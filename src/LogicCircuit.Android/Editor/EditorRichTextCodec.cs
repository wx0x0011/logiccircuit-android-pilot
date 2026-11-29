// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Text.Style;
using Android.Widget;
using LogicCircuit.Editor;
using Alignment = Android.Text.Layout.Alignment;
using JObject = Java.Lang.Object;

namespace LogicCircuit.AndroidPilot;

internal static class RichNoteSpans {
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly ConditionalWeakTable<EditText,DocumentState> Documents = new();
    private static readonly Java.Lang.Class All = Java.Lang.Class.FromType(typeof(JObject));
    private const string SoftBreak = "LogicCircuit.LineBreak";
    private sealed record Picture(byte[] Bytes,XElement Image);
    private sealed class DocumentState {
        public CircuitNoteContent? Content;
        public XElement? Root;
        public List<XElement> Original = new();
        public Dictionary<string,Picture> Pictures = new();
        public int PreviewPixels;
    }
    private sealed record Style(bool Bold=false,bool Italic=false,bool Underline=false,bool Strike=false,
        int Size=0,Color? Foreground=null,Color? Background=null,string? Family=null,string? Link=null);

    public static void Load(EditText edit,CircuitNoteContent content) {
        Documents.Remove(edit);
        var state = Documents.GetOrCreateValue(edit);
        state.Content = content;
        using var text = new SpannableStringBuilder();
        if (content.Markup == null) text.Append(content.Text);
        else {
            using var input = new StringReader(content.Markup);
            using var reader = XmlReader.Create(input,new XmlReaderSettings {
                DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=4*1024*1024
            });
            var root = state.Root = XElement.Load(reader,LoadOptions.PreserveWhitespace);
            var blocks = Blocks(root);
            var imageData = root.DescendantsAndSelf(Wpf+"Image").Select((image,i) =>
                (image, data: i < content.Images.Count ? content.Images[i] : Array.Empty<byte>()))
                .ToDictionary(p=>p.image,p=>p.data);
            foreach (var block in blocks) {
                if (block != blocks[0]) text.Append("\n");
                int start = text.Length();
                var style = block.Ancestors().Reverse().Aggregate(new Style(),Inherit);
                Walk(block,style,0);
                var alignment = block.AncestorsAndSelf().Select(x=>(string?)x.Attribute("TextAlignment")).FirstOrDefault(s=>s!=null);
                if (alignment is "Center" or "Right" && text.Length()>start)
                    Add(text,new AlignmentSpanStandard(alignment=="Center" ? Alignment.AlignCenter! : Alignment.AlignOpposite!),start,text.Length());
            }

            void Walk(XElement e,Style parent,int depth) {
                if (depth>128) throw new InvalidDataException(UiLanguage.Text("The note markup is nested too deeply."));
                string name=e.Name.LocalName;
                if (name=="Image") { AddImage(edit,state,text,imageData[e],e); return; }
                if (name=="LineBreak") { AppendRun(text,"\n",parent); return; }
                if (name.Contains('.') && !name.EndsWith(".Inlines",StringComparison.Ordinal) &&
                    !name.EndsWith(".Child",StringComparison.Ordinal)) return;
                var style=Inherit(parent,e);
                if (e.Attribute("Text") is {} attribute && name=="Run") AppendRun(text,attribute.Value,style);
                foreach (var node in e.Nodes()) {
                    if (node is XElement element) Walk(element,style,depth+1);
                    else if (node is XText t && (name=="Run" || !string.IsNullOrWhiteSpace(t.Value) ||
                        !t.Value.Contains('\n') || e.AncestorsAndSelf().Any(x=>(string?)x.Attribute(XNamespace.Xml+"space")=="preserve")))
                        AppendRun(text,t.Value,style);
                }
            }
        }
        edit.SetText(text,TextView.BufferType.Editable);
        state.Original = Paragraphs(edit,state);
    }

    private static List<XElement> Blocks(XElement root) {
        var elements=root.DescendantsAndSelf().Where(e => e.Name.LocalName is "Paragraph" or "BlockUIContainer")
            .Where(e=>!e.Ancestors().Any(a=>a.Name.LocalName is "Paragraph" or "BlockUIContainer")).ToList();
        if(elements.Count==0) elements.Add(root);
        return elements;
    }

