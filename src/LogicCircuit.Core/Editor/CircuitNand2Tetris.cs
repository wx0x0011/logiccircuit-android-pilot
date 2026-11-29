// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LogicCircuit.Editor;

public static class CircuitNand2Tetris
{
    public static string Export(CircuitDocument document, Guid sheetId)
    {
        var files = ExportProject(document, sheetId);
        var names = new HdlNames(document, false);
        return files[names.Modules[sheetId] + ".hdl"];
    }

    public static IReadOnlyDictionary<string,string> ExportProject(CircuitDocument document, Guid sheetId)
    {
        var names = new HdlNames(document, false);
        var result = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        CombinationalDependencies.Check(document, sheetId,
            sheet => new NotSupportedException($"{sheet.Name}: combinational feedback (gate latch) cannot be loaded by the Nand2Tetris simulator. Export this circuit to Verilog."),
            checkedSheet: graph => result.Add(names.Modules[graph.Sheet.Id] + ".hdl", new Emitter(graph, names).Export()));
        return result;
    }

    private sealed class Emitter(HdlSheet graph, HdlNames names)
    {
        private readonly StringBuilder text = new();
        private readonly Dictionary<int,string> sources = [];
        private int sequence;

        public string Export()
        {
            string name = names.Modules[graph.Sheet.Id];
            text.AppendLine($"CHIP {name} {{");
            var boundary = graph.Boundary.ToArray();
            void Interface(string kind, string keyword)
            {
                var pins = boundary.Where(p => p.Element.Kind == kind).Select(p =>
                {
                    int bits = p.Ports[0].Bits.Length;
                    return names.Ports[p.Element.DefinitionId] + (bits == 1 ? "" : $"[{bits}]");
                }).ToArray();
                if (pins.Length != 0) text.AppendLine($"    {keyword} {string.Join(", ", pins)};");
            }
            Interface("InputPin", "IN");
            Interface("OutputPin", "OUT");
            text.AppendLine("    PARTS:");
            foreach (var p in graph.Parts)
            {
                if (p.Element.Kind == "InputPin")
                    foreach (var (bit, i) in p.Ports[0].Bits.Select((bit,i) => (bit,i)))
                        sources.Add(bit, Slice(names.Ports[p.Element.DefinitionId], p.Ports[0].Bits.Length, i));
                if (p.Element.Kind == "Constant")
                {
                    uint value = HdlSheet.Constant(p.Element);
                    for (int i = 0; i < p.Ports[0].Bits.Length; i++)
                        sources.Add(p.Ports[0].Bits[i], ((value >> i) & 1) == 0 ? "false" : "true");
                }
            }
            foreach (var p in graph.Parts)
            {
                var e = p.Element;
                switch (e.Kind)
                {
                    case "InputPin": case "OutputPin": case "Constant": case "Splitter":
                    case "Probe": case "Led": case "SevenSegment": case "LedMatrix": case "TextNote": case "Sound":
                        break;
                    case "And": case "Or": case "Xor": case "Not":
                        Gate(p);
                        break;
                    case "Subcircuit":
                        if (graph.Sheet.Id == e.DefinitionId) throw new InvalidDataException("Recursive HDL component.");
                        Instance(names.Modules[e.DefinitionId],
                            p.Ports.Select(port => (names.Ports[port.Terminal.PinId!.Value], port)));
                        break;
                    case "Memory":
                        Memory(p);
                        break;
                    default:
                        throw new NotSupportedException($"{graph.Sheet.Name}: {e.Kind} ({e.Label}) has no Nand2Tetris HDL equivalent.");
                }
            }
            foreach (var p in boundary.Where(p => p.Element.Kind == "OutputPin"))
            {
                var port = p.Ports[0];
                for (int i = 0; i < port.Bits.Length; i++)
                    Copy(Source(port.Bits[i]), Slice(names.Ports[p.Element.DefinitionId], port.Bits.Length, i));
            }
            text.AppendLine("}");
            return text.ToString();
        }

