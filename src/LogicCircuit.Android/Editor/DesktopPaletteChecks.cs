// SPDX-License-Identifier: GPL-3.0-only
#if DEBUG
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    internal static void VerifyPaletteDescriptors()
    {
        var doc=CircuitDocument.New("Palette fixture");
        var sheet=doc.ActiveSheet;
        for(int i=0;i<PaletteParts.Length;i++)
        {
            var descriptor=PaletteParts[i];
            var settings=descriptor.Options.ToDictionary(f=>f.Key,f=>f.Initial);
            var location=new GridPoint(i*20,-4);
            var e=InstantiatePalettePart(sheet,descriptor,settings,location);
            if(e.Position!=location || e.Kind=="Unknown") throw new InvalidDataException(descriptor.Title+" placement");
        }
        string original=doc.ToXml();
        if(sheet.PreviewSymbol().DefinitionId!=sheet.Id || doc.ToXml()!=original)
            throw new InvalidDataException("A sheet preview changed the project");

        CircuitElement Sample(string kind,params (string Key,string Value)[] overrides)
        {
            var descriptor=PaletteParts.Single(p=>p.Kind==kind);
            var data=descriptor.Options.ToDictionary(f=>f.Key,f=>f.Initial);
            foreach(var edit in overrides) data[edit.Key]=edit.Value;
            return InstantiatePalettePart(sheet,descriptor,data,new(200,-30));
        }
        var constant=Sample("Constant",("BitWidth","8"),("Value","A5"),("PinSide","Bottom"));
        var button=Sample("Button",("IsToggle","True"),("Notation","EN"),("PinSide","Top"));
        var splitter=Sample("Splitter",("PinCount","4"),("BranchBits","8"),("Clockwise","Right"));
        var gate=Sample("Nand",("InputCount","5"));
        var pin=Sample("OutputPin",("BitWidth","16"),("PinSide","Bottom"));
        if(constant.Get("Value")!="165" || constant.Get("BitWidth")!="8" || constant.Get("PinSide")!="Bottom" ||
            !bool.Parse(button.Get("IsToggle")) || button.Get("Notation")!="EN" || button.Get("PinSide")!="Top" ||
            splitter.Get("BitWidth")!="32" || splitter.Get("PinCount")!="4" || bool.Parse(splitter.Get("Clockwise")) ||
            gate.InputCount!=5 || !gate.Inverted || pin.Get("BitWidth")!="16" || pin.Get("PinSide")!="Bottom")
            throw new InvalidDataException("Palette settings did not reach the placed symbols");
    }
}
#endif
