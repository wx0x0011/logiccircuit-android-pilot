// SPDX-License-Identifier: GPL-3.0-only
#if DEBUG
using Android.Content;
using Android.Database;
using Android.OS;
using Android.Provider;
using LogicCircuit.Editor;
using AndroidUri = Android.Net.Uri;

namespace LogicCircuit.AndroidPilot;

// Debug-only app-private provider. Android's ContentResolver opens its actual file descriptors.
[ContentProvider(new[] { ProviderAuthority }, Exported = false)]
public sealed class WorkspaceVerificationProvider : ContentProvider
{
    internal const string ProviderAuthority = "org.rui.logiccircuit.corepilot.workspace-check";

    public override bool OnCreate() => true;
    public override string GetType(AndroidUri uri) => "application/xml";

    private Java.IO.File FileFor(AndroidUri uri)
    {
        var segments = uri.PathSegments;
        if (uri.Authority != ProviderAuthority || segments?.Count != 2 || segments[0] != "document"
            || !Guid.TryParseExact(segments[1], "N", out Guid id))
            throw new Java.IO.FileNotFoundException("Unknown verification document");
        return new Java.IO.File(Context!.CacheDir, "circuit-check-" + id.ToString("N") + ".CircuitProject");
    }

    public override ParcelFileDescriptor OpenFile(AndroidUri uri, string mode)
    {
        using var file = FileFor(uri);
        return ParcelFileDescriptor.Open(file, ParcelFileDescriptor.ParseMode(mode))
            ?? throw new Java.IO.FileNotFoundException(file.Name);
    }

    public override int Delete(AndroidUri uri, string? selection, string[]? selectionArgs)
    {
        using var file = FileFor(uri);
        return file.Delete() ? 1 : 0;
    }

    public override ICursor? Query(AndroidUri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
        => throw new Java.Lang.UnsupportedOperationException();
    public override AndroidUri? Insert(AndroidUri uri, ContentValues? values) => throw new Java.Lang.UnsupportedOperationException();
    public override int Update(AndroidUri uri, ContentValues? values, string? selection, string[]? selectionArgs)
        => throw new Java.Lang.UnsupportedOperationException();
}

internal static class EditorDocumentChecks
{
    internal static string Run(ContentResolver resolver)
    {
        using var uri = DocumentsContract.BuildDocumentUri(WorkspaceVerificationProvider.ProviderAuthority, Guid.NewGuid().ToString("N"))!;
        bool created = false;
        try
        {
            var doc = CircuitDocument.New("Document round-trip");
            var sheet = doc.ActiveSheet;
            var button = sheet.Add("Button", new(1,2), "A");
            var probe = sheet.Add("Probe", new(9,2), "Q");
            GridPoint Pin(CircuitElement e) => CircuitGeometry.Pins(e).Single().Point;
            var wire = sheet.AddWire(Pin(button), Pin(probe));
            doc.SetProjectProperty("Note", new string('x', 8192));
            using (var original = EditorDocumentIo.Snapshot(doc))
            {
                EditorDocumentIo.Write(resolver, uri, original);
                created = true;
            }
            var opened = EditorDocumentIo.Load(resolver, uri);
            if (opened.ActiveSheet.Wires.Single().B != Pin(probe))
                throw new InvalidDataException("The first save changed the wire endpoint.");

            // Exercise the mutation used by a committed touch drag, including the attached wire.
            var edited = opened.ActiveSheet;
            var destination = new GridPoint(15,6);
            edited.Move(probe.Id, destination);
            opened.SetProjectProperty("Note", "Moved");
            using (var updated = EditorDocumentIo.Snapshot(opened))
                EditorDocumentIo.Write(resolver, uri, updated);
            var reopened = EditorDocumentIo.Load(resolver, uri);
            var actual = reopened.ActiveSheet;
            var actualProbe = actual.Elements.Single(e => e.Id == probe.Id);
            var line = actual.Wires.Single();
            if (reopened.GetProperty("Note") != "Moved" || actual.Id != sheet.Id || actualProbe.Position != destination ||
                line.Id != wire.Id || line.A != Pin(button) || line.B != Pin(actualProbe) || line.B == Pin(probe))
                throw new InvalidDataException("Reopening changed the project, component position, or wire connections.");
            var sim = new CircuitSimulation(reopened, actual.Id);
            if (!sim.IsValid || sim.ReadSymbol(probe.Id) != "0" || !sim.ToggleInput(button.Id) || sim.ReadSymbol(probe.Id) != "1")
                throw new InvalidDataException(sim.Error ?? "The reopened wire did not carry the input change to the probe.");
            sim.Stop();
            return "PASS · Android document round-trip via content URI (open, move a connected component, overwrite, reopen, simulate)";
        }
        catch (Exception ex) { return "FAIL · Android document round-trip via content URI · " + ex.Message; }
        finally { if (created) resolver.Delete(uri, null, null); }
    }
}
#endif
