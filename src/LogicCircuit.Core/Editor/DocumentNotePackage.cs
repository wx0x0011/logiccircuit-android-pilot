// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace LogicCircuit.Editor;

public sealed partial record CircuitNoteContent {
    private static readonly XNamespace Wpf="http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Relationships="http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace ContentTypes="http://schemas.openxmlformats.org/package/2006/content-types";
    private const string WpfRelationship="http://schemas.microsoft.com/wpf/2005/10/xaml/";

    /// <summary>Encode a desktop-compatible text note. Images follow document order and are embedded in an OPC package.</summary>
    public static string Encode(string markup,IReadOnlyList<byte[]> images) {
        using var source=new StringReader(markup);
        using var reader=XmlReader.Create(source,new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,
            XmlResolver=null,MaxCharactersInDocument=4*1024*1024 });
        var body=XElement.Load(reader,LoadOptions.PreserveWhitespace);
        if(body.Name.Namespace!=Wpf || body.Name.LocalName is not ("FlowDocument" or "Section"))
            throw new InvalidDataException("The root element of a note must be a WPF FlowDocument or Section.");
        var elements=body.Descendants(Wpf+"Image").ToArray();
        if(elements.Length!=images.Count) throw new InvalidDataException("The note must have one image for each image placeholder.");
        if(images.Count==0) {
            body.Name=Wpf+"FlowDocument";
            return body.ToString(SaveOptions.DisableFormatting);
        }

        var types=new XElement(ContentTypes+"Types",ContentType("xaml","application/vnd.ms-wpf.xaml+xml"),
            ContentType("rels","application/vnd.openxmlformats-package.relationships+xml"));
        var media=new XElement(Relationships+"Relationships");
        using var buffer=new MemoryStream();
        using(var package=new ZipArchive(buffer,ZipArchiveMode.Create,true)) {
            body.Name=Wpf+"Section";
            int total=0;
            var extensions=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<images.Count;i++) {
                byte[] data=images[i];
                if(data.Length>16*1024*1024-total) throw new InvalidDataException("The images in this note exceed the 16 MiB limit.");
                total+=data.Length;
                var (ext,mime)=ImageType(data);
                if(extensions.Add(ext)) types.Add(ContentType(ext,mime));
                string n=(i+1).ToString(CultureInfo.InvariantCulture);
                string file="Image"+n+"."+ext;
                using (var output=package.CreateEntry("Xaml/"+file,CompressionLevel.NoCompression).Open()) output.Write(data);
                media.Add(Relationship("Image"+n,"component","/Xaml/"+file));
                var image=elements[i];
                image.Attribute("Source")?.Remove();
                image.Elements(Wpf+"Image.Source").Remove();
                image.AddFirst(new XElement(Wpf+"Image.Source",new XElement(Wpf+"BitmapImage",
                    new XAttribute("UriSource","./"+file),new XAttribute("CacheOption","OnLoad"))));
            }
            WritePart(package,"Xaml/Document.xaml",body);
            WritePart(package,"Xaml/_rels/Document.xaml.rels",media);
            WritePart(package,"_rels/.rels",new XElement(Relationships+"Relationships",
                Relationship("Document","entry","/Xaml/Document.xaml")));
            WritePart(package,"[Content_Types].xml",types);
        }
        return Convert.ToBase64String(buffer.ToArray(),Base64FormattingOptions.InsertLineBreaks);
    }

    private static XElement ContentType(string extension,string mime) => new(ContentTypes+"Default",
        new XAttribute("Extension",extension),new XAttribute("ContentType",mime));
    private static XElement Relationship(string id,string kind,string target) => new(Relationships+"Relationship",
        new XAttribute("Type",WpfRelationship+kind),new XAttribute("Target",target),new XAttribute("Id",id));
    private static void WritePart(ZipArchive zip,string name,XElement xml) {
        using var stream=zip.CreateEntry(name,CompressionLevel.Optimal).Open();
        xml.Save(stream,SaveOptions.DisableFormatting);
    }
    private static (string Extension,string Mime) ImageType(ReadOnlySpan<byte> b) {
        if(b.Length>=8 && b[0]==0x89 && b[1]==0x50 && b[2]==0x4e && b[3]==0x47) return ("png","image/png");
        if(b.Length>=3 && b[0]==0xff && b[1]==0xd8 && b[2]==0xff) return ("jpeg","image/jpeg");
        if(b.StartsWith("GIF87a"u8) || b.StartsWith("GIF89a"u8)) return ("gif","image/gif");
        if(b.StartsWith("BM"u8)) return ("bmp","image/bmp");
        if(b.Length>=4 && ((b[0]==73 && b[1]==73 && b[2]==42 && b[3]==0) ||
            (b[0]==77 && b[1]==77 && b[2]==0 && b[3]==42))) return ("tif","image/tiff");
        throw new InvalidDataException("Note images must be PNG, JPEG, GIF, BMP, or TIFF files.");
    }
}
