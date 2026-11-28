using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LogicCircuit.Editor;

public sealed partial class CircuitSimulation {
    internal sealed class Sets {
        private readonly List<int> parent = new();
        private readonly List<byte> rank = new();
        public int Count => parent.Count;
        public int Add() { int id = parent.Count; parent.Add(id); rank.Add(0); return id; }
        public int Find(int i) {
            while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
            return i;
        }
        public void Join(int a, int b) {
            a = Find(a); b = Find(b);
            if (a == b) return;
            if (rank[a] < rank[b]) { parent[a] = b; return; }
            parent[b] = a;
            if (rank[a] == rank[b]) rank[a]++;
        }
    }

    internal sealed record PinPlan(CircuitTerminal Pin, int Bus);
    internal sealed record ElementPlan(CircuitElement Element, PinPlan[] Pins);

    // Screen positions and native endpoint connectivity are identical for every instance of a sheet.
    internal sealed class SheetPlan {
        public readonly List<ElementPlan> Elements = new();
        public readonly Dictionary<Guid,int> Symbols = new();
        public readonly Dictionary<GridPoint,int> Points = new();
        public readonly Dictionary<Guid,int> Wires = new();
        public readonly Dictionary<int,int> Widths = new();
        public readonly string Name;

        public SheetPlan(CircuitSheet sheet) {
            Name = sheet.Name;
            var positions = new Sets();
            var endpoints = new Dictionary<GridPoint,int>();
            int Endpoint(GridPoint point) {
                if (!endpoints.TryGetValue(point, out int id)) endpoints[point] = id = positions.Add();
                return id;
            }
            foreach (var wire in sheet.Wires) {
                int start = Endpoint(wire.A);
                positions.Join(start, Endpoint(wire.B));
                Wires[wire.Id] = start;
            }
            foreach (var pair in endpoints) Points[pair.Key] = positions.Find(pair.Value);
            foreach (var key in Wires.Keys.ToArray()) Wires[key] = positions.Find(Wires[key]);
            foreach (var id in Points.Values) Widths[id] = 0;
            foreach (var element in sheet.Elements) {
                var pins = new List<PinPlan>();
                foreach (var pin in CircuitGeometry.Pins(element)) {
                    // The desktop ConductorMap joins only wire endpoints. Pins touching
                    // with no wire and wires crossing in the middle are independent.
                    if (!endpoints.TryGetValue(pin.Point,out int endpoint)) {
                        endpoint = positions.Add();
                        Points.TryAdd(pin.Point, endpoint);
                    }
                    int bus = positions.Find(endpoint);
                    int width = Widths.GetValueOrDefault(bus);
                    if (pin.BitWidth < 0 || pin.BitWidth > 32)
                        throw new InvalidDataException($"Pin '{pin.Name}' in circuit '{Name}' has an unsupported bit width of {pin.BitWidth}.");
                    if (width != 0 && pin.BitWidth != 0 && width != pin.BitWidth)
                        throw new InvalidDataException($"In circuit '{Name}', pin '{pin.Name}' of '{element.Label}' has a width of {pin.BitWidth} bits but the wire has a width of {width} bits.");
                    Widths[bus] = Math.Max(width,pin.BitWidth);
                    pins.Add(new PinPlan(pin,bus));
                }
                Symbols.Add(element.Id,Elements.Count);
                Elements.Add(new ElementPlan(element,pins.ToArray()));
            }
        }
    }

    private sealed class Compiler {
        private readonly CircuitSimulation simulation;
        private readonly CircuitDocument document;
        private readonly Dictionary<Guid,SheetPlan> plans = new();
        private readonly HashSet<Guid> active = new();
        private readonly List<Bus> buses = new();
        private readonly Sets bits = new();
        private long partCount;

        public Compiler(CircuitSimulation simulation, CircuitDocument document) {
            this.simulation = simulation; this.document = document;
        }

