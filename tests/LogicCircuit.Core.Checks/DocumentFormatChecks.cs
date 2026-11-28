using System.Xml.Linq;
using LogicCircuit.Editor;

internal static class DocumentFormatChecks {
    private static void Check(bool ok, string message) {
        if (!ok) throw new InvalidOperationException(message);
    }
    public static void Run() {
        CheckWireEndpoints();
        var document = CircuitDocument.New("Étude Ω");
        var main = document.ActiveSheet;
        var scope = main.Add("Probe", new(12,1),"Q");
        var button = main.Add("Button", new(0,1),"A");
        var source = CircuitGeometry.Pins(button).Single().Point;
        var drain = CircuitGeometry.Pins(scope).Single().Point;
        var first = main.AddWire(source,drain);
        var branch = new GridPoint(8,source.Y);
        main.AddWire(branch,new GridPoint(8,8));
        Check(main.Wires.Count == 3,"T-junction did not split the existing conductor.");
        main.Move(button.Id,new GridPoint(0,3));
        Check(first.A == CircuitGeometry.Pins(button).Single().Point,"Wire detached during drag.");
        main.Rotate(button.Id);
        Check(first.A == CircuitGeometry.Pins(button).Single().Point,"Wire detached during rotation.");
        var sub = document.AddSheet("Full adder");
        var pin = sub.Add("InputPin",new(1,2),"A");
        var instance = main.AddSubcircuit(sub.Id,new(3,10));
        var terminal = CircuitGeometry.Pins(instance).Single();
        Check(terminal.PinId == pin.DefinitionId,"Subcircuit port does not identify inner pin.");
        var branch2 = main.AddWire(new(0,11),terminal.Point);
        sub.Add("InputPin",new(1,6),"B");
        var pinAfter = CircuitGeometry.Pins(instance).Single(p=>p.PinId == pin.DefinitionId);
        Check(branch2.B == pinAfter.Point,"Adding a port detached a parent wire.");
        bool refused=false;
        try { sub.AddSubcircuit(main.Id,new(0,0)); } catch (InvalidOperationException) { refused=true; }
        Check(refused,"Recursive circuit placement was accepted.");
        document.Xml.Root!.Add(new XElement(XName.Get("Extension","urn:example:plugin"), new XAttribute("note","données ♫")));
        var before = document.ToXml();
        using var stream = new MemoryStream();
        document.Save(stream); stream.Position=0;
        var copy = CircuitDocument.Load(stream);
        Check(stream.CanRead && copy.Name=="Étude Ω" && copy.Sheets.Count==2,"Project round-trip failed.");
        Check(copy.Xml.Root!.Element(XName.Get("Extension","urn:example:plugin"))?.Attribute("note")?.Value=="données ♫","Unknown XML payload lost.");
        Check(copy.ActiveSheet.Wires.Select(w=>w.Id).SequenceEqual(main.Wires.Select(w=>w.Id)),"Wire identity changed.");
        Check(CircuitDocument.Parse(before).FindSheet(sub.Id)?.Elements.Count==2,"Snapshot lost child circuit.");
        refused=false;
        try { CircuitDocument.Parse("<!DOCTYPE xml [<!ENTITY a 'entity'>]><xml>&a;</xml>"); } catch(System.Xml.XmlException){refused=true;}
        Check(refused,"DTD accepted.");
        var clipboardProject=CircuitDocument.New("Clipboard");
        var clipping=clipboardProject.ActiveSheet;
        var sourcePin=clipping.Add("InputPin",new(1,2),"A");
        var sinkPin=clipping.Add("OutputPin",new(9,2),"Q");
        var link=clipping.AddWire(CircuitGeometry.Pins(sourcePin)[0].Point,CircuitGeometry.Pins(sinkPin)[0].Point);
        var pasted=clipping.PasteSelection(clipping.CopySelection(new[]{sourcePin.Id,sinkPin.Id}),new(24,5));
        Check(pasted.Count==3 && clippedNames().SequenceEqual(new[]{"A","A2","Q","Q2"}),"Clipboard failed to clone wires or uniquely name pins.");
        IEnumerable<string> clippedNames() => clipping.Elements.Select(e=>e.Get("Name")).OrderBy(s=>s);
        var copyWire=clipping.Wires.Single(w=>w.Id!=link.Id);
        var endBefore=copyWire.A;
        clipping.MoveSelection(pasted,2,3);
        Check(copyWire.A==new GridPoint(endBefore.X+2,endBefore.Y+3), "Moving the selected wire and its pins moved an endpoint twice.");
        var pastedPin=clipping.Elements.Single(e=>e.Get("Name")=="A2");
        Check(pastedPin.DefinitionId!=sourcePin.DefinitionId && CircuitGeometry.Pins(pastedPin)[0].Point==copyWire.A,
              "Clipboard pins share identity or detached from copied wires.");
        var memory=clipping.Add("Memory",new(30,0));
        clipping.SetProperty(memory.Id,"DataBitWidth","8");
        clipping.SetProperty(memory.Id,"Data",Convert.ToBase64String(new byte[]{2,7}));
        clipping.SetProperty(memory.Id,"DataBitWidth","16");
        Check(Convert.FromBase64String(memory.Get("Data")).SequenceEqual(new byte[]{2,0,7}),"Resizing ROM merged adjacent words.");
        const string section="<Section xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><Paragraph><Run FontWeight='Bold'>Résumé</Run><LineBreak/><Run>Δοκιμή</Run><InlineUIContainer><Image Width='1' Height='1'/></InlineUIContainer></Paragraph></Section>";
        var png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        string pack=CircuitNoteContent.Encode(section,new[]{png});
        var note=clipping.Add("TextNote",new(0,10));
        clipping.SetProperty(note.Id,"Note",pack);
        var decoded=note.NoteContent();
        Check(decoded.Text=="Résumé\nΔοκιμή" && decoded.Markup!.Contains("Bold") && decoded.Images.Single().SequenceEqual(png),"Rich text, line break or embedded PNG lost.");
        clipping.SetProperty(note.Id,"Width","5");
        Check(note.Get("Note")==pack,"Changing note geometry replaced the original rich text package.");
    }
    private static void CheckWireEndpoints() {
        var doc=CircuitDocument.New("Wire geometry");
        var sheet=doc.ActiveSheet;
        var wire=sheet.AddWire(new(-2,0),new(2,0));
        sheet.SetWireEndpoints(wire.Id,wire.B,wire.A);
        Check(sheet.Wires.Count==1 && sheet.Wires[0].Id==wire.Id && wire.A==new GridPoint(2,0) && wire.B==new GridPoint(-2,0),
            "Exchanging both endpoints removed or replaced the wire.");
        string before=doc.ToXml();
        bool refused=false;
        try { sheet.SetWireEndpoints(wire.Id,new(5,2),new(5,2)); } catch(ArgumentException) { refused=true; }
        Check(refused && doc.ToXml()==before,"A zero-length settings edit changed the drawing.");

        var farSide=sheet.AddWire(new(0,4),new(5,4));
        sheet.AddWire(new(-2,3),new(-4,3));
        sheet.SetWireEndpoints(wire.Id,new(-2,0),new(-2,5));
        Check(sheet.Wires.Count==4 && wire.B==new GridPoint(-2,3) && farSide.B==new GridPoint(5,4),
            "Editing both endpoints failed to split at a real branch.");
        var extension=sheet.Wires.Single(w=>w.A==new GridPoint(-2,3) && w.B==new GridPoint(-2,5));
        sheet.SetWireEndpoints(extension.Id,extension.A,new(2,4));
        Check(sheet.Wires.Count==5 && farSide.B==new GridPoint(2,4),
            "Landing on the interior of another wire did not create a junction.");
    }
}
