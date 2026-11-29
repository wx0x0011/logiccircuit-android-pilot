// SPDX-License-Identifier: GPL-3.0-only
namespace LogicCircuit.Editor;

public sealed partial class CircuitSheet
{
    /// <summary>A symbol for this sheet's palette entry. The row is never inserted into the document.</summary>
    public CircuitElement PreviewSymbol() => new(Document, DocumentFields.Make(Document.Ns, "CircuitSymbol",
        ("CircuitSymbolId", Id), ("CircuitId", Id)));
}
