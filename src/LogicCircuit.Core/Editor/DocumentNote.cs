// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace LogicCircuit.Editor;

public sealed partial record CircuitNoteContent(string Text, IReadOnlyList<byte[]> Images) {
    public string? Markup { get; init; }
}

public sealed partial class CircuitElement {
    private string? savedNote;
    private CircuitNoteContent? noteContent;

    public CircuitNoteContent NoteContent() {
        string source=Get("Note");
        if(noteContent!=null && source==savedNote) return noteContent;
        noteContent=ReadNote(source);
        savedNote=source;
        return noteContent;
    }

    private const int MaxMarkup=4*1024*1024, MaxMedia=16*1024*1024;
    private static readonly XmlReaderSettings NoteReader=new() {
        DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=MaxMarkup
    };

    private static CircuitNoteContent ReadNote(string source) {
        var trimmed=source.AsSpan().TrimStart();
        bool package=trimmed.StartsWith("UEsD",StringComparison.Ordinal);
        if(!package && !trimmed.StartsWith("<",StringComparison.Ordinal))
            return new(source,Array.Empty<byte[]>());
        try {
            if(!package) {
                using var input=new StringReader(source);
                using var reader=XmlReader.Create(input,NoteReader);
                return FromMarkup(XElement.Load(reader,LoadOptions.PreserveWhitespace),null);
            }
            if(source.Length>32*1024*1024) throw new InvalidDataException();
            using var stream=new MemoryStream(Convert.FromBase64String(source),false);
            using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
            var markup=zip.GetEntry("Xaml/Document.xaml");
            if(markup==null) {
                var relation=zip.GetEntry("_rels/.rels");
                if(relation!=null) {
                    var root=ReadEntry(relation);
                    var entry=root.Elements().FirstOrDefault(e=>e.Attribute("Type")?.Value=="http://schemas.microsoft.com/wpf/2005/10/xaml/entry" && (string?)e.Attribute("TargetMode")!="External");
                    if(entry?.Attribute("Target") is XAttribute target) markup=zip.GetEntry(target.Value.TrimStart('/'));
                }
            }
            if(markup==null) throw new InvalidDataException();
            var body=ReadEntry(markup);
            var baseUri=new Uri("https://package.invalid/"+markup.FullName);
            int total=0;
            byte[] Media(XElement image) {
                var uri=(string?)image.Attribute("Source") ?? (string?)image.Descendants().FirstOrDefault(n=>n.Name.LocalName=="BitmapImage")?.Attribute("UriSource");
                if(string.IsNullOrEmpty(uri) || !Uri.TryCreate(baseUri,uri,out var resolved) ||
                   resolved.Scheme!=baseUri.Scheme || resolved.Host!=baseUri.Host || resolved.Port!=baseUri.Port || !string.IsNullOrEmpty(resolved.Query))
                    return Array.Empty<byte>();
                var resource=zip.GetEntry(Uri.UnescapeDataString(resolved.AbsolutePath.TrimStart('/')));
                if(resource==null || resource.Length==0 || resource.Length>MaxMedia-total) return Array.Empty<byte>();
                var bytes=new byte[(int)resource.Length];
                using var data=resource.Open();
                data.ReadExactly(bytes,0,bytes.Length);
                total+=bytes.Length;
                return bytes;
            }
            return FromMarkup(body,Media);
        } catch(Exception ex) when(ex is InvalidDataException or IOException or FormatException or XmlException or ArgumentException) {
            return new(package?"[Unreadable rich text note]":"[Unreadable note markup]",Array.Empty<byte[]>());
        }
    }

    private static XElement ReadEntry(ZipArchiveEntry entry) {
        if(entry.Length>MaxMarkup) throw new InvalidDataException();
        using var data=entry.Open();
        using var reader=XmlReader.Create(data,NoteReader);
        return XElement.Load(reader,LoadOptions.PreserveWhitespace);
    }

    private static CircuitNoteContent FromMarkup(XElement root,Func<XElement,byte[]>? imageData) {
        string ReadText(XElement element) {
            var text=new StringBuilder();
            foreach(var node in element.DescendantNodesAndSelf()) {
                if(node is XText t) text.Append(t.Value);
                else if(node is XElement e && e.Name.LocalName=="LineBreak") text.Append('\n');
                else if(node is XElement run && run.Name.LocalName=="Run") text.Append((string?)run.Attribute("Text"));
            }
            return text.ToString();
        }
        var paragraphs=root.DescendantsAndSelf().Where(e=>e.Name.LocalName=="Paragraph").ToArray();
        string text=paragraphs.Length==0 ? ReadText(root) : string.Join("\n",paragraphs.Select(ReadText));
        var images=root.DescendantsAndSelf().Where(e=>e.Name.LocalName=="Image").Select(e=>imageData?.Invoke(e)??Array.Empty<byte>()).ToArray();
        return new CircuitNoteContent(text,images){Markup=root.ToString(SaveOptions.DisableFormatting)};
    }
}
