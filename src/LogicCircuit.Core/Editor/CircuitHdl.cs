// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LogicCircuit.Editor;

internal sealed record HdlPort(CircuitTerminal Terminal, int[] Bits);
internal sealed record HdlPart(CircuitElement Element, HdlPort[] Ports)
{
    public HdlPort this[string name] => Ports.Single(p => p.Terminal.Name == name);
}

internal sealed class HdlSheet
{
    public CircuitSheet Sheet { get; }
    public readonly List<HdlPart> Parts = [];
    public readonly HashSet<int> Driven = [];
    public readonly SortedSet<int> Nets = [];
    public readonly HashSet<int> WiredAnd = [];
    public IEnumerable<HdlPart> Boundary => Parts.Where(p => p.Element.Kind is "InputPin" or "OutputPin");

    public HdlSheet(CircuitSheet sheet)
    {
        Sheet = sheet;
        var plan = new CircuitSimulation.SheetPlan(sheet);
        var set = new CircuitSimulation.Sets();
        var buses = plan.Widths.ToDictionary(p => p.Key,
            p => Enumerable.Range(0, Math.Max(1, p.Value)).Select(_ => set.Add()).ToArray());
        foreach (var item in plan.Elements.Where(x => x.Element.Kind == "Splitter"))
        {
            var wide = buses[item.Pins.Single(p => p.Pin.Name == "Wide").Bus];
            foreach (var pin in item.Pins.Where(p => p.Pin.Name != "Wide"))
            {
                int start = int.Parse(pin.Pin.Name.AsSpan(3), CultureInfo.InvariantCulture);
                var narrow = buses[pin.Bus];
                for (int bit = 0; bit < narrow.Length; bit++) set.Join(wide[start + bit], narrow[bit]);
            }
        }
        var shared = new Dictionary<int,bool>();
        foreach (var item in plan.Elements)
        {
            var ports = item.Pins.Select(p => new HdlPort(p.Pin, buses[p.Bus].Select(set.Find).ToArray())).ToArray();
            Parts.Add(new(item.Element, ports));
            foreach (var port in ports)
            {
                Nets.UnionWith(port.Bits);
                if (!port.Terminal.IsOutput) continue;
                bool tristate = item.Element.Kind is "TriState1" or "TriState2";
                foreach (int bit in port.Bits)
                {
                    if (shared.TryGetValue(bit, out var other) && !(other && tristate))
                        throw new InvalidDataException($"{sheet.Name}: multiple outputs drive the same bit at {item.Element.Label}.");
                    if (shared.ContainsKey(bit)) WiredAnd.Add(bit);
                    shared[bit] = tristate;
                    Driven.Add(bit);
                }
            }
        }
    }
    public static uint Constant(CircuitElement e)
    {
        if (!long.TryParse(e.Get("Value", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new InvalidDataException($"Invalid constant: {e.Label}");
        return unchecked((uint)value);
    }
}

internal sealed class HdlNames
{
    public readonly Dictionary<Guid,string> Modules = [];
    public readonly Dictionary<Guid,string> Ports = [];
    private readonly bool verilog;
    public HdlNames(CircuitDocument document, bool verilog)
    {
        this.verilog = verilog;
        var modules = new HashSet<string>(verilog ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        if (!verilog)
        {
            modules.UnionWith(["Nand", "RAM8", "RAM64", "RAM512", "RAM4K", "RAM16K", "ROM32K", "CON", "PRN", "AUX", "NUL"]);
            for (int i = 1; i <= 9; i++) { modules.Add("COM" + i); modules.Add("LPT" + i); }
        }
        foreach (var sheet in document.Sheets)
        {
            Modules.Add(sheet.Id, Allocate(sheet.Name, modules));
            var scope = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pin in sheet.Elements.Where(x => x.Kind is "InputPin" or "OutputPin"))
                Ports.Add(pin.DefinitionId, Allocate(pin.Get("Name", pin.Label), scope));
        }
    }

    private string Allocate(string name, HashSet<string> used)
    {
        var result = new StringBuilder();
        foreach (var ch in name)
        {
            if (char.IsAsciiLetterOrDigit(ch) || (verilog && ch == '_')) result.Append(ch);
            else result.Append('U').Append(((int)ch).ToString("X4", CultureInfo.InvariantCulture));
        }
        string stem = result.ToString();
        if (stem.Length == 0 || !char.IsAsciiLetter(stem[0]) || stem.StartsWith("lcInternal", StringComparison.Ordinal) ||
            (!verilog && stem is "CHIP" or "IN" or "OUT" or "PARTS" or "true" or "false" or "BUILTIN" or "CLOCKED"))
            stem = "User" + stem;
        string next = stem;
        for (int i = 2; !used.Add(next); i++) next = stem + i.ToString(CultureInfo.InvariantCulture);
        // Escaping permits reserved words, including those added in newer Verilog standards.
        return verilog ? "\\" + next + " " : next;
    }
}
