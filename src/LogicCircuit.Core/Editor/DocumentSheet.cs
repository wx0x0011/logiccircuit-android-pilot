using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace LogicCircuit.Editor;

public sealed partial class CircuitSheet {
    private readonly List<CircuitElement> elements = new();
    private readonly List<CircuitWire> wires = new();
    internal CircuitSheet(CircuitDocument document, XElement row) { Document=document; Record=row; }
    public CircuitDocument Document { get; }
    public XElement Record { get; }
    public Guid Id => Record.Key("LogicalCircuitId");
    public string Name => Record.Read("Name","Main");
    public IReadOnlyList<CircuitElement> Elements => elements;
    public IReadOnlyList<CircuitWire> Wires => wires;

    internal void Register(XElement row) {
        if (row.Name.LocalName=="Wire") {
            var wire = new CircuitWire(row);
            if (wire.Id == Guid.Empty) throw new InvalidDataException("A wire is missing its ID.");
            wires.Add(wire);
        } else {
            var e = new CircuitElement(Document,row);
            if (e.Id == Guid.Empty) throw new InvalidDataException("A component is missing its ID.");
            elements.Add(e);
        }
    }
    private CircuitElement RequireElement(Guid id) => elements.First(e=>e.Id == id);
    private CircuitElement NewSymbol(Guid definition, GridPoint at) {
        var row = DocumentFields.Make(Document.Ns,"CircuitSymbol",("CircuitSymbolId",Guid.NewGuid()),
            ("LogicalCircuitId",Id),("CircuitId",definition),("X",at.X),("Y",at.Y));
        Document.Insert(row);
        Register(row);
        return elements[^1];
    }
    public CircuitElement AddSubcircuit(Guid sheet, GridPoint position) {
        CheckSubcircuit(sheet);
        return NewSymbol(sheet,position);
    }
    private void CheckSubcircuit(Guid sheet) {
        var child = Document.FindSheet(sheet) ?? throw new ArgumentException("Unknown circuit.");
        var pending = new Stack<CircuitSheet>();
        var seen = new HashSet<Guid>();
        pending.Push(child);
        while (pending.TryPop(out var next)) {
            if (next.Id == Id) throw new InvalidOperationException("A circuit cannot contain itself.");
            if (!seen.Add(next.Id)) continue;
            foreach (var e in next.Elements) {
                var nested = Document.FindSheet(e.DefinitionId);
                if (nested != null) pending.Push(nested);
            }
        }
    }
    public CircuitElement Add(string kind, GridPoint position, string? label=null, int inputCount=2) {
        string gate = kind switch { "Nand"=>"And","Nor"=>"Or","Xnor"=>"Xor","Buffer"=>"Not",_=>kind };
        if (gate is "And" or "Or" or "Xor" or "Not" or "Clock" or "Led" or "SevenSegment" or "TriState1" or "TriState2") {
            var id = CircuitElement.GateId(gate,inputCount,kind is "Not" or "Nand" or "Nor" or "Xnor");
            return NewSymbol(id,position);
        }
        if (kind=="TextNote") {
            var row=DocumentFields.Make(Document.Ns,"TextNote",("TextNoteId",Guid.NewGuid()),("LogicalCircuitId",Id),
                ("X",position.X),("Y",position.Y),("Width",10),("Height",4),("Note",NoteMarkup(label ?? "Note")));
            Document.Insert(row);
            Register(row);
            return elements[^1];
        }
        string table = kind switch {
            "InputPin" or "OutputPin" => "Pin", "Button" => "CircuitButton", "Probe" => "CircuitProbe",
            "Ram" or "Rom" or "RAM" or "ROM" or "Memory"=>"Memory",
            "Constant" or "Sensor" or "Splitter" or "LedMatrix" or "Sound" or "GraphicsArray"=>kind,
            _=>throw new ArgumentException($"Cannot place component '{kind}'.")
        };
        Guid key=Guid.NewGuid();
        var definition=DocumentFields.Make(Document.Ns,table,(table+"Id",key));
        var parents = table == "Pin" ? CaptureInstances() : null;
        switch (table) {
        case "Pin":
            bool output=kind=="OutputPin";
            string stem=string.IsNullOrWhiteSpace(label)?(output?"Out":"In"):label.Trim();
            string name=stem;
            for (int suffix=2; HasPinName(name); suffix++) name=stem+suffix.ToString(CultureInfo.InvariantCulture);
            definition.Write("CircuitId",Id); definition.Write("Name",name);
            definition.Write("JamNotation",name);
            definition.Write("PinType",output?"Output":"Input");
            definition.Write("PinSide",output?"Right":"Left");
            definition.Write("Index",elements.Where(e=>e.Kind==kind).Select(e=>e.Definition!.Number("Index")).DefaultIfEmpty(-1).Max()+1);
            break;
        case "CircuitButton": definition.Write("Notation",label ?? "Button"); definition.Write("IsToggle",true); break;
        case "CircuitProbe": if (!string.IsNullOrEmpty(label)) definition.Write("Name",label); break;
        case "Memory":
            definition.Write("Writable",kind is "Ram" or "RAM" or "Memory");
            definition.Write("AddressBitWidth",4); definition.Write("DataBitWidth",8);
            definition.Write("OnStart","Zeros"); break;
        case "Splitter": definition.Write("BitWidth",2); definition.Write("PinCount",2); definition.Write("Clockwise",true); break;
        case "LedMatrix": definition.Write("Rows",4); definition.Write("Columns",4); break;
        case "Sensor": case "Sound": if (label != null) definition.Write("Notation",label); break;
        }
        Document.Insert(definition);
        var element=NewSymbol(key,position);
        RestoreInstances(parents);
        return element;
    }