    private static int Size(XAttribute? attr) => double.TryParse(attr?.Value,NumberStyles.Float,CultureInfo.InvariantCulture,
        out var n) && double.IsFinite(n) && n>0 ? (int)Math.Clamp(Math.Round(n),1,4096) : 0;
    private static Color? Brush(string? value) {
        if(string.IsNullOrWhiteSpace(value)) return null;
        if(value[0]=='#' && value.Length is 4 or 5)
            value = "#" + string.Concat(value.Skip(1).Select(c=>new string(c,2)));
        try { return Color.ParseColor(value); }
        catch(Java.Lang.IllegalArgumentException) { return null; }
    }

    private static Style Inherit(Style parent,XElement e) {
        string tag=e.Name.LocalName;
        string? weight=(string?)e.Attribute("FontWeight"),slant=(string?)e.Attribute("FontStyle");
        string? decoration=(string?)e.Attribute("TextDecorations");
        int size=Size(e.Attribute("FontSize"));
        return new Style(weight==null ? tag=="Bold" || parent.Bold :
                weight is "Bold" or "SemiBold" or "DemiBold" or "ExtraBold" or "Black" or "Heavy" ||
                int.TryParse(weight,out int numeric) && numeric>=600,
            slant==null ? tag=="Italic" || parent.Italic : slant is "Italic" or "Oblique",
            tag is "Underline" or "Hyperlink" || (decoration?.Contains("Underline")==true) || parent.Underline,
            decoration?.Contains("Strikethrough")==true || parent.Strike,
            size>0 ? size : parent.Size, Brush((string?)e.Attribute("Foreground")) ?? parent.Foreground,
            Brush((string?)e.Attribute("Background")) ?? parent.Background,
            (string?)e.Attribute("FontFamily") ?? parent.Family,
            tag=="Hyperlink" ? (string?)e.Attribute("NavigateUri") : parent.Link);
    }

    private static void AppendRun(SpannableStringBuilder text,string value,Style s) {
        if(value.Length==0) return;
        int start=text.Length();
        text.Append(value);
        int end=text.Length();
        if(s.Bold || s.Italic)
            Add(text,new StyleSpan(s.Bold && s.Italic ? TypefaceStyle.BoldItalic : s.Bold ? TypefaceStyle.Bold : TypefaceStyle.Italic),start,end);
        if(s.Underline) Add(text,new UnderlineSpan(),start,end);
        if(s.Strike) Add(text,new StrikethroughSpan(),start,end);
        if(s.Size>0) Add(text,new AbsoluteSizeSpan(s.Size,true),start,end);
        if(s.Foreground is {} fg) Add(text,new ForegroundColorSpan(fg),start,end);
        if(s.Background is {} bg) Add(text,new BackgroundColorSpan(bg),start,end);
        if(s.Family!=null) Add(text,new TypefaceSpan(s.Family),start,end);
        if(s.Link!=null) Add(text,new URLSpan(s.Link),start,end);
        for(int i=value.IndexOf('\n'); i>=0; i=value.IndexOf('\n',i+1))
            Add(text,new global::Android.Text.Annotation(SoftBreak,"1"),start+i,start+i+1);
    }

    private static void Add(ISpannable text,JObject span,int start,int end) {
        using(span) text.SetSpan(span,start,end,SpanTypes.ExclusiveExclusive);
    }

