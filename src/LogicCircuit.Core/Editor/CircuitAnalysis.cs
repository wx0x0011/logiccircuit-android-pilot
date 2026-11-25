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

    public CircuitTruthTable(CircuitDocument document, Guid sheetId) {
        var sheet = document.FindSheet(sheetId) ?? throw new ArgumentException("找不到选中的电路。");
        CombinationalDependencies.Check(document, sheetId,
            current => new InvalidOperationException($"图纸 {current.Name} 含信号反馈。请用示波器观察时序。"),
            validate: current => {
                if (current.Elements.Any(e => e.Kind is "Clock" or "Sensor" or "GraphicsArray" ||
                    e.Kind == "Memory" && e.Flag("Writable")))
                    throw new InvalidOperationException("这个电路包含时序输入或可写存储器。请使用示波器观察随时间变化的输出。");
            });
        inputs = sheet.Elements.Where(e => e.Kind is "InputPin" or "Button").ToArray();
        outputs = sheet.Elements.Where(e => e.Kind is "OutputPin" or "Probe" or "Led" or "SevenSegment").ToArray();
        if (outputs.Length == 0) throw new InvalidOperationException("在图纸上放置输出引脚、探针或 LED 后可以生成真值表。");
        widths = inputs.Select(e => int.TryParse(e.Get("BitWidth","1"), out int n) ? Math.Clamp(n,1,32) : 1).ToArray();
        int bits = widths.Sum();
        if (bits > 16) throw new InvalidOperationException($"输入共 {bits} 位。交互真值表支持最多 16 位，较大电路可按子电路查看。");
        RowCount = 1 << bits;
        simulation = new CircuitSimulation(document, sheetId);
        if (!simulation.IsValid) throw new InvalidOperationException(simulation.Error ?? "仿真无法启动。");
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
            if (!simulation.SetInputs(vector)) throw new InvalidOperationException(simulation.Error ?? "无法计算此行。");
            if (inputs.Length != 0) text.Append("\t│\t");
            text.AppendJoin('\t', outputs.Select(o => simulation.ReadSymbol(o.Id))).AppendLine();
        }
        return text.ToString();
    }
}
