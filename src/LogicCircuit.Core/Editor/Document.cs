using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace LogicCircuit.Editor;

public readonly record struct GridPoint(int X, int Y);

internal static class DocumentFields {
    public static string Read(this XElement row, string name, string fallback = "") =>
        row.Element(row.Name.Namespace + name)?.Value ?? (string?)row.Attribute(name) ?? fallback;
    public static Guid Key(this XElement row, string name) =>
        Guid.TryParse(row.Read(name), out var id) ? id : Guid.Empty;
    public static int Number(this XElement row, string name, int fallback = 0) =>
        int.TryParse(row.Read(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : fallback;
    public static void Write(this XElement row, string name, object value) {
        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        var field = row.Element(row.Name.Namespace + name);
        if (field != null) { field.Value = text; row.Attribute(name)?.Remove(); }
        else if (text.Length >= 4096) {
            row.Attribute(name)?.Remove();
            row.Add(new XElement(row.Name.Namespace + name, text));
        } else row.SetAttributeValue(name, text);
    }
    public static XElement Make(XNamespace ns, string table, params (string Key, object Value)[] fields) {
        var row = new XElement(ns + table);
        foreach (var (key, value) in fields) row.Write(key, value);
        return row;
    }
}

public sealed partial class CircuitDocument {
    // 2.0.0.14 introduced attribute persistence and is also understood by the desktop .15 reader.
    internal const string CurrentNamespace = "http://LogicCircuit.net/2.0.0.14/CircuitProject.xsd";
    private readonly XElement project;
    private readonly Dictionary<Guid, XElement> definitions = new();
    private readonly Dictionary<Guid, CircuitSheet> sheets = new();
    private static readonly string[] TableOrder = {
        "Project","CollapsedCategory","LogicalCircuit","Pin","CircuitProbe","Constant","CircuitButton",
        "Memory","LedMatrix","Splitter","Sensor","Sound","GraphicsArray","CircuitSymbol","Wire","TextNote"
    };
    public XDocument Xml { get; }
    internal XElement Root => Xml.Root!;
    internal XNamespace Ns => Root.Name.Namespace;
    public IReadOnlyList<CircuitSheet> Sheets => sheets.Values.ToArray();
    public string Name { get => project.Read("Name", "Circuit Project"); set => project.Write("Name", value); }
    public CircuitSheet ActiveSheet {
        get => FindSheet(project.Key("LogicalCircuitId")) ?? sheets.Values.First();
        set {
            if (!sheets.TryGetValue(value.Id, out var member) || member != value)
                throw new ArgumentException("The circuit belongs to another project.");
            project.Write("LogicalCircuitId", value.Id);
        }
    }

    private CircuitDocument(XDocument xml) {
        Xml = xml;
        if (xml.Root?.Name.LocalName != "CircuitProject") throw new InvalidDataException("Not a LogicCircuit project.");
        UpgradeLegacy(Root);
        project = Root.Element(Ns + "Project") ?? throw new InvalidDataException("Project record is missing.");
        foreach (var row in Root.Elements()) {
            if (row.Name.Namespace != Ns) continue;
            string table = row.Name.LocalName;
            if (table == "LogicalCircuit") {
                Guid id = RequiredId(row);
                if (!sheets.TryAdd(id, new CircuitSheet(this,row))) throw new InvalidDataException("Duplicate logical circuit ID.");
            }
            if (IsDefinition(row)) RegisterDefinition(row);
        }
        if (sheets.Count == 0) throw new InvalidDataException("No logical circuits in project.");
        foreach (var row in Root.Elements()) {
            if (row.Name.Namespace != Ns || row.Name.LocalName is not ("CircuitSymbol" or "TextNote" or "Wire")) continue;
            var sheet = FindSheet(row.Key("LogicalCircuitId"));
            if (sheet == null) throw new InvalidDataException("Drawing record refers to a missing logical circuit.");
            sheet.Register(row);
        }
    }

    private static Guid RequiredId(XElement row) {
        Guid id = row.Key(row.Name.LocalName+"Id");
        if (id == Guid.Empty) throw new InvalidDataException($"Missing or invalid {row.Name.LocalName} ID.");
        return id;
    }
    private static bool IsDefinition(XElement row) {
        string type = row.Name.LocalName;
        return type is not ("Project" or "CircuitSymbol" or "Wire" or "TextNote" or "CollapsedCategory")
            && row.Key(type+"Id") != Guid.Empty;
    }
    internal XElement? Definition(Guid id) => definitions.GetValueOrDefault(id);
    private void RegisterDefinition(XElement row) {
        if (!definitions.TryAdd(RequiredId(row), row)) throw new InvalidDataException("Duplicate component definition ID.");
    }
    public CircuitSheet? FindSheet(Guid id) => sheets.GetValueOrDefault(id);
    public static CircuitDocument New(string name = "Untitled") {
        XNamespace ns = CurrentNamespace;
        Guid sheet = Guid.NewGuid();
        return new CircuitDocument(new XDocument(new XElement(ns+"CircuitProject",
            DocumentFields.Make(ns, "Project", ("ProjectId",Guid.NewGuid()), ("Name", name), ("LogicalCircuitId",sheet)),
            DocumentFields.Make(ns, "LogicalCircuit", ("LogicalCircuitId",sheet), ("Name","Main"), ("Notation","Main")))));
    }
    private static XmlReaderSettings Settings() => new() {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = false,
        MaxCharactersInDocument = 128L * 1024 * 1024
    };
    public static CircuitDocument Load(Stream stream) {
        using var reader = XmlReader.Create(stream,Settings());
        return new CircuitDocument(XDocument.Load(reader, LoadOptions.PreserveWhitespace));
    }
    public static CircuitDocument Parse(string text) {
        using var sr = new StringReader(text);
        using var reader = XmlReader.Create(sr,Settings());
        return new CircuitDocument(XDocument.Load(reader, LoadOptions.PreserveWhitespace));
    }
    public string ToXml() => Xml.ToString(SaveOptions.DisableFormatting);
    public void Save(Stream stream) {
        using var writer = XmlWriter.Create(stream,new XmlWriterSettings {
            Encoding = new UTF8Encoding(false), CloseOutput = false, Indent = true,
            NewLineHandling = NewLineHandling.Entitize
        });
        Xml.Save(writer);
    }
    internal void Insert(XElement row) {
        int order = Array.IndexOf(TableOrder,row.Name.LocalName);
        // Desktop reads records in order: a pin must follow its circuit, a symbol its definition.
        var next = Root.Elements().FirstOrDefault(e => e.Name.Namespace == Ns && Array.IndexOf(TableOrder,e.Name.LocalName) > order);
        if (next != null) next.AddBeforeSelf(row); else Root.Add(row);
        if (IsDefinition(row)) RegisterDefinition(row);
    }
    internal void DropDefinition(Guid id) {
        if (definitions.Remove(id, out var row)) row.Remove();
    }
    private string CheckName(Guid id, string name) {
        string text = name.Trim();
        if (text.Length == 0 || sheets.Values.Any(s => s.Id != id && string.Equals(s.Name,text,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a nonempty, unique circuit name.");
        return text;
    }
    public CircuitSheet AddSheet(string name) {
        name = CheckName(Guid.Empty,name);
        Guid id = Guid.NewGuid();
        var row = DocumentFields.Make(Ns,"LogicalCircuit",("LogicalCircuitId",id),("Name",name),("Notation",name));
        Insert(row);
        var sheet = new CircuitSheet(this,row);
        sheets.Add(id,sheet);
        return sheet;
    }
    public void RenameSheet(Guid id, string name) {
        var sheet = sheets[id];
        name = CheckName(id,name);
        if (sheet.Record.Read("Notation") == sheet.Name) sheet.Record.Write("Notation",name);
        sheet.Record.Write("Name",name);
    }
    public void DeleteSheet(Guid id) {
        var sheet = sheets[id];
        if (sheets.Count == 1) throw new InvalidOperationException("Keep at least one circuit in the project.");
        if (sheets.Values.Where(s=>s.Id != id).Any(s=>s.Elements.Any(e=>e.DefinitionId == id)))
            throw new InvalidOperationException("Remove this circuit's instances before deleting it.");
        foreach (var symbol in sheet.Elements.ToArray()) sheet.Remove(symbol.Id);
        foreach (var wire in sheet.Wires.ToArray()) sheet.Remove(wire.Id);
        foreach (var row in definitions.Values.Where(e=>e.Name.LocalName=="Pin" && e.Key("CircuitId")==id).ToArray())
            DropDefinition(row.Key("PinId"));
        if (project.Key("LogicalCircuitId") == id) ActiveSheet = sheets.Values.First(s=>s.Id != id);
        if (project.Key("StartupCircuitId") == id) project.Write("StartupCircuitId",Guid.Empty);
        sheets.Remove(id);
        DropDefinition(id);
    }
}

public sealed partial class CircuitElement {
    internal CircuitElement(CircuitDocument document, XElement row) { Document=document; Record=row; }
    public CircuitDocument Document { get; }
    public XElement Record { get; }
    private bool IsText => Record.Name.LocalName == "TextNote";
    public Guid Id => Record.Key(IsText ? "TextNoteId" : "CircuitSymbolId");
    public Guid DefinitionId => IsText ? Id : Record.Key("CircuitId");
    public XElement? Definition => IsText ? Record : Document.Definition(DefinitionId);
    public GridPoint Position => new(Record.Number("X"), Record.Number("Y"));
    public int Rotation => Record.Read("Rotation") switch { "Right" => 1, "Down" => 2, "Left" => 3, _ => 0 };
    public string Get(string key, string fallback="") => Definition?.Read(key,fallback) ?? fallback;
    public int InputCount => Definition == null ? DefinitionId.ToByteArray()[14] : 0;
    public bool Inverted => Definition == null ? DefinitionId.ToByteArray()[15] == 1 : bool.TryParse(Get("Inverted"),out var inv) && inv;
    public string Kind => Definition?.Name.LocalName switch {
        null => GateKind(DefinitionId), "Pin" => Get("PinType") == "Output" ? "OutputPin" : "InputPin",
        "CircuitButton" => "Button", "CircuitProbe" => "Probe", "LogicalCircuit" => "Subcircuit",
        "TextNote" or "Memory" or "Constant" or "Sensor" or "Splitter" or "Sound" or "LedMatrix" or "GraphicsArray" => Definition.Name.LocalName,
        _ => "Unknown"
    };
    public string Label => Kind switch {
        "TextNote" => NoteContent().Text, "InputPin" or "OutputPin" => Get("Name",Kind),
        "Probe" => string.IsNullOrEmpty(Get("Name")) ? "Probe" : Get("Name"),
        "Subcircuit" => string.IsNullOrWhiteSpace(Get("Notation")) ? Get("Name","Circuit") : Get("Notation"),
        "Button" or "Sensor" or "Sound" => string.IsNullOrWhiteSpace(Get("Notation")) ? Kind : Get("Notation"),
        "Memory" => string.Equals(Get("Writable"),"true",StringComparison.OrdinalIgnoreCase) ? "RAM" : "ROM",
        "Constant" => Get("Value","0"), "And" when Inverted => "NAND", "Or" when Inverted => "NOR", "Xor" when Inverted => "XNOR",
        "Not" when !Inverted => "BUF", "And" or "Or" or "Not" or "Xor" => Kind.ToUpperInvariant(),
        "Unknown" => Definition?.Name.LocalName ?? "?", _ => Kind
    };
    internal static string GateKind(Guid id) {
        byte[] bytes=id.ToByteArray();
        if (bytes.Take(13).Any(b=>b!=0) || bytes[15]>1) return "Unknown";
        return bytes[13] switch { 1=>"Clock",2=>"Not",3=>"Or",4=>"And",5=>"Xor",
            8=>bytes[14]==8?"SevenSegment":"Led",10=>"TriState1",11=>"TriState2",_=>"Unknown" };
    }
    internal static Guid GateId(string kind, int count, bool inverted) {
        var bytes=new byte[16];
        bytes[13]=kind switch { "Clock"=>1,"Not"=>2,"Or"=>3,"And"=>4,"Xor"=>5,"Led" or "SevenSegment"=>8,"TriState1"=>10,"TriState2"=>11,_=>throw new ArgumentException("Unknown gate type.") };
        if (kind is "And" or "Or" or "Xor" && (count < 2 || count > 18)) throw new ArgumentOutOfRangeException(nameof(count),"Gate inputs must be 2–18.");
        bytes[14]=(byte)(kind switch { "Clock"=>0,"Not" or "Led"=>1, "SevenSegment"=>8,"TriState1" or "TriState2"=>2,_=>count });
        bytes[15]=(byte)(inverted ? 1 : 0);
        return new Guid(bytes);
    }
}

public sealed class CircuitWire {
    internal CircuitWire(XElement row) { Record=row; }
    public XElement Record { get; }
    public Guid Id => Record.Key("WireId");
    public GridPoint A => new(Record.Number("X1"),Record.Number("Y1"));
    public GridPoint B => new(Record.Number("X2"),Record.Number("Y2"));
    internal void End(bool first, GridPoint position) {
        Record.Write(first?"X1":"X2",position.X);
        Record.Write(first?"Y1":"Y2",position.Y);
    }
}
