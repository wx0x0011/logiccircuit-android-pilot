using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace LogicCircuit.Editor;

public sealed partial class CircuitDocument {
    // These in-memory migrations correspond to the desktop ConvertFrom.* stylesheets.
    // Keeping the untouched records (including extension XML) retains their original payload.
    private static void UpgradeLegacy(XElement root) {
        const string prefix="http://LogicCircuit.net/";
        const string suffix="/CircuitProject.xsd";
        string uri=root.Name.NamespaceName;
        if(!uri.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) || !uri.EndsWith(suffix,StringComparison.Ordinal) ||
            !Version.TryParse(uri.Substring(prefix.Length,uri.Length-prefix.Length-suffix.Length),out var ver) ||
            ver == null || !(ver.Major==1 && ver.Minor==0 && ver.Build==0 && ver.Revision is 2 or 3 ||
                              ver.Major==2 && ver.Minor==0 && ver.Build==0 && ver.Revision is >=1 and <=15))
            throw new InvalidDataException("Unsupported LogicCircuit project schema: "+uri);
        if(ver.Major==2 && ver.Revision>=14) return;
        XNamespace old=root.Name.Namespace;
        var symbols=root.Elements(old+"CircuitSymbol").ToArray();
        if(ver.Major==1) {
            var splitters=root.Elements(old+"Splitter").ToDictionary(r=>r.Key("SplitterId"));
            foreach(var row in symbols) {
                if(!splitters.TryGetValue(row.Key("CircuitId"),out var splitter)) continue;
                string rotation=splitter.Read("Rotation");
                if(rotation is "Up" or "Down") {
                    int pins=splitter.Number("PinCount");
                    row.Write("Rotation","Left");
                    row.Write("X",row.Number("X")+(pins+1)/2);
                    row.Write("Y",row.Number("Y")-pins/2);
                } else {
                    row.Element(old+"Rotation")?.Remove();
                    row.Attribute("Rotation")?.Remove();
                }
            }
            foreach(var row in splitters.Values) {
                if(row.Read("Rotation") is "Left" or "Down") row.Write("Clockwise",true);
                row.Element(old+"Rotation")?.Remove(); row.Attribute("Rotation")?.Remove();
            }
        }
        if(ver.Major==1 || ver.Revision<=5) {
            foreach(var row in symbols) {
                Guid original=row.Key("CircuitId");
                byte[] bytes=original.ToByteArray();
                if(bytes.Take(13).Any(b=>b!=0)) continue;
                if((ver.Major==1 || ver.Revision<=3) && bytes[13] is 6 or 7) {
                    if(bytes[13]==7) bytes[15]=1;
                    bytes[13]=5;
                    row.Write("CircuitId",new Guid(bytes));
                } else if(bytes[13]==9) {
                    Guid id=row.Key("CircuitSymbolId");
                    row.AddBeforeSelf(DocumentFields.Make(old,"CircuitProbe",("CircuitProbeId",id),("Name",id)));
                    row.Write("CircuitId",id);
                }
            }
        }
        if(ver.Major==1 || ver.Revision<=10) {
            foreach(var r in root.Elements(old+"LogicalCircuit")) {
                if(bool.TryParse(r.Read("IsDisplay"),out bool on) && on) r.Write("CircuitShape","Display");
                r.Element(old+"IsDisplay")?.Remove(); r.Attribute("IsDisplay")?.Remove();
            }
        }
        if(ver.Major==1 || ver.Revision<=9) {
            foreach(var r in root.Elements().Where(r=>r.Name.Namespace==old)) {
                var desc=r.Element(old+"Description");
                if(desc!=null) desc.Name=old+"Note";
            }
        }
        XNamespace current=CurrentNamespace;
        foreach(var node in root.DescendantsAndSelf().Where(n=>n.Name.Namespace==old).ToArray()) node.Name=current+node.Name.LocalName;
        foreach(var a in root.DescendantsAndSelf().Attributes().Where(a=>a.IsNamespaceDeclaration && a.Value==old.NamespaceName).ToArray())
            a.Value=current.NamespaceName;
    }
}
