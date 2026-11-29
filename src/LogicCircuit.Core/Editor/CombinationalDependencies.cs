// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LogicCircuit.Editor;

internal static class CombinationalDependencies
{
    private readonly record struct BoundaryBit(Guid Pin, int Bit);

    // Visit each reachable sheet once, in dependency order. Each output bit retains
    // precisely the child input bits reachable through its combinational wiring.
    public static void Check(CircuitDocument document, Guid root, Func<CircuitSheet,Exception> feedback,
        Action<CircuitSheet>? validate = null, Action<HdlSheet>? checkedSheet = null)
    {
        var summaries = new Dictionary<Guid,Dictionary<BoundaryBit,HashSet<BoundaryBit>>>();
        var active = new HashSet<Guid>();
        void Visit(Guid id)
        {
            if (summaries.ContainsKey(id)) return;
            var sheet = document.FindSheet(id) ?? throw new InvalidDataException($"Missing logical circuit {id}.");
            if (active.Count >= 256 || !active.Add(id))
                throw new InvalidDataException($"{sheet.Name}: recursive or excessively deep circuit hierarchy.");
            validate?.Invoke(sheet);
            foreach (var child in sheet.Elements.Where(e => e.Kind == "Subcircuit")) Visit(child.DefinitionId);
            var graph = new HdlSheet(sheet);
            summaries.Add(id, Dependencies(graph, summaries, feedback));
            checkedSheet?.Invoke(graph);
            active.Remove(id);
        }
        Visit(root);
    }

    private static Dictionary<BoundaryBit,HashSet<BoundaryBit>> Dependencies(HdlSheet graph,
        Dictionary<Guid,Dictionary<BoundaryBit,HashSet<BoundaryBit>>> children, Func<CircuitSheet,Exception> feedback)
    {
        var sources = graph.Nets.ToDictionary(n => n, _ => new HashSet<BoundaryBit>());
        var previous = graph.Nets.ToDictionary(n => n, _ => new HashSet<int>());
        foreach (var part in graph.Parts)
        {
            var e = part.Element;
            if (e.Kind == "InputPin")
            {
                var bits = part.Ports[0].Bits;
                for (int i = 0; i < bits.Length; i++) sources[bits[i]].Add(new(e.DefinitionId, i));
            }
            else if (e.Kind is "Memory" or "GraphicsArray")
            {
                // Both ROM read ports are asynchronous and have independent address buses.
                // Writes change stored state and form no combinational data-in to data-out path.
                foreach (var port in part.Ports.Where(p => p.Terminal.IsOutput))
                {
                    var address = part[port.Terminal.Name == "DataOut2" ? "Address2" : "Address"];
                    foreach (int bit in port.Bits) previous[bit].UnionWith(address.Bits);
                }
            }
            else if (e.Kind is "Not" or "And" or "Or" or "Xor" or "TriState1" or "TriState2")
            {
                var inputs = part.Ports.Where(p => !p.Terminal.IsOutput).SelectMany(p => p.Bits);
                foreach (var bit in part["q"].Bits) previous[bit].UnionWith(inputs);
            }
            else if (e.Kind == "Subcircuit")
            {
                var ports = part.Ports.ToDictionary(p => p.Terminal.PinId!.Value);
                foreach (var ((id, bit), dependsOn) in children[e.DefinitionId])
                    foreach (var (input, inputBit) in dependsOn)
                        previous[ports[id].Bits[bit]].Add(ports[input].Bits[inputBit]);
            }
        }
        var after = graph.Nets.ToDictionary(n => n, _ => new List<int>());
        foreach (var (sink, inputs) in previous)
            foreach (int source in inputs) after[source].Add(sink);
        var ready = new Queue<int>(graph.Nets.Where(n => previous[n].Count == 0));
        int count = 0;
        while (ready.TryDequeue(out int net))
        {
            count++;
            foreach (int sink in after[net])
            {
                sources[sink].UnionWith(sources[net]);
                previous[sink].Remove(net);
                if (previous[sink].Count == 0) ready.Enqueue(sink);
            }
        }
        if (count != graph.Nets.Count)
            throw feedback(graph.Sheet);
        var output = new Dictionary<BoundaryBit,HashSet<BoundaryBit>>();
        foreach (var p in graph.Boundary.Where(p => p.Element.Kind == "OutputPin"))
            for (int i = 0; i < p.Ports[0].Bits.Length; i++)
                output.Add(new(p.Element.DefinitionId, i), sources[p.Ports[0].Bits[i]]);
        return output;
    }

}