        private static string Slice(string name, int width, int index) => width == 1 ? name : $"{name}[{index}]";
        private static string Net(int bit) => "lcInternalNet" + bit;
        private string Temp() => "lcInternalGate" + sequence++;
        private string Source(int bit)
        {
            if (!graph.Driven.Contains(bit))
                throw new InvalidDataException($"{graph.Sheet.Name}: floating input or output cannot be represented in two-state HDL.");
            return sources.GetValueOrDefault(bit) ?? Net(bit);
        }
        private string Nand(string a, string b, string? output = null)
        {
            string result = output ?? Temp();
            text.AppendLine($"    Nand(a={a}, b={b}, out={result});");
            return result;
        }
        private string Not(string a, string? output = null) => Nand(a, a, output);
        private void Copy(string a, string output) => Not(Not(a), output);

        private void Gate(HdlPart p)
        {
            var e = p.Element;
            var inputs = p.Ports.Where(port => !port.Terminal.IsOutput && graph.Driven.Contains(port.Bits[0]))
                .Select(port => Source(port.Bits[0])).ToArray();
            if (inputs.Length == 0)
                throw new InvalidDataException($"{graph.Sheet.Name}: {e.Label} has no driven inputs.");
            string destination = Net(p["q"].Bits[0]);
            if (e.Kind == "Not")
            {
                if (e.Inverted) Not(inputs[0], destination); else Copy(inputs[0], destination);
                return;
            }
            string value = inputs[0];
            for (int i = 1; i < inputs.Length; i++)
            {
                string b = inputs[i];
                switch (e.Kind)
                {
                    case "And": value = Not(Nand(value, b)); break;
                    case "Or": value = Nand(Not(value), Not(b)); break;
                    case "Xor":
                        string t = Nand(value, b);
                        value = Nand(Nand(value, t), Nand(b, t));
                        break;
                }
            }
            if (e.Inverted) Not(value, destination); else Copy(value, destination);
        }

        private void Instance(string chip, IEnumerable<(string Name,HdlPort Port)> pins)
        {
            var bindings = new List<string>();
            foreach (var (name, port) in pins)
            {
                for (int i = 0; i < port.Bits.Length; i++)
                {
                    string target = port.Terminal.IsOutput ? Net(port.Bits[i]) : Source(port.Bits[i]);
                    bindings.Add($"{Slice(name, port.Bits.Length, i)}={target}");
                }
            }
            text.AppendLine($"    {chip}({string.Join(", ", bindings)});");
        }

        private void Memory(HdlPart p)
        {
            var e = p.Element;
            int bits = p["Address"].Bits.Length;
            if (p["DataOut"].Bits.Length != 16 || e.Flag("DualPort"))
                throw new NotSupportedException($"{graph.Sheet.Name}: Nand2Tetris memory requires a single read port and 16-bit data.");
            if (!e.Flag("Writable"))
            {
                if (bits != 15 || !string.IsNullOrWhiteSpace(e.Get("Data")))
                    throw new NotSupportedException("ROM32K requires 15 address bits and an external .hack image. Embedded ROM contents cannot be represented in one HDL file.");
                Instance("ROM32K", [("address", p["Address"]), ("out", p["DataOut"])]);
                return;
            }
            if (e.Flag("WriteOn1")) throw new NotSupportedException("Nand2Tetris RAM uses the platform clock; rising-edge write mode is unsupported.");
            string name = bits switch { 3 => "RAM8", 6 => "RAM64", 9 => "RAM512", 12 => "RAM4K", 14 => "RAM16K",
                _ => throw new NotSupportedException("Nand2Tetris RAM supports 3, 6, 9, 12 or 14 address bits.") };
            if (e.Get("OnStart") is "Ones" or "Data")
                throw new NotSupportedException("Nand2Tetris RAM cannot embed an initial memory image.");
            text.AppendLine("    // RAM writes follow the Nand2Tetris simulator's implicit clock while load is high.");
            Instance(name, [("address", p["Address"]), ("in", p["DataIn"]), ("load", p["Write"]), ("out", p["DataOut"])]);
        }
    }
}
