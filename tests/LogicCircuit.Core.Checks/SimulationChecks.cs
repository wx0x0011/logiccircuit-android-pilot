using LogicCircuit.Editor;

internal static class SimulationChecks {
    private static void Check(bool result, string message) {
        if (!result) throw new InvalidOperationException(message);
    }
    private static GridPoint Pin(CircuitElement element, string? name = null) =>
        CircuitGeometry.Pins(element).Single(p => name == null || p.Name == name).Point;

    public static void Run() {
        CheckBus();
        CheckTristate();
        CheckFeedback();
        CheckHierarchy();
        CheckConnectedProbes();
        CheckCompositeDisplay();
        CheckRuntimeMemory();
        CheckOutputInversion();
    }

    private static void CheckBus() {
        var doc = CircuitDocument.New();
        var sheet = doc.ActiveSheet;
        var input = sheet.Add("InputPin",new(0,0));
        sheet.SetProperty(input.Id,"BitWidth","32");
        var split = sheet.Add("Splitter",new(20,4));
        sheet.SetProperty(split.Id,"BitWidth","32");
        var low = sheet.Add("Probe",new(40,1));
        var high = sheet.Add("Probe",new(40,10));
        var wide = sheet.AddWire(Pin(input),Pin(split,"Wide"));
        sheet.AddWire(Pin(split,"bit0"),Pin(low));
        sheet.AddWire(Pin(split,"bit16"),Pin(high));
        var simulation = new CircuitSimulation(doc,sheet.Id);
        Check(simulation.IsValid,simulation.Error ?? "32-bit bus rejected");
        Check(simulation.SetInput(input.Id,0xF12389AB),"32-bit input rejected");
        Check(simulation.ReadWire(wide.Id)=="0xF12389AB","32-bit sign or display error");
        Check(simulation.ReadSymbol(low.Id)=="0x89AB" && simulation.ReadSymbol(high.Id)=="0xF123",
            "16-bit halves have wrong ordering");
        var incompatible = sheet.Add("Led",new(14,16));
        sheet.AddWire(Pin(input),Pin(incompatible));
        Check(!new CircuitSimulation(doc,sheet.Id).IsValid,"32-bit to 1-bit wiring should report an error");
    }

    private static void CheckTristate() {
        var doc = CircuitDocument.New();
        var sheet = doc.ActiveSheet;
        var one = sheet.Add("Constant",new(0,0));
        sheet.SetProperty(one.Id,"Value","1");
        var firstEnable = sheet.Add("InputPin",new(1,7));
        var zero = sheet.Add("Constant",new(0,18));
        var secondEnable = sheet.Add("InputPin",new(1,25));
        var first = sheet.Add("TriState1",new(12,0));
        var second = sheet.Add("TriState2",new(12,18));
        var probe = sheet.Add("Probe",new(30,8));
        sheet.AddWire(Pin(one),Pin(first,"x1"));
        sheet.AddWire(Pin(firstEnable),Pin(first,"Enable"));
        sheet.AddWire(Pin(zero),Pin(second,"x1"));
        sheet.AddWire(Pin(secondEnable),Pin(second,"Enable"));
        sheet.AddWire(Pin(first,"q"),Pin(probe));
        sheet.AddWire(Pin(second,"q"),Pin(probe));
        var sim = new CircuitSimulation(doc,sheet.Id);
        Check(sim.IsValid,sim.Error ?? "Tri-state circuit rejected");
        Check(sim.ReadSymbol(probe.Id)=="z","Disabled tri-state drivers should float");
        sim.SetInput(firstEnable.Id,1);
        Check(sim.ReadSymbol(probe.Id)=="1","Active tri-state high was lost");
        sim.SetInput(secondEnable.Id,1);
        Check(sim.ReadSymbol(probe.Id)=="0","Desktop tri-state resolves concurrent low and high to low");
        Check(!sim.SetInputs(new Dictionary<Guid,uint> { [firstEnable.Id]=0, [probe.Id]=1 }),
            "A probe was accepted as an input");
        Check(sim.ReadSymbol(firstEnable.Id)=="1","Partial write after invalid vector");
        sheet.AddWire(Pin(zero),Pin(probe));
        Check(!new CircuitSimulation(doc,sheet.Id).IsValid,"Regular driver on a tri-state bus was accepted");
    }

    private static void CheckFeedback() {
        var doc = CircuitDocument.New();
        var sheet = doc.ActiveSheet;
        var inv = sheet.Add("Not",new(8,3));
        sheet.AddWire(Pin(inv,"q"),Pin(inv,"x1"));
        var simulation = new CircuitSimulation(doc,sheet.Id);
        Check(!simulation.IsValid && simulation.ReadSymbol(inv.Id)=="?","Inverter oscillation appeared stable");
    }

    private static void CheckHierarchy() {
        var doc = CircuitDocument.New();
        var top = doc.ActiveSheet;
        var child = doc.AddSheet("Sound circuit");
        var pin = child.Add("InputPin",new(0,2),"Play");
        var sound = child.Add("Sound",new(10,2));
        child.AddWire(Pin(pin),Pin(sound));
        var instance = top.AddSubcircuit(child.Id,new(15,4));
        var clock = top.Add("Clock",new(1,4));
        top.AddWire(Pin(clock),Pin(instance));
        var sim = new CircuitSimulation(doc,top.Id);
        Check(sim.IsValid && !sim.SoundActive,sim.Error ?? "Unexpected sound before tick");
        sim.Tick();
        Check(sim.SoundActive,"Child sound did not follow clock");
        sim.Tick();
        Check(!sim.SoundActive,"Child sound did not stop on falling edge");
        sim.Tick();
        sim.Stop();
        Check(!sim.SoundActive,"Sound continued after stopping the simulation");
    }

