using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LogicCircuit.Editor;

/// <summary>A running instance of one sheet, including independent instances of every child circuit.</summary>
public sealed partial class CircuitSimulation {
    private readonly Dictionary<Guid, Part> visible = new();
    private readonly Dictionary<Instance,InstanceState> instances = new();
    private InstanceState? currentState;
    private readonly List<Part> parts = new();
    private readonly List<int> soundInputs = new();
    private CircuitState? state;
    private bool stopped;

    public bool IsValid => Error == null;
    public string? Error { get; private set; }
    public Instance RootInstance { get; private set; } = null!;
    public Instance CurrentInstance { get; private set; } = null!;
    public sealed record ScopeChannel(Guid RuntimeId, string Label);
    public IReadOnlyList<ScopeChannel> ConnectedProbes { get; private set; } = Array.Empty<ScopeChannel>();

    private void BindProbeChannels(HashSet<int> driven) {
        var channels = new List<ScopeChannel>();
        void Collect(Instance instance, string path) {
            foreach (var part in instances[instance].Parts) {
                if (part.Element.Kind != "Probe" || !part.Ports[0].Bus.Bits.Any(driven.Contains)) continue;
                var e = part.Element;
                string name = e.Label == "Probe" ? $"Probe ({e.Position.X}, {e.Position.Y})" : e.Label;
                channels.Add(new ScopeChannel(Handle(part), path + "/" + name));
            }
            foreach (var child in instance.Children) {
                var point = child.Symbol!.Position;
                Collect(child, $"{path}/{child.Sheet.Name} ({point.X}, {point.Y})");
            }
        }
        Collect(RootInstance, RootInstance.Sheet.Name);
        ConnectedProbes = channels;
    }
    public sealed class Instance {
        private readonly List<Instance> children = new();
        public CircuitSheet Sheet { get; }
        public CircuitElement? Symbol { get; }
        public Instance? Parent { get; }
        public IReadOnlyList<Instance> Children => children;
        internal Instance(CircuitSheet sheet, Instance? parent,CircuitElement? symbol) {
            Sheet=sheet; Parent=parent; Symbol=symbol;
            parent?.children.Add(this);
        }
    }
    private sealed record InstanceState(SheetPlan Plan, Dictionary<int,Bus> Nets, Part[] Parts);
    public bool SelectInstance(Instance instance) {
        if (stopped || !IsValid || instance==null || !instances.TryGetValue(instance,out var data)) return false;
        CurrentInstance=instance;
        currentState=data;
        return true;
    }
    private Part? FindPart(Guid id) {
        if(currentState!=null && currentState.Plan.Symbols.TryGetValue(id,out int index)) return currentState.Parts[index];
        return visible.GetValueOrDefault(id);
    }
    // UI handles stay bound to the exact device even if an input dialog outlives instance navigation.
    private Guid Handle(Part part) {
        if(part.Handle.HasValue)return part.Handle.Value;
        Guid id=Guid.NewGuid();
        visible.Add(id,part);part.Handle=id;
        return id;
    }
    public Guid? RuntimeId(Guid symbolId) => FindPart(symbolId) is {} part ? Handle(part) : null;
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
            Error = "The circuit did not settle. Check for combinational feedback or an oscillating loop.";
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
        if (stopped || !IsValid || FindPart(symbolId) is not {} part || !CanSet(part)) return false;
        Assign(part,value);
        Evaluate(false);
        return IsValid;
    }

    // Apply a complete test vector before the network settles, including simultaneous edge changes.
    public bool SetInputs(IReadOnlyDictionary<Guid,uint> inputs) {
        if (stopped || !IsValid) return false;
        foreach (var id in inputs.Keys)
            if (FindPart(id) is not {} part || !CanSet(part)) return false;
        foreach (var pair in inputs) Assign(FindPart(pair.Key)!,pair.Value);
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
        if (FindPart(symbolId) is not {} part || part.Source == null) return false;
        return SetInput(symbolId, unchecked(part.Source.Value + 1));
    }

    public bool SetButtonPressed(Guid symbolId, bool pressed) {
        if (FindPart(symbolId) is not {} part || part.Element.Kind != "Button") return false;
        if (part.Element.Flag("IsToggle")) return !pressed || ToggleInput(symbolId);
        return SetInput(symbolId, (pressed ^ part.Element.Flag("Inverted")) ? 1u : 0u);
    }

    public string ReadAt(GridPoint point) => IsValid && currentState!=null && currentState.Plan.Points.TryGetValue(point,out int net)
        ? Render(currentState.Nets[net]) : "?";
    public string ReadWire(Guid wireId) => IsValid && currentState!=null && currentState.Plan.Wires.TryGetValue(wireId,out int net)
        ? Render(currentState.Nets[net]) : "?";
    public string ReadSymbol(Guid symbolId) {
        if (!IsValid || FindPart(symbolId) is not {} part) return "?";
        if (part.Element.Kind == "SevenSegment")
            return string.Concat(part.Ports.Select(p => Render(p.Bus)));
        if (part.Element.Kind is "TextNote" or "Subcircuit" or "LedMatrix" or "GraphicsArray") return "";
        Port? port = part.Ports.FirstOrDefault(p => p.Pin.IsOutput) ?? part.Ports.FirstOrDefault();
        return port == null ? "" : Render(port.Bus);
    }

    public DeviceMemory? GetMemory(Guid symbolId) => FindPart(symbolId)?.Memory;
    public DeviceLedMatrix? GetDisplayMatrix(Guid symbolId) => FindPart(symbolId)?.Matrix;
    public bool SetMemoryCell(Guid runtimeId, uint address, uint value) {
        if (stopped || !IsValid || state == null || FindPart(runtimeId) is not {} part ||
            part.Memory is not { } memory || part.MemoryFunction == null) return false;
        if (!memory.IsGraphics && !part.Element.Flag("Writable") || address >= memory.CellCount ||
            value > DeviceSettings.Mask(memory.DataBitWidth)) return false;
        memory.SetCell(address,value);
        state.MarkUpdated(part.MemoryFunction);
        Evaluate(false);
        return IsValid;
    }

    /// <summary>Instance-specific handle for a child inside a composite display, valid for this run.</summary>
    public Guid? ResolveDisplayChild(Guid parentRuntimeId, Guid originalChildSymbolId) {
        if(FindPart(parentRuntimeId)?.Child is not {} child) return null;
        var data=instances[child];
        return data.Plan.Symbols.TryGetValue(originalChildSymbolId,out int index) ? Handle(data.Parts[index]) : null;
    }

    public CircuitElement? ResolveElement(Guid runtimeId) => FindPart(runtimeId)?.Element;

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
        throw new InvalidDataException($"Constant '{e.Label}' has an invalid value '{text}'.");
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
        public Instance? Child;
        public Guid? Handle;
        public bool Tristate => Element.Kind is "TriState1" or "TriState2";
    }
}
