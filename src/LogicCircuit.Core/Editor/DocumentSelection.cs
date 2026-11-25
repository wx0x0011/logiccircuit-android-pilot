using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace LogicCircuit.Editor;

public sealed partial class CircuitDocument {
    public string GetProperty(string key,string fallback="") => project.Read(key,fallback);
    public void SetProjectProperty(string key,string value) {
        switch(key) {
        case "Name": case "Note": break;
        case "Frequency": if(!int.TryParse(value,out int f) || f<1 || f>50) throw new ArgumentOutOfRangeException(key); break;
        case "IsMaximumSpeed": _=bool.Parse(value); break;
        case "StartupCircuitId": if(Guid.Parse(value)!=Guid.Empty && FindSheet(Guid.Parse(value))==null) throw new ArgumentException("Unknown startup circuit."); break;
        default: throw new ArgumentException("Unknown or read-only project field: "+key);
        }
        project.Write(key,value);
    }
}

public sealed partial class CircuitSheet {
    public string GetProperty(string key,string fallback="") => Record.Read(key,fallback);
    public void SetSheetProperty(string key,string value) {
        if(key=="Name") { Document.RenameSheet(Id,value); return; }
        if(key is not ("Notation" or "Note" or "Category" or "CircuitShape" or "Validators" or "ExportToHDL")) throw new ArgumentException("Unknown sheet field.");
        if(key=="ExportToHDL") _=bool.Parse(value);
        var parents=CaptureInstances();
        Record.Write(key,value); RestoreInstances(parents);
    }
    public void MoveSelection(IReadOnlyCollection<Guid> ids,int dx,int dy) {
        if(dx==0 && dy==0) return;
        GridPoint Offset(GridPoint p) => new(checked(p.X+dx),checked(p.Y+dy));
        var selected=ids.ToHashSet();
        var moving=elements.Where(e=>selected.Contains(e.Id)).ToArray();
        var positions=moving.ToDictionary(e=>e,e=>Offset(e.Position));
        var attached=moving.ToDictionary(e=>e,e=>Capture(e).Where(end=>!selected.Contains(end.Wire.Id)).ToList());
        var endpoints=wires.Where(w=>selected.Contains(w.Id)).ToDictionary(w=>w,w=>(A:Offset(w.A),B:Offset(w.B)));
        var parents=moving.Any(e=>e.Kind is "InputPin" or "OutputPin") ? CaptureInstances() : null;
        foreach(var (e,p) in positions) { e.Record.Write("X",p.X);e.Record.Write("Y",p.Y); }
        foreach(var (wire,ends) in endpoints) { wire.End(true,ends.A);wire.End(false,ends.B); }
        foreach(var (e,ends) in attached) Reattach(e,ends);
        RestoreInstances(parents);
    }
    public string CopySelection(IReadOnlyCollection<Guid> ids) {
        var selected=ids.ToHashSet();
        var items=elements.Where(e=>selected.Contains(e.Id)).ToArray();
        var pins=items.SelectMany(CircuitGeometry.Pins).Select(p=>p.Point).ToHashSet();
        var links=wires.Where(w=>selected.Contains(w.Id) || pins.Contains(w.A)&&pins.Contains(w.B)).ToArray();
        var privateDefs=items.Where(e=>e.Definition!=null && e.Kind is not ("TextNote" or "Subcircuit")).Select(e=>e.Definition!).Distinct();
        var root=new XElement("LogicCircuitSelection",new XElement("Definitions",privateDefs),new XElement("Drawing",items.Select(e=>e.Record),links.Select(w=>w.Record)));
        return root.ToString(SaveOptions.DisableFormatting);
    }
    public IReadOnlyList<Guid> PasteSelection(string fragment,GridPoint anchoredAt) {
        using var input=new StringReader(fragment);
        using var reader=XmlReader.Create(input,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=128L*1024*1024});
        var root=XElement.Load(reader);
        if(root.Name != "LogicCircuitSelection") throw new InvalidDataException("Not a LogicCircuit selection.");
        var defs=(root.Element("Definitions")?.Elements()??Enumerable.Empty<XElement>()).ToDictionary(d=>d.Key(d.Name.LocalName+"Id"));
        var drawing=(root.Element("Drawing")?.Elements()??Enumerable.Empty<XElement>()).Select(r=>new XElement(r)).ToList();
        if(drawing.Count==0) return Array.Empty<Guid>();
        if(drawing.Any(r=>r.Name.LocalName is not ("CircuitSymbol" or "TextNote" or "Wire"))) throw new InvalidDataException("Invalid selection record.");
        var points=drawing.SelectMany(r=>r.Name.LocalName=="Wire"?new[]{new GridPoint(r.Number("X1"),r.Number("Y1")),new GridPoint(r.Number("X2"),r.Number("Y2"))}:new[]{new GridPoint(r.Number("X"),r.Number("Y"))}).ToArray();
        var origin=new GridPoint(points.Min(p=>p.X),points.Min(p=>p.Y));
        var rows = new List<XElement>();
        var result = new List<Guid>();
        var reserved=elements.Where(e=>e.Kind is "InputPin" or "OutputPin").Select(e=>e.Get("Name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        XElement Rehome(XElement row) {
            XNamespace source=row.Name.Namespace;
            foreach(var e in row.DescendantsAndSelf().Where(e=>e.Name.Namespace==source).ToArray()) e.Name=Document.Ns+e.Name.LocalName;
            foreach(var a in row.DescendantsAndSelf().Attributes().Where(a=>a.IsNamespaceDeclaration && a.Value==source.NamespaceName).ToArray()) a.Remove();
            return row;
        }
        foreach(var r in drawing) {
            string table=r.Name.LocalName;
            Guid key=Guid.NewGuid();
            r.Write(table+"Id",key);r.Write("LogicalCircuitId",Id);
            foreach(var part in table=="Wire"?new[]{"1","2"}:new[]{""}) {
                r.Write("X"+part,checked((int)((long)r.Number("X"+part)-origin.X+anchoredAt.X)));
                r.Write("Y"+part,checked((int)((long)r.Number("Y"+part)-origin.Y+anchoredAt.Y)));
            }
            if(table=="CircuitSymbol") {
                Guid original=r.Key("CircuitId");
                if(defs.TryGetValue(original,out var definition)) {
                    var d=Rehome(new XElement(definition));string type=d.Name.LocalName;
                    if(type is not ("Pin" or "Memory" or "Constant" or "CircuitButton" or "CircuitProbe" or "GraphicsArray" or "Sensor" or "Splitter" or "LedMatrix" or "Sound")) throw new InvalidDataException("Unsupported clipboard component.");
                    Guid newId=Guid.NewGuid();d.Write(type+"Id",newId);r.Write("CircuitId",newId);
                    if(type=="Pin") {
                        string stem=d.Read("Name","Pin"),name=stem;
                        for(int i=2;!reserved.Add(name);i++) name=stem+i.ToString(CultureInfo.InvariantCulture);
                        if(d.Read("JamNotation")==stem) d.Write("JamNotation",name);
                        d.Write("Name",name);d.Write("CircuitId",Id);
                    }
                    rows.Add(d);
                } else if(CircuitElement.GateKind(original)=="Unknown") CheckSubcircuit(original);
            }
            rows.Add(Rehome(r));result.Add(key);
        }
        var parents=rows.Any(r=>r.Name.LocalName=="Pin")?CaptureInstances():null;
        foreach(var row in rows) {
            Document.Insert(row);
            if(row.Name.LocalName is "CircuitSymbol" or "TextNote" or "Wire") Register(row);
        }
        RestoreInstances(parents);
        return result;
    }
}
