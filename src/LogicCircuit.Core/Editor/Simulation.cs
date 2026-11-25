using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LogicCircuit.Editor;

/// <summary>A running instance of one sheet, including independent instances of every child circuit.</summary>
public sealed partial class CircuitSimulation {
    private readonly Dictionary<Guid, Part> visible = new();
    private readonly Dictionary<GridPoint, Bus> points = new();
    private readonly Dictionary<Guid, Bus> wires = new();
    private readonly List<Part> parts = new();
    private readonly List<int> soundInputs = new();
    private CircuitState? state;
    private bool stopped;

    public bool IsValid => Error == null;
    public string? Error { get; private set; }
    public bool SoundActive => !stopped && IsValid && state != null && soundInputs.Any(bit => state[bit] == State.On1);

    public CircuitSimulation(CircuitDocument document, Guid sheetId) {
        try {
            var compiler = new Compiler(this, document);
            compiler.Build(sheetId);
            Evaluate(false);
        } catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException or OverflowException or InvalidOperationException) {
            Error = ex.Message;
        }
    }

    private void Evaluate(bool clock) {
        if (stopped || !IsValid || state == null) return;
        if (!state.Evaluate(clock, Math.Clamp((long)state.Count * 128L, 4096L, 1000000L)))
            Error = "电路无法稳定。请检查组合反馈或振荡回路。";
    }

    public void Tick() {
        if (stopped || !IsValid) return;
        foreach (Part part in clocked) {
            if (part.Sensor != null) {
                part.Sensor.Tick();
                part.Source!.Value = part.Sensor.Value;
            } else if (part.Source != null) {
                part.Source.Value ^= 1;
            }
            part.Matrix?.Tick();
        }
        Evaluate(false);
    }

    public void Stop() {
        if (stopped) return;
        stopped = true;
        if (IsValid)
            foreach (Part part in parts) part.Memory?.SaveOnStop();
    }

    public bool SetInput(Guid symbolId, uint value) {
        if (stopped || !IsValid || !visible.TryGetValue(symbolId, out var part) || !CanSet(part)) return false;
        Assign(part,value);
        Evaluate(false);
        return IsValid;
    }

    // Apply a complete test vector before the network settles, including simultaneous edge changes.
    public bool SetInputs(IReadOnlyDictionary<Guid,uint> inputs) {
        if (stopped || !IsValid) return false;
        foreach (var id in inputs.Keys)
            if (!visible.TryGetValue(id, out var part) || !CanSet(part)) return false;
        foreach (var pair in inputs) Assign(visible[pair.Key],pair.Value);
        Evaluate(false);
        return IsValid;
    }

    private static bool CanSet(Part part) => part.Source != null && part.Element.Kind != "Clock" &&
        part.Sensor is not { IsInteractive: false };

    private static void Assign(Part part,uint value) {
        part.Source!.Value = value;
        if (part.Sensor != null) part.Sensor.Value = value;
    }

    public bool ToggleInput(Guid symbolId) {
        if (!visible.TryGetValue(symbolId, out var part) || part.Source == null) return false;
        return SetInput(symbolId, unchecked(part.Source.Value + 1));
    }

    public bool SetButtonPressed(Guid symbolId, bool pressed) {
        if (!visible.TryGetValue(symbolId, out var part) || part.Element.Kind != "Button") return false;
        if (part.Element.Flag("IsToggle")) return !pressed || ToggleInput(symbolId);
        return SetInput(symbolId, (pressed ^ part.Element.Flag("Inverted")) ? 1u : 0u);
    }

    public string ReadAt(GridPoint point) => IsValid && points.TryGetValue(point,out var bus) ? Render(bus) : "?";
    public string ReadWire(Guid wireId) => IsValid && wires.TryGetValue(wireId,out var bus) ? Render(bus) : "?";
    public string ReadSymbol(Guid symbolId) {
        if (!IsValid || !visible.TryGetValue(symbolId,out var part)) return "?";
        if (part.Element.Kind == "SevenSegment")
            return string.Concat(part.Ports.Select(p => Render(p.Bus)));
        if (part.Element.Kind is "TextNote" or "Subcircuit" or "LedMatrix" or "GraphicsArray") return "";
        Port? port = part.Ports.FirstOrDefault(p => p.Pin.IsOutput) ?? part.Ports.FirstOrDefault();
        return port == null ? "" : Render(port.Bus);
    }

    public DeviceMemory? GetMemory(Guid symbolId) => visible.GetValueOrDefault(symbolId)?.Memory;
    public DeviceLedMatrix? GetDisplayMatrix(Guid symbolId) => visible.GetValueOrDefault(symbolId)?.Matrix;
    public bool SetMemoryCell(Guid runtimeId, uint address, uint value) {
        if (stopped || !IsValid || state == null || !visible.TryGetValue(runtimeId,out var part) ||
            part.Memory is not { } memory || part.MemoryFunction == null) return false;
        if (!memory.IsGraphics && !part.Element.Flag("Writable") || address >= memory.CellCount ||
            value > DeviceSettings.Mask(memory.DataBitWidth)) return false;
        memory.SetCell(address,value);
        state.MarkUpdated(part.MemoryFunction);
        Evaluate(false);
        return IsValid;
    }

    /// <summary>Instance-specific handle for a child inside a composite display, valid for this run.</summary>
    public Guid? ResolveDisplayChild(Guid parentRuntimeId, Guid originalChildSymbolId) =>
        visible.TryGetValue(parentRuntimeId,out var part) && part.DisplayChildren != null &&
        part.DisplayChildren.TryGetValue(originalChildSymbolId,out var child) ? child : null;

    public CircuitElement? ResolveElement(Guid runtimeId) => visible.GetValueOrDefault(runtimeId)?.Element;

    private string Render(Bus bus) {
        if (state == null) return "?";
        if (bus.Width == 1) return state[bus.Bits[0]] switch { State.On0=>"0", State.On1=>"1", _=>"z" };
        return CircuitFunction.ToText(bus.Bits.Select(bit => state[bit]), true);
    }

    private static uint Initial(CircuitElement e) {
        if (e.Kind == "Button") return e.Flag("Inverted") ? 1u : 0u;
        if (e.Kind != "Constant") return 0;
        string text = e.Get("Value", "0");
        if (text.StartsWith("0x",StringComparison.OrdinalIgnoreCase))
            return uint.Parse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
            return unchecked((uint)value);
        throw new InvalidDataException($"常量 {e.Label} 的值无效：{text}");
    }

    private readonly List<Part> clocked = new();
    private sealed class Bus {
        public int[] Bits = Array.Empty<int>();
        public int Width;
    }

    private sealed class Port {
        public required CircuitTerminal Pin;
        public required Bus Bus;
        public int[]? Drive;
    }

    private sealed class Part {
        public required CircuitElement Element;
        public required Port[] Ports;
        public bool InternalPin;
        public SourceFunction? Source;
        public DeviceMemory? Memory;
        public MemoryFunction? MemoryFunction;
        public DeviceSensor? Sensor;
        public DeviceLedMatrix? Matrix;
        public Dictionary<Guid,Guid>? DisplayChildren;
        public bool Tristate => Element.Kind is "TriState1" or "TriState2";
    }
}