    private static void CheckConnectedProbes() {
        var doc = CircuitDocument.New();
        var top = doc.ActiveSheet;
        var child = doc.AddSheet("Leaf");
        var source = child.Add("Button",new(1,2));
        var probe = child.Add("Probe",new(12,2),"Signal");
        child.AddWire(Pin(source),Pin(probe));
        child.Add("Probe",new(12,8),"Unconnected");
        top.AddSubcircuit(child.Id,new(4,4));
        top.AddSubcircuit(child.Id,new(20,4));
        var run = new CircuitSimulation(doc,top.Id);
        Check(run.IsValid,run.Error ?? "Failed to start probe test");
        var probes = run.ConnectedProbes;
        Check(probes.Count==2 && probes[0].Label!=probes[1].Label,"Probe instances or connectivity lost");
        var firstInstance = run.RootInstance.Children[0];
        run.SelectInstance(firstInstance);
        run.ToggleInput(source.Id);
        run.SelectInstance(run.RootInstance);
        Check(run.ReadSymbol(probes[0].RuntimeId)=="1" && run.ReadSymbol(probes[1].RuntimeId)=="0",
            "Scope samples should follow each instance independently of the visible sheet");
    }

    private static void CheckCompositeDisplay() {
        var doc = CircuitDocument.New();
        var top = doc.ActiveSheet;
        var panel = doc.AddSheet("LED panel");
        var button = panel.Add("Button",new(0,0));
        var led = panel.Add("Led",new(8,2));
        panel.AddWire(Pin(button),Pin(led));
        var nested = doc.AddSheet("Panel group");
        var inner = nested.AddSubcircuit(panel.Id,new(0,0));
        nested.SetProperty(inner.Id,"CircuitShape","Display");
        var first = top.AddSubcircuit(nested.Id,new(10,0));
        top.SetProperty(first.Id,"CircuitShape","Display");
        var second = top.AddSubcircuit(nested.Id,new(35,0));
        var sim = new CircuitSimulation(doc,top.Id);
        Check(sim.IsValid,sim.Error ?? "Composite display failed");
        Guid Child(Guid id,CircuitElement member) => sim.ResolveDisplayChild(id,member.Id) ??
            throw new InvalidOperationException($"Display lost {member.Label}");
        Guid firstPanel = Child(first.Id,inner), secondPanel = Child(second.Id,inner);
        Guid firstButton = Child(firstPanel,button), secondButton = Child(secondPanel,button);
        Check(firstButton!=secondButton && sim.ResolveElement(firstButton)?.Id==button.Id,
            "Two instances of a composite button must be independent");
        Check(sim.SetButtonPressed(firstButton,true),"Could not press a composite display button");
        Check(sim.ReadSymbol(Child(firstPanel,led))=="1" && sim.ReadSymbol(Child(secondPanel,led))=="0",
            "Pressing one panel changed the other instance");
    }

    private static void CheckRuntimeMemory() {
        var doc = CircuitDocument.New();
        var sheet = doc.ActiveSheet;
        var ram = sheet.Add("RAM",new(8,4));
        sheet.SetProperty(ram.Id,"OnStart","Data");
        var probe = sheet.Add("Probe",new(22,4));
        sheet.AddWire(Pin(ram,"DataOut"),Pin(probe));
        var sim = new CircuitSimulation(doc,sheet.Id);
        Check(sim.SetMemoryCell(ram.Id,0,0xAB),sim.Error ?? "RAM inspector write failed");
        Check(sim.ReadSymbol(probe.Id)=="0xAB","Inspector write failed to update live read port");
        Check(!sim.SetMemoryCell(ram.Id,16,1) && !sim.SetMemoryCell(ram.Id,0,256),"Invalid RAM inspector value accepted");
        sim.Stop();
        var restarted = new CircuitSimulation(doc,sheet.Id);
        Check(restarted.ReadSymbol(probe.Id)=="0xAB","Persisted RAM did not survive restart");
    }

    private static void CheckOutputInversion() {
        var doc = CircuitDocument.New();
        var sheet = doc.ActiveSheet;
        var input = sheet.Add("InputPin",new(0,2));
        var buffer = sheet.Add("Not",new(16,4));
        sheet.SetProperty(buffer.Id,"Inverted","false");
        var nand = sheet.Add("Nand",new(35,4));
        sheet.AddWire(Pin(input),Pin(buffer,"x1"));
        sheet.AddWire(Pin(buffer,"q"),Pin(nand,"x1"));
        sheet.AddWire(Pin(buffer,"q"),Pin(nand,"x2"));
        var sim = new CircuitSimulation(doc,sheet.Id);
        Check(sim.IsValid && sim.ReadSymbol(buffer.Id)=="0" && sim.ReadSymbol(nand.Id)=="1",
            "Low input did not pass through a noninverting buffer");
        Check(sim.SetInput(input.Id,1) && sim.ReadSymbol(buffer.Id)=="1" && sim.ReadSymbol(nand.Id)=="0",
            "High input did not pass through a noninverting buffer");
    }
}
