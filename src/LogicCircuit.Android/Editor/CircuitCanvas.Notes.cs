// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Text.Style;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    // Desktop TextNote layout uses 18 device-independent pixels per grid unit.
    private const int NoteGrid = 18;
    private readonly Dictionary<Guid,NoteLayout> notes = new();
    private int notePixels;

    private sealed class NoteLayout : IDisposable
    {
        internal readonly TextPaint Paint = new(PaintFlags.AntiAlias);
        internal readonly SpannableStringBuilder Text = new();
        internal readonly List<Bitmap> Pictures = [];
        internal StaticLayout? Layout;
        internal int Pixels;

        public void Dispose()
        {
            Layout?.Dispose(); Text.Dispose(); Paint.Dispose();
            foreach (var bitmap in Pictures) bitmap.Dispose();
        }
    }

    private void ReleaseNotes()
    {
        foreach (var note in notes.Values) note.Dispose();
        notes.Clear(); notePixels = 0;
    }

    private void DrawRichNote(Canvas c,CircuitElement element,float w,float h)
    {
        if (!notes.TryGetValue(element.Id,out var note))
        {
            var size=CircuitGeometry.Size(element);
            int width=(int)Math.Clamp((long)size.Width*NoteGrid-4,1,32768);
            int height=(int)Math.Clamp((long)size.Height*NoteGrid,1,32768);
            note=BuildNote(element.NoteContent(),width,height);
            if (notes.Count>=256 || notePixels+note.Pixels>4_000_000) ReleaseNotes();
            notes.Add(element.Id,note); notePixels+=note.Pixels;
        }
        c.Save();
        c.ClipRect(0,0,w,h);
        c.Scale(view.Scale/NoteGrid,view.Scale/NoteGrid);
        c.Translate(2,1);
        note.Layout?.Draw(c);
        c.Restore();
    }

    private readonly record struct NoteStyle(bool Bold=false,bool Italic=false,bool Underline=false,
        bool Strike=false,int Size=0,Color? Foreground=null,Color? Background=null,string? Family=null);

    private NoteLayout BuildNote(CircuitNoteContent content,int width,int height)
    {
        var note=new NoteLayout();
        note.Paint.Color=Ink;
        note.Paint.TextSize=12;
        int imageIndex=0;
        int paragraphs=0;
        if (content.Markup==null) note.Text.Append(content.Text);
        else
        {
            try
            {
                using var source=new StringReader(content.Markup);
                using var reader=XmlReader.Create(source,new XmlReaderSettings {
                    DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=4*1024*1024 });
                var root=XElement.Load(reader,LoadOptions.PreserveWhitespace);
                Walk(root,default,0);
            }
            catch (Exception ex) when (ex is XmlException or ArgumentException or InvalidOperationException)
            {
                note.Text.Clear(); note.Text.Append(content.Text);
            }
        }
        using var builder=StaticLayout.Builder.Obtain(note.Text,0,note.Text.Length(),note.Paint,width);
        builder.SetIncludePad(false);
        builder.SetMaxLines(Math.Max(1,height/4+2));
        note.Layout=builder.Build();
        return note;

        void Walk(XElement element,NoteStyle inherited,int depth)
        {
            if (depth>96) throw new InvalidOperationException("笔记嵌套过深");
            string tag=element.Name.LocalName;
            if (tag=="Image")
            {
                var bytes=imageIndex<content.Images.Count ? content.Images[imageIndex] : [];
                imageIndex++;
                if (!AddNoteImage(note,element,bytes,width,height)) note.Text.Append("[图片]");
                return;
            }
            if (tag=="LineBreak") { note.Text.Append("\n"); return; }
            if (tag.Contains('.') || tag.EndsWith("Brush",StringComparison.Ordinal)) return;
            if (tag=="Paragraph" && paragraphs++>0) note.Text.Append("\n");
            int start=note.Text.Length();
            var style=ReadNoteStyle(element,tag,inherited);
            if (tag=="Run" && element.Attribute("Text") is {} textAttr) Append(textAttr.Value,style);
            if (tag=="Paragraph" && element.Parent?.Name.LocalName=="ListItem") note.Text.Append("• ");
            foreach (var node in element.Nodes())
            {
                if (node is XElement child) Walk(child,style,depth+1);
                else if (node is XText plain &&
                    (!string.IsNullOrWhiteSpace(plain.Value) || !plain.Value.Contains('\n') || tag=="Run"))
                    Append(plain.Value,style);
            }
            string? align=(string?)element.Attribute("TextAlignment");
            if (tag=="Paragraph" && start<note.Text.Length() && align is "Center" or "Right")
            {
                var alignment=align=="Center" ? global::Android.Text.Layout.Alignment.AlignCenter :
                    global::Android.Text.Layout.Alignment.AlignOpposite;
                Span(new AlignmentSpanStandard(alignment!),start);
            }
        }

        void Append(string text,NoteStyle style)
        {
            if (text.Length==0) return;
            int start=note.Text.Length();
            note.Text.Append(text);
            if (style.Bold || style.Italic) Span(new StyleSpan(style.Bold && style.Italic ? TypefaceStyle.BoldItalic :
                style.Bold ? TypefaceStyle.Bold : TypefaceStyle.Italic),start);
            if (style.Underline) Span(new UnderlineSpan(),start);
            if (style.Strike) Span(new StrikethroughSpan(),start);
            if (style.Size>0) Span(new AbsoluteSizeSpan(style.Size),start);
            if (style.Foreground.HasValue) Span(new ForegroundColorSpan(style.Foreground.Value),start);
            if (style.Background.HasValue) Span(new BackgroundColorSpan(style.Background.Value),start);
            if (style.Family!=null) Span(new TypefaceSpan(style.Family),start);
        }

        void Span(Java.Lang.Object span,int start)
        {
            using (span) note.Text.SetSpan(span,start,note.Text.Length(),SpanTypes.ExclusiveExclusive);
        }
    }

    private static NoteStyle ReadNoteStyle(XElement e,string tag,NoteStyle inherited)
    {
        string? weight=(string?)e.Attribute("FontWeight"), italic=(string?)e.Attribute("FontStyle");
        string? family=(string?)e.Attribute("FontFamily"), decoration=(string?)e.Attribute("TextDecorations");
        if (family!=null)
        {
            if (family.Contains("Courier",StringComparison.OrdinalIgnoreCase) || family.Contains("Consol",StringComparison.OrdinalIgnoreCase)) family="monospace";
            else if (family.Contains("Times",StringComparison.OrdinalIgnoreCase) || family.Contains("Georgia",StringComparison.OrdinalIgnoreCase)) family="serif";
            else family="sans-serif";
        }
        float size=NoteDimension((string?)e.Attribute("FontSize"));
        return new NoteStyle(weight==null ? inherited.Bold || tag=="Bold" : weight is "Bold" or "SemiBold" or "DemiBold" or "Black" or "ExtraBold",
            italic==null ? inherited.Italic || tag=="Italic" : italic is "Italic" or "Oblique",
            inherited.Underline || tag is "Underline" or "Hyperlink" || decoration?.Contains("Underline")==true,
            inherited.Strike || decoration?.Contains("Strikethrough")==true,
            size>0 ? Math.Clamp((int)Math.Round(size),1,512) : inherited.Size,
            NoteColor((string?)e.Attribute("Foreground"),true) ?? inherited.Foreground,
            NoteColor((string?)e.Attribute("Background"),false) ?? inherited.Background,family??inherited.Family);
    }

    private static Color? NoteColor(string? text,bool foreground)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            var color=Color.ParseColor(text);
            if (foreground && color.R<24 && color.G<24 && color.B<24) return Ink;
            return color;
        }
        catch (Java.Lang.IllegalArgumentException) { return null; }
    }

    private static float NoteDimension(string? text)
        => float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out float v) && float.IsFinite(v) && v>0 ?
            Math.Min(v,32768) : 0;

    private bool AddNoteImage(NoteLayout note,XElement element,byte[] bytes,int width,int height)
    {
        if (bytes.Length==0 || note.Pixels>=1_500_000) return false;
        using var options=new BitmapFactory.Options { InJustDecodeBounds=true };
        BitmapFactory.DecodeByteArray(bytes,0,bytes.Length,options)?.Dispose();
        int iw=options.OutWidth, ih=options.OutHeight;
        if (iw<=0 || ih<=0) return false;
        float dw=NoteDimension((string?)element.Attribute("Width")),dh=NoteDimension((string?)element.Attribute("Height"));
        if (dw==0) dw=dh>0 ? dh*iw/ih : iw;
        if (dh==0) dh=dw*ih/iw;
        float shrink=Math.Min(1,Math.Min(width/dw,height/dh));
        int displayW=Math.Max(1,(int)Math.Round(dw*shrink)), displayH=Math.Max(1,(int)Math.Round(dh*shrink));
        int budget=Math.Min(1_000_000,1_500_000-note.Pixels);
        int sample=1;
        while ((long)Math.Max(1,iw/sample)*Math.Max(1,ih/sample)>budget ||
               iw/(2L*sample)>=displayW*2L && ih/(2L*sample)>=displayH*2L) sample*=2;
        options.InJustDecodeBounds=false; options.InSampleSize=sample;
        var bitmap=BitmapFactory.DecodeByteArray(bytes,0,bytes.Length,options);
        if (bitmap==null) return false;
        note.Pictures.Add(bitmap); note.Pixels+=bitmap.Width*bitmap.Height;
        using var drawable=new BitmapDrawable(Resources,bitmap);
        drawable.SetBounds(0,0,displayW,displayH);
        int start=note.Text.Length();
        note.Text.Append("\uFFFC");
        using var span=new ImageSpan(drawable);
        note.Text.SetSpan(span,start,note.Text.Length(),SpanTypes.ExclusiveExclusive);
        return true;
    }
}
