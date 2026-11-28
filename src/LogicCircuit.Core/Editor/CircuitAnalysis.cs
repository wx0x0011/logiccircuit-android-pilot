using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

namespace LogicCircuit.Editor;

public sealed class CircuitTruthTable {
    private readonly CircuitSimulation simulation;
    private readonly CircuitElement[] inputs;
    private readonly CircuitElement[] outputs;
    private readonly int[] widths;
    public int RowCount { get; }

    public CircuitTruthTable(CircuitDocument document, Guid sheetId, bool externalPinsOnly = false) {
        var sheet = document.FindSheet(sheetId) ?? throw new ArgumentException("The selected circuit could not be found.");
        CombinationalDependencies.Check(document, sheetId,
            current => new InvalidOperationException($"Circuit '{current.Name}' contains a feedback loop. Use the oscilloscope to observe its signals over time."),
            validate: current => {
                if (current.Elements.Any(e => e.Kind is "Clock" or "Sensor" or "GraphicsArray" ||
                    e.Kind == "Memory" && e.Flag("Writable")))
                    throw new InvalidOperationException("This circuit contains a clocked input or writable memory. Use the oscilloscope to observe its outputs over time.");
            });
        if (externalPinsOnly) {
            var pins = CircuitGeometry.OrderedPins(sheet).ToArray();
            inputs = pins.Where(p => p.Kind == "InputPin").ToArray();
            outputs = pins.Where(p => p.Kind == "OutputPin").ToArray();
            if (inputs.Length == 0 || outputs.Length == 0)
                throw new InvalidOperationException("Add at least one input pin and one output pin to generate a truth table.");
        } else {
            inputs = sheet.Elements.Where(e => e.Kind is "InputPin" or "Button").ToArray();
            outputs = sheet.Elements.Where(e => e.Kind is "OutputPin" or "Probe" or "Led" or "SevenSegment").ToArray();
        }
        if (outputs.Length == 0) throw new InvalidOperationException("Add an output pin, probe, or LED to generate a truth table.");
        widths = inputs.Select(e => int.TryParse(e.Get("BitWidth","1"), out int n) ? Math.Clamp(n,1,32) : 1).ToArray();
        int bits = widths.Sum();
        if (bits > 16) throw new InvalidOperationException($"The inputs span {bits} bits. The interactive truth table supports up to 16 bits. Open a subcircuit to inspect a smaller set of inputs.");
        RowCount = 1 << bits;
        simulation = new CircuitSimulation(document, sheetId);
        if (!simulation.IsValid) throw new InvalidOperationException(simulation.Error ?? "The simulation could not start.");
    }

    public string Page(int first, int count, CancellationToken cancellationToken = default) {
        var text = new StringBuilder();
        string Name(CircuitElement e) => string.IsNullOrWhiteSpace(e.Label) ? e.Kind : e.Label.Replace('\t', ' ').Replace('\n',' ');
        text.AppendJoin('\t', inputs.Select(Name));
        if (inputs.Length != 0) text.Append("\t│\t");
        text.AppendJoin('\t', outputs.Select(Name)).AppendLine();
        int end = Math.Min(RowCount, checked(first + count));
        var vector = new Dictionary<Guid,uint>();
        for (int row = Math.Max(0, first); row < end; row++) {
            cancellationToken.ThrowIfCancellationRequested();
            int remaining = widths.Sum();
            for (int i = 0; i < inputs.Length; i++) {
                remaining -= widths[i];
                uint value = ((uint)row >> remaining) & ((1u << widths[i]) - 1);
                vector[inputs[i].Id] = value;
                if (i != 0) text.Append('\t');
                text.Append(value.ToString(CultureInfo.InvariantCulture));
            }
            if (!simulation.SetInputs(vector)) throw new InvalidOperationException(simulation.Error ?? "This row could not be evaluated.");
            if (inputs.Length != 0) text.Append("\t│\t");
            text.AppendJoin('\t', outputs.Select(o => simulation.ReadSymbol(o.Id))).AppendLine();
        }
        return text.ToString();
    }
}