    private static string NoteMarkup(string text) {
        XNamespace ns="http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        return new XElement(ns+"FlowDocument",text.Replace("\r\n","\n").Split('\n').Select(p=>new XElement(ns+"Paragraph",p))).ToString(SaveOptions.DisableFormatting);
    }
    private bool HasPinName(string name, Guid except=default) => elements.Any(e=>e.DefinitionId!=except &&
        e.Kind is "InputPin" or "OutputPin" && string.Equals(e.Get("Name"),name,StringComparison.OrdinalIgnoreCase));

    private sealed record Attached(CircuitWire Wire, bool First, string PinName, Guid? PinId, int PinIndex);
    private List<Attached> Capture(CircuitElement element) {
        var result = new List<Attached>();
        var pins = CircuitGeometry.Pins(element);
        var terminals = pins.Select((p,index)=>(p,index)).ToLookup(pair=>pair.p.Point);
        foreach (var wire in wires) {
            foreach(var (p,i) in terminals[wire.A].Take(1)) result.Add(new Attached(wire,true,p.Name,p.PinId,i));
            foreach(var (p,i) in terminals[wire.B].Take(1)) result.Add(new Attached(wire,false,p.Name,p.PinId,i));
        }
        return result;
    }
    private static void Reattach(CircuitElement element, List<Attached> attached) {
        if (attached.Count==0) return;
        var pins=CircuitGeometry.Pins(element);
        foreach (var end in attached) {
            int index=-1;
            if (end.PinId.HasValue) {
                for (int i=0; i<pins.Count;i++) if (pins[i].PinId==end.PinId) { index=i; break; }
            } else {
                if (end.PinIndex<pins.Count && pins[end.PinIndex].Name==end.PinName) index=end.PinIndex;
                else for (int i=0; i<pins.Count;i++) if (pins[i].Name==end.PinName){ index=i; break; }
            }
            if(index>=0) end.Wire.End(end.First,pins[index].Point);
        }
    }
    private Dictionary<CircuitElement,List<Attached>> CaptureInstances() {
        var result=new Dictionary<CircuitElement,List<Attached>>();
        foreach(var sheet in Document.Sheets)
            foreach(var e in sheet.Elements.Where(e=>e.Kind=="Subcircuit" && e.DefinitionId==Id)) result.Add(e,sheet.Capture(e));
        return result;
    }
    private static void RestoreInstances(Dictionary<CircuitElement,List<Attached>>? snapshot) {
        if(snapshot!=null) foreach(var pair in snapshot) Reattach(pair.Key,pair.Value);
    }
    public void Move(Guid id, GridPoint position) {
        var e=RequireElement(id);
        if (e.Position==position) return;
        var snapshot=Capture(e);
        var parents=e.Kind is "InputPin" or "OutputPin" ? CaptureInstances() : null;
        e.Record.Write("X",position.X);
        e.Record.Write("Y",position.Y);
        Reattach(e,snapshot);
        RestoreInstances(parents);
    }
    public void Rotate(Guid id) {
        var e=RequireElement(id);
        var snapshot=Capture(e);
        e.Record.Write("Rotation",new[]{"Up","Right","Down","Left"}[(e.Rotation+1)%4]);
        Reattach(e,snapshot);
    }
    public void Remove(Guid id) {
        var wire=wires.Find(w=>w.Id==id);
        if (wire!=null) { wires.Remove(wire); wire.Record.Remove(); return; }
        var e=RequireElement(id);
        var parents=e.Kind is "InputPin" or "OutputPin" ? CaptureInstances() : null;
        bool removeDefinition=e.Kind is not ("Subcircuit" or "TextNote" or "Unknown") && e.Definition!=null;
        var definition=e.DefinitionId;
        elements.Remove(e);
        e.Record.Remove();
        if(removeDefinition && !Document.Sheets.SelectMany(s=>s.Elements).Any(s=>s.DefinitionId==definition))
            Document.DropDefinition(definition);
        RestoreInstances(parents);
    }
    public void SetProperty(Guid id, string key, string value) {
        var e=RequireElement(id);
        if(key.EndsWith("Id",StringComparison.Ordinal) || key is "X" or "Y" or "Rotation" or "PinType")
            throw new ArgumentException("This field is managed by the circuit editor.");
        if(e.Definition==null) {
            if(key is not ("Inverted" or "InputCount") || e.Kind is not ("And" or "Or" or "Xor" or "Not"))
                throw new ArgumentException("This gate property cannot be changed.");
            int count=key=="InputCount"?Int(value):e.InputCount;
            bool inverted=key=="Inverted"?bool.Parse(value):e.Inverted;
            var gateId=CircuitElement.GateId(e.Kind,count,inverted);
            var snapshot=Capture(e);
            e.Record.Write("CircuitId",gateId); Reattach(e,snapshot); return;
        }
        if(key=="Label") {
            key=e.Kind switch { "InputPin" or "OutputPin" or "Probe"=>"Name","Button" or "Sensor" or "Sound" or "Subcircuit"=>"Notation",
                "TextNote"=>"Note","Constant"=>"Value",_=>throw new ArgumentException("This component has no editable label.") };
            if(e.Kind=="TextNote") value=NoteMarkup(value);
        }
        if ((e.Kind is "InputPin" or "OutputPin") && key=="Name" && (string.IsNullOrWhiteSpace(value) || HasPinName(value,e.DefinitionId)))
            throw new ArgumentException("Pin names must be nonempty and unique within a circuit.");
        if(e.Kind=="Subcircuit" && key=="Name") { Document.RenameSheet(e.DefinitionId,value); return; }
        ValidateProperty(e,key,value);
        if(e.Kind=="Memory" && (key is "AddressBitWidth" or "DataBitWidth") && e.Get("Data").Length>0) {
            int address=key=="AddressBitWidth"?Int(value):e.Definition.Number("AddressBitWidth",1);
            int data=key=="DataBitWidth"?Int(value):e.Definition.Number("DataBitWidth",1);
            e.Definition.Write("Data",DeviceMemory.ResizeSavedData(e,address,data));
        }
        bool layout=key is "PinSide" or "Index" or "Name" or "Notation" or "Width" or "Height" or "BitWidth" or "PinCount"
            or "Clockwise" or "Rows" or "Columns" or "MatrixType" or "DualPort" or "Writable" or "CircuitShape" or "Zoom";
        var attached=layout ? Capture(e) : null;
        var parents=layout && e.Kind is "InputPin" or "OutputPin" ? CaptureInstances() : null;
        if(e.Kind is "InputPin" or "OutputPin" && key=="Name" && e.Get("JamNotation")==e.Get("Name"))
            e.Definition.Write("JamNotation",value);
        e.Definition.Write(key,value);
        if(attached!=null) Reattach(e,attached);
        RestoreInstances(parents);
    }
    private static int Int(string value) => int.Parse(value, NumberStyles.Integer,CultureInfo.InvariantCulture);
    private static void ValidateProperty(CircuitElement e,string key,string value) {
        var range=key switch {
            "BitWidth" or "DataBitWidth"=>(1,32), "AddressBitWidth"=>(1,16),
            "PinCount"=>(2,32),"Columns" or "Rows"=>(1,10),
            "Width" or "Height" when e.Kind=="Button"=>(2,20),
            "Width" when e.Kind=="GraphicsArray"=>(1,640), "Height" when e.Kind=="GraphicsArray"=>(1,480),
            "Width" or "Height"=>(1,int.MaxValue),"Zoom" when e.Kind=="GraphicsArray"=>(1,4),
            "Colors"=>(1,3),"Index"=>(0,int.MaxValue),_ => (0,0)
        };
        if(range.Item2>0) {
            int n=Int(value);
            if(n<range.Item1||n>range.Item2) throw new ArgumentOutOfRangeException(key);
        }
        if(key is "IsToggle" or "Writable" or "DualPort" or "WriteOn1" or "Inverted" or "Clockwise") _=bool.Parse(value);
        if(key=="PinSide" && value is not ("Left" or "Right" or "Top" or "Bottom")) throw new ArgumentException("Invalid pin side.");
        if(key=="Value" && e.Kind=="Constant") _=Int(value);
        if(e.Kind=="Splitter" && ((key=="PinCount" && Int(value)>e.Definition!.Number("BitWidth",2)) ||
            (key=="BitWidth" && Int(value)<e.Definition!.Number("PinCount",2)))) throw new ArgumentException("Splitter pin count must not exceed its bit width.");
    }

