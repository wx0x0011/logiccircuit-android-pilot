using System.Xml.Linq;
using LogicCircuit.Editor;

internal static class SubcircuitImportChecks {
    private static void Check(bool expected,string message) {
        if (!expected) throw new InvalidOperationException(message);
    }

    public static void Run() {
        var library = CircuitDocument.New("External collection");
        var block = library.ActiveSheet;
        library.RenameSheet(block.Id,"Block");
        var child = library.AddSheet("Shared");
        library.AddSheet("Unrelated");
        var constant=child.Add("Constant",new(0,0));
        child.SetProperty(constant.Id,"Value","1");
        var output=child.Add("OutputPin",new(8,0),"Q");
        child.AddWire(CircuitGeometry.Pins(constant).Single().Point,CircuitGeometry.Pins(output).Single().Point);
        var gate=child.Add("Xor",new(0,8));
        child.Add("TextNote",new(8,8),"Note");
        var first=block.AddSubcircuit(child.Id,new(0,0));
        block.AddSubcircuit(child.Id,new(0,8));
        var topOut=block.Add("OutputPin",new(14,0),"Q");
        block.AddWire(CircuitGeometry.Pins(first).Single().Point,CircuitGeometry.Pins(topOut).Single().Point);

        // The destination already owns identical IDs with different behavior.
        var target=CircuitDocument.Parse(library.ToXml());
        target.FindSheet(child.Id)!.SetProperty(constant.Id,"Value","0");
        string before=target.ToXml();
        var v15=CircuitDocument.Parse(library.ToXml().Replace("2.0.0.14","2.0.0.15",StringComparison.Ordinal));
        string original=v15.ToXml();
        var result=target.WithImportedSheet(v15,block.Id,out Guid initial);
        Check(target.ToXml()==before && v15.ToXml()==original,"An input document was mutated.");
        Check(result.ActiveSheet.Id==target.ActiveSheet.Id && result.Sheets.Count==target.Sheets.Count+2,
            "Import should keep the active sheet and copy precisely the transitive closure.");
        var imported=result.FindSheet(initial)!;
        Check(imported.Name=="Block (2)", "The conflicting sheet title was reused.");
        var importedChildren=imported.Elements.Where(e=>e.Kind=="Subcircuit").Select(e=>e.DefinitionId).Distinct().ToArray();
        Check(importedChildren.Length==1 && importedChildren[0]!=child.Id,"A shared child was duplicated or bound to the existing sheet.");
        var importedChild=result.FindSheet(importedChildren[0])!;
        Check(importedChild.Name=="Shared (2)" && importedChild.Elements.Single(e=>e.Kind=="OutputPin").Get("CircuitId")==importedChild.Id.ToString(),
            "The cloned interface pin lost its owner.");
        Check(importedChild.Elements.Single(e=>e.Kind=="Xor").DefinitionId==gate.DefinitionId,
            "A fixed built-in gate signature was rewritten.");
        Check(importedChild.Elements.Single(e=>e.Kind=="TextNote").Label=="Note" && importedChild.Wires.Count==1,
            "Drawing data lost during cross-schema import.");
        var reloaded=CircuitDocument.Parse(result.ToXml());
        Check(new ScriptProject(reloaded).Tester(imported.Name).GetOutput("Q")==1,
            "The nested imported netlist bound to the destination's conflicting constant.");
        Check(new ScriptProject(reloaded).Tester(block.Name).GetOutput("Q")==0,
            "The pre-existing circuit was changed.");
        var again=reloaded.WithImportedSheet(v15,block.Id,out Guid duplicate);
        var third=again.FindSheet(duplicate)!;
        Check(third.Name=="Block (3)" && duplicate!=initial &&
            third.Elements.First(e=>e.Kind=="Subcircuit").DefinitionId!=importedChildren[0],
            "Repeated import reused an earlier instance or its dependencies.");
        Check(again.Sheets.SelectMany(s=>s.Elements.Select(e=>e.Id).Concat(s.Wires.Select(w=>w.Id))).Distinct().Count()==
            again.Sheets.Sum(s=>s.Elements.Count+s.Wires.Count), "Cloned drawing IDs collided.");

        var invalid=CircuitDocument.Parse(original);
        var instance=invalid.FindSheet(block.Id)!.Elements.First(e=>e.Kind=="Subcircuit");
        instance.Record.SetAttributeValue("CircuitId",block.Id);
        bool rejected=false;
        try { target.WithImportedSheet(invalid,block.Id,out _); }
        catch (InvalidDataException) { rejected=true; }
        Check(rejected && target.ToXml()==before,"A recursive import partially mutated the destination.");
    }
}
