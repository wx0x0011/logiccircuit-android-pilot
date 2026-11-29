// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using LogicCircuit.Editor;
using AndroidUri = Android.Net.Uri;

namespace LogicCircuit.AndroidPilot;

internal static class EditorDocumentIo
{
    internal static CircuitDocument Load(ContentResolver resolver, AndroidUri uri)
    {
        using var input = resolver.OpenInputStream(uri) ?? throw new IOException(UiLanguage.Text("The selected file could not be opened for reading."));
        return CircuitDocument.Load(input);
    }

    // Finish serializing before opening the destination. A document error must preserve the last saved copy.
    internal static MemoryStream Snapshot(CircuitDocument document)
    {
        var stream = new MemoryStream();
        try
        {
            document.Save(stream);
            stream.Position = 0;
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    internal static void Write(ContentResolver resolver, AndroidUri uri, Stream snapshot)
    {
        using var output = resolver.OpenOutputStream(uri, "wt") ?? throw new IOException(UiLanguage.Text("Could not write to the selected location."));
        snapshot.CopyTo(output);
        output.Flush();
    }
}
