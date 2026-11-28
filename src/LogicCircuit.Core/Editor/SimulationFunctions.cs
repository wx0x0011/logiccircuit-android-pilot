using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LogicCircuit.Editor;

public sealed partial class CircuitSimulation {
    private readonly HashSet<Guid> persistentDefinitions = new();

    private void Define(Part part, CircuitState state, HashSet<int> driven) {
        var element = part.Element;
        if (part.InternalPin) return;
        switch (element.Kind) {
        case "Unknown":
            throw new InvalidDataException($"Cannot simulate component '{element.Label}' ({element.DefinitionId}).");
        case "Sound":
            soundInputs.Add(part.Ports.Single().Bus.Bits[0]);
            return;
        case "Probe": case "Led": case "SevenSegment": case "TextNote":
        case "Subcircuit": case "OutputPin": case "Splitter":
            return;
        case "Sensor": case "Clock": case "Button": case "Constant": case "InputPin":
            if (element.Kind == "Sensor") part.Sensor = new DeviceSensor(element);
            var output = part.Ports.Single(p => p.Pin.IsOutput);
            part.Source = new SourceFunction(state, output.Drive!, part.Sensor?.Value ?? Initial(element));
            if (element.Kind is "Clock" or "Sensor") clocked.Add(part);
            return;
        case "Memory": case "GraphicsArray":
            if (element.Kind == "Memory" && element.Flag("Writable") && element.Get("OnStart") is "Data" or "3" &&
                !persistentDefinitions.Add(element.DefinitionId))
                throw new InvalidDataException("A simulation can contain only one instance of each persistent RAM component.");
            part.Memory = new DeviceMemory(element);
            part.MemoryFunction = new MemoryFunction(state,part);
            state.MarkUpdated(part.MemoryFunction);
            return;
        case "LedMatrix":
            part.Matrix = new DeviceLedMatrix(element);
            state.MarkUpdated(new MatrixFunction(state,part));
            clocked.Add(part);
            return;
        }
        int result = part.Ports.Single(p => p.Pin.IsOutput).Drive![0];
        Port[] pins = part.Ports.Where(p => !p.Pin.IsOutput).ToArray();
        if (part.Tristate) {
            Port enable = pins.Single(p => p.Pin.Name == "Enable");
            Port data = pins.Single(p => p != enable);
            // Both native symbols pass data when enabled; the control pin is drawn on opposite sides.
            state.MarkUpdated(new GateFunction(state, new[] { data.Bus.Bits[0],enable.Bus.Bits[0] },result,"TriState",false));
            return;
        }
        var input = pins.Select(p => p.Bus.Bits[0]).Where(driven.Contains).ToArray();
        // Native gate compilation skips physically undriven pins. With no driver at all its output remains z.
        if (input.Length == 0) return;
        CircuitFunction function = (element.Kind, element.Inverted) switch {
            ("And",false) => FunctionAnd.Create(state,input,result),
            ("Xor",false) => FunctionXor.Create(state,input,result),
            ("Not",_) or ("Or",_) or ("And",true) or ("Xor",true) =>
                new GateFunction(state,input,result,element.Kind,element.Inverted),
            _ => throw new InvalidDataException($"Cannot simulate component type '{element.Kind}'.")
        };
        state.MarkUpdated(function);
    }

    private sealed class SourceFunction : CircuitFunction {
        private readonly uint mask;
        private uint value;
        public uint Value {
            get => value;
            set {
                uint normalized = value & mask;
                if (normalized == this.value) return;
                this.value = normalized;
                CircuitState.MarkUpdated(this);
            }
        }
        public SourceFunction(CircuitState state,int[] output,uint initial) : base(state,null,output) {
            mask = output.Length == 32 ? uint.MaxValue : (1u << output.Length)-1u;
            value = initial & mask;
        }
        public override bool Evaluate() => SetResult(unchecked((int)Value));
        public override string ReportName => "Input";
    }

