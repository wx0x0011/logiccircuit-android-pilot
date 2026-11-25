using System;
using System.Collections.Generic;
using System.Linq;

namespace LogicCircuit.Editor;

/// <summary>Interactive testing of an isolated project snapshot, using the same simulator as the canvas.</summary>
public sealed class ScriptProject {
    private readonly CircuitDocument document;
    public ScriptProject(CircuitDocument document) { this.document = document; }
    public string Name => document.Name;
    public string[] SheetNames => document.Sheets.Select(sheet => sheet.Name).ToArray();
    public CircuitTester CreateTester(string circuitName) => Tester(circuitName);
    public CircuitTester Tester() => new(document, document.ActiveSheet);
    public CircuitTester Tester(string circuitName) {
        var sheet = document.Sheets.FirstOrDefault(s => s.Name == circuitName);
        return sheet == null ? throw new ArgumentException($"没有名为 {circuitName} 的电路。") : new(document, sheet);
    }
}

public sealed class CircuitTester {
    private readonly CircuitSimulation simulation;
    private readonly Dictionary<string,CircuitElement> inputs, outputs;
    private readonly Dictionary<Guid,uint> pending = new();

    internal CircuitTester(CircuitDocument document, CircuitSheet sheet) {
        Dictionary<string,CircuitElement> Named(params string[] kinds) {
            var result = new Dictionary<string,CircuitElement>(StringComparer.Ordinal);
            foreach (var element in sheet.Elements.Where(e => kinds.Contains(e.Kind))) {
                // Desktop pin names are unique. Unnamed probes and buttons may repeat.
                string name = element.Label;
                if (!result.TryAdd(name,element)) result[$"{name}_{element.Id:N}"] = element;
            }
            return result;
        }
        inputs = Named("InputPin","Button");
        outputs = Named("OutputPin","Probe","Led");
        simulation = new CircuitSimulation(document,sheet.Id);
        if (!simulation.IsValid) throw new InvalidOperationException(simulation.Error);
    }
    public string[] InputNames => inputs.Keys.ToArray();
    public string[] OutputNames => outputs.Keys.ToArray();
    public void SetInput(string inputName, int value) {
        if (!inputs.TryGetValue(inputName,out var element)) throw new ArgumentException($"找不到输入 {inputName}。");
        int bits = CircuitGeometry.Pins(element)[0].BitWidth;
        if (bits < 32 && (value < 0 || (uint)value >= (1u << bits))) throw new ArgumentOutOfRangeException(nameof(value), $"输入 {inputName} 只有 {bits} 位。");
        pending[element.Id] = unchecked((uint)value);
    }
    public bool Evaluate() {
        bool valid = simulation.SetInputs(pending);
        pending.Clear();
        return valid;
    }
    public void Tick() { if (Evaluate()) simulation.Tick(); }
    public long GetStateOutput(string outputName) {
        if (!outputs.TryGetValue(outputName,out var output)) throw new ArgumentException($"找不到输出 {outputName}。");
        return simulation.PackedOutput(output.Id).Packed;
    }
    public int GetOutput(string outputName) {
        if (!outputs.TryGetValue(outputName,out var output)) throw new ArgumentException($"找不到输出 {outputName}。");
        var (packed,width) = simulation.PackedOutput(output.Id);
        int result = 0;
        for (int bit=0; bit<width; bit++) {
            var signal = (State)((packed >> (2*bit)) & 3L);
            if (signal == State.Off) throw new InvalidOperationException("输出包含高阻位。可用 GetStateOutput 读取三态值。");
            if (signal == State.On1) result |= 1 << bit;
        }
        return result;
    }
}

public sealed partial class CircuitSimulation {
    internal (long Packed, int Width) PackedOutput(Guid id) {
        if (!IsValid || state == null || !visible.TryGetValue(id,out var part) || part.Ports.Length == 0)
            throw new InvalidOperationException(Error ?? "找不到可读取的输出。");
        var bits = part.Ports[0].Bus.Bits;
        long packed = 0;
        for (int i=0; i<bits.Length; i++) packed |= (long)state[bits[i]] << (2*i);
        return (packed,bits.Length);
    }
}