    private CircuitWire NewWire(GridPoint a,GridPoint b) {
        var row=DocumentFields.Make(Document.Ns,"Wire",("WireId",Guid.NewGuid()),("LogicalCircuitId",Id),
            ("X1",a.X),("Y1",a.Y),("X2",b.X),("Y2",b.Y));
        Document.Insert(row);
        Register(row);
        return wires[^1];
    }
    private static bool Inside(GridPoint p, GridPoint a, GridPoint b) =>
        p!=a && p!=b && p.X>=Math.Min(a.X,b.X) && p.X<=Math.Max(a.X,b.X) &&
        p.Y>=Math.Min(a.Y,b.Y) && p.Y<=Math.Max(a.Y,b.Y) &&
        ((decimal)p.X-a.X)*((decimal)b.Y-a.Y)==((decimal)p.Y-a.Y)*((decimal)b.X-a.X);
    private void SplitAt(GridPoint point,CircuitWire? except=null) {
        foreach(var wire in wires.Where(w=>w!=except && Inside(point,w.A,w.B)).ToArray()) {
            var end=wire.B;
            wire.End(false,point);
            NewWire(point,end);
        }
    }
    private IEnumerable<GridPoint> ExistingEnds(GridPoint a,GridPoint b) => wires.SelectMany(w=>new[]{w.A,w.B})
        .Where(p=>Inside(p,a,b)).Distinct().OrderBy(p=>Math.Abs((long)p.X-a.X)+Math.Abs((long)p.Y-a.Y));
    public CircuitWire AddWire(GridPoint a,GridPoint b) {
        if(a==b) throw new ArgumentException("A wire needs two distinct endpoints.");
        SplitAt(a); SplitAt(b);
        CircuitWire? first=null;
        foreach(var next in ExistingEnds(a,b).Append(b).ToArray()) {
            var part=wires.FirstOrDefault(w=>(w.A==a && w.B==next) || (w.B==a && w.A==next)) ?? NewWire(a,next);
            first??=part;
            a=next;
        }
        return first!;
    }
    public void MoveWireEnd(Guid id,bool first,GridPoint position) {
        var wire=wires.First(w=>w.Id==id);
        if((first?wire.A:wire.B)==position) return;
        var fixedEnd=first?wire.B:wire.A;
        if(position==fixedEnd){ Remove(id);return; }
        SetWireEndpoints(wire, first ? position : wire.A, first ? wire.B : position);
    }
    public void SetWireEndpoints(Guid id, GridPoint a, GridPoint b) =>
        SetWireEndpoints(wires.First(w => w.Id == id), a, b);
    private void SetWireEndpoints(CircuitWire wire, GridPoint a, GridPoint b) {
        if(a==b) throw new ArgumentException("A wire needs two distinct endpoints.");
        if(a==wire.A && b==wire.B) return;
        if(a!=wire.A) SplitAt(a,wire);
        if(b!=wire.B) SplitAt(b,wire);
        wire.End(true,a);
        wire.End(false,b);
        foreach(var p in ExistingEnds(a,b).ToArray()) SplitAt(p);
    }
}