    public static void InsertImage(EditText edit,byte[] bytes) {
        if(bytes.Length==0 || bytes.Length>16*1024*1024) throw new InvalidDataException(UiLanguage.Text("The image file is empty or exceeds 16 MiB."));
        using var options = new BitmapFactory.Options { InJustDecodeBounds=true };
        BitmapFactory.DecodeByteArray(bytes,0,bytes.Length,options)?.Dispose();
        if(options.OutWidth<=0 || options.OutHeight<=0) throw new InvalidDataException(UiLanguage.Text("Could not decode the selected image."));
        if(!(bytes.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10}) ||
             bytes.AsSpan().StartsWith(new byte[]{255,216,255}))) {
            options.InJustDecodeBounds=false;
            options.InSampleSize=Sample(options.OutWidth,options.OutHeight,4_000_000);
            using var bitmap=BitmapFactory.DecodeByteArray(bytes,0,bytes.Length,options) ?? throw new InvalidDataException(UiLanguage.Text("Could not convert the image."));
            using var stream=new MemoryStream();
            if(!bitmap.Compress(Bitmap.CompressFormat.Png!,100,stream) || stream.Length>16*1024*1024)
                throw new InvalidDataException(UiLanguage.Text("The converted image exceeds the size limit for notes."));
            bytes=stream.ToArray();
        }
        var state=Documents.GetOrCreateValue(edit);
        var editable=edit.EditableText ?? throw new InvalidOperationException(UiLanguage.Text("The note is not open."));
        int start=Math.Clamp(Math.Min(edit.SelectionStart,edit.SelectionEnd),0,editable.Length());
        int end=Math.Clamp(Math.Max(edit.SelectionStart,edit.SelectionEnd),start,editable.Length());
        using var addition=new SpannableStringBuilder();
        AddImage(edit,state,addition,bytes,new XElement(Wpf+"Image",new XAttribute("Width",Math.Min(240,options.OutWidth))));
        editable.Replace(start,end,addition,0,addition.Length());
        edit.SetSelection(start+addition.Length());
    }

    private static int Sample(int width,int height,int pixels) {
        int n=1;
        while((long)Math.Max(1,width/n)*Math.Max(1,height/n)>pixels) n*=2;
        return n;
    }

    private static void AddImage(EditText edit,DocumentState state,SpannableStringBuilder text,byte[] bytes,XElement image) {
        using var options=new BitmapFactory.Options { InJustDecodeBounds=true };
        if(bytes.Length!=0) BitmapFactory.DecodeByteArray(bytes,0,bytes.Length,options)?.Dispose();
        int iw=Math.Max(1,options.OutWidth), ih=Math.Max(1,options.OutHeight);
        float density=edit.Resources!.DisplayMetrics!.Density;
        int width=Size(image.Attribute("Width")),height=Size(image.Attribute("Height"));
        if(width==0) width=(int)Math.Clamp(height>0 ? (double)height*iw/ih : iw,1,4096);
        if(height==0) height=(int)Math.Clamp((double)width*ih/iw,1,4096);
        double scale=Math.Min(density,Math.Min(300*density/width,220*density/height));
        int w=Math.Max(1,(int)(width*scale)),h=Math.Max(1,(int)(height*scale));
        Bitmap? bitmap=null;
        if(options.OutWidth>0 && state.PreviewPixels<3_000_000) {
            options.InJustDecodeBounds=false;
            options.InSampleSize=Sample(iw,ih,Math.Max(1,Math.Min(300_000,3_000_000-state.PreviewPixels)));
            bitmap=BitmapFactory.DecodeByteArray(bytes,0,bytes.Length,options);
            if(bitmap!=null) state.PreviewPixels+=bitmap.Width*bitmap.Height;
        }
        using Drawable drawable=bitmap==null ? new ColorDrawable(Color.Gray) : new BitmapDrawable(edit.Resources,bitmap);
        drawable.SetBounds(0,0,w,h);
        string id=Guid.NewGuid().ToString("N");
        state.Pictures.Add(id,new(bytes,new XElement(image)));
        int pos=text.Length(); text.Append("\uFFFC");
        Add(text,new ImageSpan(drawable,id),pos,pos+1);
    }

    private static JObject[] Spans(ISpanned text,int start,int end) => text.GetSpans(start,end,All) ?? [];
    private static bool Break(ISpanned text,int index) =>
        Spans(text,index,index+1).OfType<global::Android.Text.Annotation>().Any(a=>a.Key==SoftBreak);
    private static string Hex(int argb) => "#" + unchecked((uint)argb).ToString("X8",CultureInfo.InvariantCulture);

    private static List<XElement> Paragraphs(EditText edit,DocumentState state) {
        var text=edit.EditableText ?? throw new InvalidOperationException(UiLanguage.Text("The note is not open."));
        string value=text.ToString() ?? "";
        var result=new List<XElement>();
        // Selection markers, composing regions and spellcheck spans must not fragment saved XAML runs.
        var cuts = new SortedSet<int> { value.Length };
        foreach(var span in Spans(text,0,value.Length)) {
            if(span is not (StyleSpan or UnderlineSpan or StrikethroughSpan or AbsoluteSizeSpan or ForegroundColorSpan
                or BackgroundColorSpan or TypefaceSpan or URLSpan or ImageSpan)) continue;
            cuts.Add(text.GetSpanStart(span));
            cuts.Add(text.GetSpanEnd(span));
        }
        int[] transitions=cuts.ToArray();
        int transition=0;
        int start=0;
        for(int i=0; i<=value.Length; i++) {
            if(i<value.Length && (value[i]!='\n' || Break(text,i))) continue;
            var p=new XElement(Wpf+"Paragraph");
            if(start<i) {
                var align=Spans(text,start,start+1).OfType<AlignmentSpanStandard>().LastOrDefault()?.Alignment;
                if(align==Alignment.AlignCenter) p.SetAttributeValue("TextAlignment","Center");
                else if(align==Alignment.AlignOpposite) p.SetAttributeValue("TextAlignment","Right");
            }
            int k=start;
            while(k<i) {
                if(value[k]=='\n') { p.Add(new XElement(Wpf+"LineBreak")); k++; continue; }
                while(transition<transitions.Length && transitions[transition]<=k) transition++;
                int next=transition<transitions.Length ? Math.Min(i,transitions[transition]) : i;
                int line=value.IndexOf('\n',k,next-k);
                if(line>=0) next=line;
                var spans=Spans(text,k,next);
                var image=spans.OfType<ImageSpan>().FirstOrDefault();
                if(image?.Source is {} id && state.Pictures.TryGetValue(id,out var picture)) {
                    var element=new XElement(picture.Image);
                    element.Elements(Wpf+"Image.Source").Remove();
                    element.SetAttributeValue("Source","./"+id);
                    p.Add(new XElement(Wpf+"InlineUIContainer",element));
                } else {
                    var run = new XElement(Wpf+"Run",new XText(value.Substring(k,next-k)));
                    var flags=spans.OfType<StyleSpan>().Aggregate(TypefaceStyle.Normal,(s,f)=>s|f.Style);
                    if(flags.HasFlag(TypefaceStyle.Bold)) run.SetAttributeValue("FontWeight","Bold");
                    if(flags.HasFlag(TypefaceStyle.Italic)) run.SetAttributeValue("FontStyle","Italic");
                    string decorations = string.Join(", ",new[]{spans.OfType<UnderlineSpan>().Any() ? "Underline" : null,
                        spans.OfType<StrikethroughSpan>().Any() ? "Strikethrough" : null}.Where(s=>s!=null));
                    if(decorations.Length!=0) run.SetAttributeValue("TextDecorations",decorations);
                    if(spans.OfType<AbsoluteSizeSpan>().LastOrDefault() is {} size)
                        run.SetAttributeValue("FontSize",size.Dip ? size.Size : Math.Max(1,(int)Math.Round(size.Size/edit.Resources!.DisplayMetrics!.Density)));
                    if(spans.OfType<ForegroundColorSpan>().LastOrDefault() is {} fg) run.SetAttributeValue("Foreground",Hex(fg.ForegroundColor));
                    if(spans.OfType<BackgroundColorSpan>().LastOrDefault() is {} bg) run.SetAttributeValue("Background",Hex(bg.BackgroundColor));
                    if(spans.OfType<TypefaceSpan>().LastOrDefault()?.Family is {} family) run.SetAttributeValue("FontFamily",family);
                    if(spans.OfType<URLSpan>().LastOrDefault()?.URL is {} url)
                        p.Add(new XElement(Wpf+"Hyperlink",new XAttribute("NavigateUri",url),run));
                    else p.Add(run);
                }
                k=next;
            }
            result.Add(p); start=i+1;
        }
        return result;
    }

    public static string Save(EditText edit) {
        var state=Documents.GetOrCreateValue(edit);
        var current=Paragraphs(edit,state);
        if(state.Content?.Markup!=null && state.Original.SequenceEqual(current,XNode.EqualityComparer))
            return state.Content.Markup;
        XElement root=state.Root==null ? new XElement(Wpf+"FlowDocument") : new XElement(state.Root);
        var original=Blocks(root);
        if(original.Count!=state.Original.Count || original[0]==root) {
            root = new XElement(Wpf+"FlowDocument",current);
        } else {
            // Keep original List/Table/Section structure, paragraph metadata and unchanged runs.
            int first=0, suffix=0, common=Math.Min(original.Count,current.Count);
            while(first<common && XNode.DeepEquals(state.Original[first],current[first])) first++;
            while(suffix<common-first && XNode.DeepEquals(state.Original[^(suffix+1)],current[^(suffix+1)])) suffix++;
            int oldEnd=original.Count-suffix, newEnd=current.Count-suffix;
            int paired=Math.Min(oldEnd-first,newEnd-first);
            for(int i=first;i<first+paired;i++) {
                if(XNode.DeepEquals(state.Original[i],current[i])) continue;
                var was=original[i];
                var now=current[i];
                foreach(var attr in was.Attributes().Where(a=>!a.IsNamespaceDeclaration &&
                    a.Name.LocalName is not ("FontWeight" or "FontStyle" or "FontSize" or "FontFamily" or "Foreground" or "Background" or "TextAlignment" or "TextDecorations")))
                    now.SetAttributeValue(attr.Name,attr.Value);
                // Runs contain their effective formatting. Cancel inherited block defaults so clearing a
                // style on the phone continues to work after reopening the note in WPF.
                var inherited=was.Ancestors().Reverse().Aggregate(new Style(),Inherit);
                if(inherited.Bold) now.SetAttributeValue("FontWeight","Normal");
                if(inherited.Italic) now.SetAttributeValue("FontStyle","Normal");
                if(inherited.Foreground.HasValue) now.SetAttributeValue("Foreground","Black");
                if(inherited.Background.HasValue) now.SetAttributeValue("Background","Transparent");
                if(now.Attribute("TextAlignment")==null &&
                    was.Ancestors().Any(a=>(string?)a.Attribute("TextAlignment") is "Center" or "Right"))
                    now.SetAttributeValue("TextAlignment","Left");
                was.ReplaceWith(now);
                original[i]=now;
            }
            if(oldEnd<newEnd) {
                var added=current.Skip(first+paired).Take(newEnd-oldEnd).ToArray();
                if(oldEnd<original.Count) original[oldEnd].AddBeforeSelf(added);
                else original[^1].AddAfterSelf(added);
            } else foreach(var removed in original.Skip(first+paired).Take(oldEnd-newEnd)) removed.Remove();
        }
        root.SetAttributeValue(XNamespace.Xml+"space","preserve");
        return root.ToString(SaveOptions.DisableFormatting);
    }

    public static IReadOnlyList<byte[]> Images(EditText edit) {
        var state=Documents.GetOrCreateValue(edit);
        var text=edit.EditableText!;
        return Spans(text,0,text.Length()).OfType<ImageSpan>().OrderBy(s=>text.GetSpanStart(s))
            .Select(span=>state.Pictures[span.Source!].Bytes).ToArray();
    }

    internal static void Verify(global::Android.Content.Context context) {
        using var icon=Bitmap.CreateBitmap(2,2,Bitmap.Config.Argb8888!)!;
        icon.EraseColor(Color.Red);
        using var encoded=new MemoryStream();
        if(!icon.Compress(Bitmap.CompressFormat.Png!,100,encoded)) throw new InvalidDataException("PNG generation failed.");
        byte[] png=encoded.ToArray();
        var first=new XElement(Wpf+"Paragraph",new XAttribute("Margin","3"),
            new XElement(Wpf+"Bold","First paragraph"),new XElement(Wpf+"LineBreak"),new XElement(Wpf+"Italic","10 µA"));
        var second=new XElement(Wpf+"Paragraph",new XAttribute("TextAlignment","Center"),
            new XElement(Wpf+"InlineUIContainer",new XElement(Wpf+"Image",new XAttribute("Width","12"))),
            new XElement(Wpf+"Run","Original image"));
        string initial=new XElement(Wpf+"FlowDocument",first,second).ToString(SaveOptions.DisableFormatting);
        using var edit=new EditText(context);
        Load(edit,new CircuitNoteContent("",new[]{png}) { Markup=initial });
        if(Save(edit)!=initial || Images(edit).Count!=1) throw new InvalidDataException("Unedited markup or image order changed.");
        var text=edit.EditableText!;
        int end=text.Length();
        const string addedText="Student";
        int selectionEnd=end+addedText.Length;
        using(var added=new Java.Lang.String(addedText)) text.Replace(end,end,added,0,addedText.Length);
        Add(text,new UnderlineSpan(),end,selectionEnd);
        Add(text,new AbsoluteSizeSpan(24,true),end,selectionEnd);
        Add(text,new ForegroundColorSpan(Color.Blue),end,selectionEnd);
        edit.SetSelection(selectionEnd);
        InsertImage(edit,png);
        string saved=Save(edit);
        var xml=XElement.Parse(saved,LoadOptions.PreserveWhitespace);
        if(!XNode.DeepEquals(xml.Element(Wpf+"Paragraph"),first) || xml.Descendants(Wpf+"Image").Count()!=2 ||
            !xml.Descendants(Wpf+"Run").Any(e=>e.Value==addedText && (string?)e.Attribute("TextDecorations")=="Underline" &&
                (string?)e.Attribute("FontSize")=="24" && (string?)e.Attribute("Foreground")=="#FF0000FF"))
            throw new InvalidDataException("Partial rich-text editing lost paragraph, selected style or image.");
        var doc=CircuitDocument.New();
        var note=doc.ActiveSheet.Add("TextNote",new(0,0));
        doc.ActiveSheet.SetProperty(note.Id,"Note",CircuitNoteContent.Encode(saved,Images(edit)));
        var restored=note.NoteContent();
        if(restored.Images.Count!=2 || restored.Images.Any(data=>!data.SequenceEqual(png)) || !restored.Text.Contains(addedText))
            throw new InvalidDataException("Desktop rich-note package failed to round-trip.");
    }
}
