// SPDX-License-Identifier: GPL-3.0-only

using LogicCircuit.Editor;

namespace LogicCircuit.MobilePilot;

// The caller supplies the user's demo file. This fixture contains only panel labels and expected behavior.
internal sealed class NibbleDemoChecks
{
    internal readonly record struct Values(int PC, int A, int Output, int Halt, int Zero);
    internal CircuitSheet Sheet { get; }
    internal CircuitElement Step { get; }
    internal CircuitElement Reset { get; }
    private readonly Dictionary<string, Guid> probes;

    internal NibbleDemoChecks(CircuitDocument document)
    {
        Sheet = document.Sheets.Single(s => s.Name == "00 CPU Demo");
        var buttons = Sheet.Elements.Where(e => e.Kind == "Button").ToDictionary(e => e.Get("Notation"));
        Step = buttons["STEP"];
        Reset = buttons["RESET"];
        foreach (var button in new[] { Step, Reset })
        {
            var b = CircuitGeometry.Bounds(button);
            Require(b.Width == 8 && b.Height == 3 && !bool.Parse(button.Get("IsToggle","False")), "STEP/RESET geometry or switch type differs from the desktop demo.");
        }
        probes = Sheet.Elements.Where(e => e.Kind == "Probe").ToDictionary(e => e.Get("Name"), e => e.Id);
        Require(probes.Count == 14, "Expected four PC, four A, four OUT, HALT and ZERO probes.");
    }

    internal Values Read(CircuitSimulation simulation)
    {
        int Bit(string label) => simulation.ReadSymbol(probes[label]) switch
        {
            "0" => 0, "1" => 1, var value => throw new InvalidDataException($"Probe {label} reads {value}.")
        };
        int Register(string prefix) => Enumerable.Range(0,4).Sum(bit => Bit(prefix + bit) << bit);
        return new(Register("PC"), Register("A"), Register("O"), Bit("HALT"), Bit("ZERO"));
    }

    internal static void Pulse(CircuitSimulation simulation, CircuitElement button)
    {
        Require(simulation.SetButtonPressed(button.Id,true) && simulation.SetButtonPressed(button.Id,false),
            $"Could not pulse {button.Get("Notation")}.");
    }

    internal static void CheckRunningInstances(CircuitSimulation sim)
    {
        var top = sim.RootInstance;
        var system = top.Children.Single(i => i.Sheet.Name == "CPU_System");
        var core = system.Children.Single(i => i.Sheet.Name == "CPU_Core");
        var registers = core.Children.Where(i => i.Sheet.Name == "Register4").ToArray();
        Require(registers.Length == 3 && registers.Select(i => i.Symbol!.Id).Distinct().Count() == 3,
            "Expected three distinct Register4 instances in CPU_Core.");
        foreach (var register in registers)
        {
            Require(ReferenceEquals(register.Parent,core) && sim.SelectInstance(register) && ReferenceEquals(sim.CurrentInstance,register),
                "Selecting a sibling register lost its physical instance.");
            Require(register.Children.Any(i => i.Sheet.Name == "DFF_Falling"), "Register does not contain a flip-flop.");
        }
        Require(sim.SelectInstance(top) && ReferenceEquals(sim.CurrentInstance,top), "Could not return to 00 CPU Demo.");
    }

    internal static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }
}

