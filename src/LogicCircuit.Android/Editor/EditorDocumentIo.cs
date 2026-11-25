// SPDX-License-Identifier: Apache-2.0
using Android.Content;
using LogicCircuit.Editor;
using AndroidUri = Android.Net.Uri;

namespace LogicCircuit.AndroidPilot;

internal static class EditorDocumentIo
{
    internal static CircuitDocument Load(ContentResolver resolver, AndroidUri uri)
    {
        using var input = resolver.OpenInputStream(uri) ?? throw new IOException("文件提供程序没有返回数据流。");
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
        using var output = resolver.OpenOutputStream(uri, "wt") ?? throw new IOException("无法写入所选位置。");
        snapshot.CopyTo(output);
        output.Flush();
    }
}
