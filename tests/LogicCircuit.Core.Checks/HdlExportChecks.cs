using LogicCircuit.Editor;
using System.Text.RegularExpressions;

internal static class HdlExportChecks
{
    private static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }

    public static void Run()
    {
        var doc = CircuitDocument.New("Export test");
        var sheet = doc.ActiveSheet;
        var a = sheet.Add("InputPin", new(0,0), "A");
        var b = sheet.Add("InputPin", new(0,4), "B");
        var xor = sheet.Add("Xor", new(5,0));
        var sum = sheet.Add("OutputPin", new(12,0), "S");
        var and = sheet.Add("And", new(5,8));
        var carry = sheet.Add("OutputPin", new(12,8), "C");
        GridPoint P(CircuitElement e, int index) => CircuitGeometry.Pins(e)[index].Point;
        void Connect(CircuitElement from, int i, CircuitElement to, int j) => sheet.AddWire(P(from,i), P(to,j));
        Connect(a,0,xor,0); Connect(b,0,xor,1); Connect(a,0,and,0); Connect(b,0,and,1);
        Connect(xor,2,sum,0); Connect(and,2,carry,0);

        string hdl = CircuitNand2Tetris.Export(doc, sheet.Id);
        var nands = Regex.Matches(hdl, @"Nand\(a=(\w+), b=(\w+), out=(\w+)\);");
        Check(nands.Count > 0, "No structural Nand gates");
        for (int i=0; i<4; i++)
        {
            // Evaluate the emitted NAND parts. The only primitive truth table assumed is NAND.
            var values = new Dictionary<string,bool> { ["A"]=(i & 1)!=0, ["B"]=(i & 2)!=0 };
            foreach (Match gate in nands)
                values.Add(gate.Groups[3].Value, !(values[gate.Groups[1].Value] && values[gate.Groups[2].Value]));
            Check(values["S"] == (values["A"] ^ values["B"]) && values["C"] == (i == 3), "Wrong emitted half-adder truth table");
        }
        var parent = doc.AddSheet("Top");
        var instance = parent.AddSubcircuit(sheet.Id,new(6,6));
        GridPoint InstancePin(CircuitElement original) => CircuitGeometry.Pins(instance).Single(p => p.PinId == original.DefinitionId).Point;
        var pA = parent.Add("InputPin", new(0,0), "a");
        var pB = parent.Add("InputPin", new(0,4), "b");
        var pQ = parent.Add("OutputPin", new(16,4), "q");
        parent.AddWire(P(pA,0), InstancePin(a));
        parent.AddWire(P(pB,0), InstancePin(b));
        parent.AddWire(InstancePin(sum), P(pQ,0));
        var package = CircuitNand2Tetris.ExportProject(doc, parent.Id);
        Check(package.Count == 2 && package.Keys.All(k => k.EndsWith(".hdl")) &&
            package["Top.hdl"].Contains("Main(") && package["Main.hdl"] == hdl,
            "Nand2Tetris package did not include the selected chip and the referenced implementation");
        string verilog = CircuitVerilog.Export(doc, parent.Id);
        Check(Regex.Matches(verilog, @"(?m)^module ").Count == 2 && verilog.Contains(" ^ ") && verilog.Contains(" & "),
            "Hierarchical Verilog did not contain both modules or operators");
        var memory = parent.Add("Ram", new(20,0));
        parent.SetProperty(memory.Id,"WriteOn1","true");
        verilog = CircuitVerilog.Export(doc, parent.Id);
        Check(verilog.Contains("always @(posedge") && verilog.Contains("  reg ["), "Verilog memory missing rising-edge write");
        parent.SetProperty(memory.Id,"WriteOn1","false");
        Check(CircuitVerilog.Export(doc, parent.Id).Contains("always @(negedge"), "Verilog memory missing falling-edge write");

        var special = doc.AddSheet("A B");
        var collision = doc.AddSheet("AU0020B");
        var excludedName = doc.AddSheet("CON");
        var both = doc.AddSheet("Cases");
        both.AddSubcircuit(special.Id,new(0,0));
        both.AddSubcircuit(collision.Id,new(8,0));
        both.AddSubcircuit(excludedName.Id,new(16,0));
        var distinct = CircuitNand2Tetris.ExportProject(doc,both.Id);
        Check(distinct.Count == 4 && distinct.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count()==4 &&
              !distinct.ContainsKey("CON.hdl"), "Chip filename collisions or reserved names were not handled");
        foreach (var chipFile in distinct.Keys.Where(file => file != "Cases.hdl"))
            Check(distinct["Cases.hdl"].Contains(Path.GetFileNameWithoutExtension(chipFile)+"("), "Overlapping module names were linked incorrectly");

        var geom = doc.AddSheet("Geometry");
        var gate2 = geom.Add("And",new(10,20));
        geom.Rotate(gate2.Id);
        var pins = CircuitGeometry.Pins(gate2);
        Check(pins[0].Point == new GridPoint(12,21) && pins[1].Point == new GridPoint(10,21) &&
            pins[2].Point == new GridPoint(11,24) && CircuitGeometry.Bounds(gate2)==new CircuitBounds(9,21,4,3),
            "Mixed-parity 90-degree rotation did not match desktop grid coordinates");
        var split = geom.Add("Splitter",new(0,0));
        geom.SetProperty(split.Id,"BitWidth","8"); geom.SetProperty(split.Id,"PinCount","3");
        var narrow = CircuitGeometry.Pins(split).Where(p => p.Name != "Wide").ToList();
        Check(narrow.Select(p=>p.Name).SequenceEqual(new[]{"bit0","bit3","bit6"}) &&
            narrow.Select(p=>p.BitWidth).SequenceEqual(new[]{3,3,2}), "Uneven splitter bit order differs");
        var feedback = doc.AddSheet("Feedback");
        var loop = feedback.Add("Not",new(2,2));
        feedback.AddWire(P(loop,1), P(loop,0));
        bool rejected = false;
        try { CircuitNand2Tetris.ExportProject(doc, feedback.Id); }
        catch (NotSupportedException ex) { rejected = ex.Message.Contains("feedback"); }
        Check(rejected, "The exporter accepted a combinational loop that the HDL simulator rejects");
        geom.Add("Sensor",new(20,20));
        try { CircuitVerilog.Export(doc,geom.Id); }
        catch (NotSupportedException) { return; }
        throw new Exception("A sensor was silently omitted from Verilog.");
    }
}