        public void Build(Guid id) {
            var sheet=document.FindSheet(id) ?? throw new InvalidDataException($"Circuit {id} was not found.");
            simulation.RootInstance=new Instance(sheet,null,null);
            Expand(simulation.RootInstance);
            simulation.SelectInstance(simulation.RootInstance);
            var indices = new Dictionary<int,int>();
            foreach (Bus bus in buses) {
                for (int i = 0; i < bus.Bits.Length; i++) {
                    int root = bits.Find(bus.Bits[i]);
                    if (!indices.TryGetValue(root,out int index)) indices[root] = index = indices.Count;
                    bus.Bits[i] = index;
                }
            }
            var state = new CircuitState(indices.Count);
            simulation.state = state;
            var drivers = new Dictionary<int,List<(Part Part, Port Port, int Bit)>>();
            foreach (Part part in simulation.parts.Where(p => !p.InternalPin && p.Element.Kind is not ("Subcircuit" or "Splitter"))) {
                foreach (Port port in part.Ports.Where(p => p.Pin.IsOutput)) {
                    port.Drive = (int[])port.Bus.Bits.Clone();
                    for (int bit = 0; bit < port.Drive.Length; bit++) {
                        int index = port.Drive[bit];
                        if (!drivers.TryGetValue(index, out var list)) drivers[index] = list = new();
                        list.Add((part,port,bit));
                    }
                }
            }
            var shared = new List<(int[] Private, int Public)>();
            foreach (var pair in drivers.Where(d => d.Value.Count > 1)) {
                if (pair.Value.Any(d => !d.Part.Tristate))
                    throw new InvalidDataException("Multiple outputs drive the same wire, and at least one cannot enter the high-impedance state. Connected outputs: " +
                        string.Join(", ",pair.Value.Select(d => d.Part.Element.Label).Distinct()));
                var inputs = new List<int>();
                foreach (var driver in pair.Value) {
                    int index = state.ReserveState();
                    driver.Port.Drive![driver.Bit] = index;
                    inputs.Add(index);
                }
                shared.Add((inputs.ToArray(),pair.Key));
            }
            var driven = drivers.Keys.ToHashSet();
            foreach (Part part in simulation.parts) simulation.Define(part, state, driven);
            foreach (var group in shared) _ = new FunctionTriStateGroup(state, group.Private, group.Public);
            state.EndDefinition();
            simulation.BindProbeChannels(driven);
        }

        private Dictionary<Guid,Bus> Expand(Instance instance) {
            Guid id=instance.Sheet.Id;
            bool root=instance.Parent==null;
            if (active.Count >= 256 || !active.Add(id))
                throw new InvalidDataException("The subcircuit hierarchy contains a recursive reference or is too deep.");
            if (!plans.TryGetValue(id, out var plan)) {
                plans[id] = plan = new SheetPlan(instance.Sheet);
            }
            partCount += plan.Elements.Count;
            if (partCount > 200000 ||
                (long)bits.Count + plan.Widths.Values.Sum(width => (long)Math.Max(1,width)) > 1000000)
                throw new InvalidDataException("The expanded circuit exceeds the mobile simulator's capacity.");
            var local = new Dictionary<int,Bus>();
            foreach (var pair in plan.Widths) {
                int width = Math.Max(1, pair.Value);
                var bus = new Bus { Width = width, Bits = new int[width] };
                for (int i = 0; i < width; i++) bus.Bits[i] = bits.Add();
                local.Add(pair.Key, bus);
                buses.Add(bus);
            }
            var instanceParts=new Part[plan.Elements.Count];
            simulation.instances.Add(instance,new InstanceState(plan,local,instanceParts));
            var boundary = new Dictionary<Guid,Bus>();
            foreach (var item in plan.Elements) {
                CircuitElement element = item.Element;
                var part = new Part { Element = element, Ports = item.Pins.Select(
                    p => new Port { Pin = p.Pin, Bus = local[p.Bus] }).ToArray() };
                simulation.parts.Add(part);
                instanceParts[plan.Symbols[element.Id]]=part;
                if(root) {part.Handle=element.Id;simulation.visible.Add(element.Id,part);}
                switch (element.Kind) {
                case "InputPin":
                case "OutputPin":
                    part.InternalPin = !root;
                    if (part.Ports.Length != 1) throw new InvalidDataException($"Port '{element.Label}' must have exactly one pin.");
                    boundary.Add(element.DefinitionId,part.Ports[0].Bus);
                    break;
                case "Subcircuit":
                    var childSheet=document.FindSheet(element.DefinitionId) ?? throw new InvalidDataException($"Subcircuit {element.DefinitionId} was not found.");
                    part.Child=new Instance(childSheet,instance,element);
                    var child = Expand(part.Child);
                    foreach (Port port in part.Ports) {
                        if (port.Pin.PinId is not Guid pinId || !child.TryGetValue(pinId,out var inner))
                            throw new InvalidDataException($"Cannot resolve port '{port.Pin.Name}' on subcircuit '{element.Label}'.");
                        JoinBuses(port.Bus, inner);
                    }
                    break;
                case "Splitter":
                    Port wide = part.Ports.Single(p => p.Pin.Name == "Wide");
                    foreach (Port narrow in part.Ports.Where(p => p != wide)) {
                        if (!narrow.Pin.Name.StartsWith("bit",StringComparison.OrdinalIgnoreCase) ||
                            !int.TryParse(narrow.Pin.Name.AsSpan(3), NumberStyles.None,CultureInfo.InvariantCulture,out int offset) ||
                            offset + narrow.Bus.Width > wide.Bus.Width)
                            throw new InvalidDataException($"Splitter '{element.Label}' has an invalid branch mapping.");
                        for(int bit=0; bit<narrow.Bus.Width; bit++) bits.Join(wide.Bus.Bits[offset+bit],narrow.Bus.Bits[bit]);
                    }
                    break;
                }
            }
            active.Remove(id);
            return boundary;
        }

        private void JoinBuses(Bus a, Bus b) {
            if (a.Width != b.Width) throw new InvalidDataException("The internal and external bit widths of a subcircuit port must match.");
            for (int i=0;i<a.Width;i++) bits.Join(a.Bits[i],b.Bits[i]);
        }
    }
}
