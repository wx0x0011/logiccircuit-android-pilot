// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private sealed record PaletteOption(string Key, string Label, string Initial, string[]? Values = null);
    private sealed record PalettePart(string Kind, string Title, string Group, params PaletteOption[] Options);
    private static string[] Digits(int start, int end) => Enumerable.Range(start, end-start+1)
        .Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray();
    private static readonly string[] PaletteWidths = Digits(1,32);
    private static PaletteOption Width(string key = "BitWidth", string label = "Bit Width", string initial = "1") =>
        new(key,label,initial,PaletteWidths);
    private static PaletteOption Direction(string initial, string label = "Pin side") =>
        new("PinSide",label,initial,["Left","Top","Right","Bottom"]);

    private static readonly PalettePart[] PaletteParts = MakePaletteParts();
    private static PalettePart[] MakePaletteParts()
    {
        const string io = "Input - Output", gates = "Primitives";
        var inputs = new PaletteOption("InputCount","Inputs","2",Digits(2,18));
        return [
            new("TextNote","Text Note","Text Note"),
            new("InputPin","Input Pin",io,Width(),Direction("Left","Side")),
            new("OutputPin","Output Pin",io,Width(),Direction("Right","Side")),
            new("Button","Button",io,new("Notation","Notation",""),new("IsToggle","Toggle","False"),Direction("Right")),
            new("Constant","Constant",io,Width(),new("Value","Value","0"),Direction("Right")),
            new("Sensor","Sensor",io,new("SensorType","Type","Random",["Series","Loop","Random","Manual","KeyCode","ASCII","Sequence","Clock"]),Width(),Direction("Right"),new("Notation","Notation","")),
            new("Clock","Clock",io),
            new("Splitter","Splitter",io,new("PinCount","Pin Count","3",Digits(2,32)),new("BranchBits","Bit Width","1",Digits(1,16)),
                new("Clockwise","Direction","Left",["Left","Right"])),
            new("Led","LED",io), new("SevenSegment","7-Segment",io),
            new("LedMatrix","LED Matrix",io,new("MatrixType","Type","Individual",["Individual","Selector"]),
                new("Rows","Rows","4",Digits(1,10)),new("Columns","Columns","4",Digits(1,10))),
            new("GraphicsArray","Graphics Array",io,new("DataBitWidth","Data Bits","8",["1","2","4","8","16","32"]),
                new("BitsPerPixel","Bits / Pixel","1",["1","2","4","8"])),
            new("Sound","Sound",io,Direction("Left"),new("Notation","Notation","")),
            new("Probe","Probe",io,new("Name","Name",""),Direction("Left")),
            new("Not","NOT",gates),new("Buffer","Buffer",gates),new("TriState2","Tri-state ↑",gates),new("TriState1","Tri-state ↓",gates),
            new("And","AND",gates,inputs),new("Nand","NAND",gates,inputs),new("Or","OR",gates,inputs),
            new("Nor","NOR",gates,inputs),new("Xor","XOR",gates,inputs),new("Xnor","XNOR",gates,inputs),
            new("Rom","ROM",gates,new("AddressBitWidth","Address Bits","1",Digits(1,16)),Width("DataBitWidth","Data Bits")),
            new("Ram","RAM",gates,new("AddressBitWidth","Address Bits","1",Digits(1,16)),Width("DataBitWidth","Data Bits"))
        ];
    }

    private readonly Dictionary<string,Dictionary<string,string>> paletteSettings = new();

    private Dictionary<string,string> Settings(PalettePart part)
    {
        if (!paletteSettings.TryGetValue(part.Kind, out var values))
            paletteSettings.Add(part.Kind, values = part.Options.ToDictionary(f => f.Key, f => f.Initial));
        return values;
    }

    private static CircuitElement InstantiatePalettePart(CircuitSheet sheet, PalettePart part, IReadOnlyDictionary<string,string> values, GridPoint position)
    {
        int gates = values.TryGetValue("InputCount", out var count) ? int.Parse(count, CultureInfo.InvariantCulture) : 2;
        var symbol = sheet.Add(part.Kind,position,part.Kind == "TextNote" ? "Text Note" : null,gates);
        if (part.Kind == "Splitter")
        {
            int branches = int.Parse(values["PinCount"], CultureInfo.InvariantCulture);
            int width = branches * int.Parse(values["BranchBits"], CultureInfo.InvariantCulture);
            sheet.SetProperty(symbol.Id,"BitWidth",width.ToString(CultureInfo.InvariantCulture));
        }
        foreach (var option in part.Options)
        {
            if (option.Key is "InputCount" or "BranchBits") continue;
            string value = values[option.Key];
            if (option.Key == "Value")
            {
                if (!uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number))
                    throw new FormatException("Enter a hexadecimal constant of up to eight digits.");
                value = unchecked((int)number).ToString(CultureInfo.InvariantCulture);
            }
            if (option.Key == "Clockwise") value = (value == "Left").ToString();
            sheet.SetProperty(symbol.Id,option.Key,value);
        }
        return symbol;
    }

    private bool PlacePalettePart(string? kind, Guid? child, GridPoint point, IReadOnlyDictionary<string,string>? frozen = null)
    {
        if (simulation != null || busy) return false;
        if (kind!=null && frozen==null && invalidParts.Contains(kind)) return false;
        Guid? inserted = null;
        Edit(() =>
        {
            if (child is Guid sheet) inserted = Sheet.AddSubcircuit(sheet,point).Id;
            else if (PaletteParts.FirstOrDefault(p => p.Kind == kind) is { } part)
                inserted = InstantiatePalettePart(Sheet,part,frozen ?? Settings(part),point).Id;
        });
        if (!inserted.HasValue) return false;
        SetTool(CanvasTool.Select);
        canvas.SelectedId = inserted.Value;
        return true;
    }
}
