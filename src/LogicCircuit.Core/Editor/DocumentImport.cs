// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace LogicCircuit.Editor;

public sealed partial class CircuitDocument {
    /// <summary>Build a new destination document containing the selected circuit and its dependency closure.</summary>
    public CircuitDocument WithImportedSheet(CircuitDocument source, Guid sheetId, out Guid importedSheetId) {
        ArgumentNullException.ThrowIfNull(source);
        var selected = source.FindSheet(sheetId) ?? throw new ArgumentException("The selected circuit could not be found.",nameof(sheetId));
        var sheetsToCopy = new HashSet<Guid>();
        var visiting = new HashSet<Guid>();
        var records = new HashSet<XElement>();
        var importedDefs = new Dictionary<Guid,Guid>();
        var names = Sheets.Select(s=>s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var reservedIds = Root.Elements().Select(r=>r.Key(r.Name.LocalName+"Id")).ToHashSet();
        var newNames = new Dictionary<Guid,string>();

        Guid NewId() {
            Guid id;
            do { id = Guid.NewGuid(); } while (!reservedIds.Add(id));
            return id;
        }
        void IncludeDefinition(XElement row) {
            if (records.Add(row)) importedDefs.Add(RequiredId(row),NewId());
        }
        void Include(CircuitSheet sheet) {
            if (sheetsToCopy.Contains(sheet.Id)) return;
            if (visiting.Count >= 256 || !visiting.Add(sheet.Id))
                throw new InvalidDataException($"The circuit hierarchy is too deep or contains a recursive reference to '{sheet.Name}'.");
            IncludeDefinition(sheet.Record);
            string stem = string.IsNullOrWhiteSpace(sheet.Name) ? "Circuit" : sheet.Name;
            string name = stem;
            for (int i = 2; !names.Add(name); i++)
                name = stem + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
            newNames.Add(sheet.Id,name);
            foreach (var symbol in sheet.Elements) {
                records.Add(symbol.Record);
                if (symbol.Kind == "TextNote") continue;
                if (symbol.Kind == "Unknown")
                    throw new InvalidDataException($"Cannot copy unknown component {symbol.DefinitionId} in circuit '{sheet.Name}'.");
                if (symbol.Kind == "Subcircuit") {
                    Include(source.FindSheet(symbol.DefinitionId)!);
                } else if (symbol.Definition is { } definition) {
                    if (definition.Name.LocalName == "Pin" && definition.Key("CircuitId") != sheet.Id)
                        throw new InvalidDataException($"Pin '{symbol.Label}' belongs to a different circuit than the drawing that contains it.");
                    IncludeDefinition(definition);
                } else if (Definition(symbol.DefinitionId) != null) {
                    throw new InvalidDataException($"The destination project uses the same component ID as the built-in gate '{symbol.Label}'.");
                }
            }
            foreach (var wire in sheet.Wires) records.Add(wire.Record);
            visiting.Remove(sheet.Id);
            sheetsToCopy.Add(sheet.Id);
        }

        Include(selected);
        // Include interface pins even when their symbols have not been placed on the drawing.
        foreach (var pin in source.Root.Elements(source.Ns+"Pin"))
            if (sheetsToCopy.Contains(pin.Key("CircuitId"))) IncludeDefinition(pin);

        var destination = new XDocument(Xml);
        XElement root = destination.Root!;
        var batches = new Dictionary<string,List<XElement>>(StringComparer.Ordinal);
        foreach (XElement original in source.Root.Elements()) {
            if (!records.Contains(original)) {
                if (!TableOrder.Contains(original.Name.LocalName) && sheetsToCopy.Contains(original.Key("LogicalCircuitId")))
                    throw new InvalidDataException($"Cannot copy extension record '{original.Name.LocalName}' from the drawing.");
                continue;
            }
            string type = original.Name.LocalName;
            var row = new XElement(original);
            if (source.Ns != Ns) {
                foreach (var node in row.DescendantsAndSelf().Where(n=>n.Name.Namespace == source.Ns))
                    node.Name = Ns + node.Name.LocalName;
                foreach (var ns in row.DescendantsAndSelf().Attributes().Where(a=>a.IsNamespaceDeclaration && a.Value==source.Ns.NamespaceName).ToArray())
                    ns.Remove();
            }
            bool drawing = type is "CircuitSymbol" or "Wire" or "TextNote";
            Guid originalId = RequiredId(original);
            row.Write(type+"Id",drawing ? NewId() : importedDefs[originalId]);
            if (drawing) row.Write("LogicalCircuitId",importedDefs[original.Key("LogicalCircuitId")]);
            if (type is "Pin" or "CircuitSymbol") {
                Guid id = original.Key("CircuitId");
                if (importedDefs.TryGetValue(id,out Guid mapped)) row.Write("CircuitId",mapped);
                // Built-in gates have fixed signatures as IDs on both platforms.
            }
            if (type=="LogicalCircuit") {
                string name = newNames[originalId];
                if (original.Read("Notation") == original.Read("Name")) row.Write("Notation",name);
                row.Write("Name",name);
            }
            if (!batches.TryGetValue(type,out var batch)) batches.Add(type,batch=new());
            batch.Add(row);
        }

        // Keep table order, copying each row once. Neither input document is mutated on failure.
        for (int i=0; i<TableOrder.Length; i++) {
            if (!batches.TryGetValue(TableOrder[i],out var batch)) continue;
            var next = root.Elements().FirstOrDefault(e=>Array.IndexOf(TableOrder,e.Name.LocalName)>i);
            if (next == null) root.Add(batch);
            else next.AddBeforeSelf(batch);
        }
        importedSheetId = importedDefs[selected.Id];
        return new CircuitDocument(destination);
    }
}