    private sealed class GateFunction : CircuitFunction {
        private readonly string kind;
        private readonly bool inverted;
        private readonly int input;
        public GateFunction(CircuitState state,int[] inputs,int output,string kind,bool inverted)
            : base(state,inputs,output) {
            this.kind = kind; this.inverted = inverted; input = inputs[0];
        }
        public override bool Evaluate() {
            State value = kind switch {
                "Not" => inverted ? Not(CircuitState[input]) : CircuitState[input],
                "Or" => Or(),
                "And" => And(),
                "Xor" => FromBool((Count(State.On1) & 1) != 0),
                "TriState" => ControlledState(State.On1),
                _ => throw new InvalidOperationException()
            };
            return SetResult0(kind != "Not" && inverted ? Not(value) : value);
        }
        public override string ReportName => kind;
    }

    private sealed class MemoryFunction : CircuitFunction {
        private readonly int[] address, input, address2, write;
        private readonly DeviceMemory memory;
        private readonly int outputWidth, secondWidth;
        public MemoryFunction(CircuitState state, Part part) : base(state,
            part.Ports.Where(p=>!p.Pin.IsOutput).SelectMany(p=>p.Bus.Bits).ToArray(),
            Find(part,"DataOut").Concat(Find(part,"DataOut2")).ToArray()) {
            address = Find(part,"Address"); address2 = Find(part,"Address2");
            input = Find(part,"DataIn"); write = Find(part,"Write");
            outputWidth = Find(part,"DataOut").Length; secondWidth = Find(part,"DataOut2").Length;
            if (address.Length == 0 || outputWidth == 0)
                throw new InvalidDataException($"Cannot resolve the address or data ports of memory '{part.Element.Label}'.");
            memory = part.Memory!;
        }
        private static int[] Find(Part part,string name) {
            Port? p=part.Ports.FirstOrDefault(t=>t.Pin.Name == name);
            return p?.Drive ?? p?.Bus.Bits ?? Array.Empty<int>();
        }
        public override bool Evaluate() {
            var data = memory.Evaluate((uint)ReadNumericState(address),(uint)ReadNumericState(input),
                write.Length == 1 ? CircuitState[write[0]] : State.Off,(uint)ReadNumericState(address2));
            bool changed = false;
            for (int i=0;i<outputWidth;i++) changed |= SetResult(i,FromBool((data[0] & (1u<<i)) != 0));
            for (int i=0;i<secondWidth;i++) changed |= SetResult(outputWidth+i,FromBool((data[1] & (1u<<i)) != 0));
            return changed;
        }
        public override string ReportName => "Memory";
    }

    private sealed class MatrixFunction : CircuitFunction {
        private readonly DeviceLedMatrix matrix;
        private readonly int[][] rows, columns;
        private readonly uint[] rowValues,columnValues;
        public MatrixFunction(CircuitState state, Part part) : base(state,
            part.Ports.SelectMany(p=>p.Bus.Bits).ToArray(),null) {
            matrix = part.Matrix!;
            rows = GetPins(part,"Row"); columns = GetPins(part,"Column");
            rowValues = new uint[rows.Length]; columnValues = new uint[columns.Length];
        }
        private static int[][] GetPins(Part part,string prefix) =>
            part.Ports.Where(p=>p.Pin.Name.StartsWith(prefix,StringComparison.Ordinal))
                .OrderBy(p=>int.Parse(p.Pin.Name.AsSpan(prefix.Length),System.Globalization.CultureInfo.InvariantCulture))
                .Select(p=>p.Bus.Bits).ToArray();
        public override bool Evaluate() {
            for(int i=0;i<rows.Length;i++) rowValues[i] = (uint)ReadNumericState(rows[i]);
            for(int i=0;i<columns.Length;i++) columnValues[i] = (uint)ReadNumericState(columns[i]);
            matrix.Update(rowValues,columnValues);
            return false;
        }
        public override string ReportName => "LED matrix";
    }
}
