// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LogicCircuit.Editor;

public static class CircuitVerilog
{
    public static string Export(CircuitDocument document, Guid sheetId)
    {
        var names = new HdlNames(document, true);
        var done = new HashSet<Guid>();
        var active = new HashSet<Guid>();
        var output = new StringBuilder("// LogicCircuit Verilog. The final module is the selected circuit.\n");
        void Visit(Guid id)
        {
            if (done.Contains(id)) return;
            if (active.Count >= 256 || !active.Add(id)) throw new InvalidDataException("Recursive or excessively deep HDL hierarchy.");
            var sheet = document.FindSheet(id) ?? throw new InvalidDataException($"Missing logical circuit {id}.");
            foreach (var child in sheet.Elements.Where(e => e.Kind == "Subcircuit")) Visit(child.DefinitionId);
            WriteModule(output, new HdlSheet(sheet), names);
            active.Remove(id);
            done.Add(id);
        }
        Visit(sheetId);
        return output.ToString();
    }

    private static string Net(int bit) => "lcInternalNet" + bit;
    private static string Bus(HdlPort port) => port.Bits.Length == 1 ? Net(port.Bits[0]) :
        "{" + string.Join(", ", port.Bits.Reverse().Select(Net)) + "}";
    private static string Range(int width) => width == 1 ? "" : $"[{width-1}:0] ";

    private static void WriteModule(StringBuilder output, HdlSheet graph, HdlNames names)
    {
        var ports = graph.Boundary.ToList();
        var io = ports.Select(p => (p.Element.Kind == "InputPin" ? "input wire " : "output wire ") +
            Range(p.Ports[0].Bits.Length) + names.Ports[p.Element.DefinitionId]);
        output.AppendLine($"\nmodule {names.Modules[graph.Sheet.Id]}({string.Join(", ", io)});");
        // LogicCircuit resolves multiple enabled tri-state drivers to low when any drives zero.
        foreach (int bit in graph.Nets) output.AppendLine($"  {(graph.WiredAnd.Contains(bit) ? "wand" : "wire")} {Net(bit)};");
        int serial = 0;
        foreach (var part in graph.Parts)
        {
            var e = part.Element;
            serial++;
            switch (e.Kind)
            {
                case "InputPin":
                    output.AppendLine($"  assign {Bus(part.Ports[0])} = {names.Ports[e.DefinitionId]};");
                    break;
                case "OutputPin":
                    output.AppendLine($"  assign {names.Ports[e.DefinitionId]} = {Bus(part.Ports[0])};");
                    break;
                case "Constant":
                    int width = part.Ports[0].Bits.Length;
                    output.AppendLine($"  assign {Bus(part.Ports[0])} = {width}'h{(HdlSheet.Constant(e) & DeviceSettings.Mask(width)):X};");
                    break;
                case "And": case "Or": case "Xor": case "Not":
                    var operands = part.Ports.Where(p => !p.Terminal.IsOutput && graph.Driven.Contains(p.Bits[0])).ToArray();
                    if (operands.Length == 0) break;
                    string expression;
                    if (e.Kind == "Not")
                        expression = e.Inverted ? $"({Bus(operands[0])} === 1'b0)" : Bus(operands[0]);
                    else
                    {
                        // A dynamically floating input counts as high for AND and low for OR/XOR.
                        var test = e.Kind == "And" ? " !== 1'b0" : " === 1'b1";
                        string op = e.Kind == "And" ? " & " : e.Kind == "Or" ? " | " : " ^ ";
                        expression = "(" + string.Join(op, operands.Select(p => "(" + Bus(p) + test + ")")) + ")";
                        if (e.Inverted) expression = "~" + expression;
                    }
                    output.AppendLine($"  assign {Bus(part["q"])} = {expression};");
                    break;
                case "TriState1": case "TriState2":
                    output.AppendLine($"  assign {Bus(part["q"])} = ({Bus(part["Enable"])} === 1'b1) ? {Bus(part["x1"])} : 1'bz;");
                    break;
                case "Subcircuit":
                    var binds = part.Ports.Select(p => "." + names.Ports[p.Terminal.PinId!.Value] + "(" + Bus(p) + ")");
                    output.AppendLine($"  {names.Modules[e.DefinitionId]} lcInternalInst{serial} ({string.Join(", ", binds)});");
                    break;
                case "Memory": case "GraphicsArray":
                    WriteMemory(output, part, "lcInternalMem" + serial);
                    break;
                case "Splitter": case "Probe": case "Led": case "SevenSegment":
                case "LedMatrix": case "TextNote": case "Sound":
                    // Splitters are resolved into bit aliases. Display-only devices have no HDL output.
                    break;
                default:
                    throw new NotSupportedException($"{graph.Sheet.Name}: {e.Kind} ({e.Label}) cannot be exported to Verilog. Use an input pin for a clock, button or sensor.");
            }
        }
        output.AppendLine("endmodule");
    }

    private static void WriteMemory(StringBuilder o, HdlPart part, string name)
    {
        var e = part.Element;
        var memory = new DeviceMemory(e, true);
        int count = memory.CellCount, bits = memory.DataBitWidth;
        bool graphics = e.Kind == "GraphicsArray";
        bool writable = graphics || e.Flag("Writable");
        string startup = writable ? e.Get("OnStart", graphics ? "Zeros" : "Random") : "Data";
        // Saved RAM/ROM contents are emitted in-word, independent of host endianness.
        o.AppendLine($"  reg [{bits - 1}:0] {name} [0:{count - 1}];");
        o.AppendLine($"  integer {name}Index;");
        o.AppendLine("  initial begin");
        string initial = startup switch { "Ones" => $"{bits}'h{DeviceSettings.Mask(bits):X}", "Random" => "$random", _ => "0" };
        o.AppendLine($"    for ({name}Index = 0; {name}Index < {count}; {name}Index = {name}Index + 1) {name}[{name}Index] = {initial};");
        if (startup == "Data" && !graphics)
        {
            for (uint addr = 0; addr < count; addr++)
            {
                uint word = memory.Read(addr);
                if (word != 0) o.AppendLine($"    {name}[{addr}] = {bits}'h{word:X};");
            }
        }
        o.AppendLine("  end");
        string address = Bus(part["Address"]);
        string Read(string a) => graphics ? $"(({a} < {count}) ? {name}[{a}] : {bits}'d0)" : $"{name}[{a}]";
        o.AppendLine($"  assign {Bus(part["DataOut"])} = {Read(address)};");
        if (part.Ports.Any(p => p.Terminal.Name == "DataOut2"))
            o.AppendLine($"  assign {Bus(part["DataOut2"])} = {Read(Bus(part["Address2"]))};");
        if (writable)
        {
            string edge = e.Flag("WriteOn1") ? "posedge" : "negedge";
            string valid = graphics ? $"if ({address} < {count}) " : "";
            o.AppendLine($"  always @({edge} {Bus(part["Write"])}) {valid}{name}[{address}] <= {Bus(part["DataIn"])};");
        }
    }
}
