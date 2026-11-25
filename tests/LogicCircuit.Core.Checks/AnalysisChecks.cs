using LogicCircuit.Editor;

internal static class AnalysisChecks {
    public static void Run() {
        IndependentSubcircuitPaths();
        TriStateAndDualReadRom();
        var doc = CircuitDocument.New("仪表");
        var sheet = doc.ActiveSheet;
        var input = sheet.Add("InputPin", new(0,0),"A");
        var output = sheet.Add("OutputPin", new(9,0),"Y");
        var inputPort = CircuitGeometry.Pins(input).Single();
        var outputPort = CircuitGeometry.Pins(output).Single();
        sheet.AddWire(inputPort.Point,outputPort.Point);
        var table = new CircuitTruthTable(doc,sheet.Id);
        if (table.RowCount != 2 || !table.Page(0,2).Contains("0\t│\t0") || !table.Page(1,1).Contains("1\t│\t1"))
            throw new InvalidOperationException("Truth table did not follow its connected input.");
        var tester = new ScriptProject(doc).CreateTester(sheet.Name);
        tester.SetInput("A",1);
        if (tester.GetOutput("Y") != 0 || !tester.Evaluate() || tester.GetStateOutput("Y") != 2 || tester.GetOutput("Y") != 1)
            throw new InvalidOperationException("CircuitTester did not latch input changes at Evaluate().");
        bool rejected = false;
        try { tester.SetInput("A",2); } catch (ArgumentOutOfRangeException) { rejected = true; }
        if (!rejected) throw new InvalidOperationException("Overflowing script input was accepted.");
    }

    private static GridPoint Point(CircuitElement element, string? pin = null) =>
        CircuitGeometry.Pins(element).Single(p => pin == null || p.Name == pin).Point;

    private static void RejectFeedback(CircuitDocument doc, CircuitSheet sheet) {
        try { _ = new CircuitTruthTable(doc,sheet.Id); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("反馈") && ex.Message.Contains(sheet.Name)) { return; }
        throw new InvalidOperationException($"True combinational feedback on {sheet.Name} was accepted.");
    }

    private static void IndependentSubcircuitPaths() {
        var doc = CircuitDocument.New();
        var child = doc.AddSheet("TwoChannels");
        var a = child.Add("InputPin",new(0,0),"a");
        var b = child.Add("InputPin",new(0,5),"b");
        var x = child.Add("OutputPin",new(10,0),"x");
        var y = child.Add("OutputPin",new(10,5),"y");
        child.AddWire(Point(a),Point(x));
        child.AddWire(Point(b),Point(y));

        foreach (bool feedback in new[]{false,true}) {
            var top = doc.AddSheet(feedback ? "RealLoop" : "Cascade");
            var chip = top.AddSubcircuit(child.Id,new(10,10));
            GridPoint Contact(CircuitElement inner) =>
                CircuitGeometry.Pins(chip).Single(p => p.PinId == inner.DefinitionId).Point;
            top.AddWire(Contact(x),Contact(b));
            var output = top.Add("OutputPin",new(22,20),"Result");
            top.AddWire(Contact(y),Point(output));
            if (feedback) {
                top.AddWire(Contact(y),Contact(a));
                RejectFeedback(doc,top);
            } else {
                var input = top.Add("InputPin",new(0,0),"Input");
                top.AddWire(Point(input),Contact(a));
                var table = new CircuitTruthTable(doc,top.Id);
                if (!table.Page(0,2).Contains("1\t│\t1") || !table.Page(0,1).Contains("0\t│\t0"))
                    throw new InvalidOperationException("Independent child channels could not cascade.");
            }
        }
    }

    private static void TriStateAndDualReadRom() {
        var doc = CircuitDocument.New();
        foreach (var (kind,pin) in new[]{("TriState1","Enable"),("TriState2","x1")}) {
            var sheet = doc.AddSheet(kind);
            var tri = sheet.Add(kind,new(4,4));
            var monitor = sheet.Add("OutputPin",new(14,8),"Result");
            sheet.AddWire(Point(tri,"q"),Point(tri,pin));
            sheet.AddWire(Point(tri,"q"),Point(monitor));
            RejectFeedback(doc,sheet);
        }
        foreach (bool feedback in new[]{false,true}) {
            var sheet = doc.AddSheet(feedback ? "RomSecondaryLoop" : "RomIndependentReads");
            var rom = sheet.Add("Rom",new(10,10));
            sheet.SetProperty(rom.Id,"AddressBitWidth","1");
            sheet.SetProperty(rom.Id,"DataBitWidth","1");
            sheet.SetProperty(rom.Id,"DualPort","true");
            var input = sheet.Add("InputPin",new(0,0),"Address");
            var output = sheet.Add("OutputPin",new(30,20),"Result");
            sheet.AddWire(Point(input),Point(rom,"Address"));
            sheet.AddWire(Point(rom,feedback ? "DataOut2" : "DataOut"),Point(rom,"Address2"));
            sheet.AddWire(Point(rom,"DataOut2"),Point(output));
            if (feedback) RejectFeedback(doc,sheet);
            else if (new CircuitTruthTable(doc,sheet.Id).RowCount != 2)
                throw new InvalidOperationException("Two independent ROM read ports were merged.");
        }
    }

}
