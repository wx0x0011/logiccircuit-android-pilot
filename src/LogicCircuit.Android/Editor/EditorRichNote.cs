// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Text;
using Android.Text.Style;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;
using JObject = Java.Lang.Object;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private const int PickRichNoteImage = 4181;
    private Action<byte[]>? insertNoteImage;

    private void EditRichNote(CircuitElement e)
    {
        var form = Form();
        var tools = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var strip = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = true };
        strip.AddView(tools);
        form.AddView(strip, new LinearLayout.LayoutParams(-1, -2));
        var edit = new EditText(this) {
            ContentDescription = "富文本注释正文",
            InputType = InputTypes.ClassText | InputTypes.TextFlagMultiLine | InputTypes.TextFlagCapSentences,
            Gravity = GravityFlags.Top | GravityFlags.Start, TextSize = 16
        };
        edit.SetTextColor(Color.Black);
        edit.SetBackgroundColor(Color.White);
        edit.SetPadding(Dp(10), Dp(8), Dp(10), Dp(8));
        edit.SetMinLines(3);
        edit.SetMaxLines(10);
        form.AddView(edit, new LinearLayout.LayoutParams(-1, -2));
        try { RichNoteSpans.Load(edit, e.NoteContent()); }
        catch (Exception ex) { Message("无法打开注释", ex.Message); return; }
        bool dirty = false;
        edit.TextChanged += (_,_) => dirty = true;
        int savedStart = 0, savedEnd = 0;
        void Button(string title, string description, Action action)
        {
            var b = new Button(this) { Text = title, ContentDescription = description, Focusable = false };
            b.SetAllCaps(false);
            b.SetMinWidth(Dp(44));
            b.Click += (_,_) => {
                savedStart = Math.Max(0, edit.SelectionStart);
                savedEnd = Math.Max(0, edit.SelectionEnd);
                try { action(); } catch(Exception ex) { Notify(ex.Message); }
            };
            tools.AddView(b, new LinearLayout.LayoutParams(-2, -2));
        }

        void Apply(Action<IEditable,int,int> format, bool paragraph = false)
        {
            var text = edit.EditableText!;
            int length = text.Length();
            int a = Math.Clamp(Math.Min(savedStart, savedEnd), 0, length);
            int b = Math.Clamp(Math.Max(savedStart, savedEnd), a, length);
            if (paragraph)
            {
                string value = text.ToString()!;
                while (a > 0 && value[a - 1] != '\n') a--;
                if (b == a || b == 0 || value[b-1] != '\n')
                {
                    while (b < length && value[b] != '\n') b++;
                    if (b < length) b++;
                }
            }
            if (b == a) { Notify(paragraph ? "请先输入段落文字。" : "长按选中要设置格式的文字。"); return; }
            format(text, a, b);
            dirty = true;
            edit.Invalidate();
        }

        Button("粗体","切换选区粗体",()=>Apply((t,a,b)=>ToggleTypeface(t,a,b,TypefaceStyle.Bold)));
        Button("斜体","切换选区斜体",()=>Apply((t,a,b)=>ToggleTypeface(t,a,b,TypefaceStyle.Italic)));
        Button("下划线","切换选区下划线",()=>Apply((t,a,b)=>{
            var spans = Spans<UnderlineSpan>(t,a,b);
            bool clear = Covers(t,spans,a,b);
            Rewrite(t,spans,a,b,x=>new UnderlineSpan());
            if (!clear) t.SetSpan(new UnderlineSpan(),a,b,SpanTypes.ExclusiveExclusive);
        }));
        Button("字号","设置选区字号",()=>Menu("选择字号", new[]{10,12,14,16,18,20,24,28,32,40,48,64}
            .Select(size=>(size.ToString(),(Action)(()=>Apply((t,a,b)=>{
                Rewrite(t,Spans<AbsoluteSizeSpan>(t,a,b),a,b,x=>new AbsoluteSizeSpan(x.Size,x.Dip));
                Rewrite(t,Spans<RelativeSizeSpan>(t,a,b),a,b,x=>new RelativeSizeSpan(x.SizeChange));
                t.SetSpan(new AbsoluteSizeSpan(size,true),a,b,SpanTypes.ExclusiveExclusive);
            })))).ToList()));
        var colors = new (string Name,string Value)[] { ("黑色","#000000"),("灰色","#60646C"),("白色","#FFFFFF"),
            ("红色","#C62828"),("橙色","#BF5700"),("绿色","#177245"),("蓝色","#1857B6"),("紫色","#713B9B") };
        Button("颜色","设置选区文字颜色",()=>Menu("文字颜色",colors.Select(item=>(item.Name,(Action)(()=>Apply((t,a,b)=>{
            Rewrite(t,Spans<ForegroundColorSpan>(t,a,b),a,b,x=>new ForegroundColorSpan(new Color(x.ForegroundColor)));
            t.SetSpan(new ForegroundColorSpan(Color.ParseColor(item.Value)),a,b,SpanTypes.ExclusiveExclusive);
        })))).ToList()));
        var alignments = new[]{("左对齐",Layout.Alignment.AlignNormal!),("居中",Layout.Alignment.AlignCenter!),("右对齐",Layout.Alignment.AlignOpposite!)};
        Button("段落","设置段落对齐",()=>Menu("段落对齐",alignments.Select(item=>(item.Item1,(Action)(()=>Apply((t,a,b)=>{
            Rewrite(t,Spans<AlignmentSpanStandard>(t,a,b),a,b,x=>new AlignmentSpanStandard(x.Alignment!), SpanTypes.Paragraph);
            t.SetSpan(new AlignmentSpanStandard(item.Item2),a,b,SpanTypes.Paragraph);
        },true)))).ToList()));
        Button("插图","从设备插入图片",()=>{
            var pick = new Intent(Intent.ActionOpenDocument);
            pick.AddCategory(Intent.CategoryOpenable);
            pick.SetType("image/*");
            StartActivityForResult(pick,PickRichNoteImage);
        });

        var dialog = new AlertDialog.Builder(this).SetTitle("编辑富文本注释")!.SetView(form)!
            .SetNegativeButton("取消",(_,_)=>{})!.SetPositiveButton("保存",(_,_)=>{})!.Create()!;
        Action<byte[]> sink = bytes => {
            int length = edit.EditableText!.Length();
            edit.SetSelection(Math.Min(savedStart,length), Math.Min(savedEnd,length));
            RichNoteSpans.InsertImage(edit,bytes);
            dirty = true;
        };
        insertNoteImage = sink;
        dialog.DismissEvent += (_,_) => { if (insertNoteImage == sink) insertNoteImage = null; };
        dialog.Show();
        dialog.Window?.SetSoftInputMode(SoftInput.StateAlwaysHidden | SoftInput.AdjustResize);
        dialog.GetButton((int)DialogButtonType.Positive)!.Click += (_,_) =>
        {
            try
            {
                if (dirty)
                {
                    string note = CircuitNoteContent.Encode(RichNoteSpans.Save(edit),RichNoteSpans.Images(edit));
                    Edit(()=>Sheet.SetProperty(e.Id,"Note",note));
                }
                dialog.Dismiss();
            }
            catch (Exception ex) { Message("注释保存失败",ex.Message); }
        };
    }

    private static T[] Spans<T>(IEditable text,int a,int b) where T : JObject
        => text.GetSpans(a,b,Java.Lang.Class.FromType(typeof(T)))?.OfType<T>()
            .Where(span=>text.GetSpanStart(span)<b && text.GetSpanEnd(span)>a).ToArray() ?? [];

    private static bool Covers<T>(IEditable text,IEnumerable<T> spans,int a,int b) where T : JObject
    {
        int through = a;
        foreach(var span in spans.OrderBy(text.GetSpanStart))
        {
            if (text.GetSpanStart(span)>through) break;
            through = Math.Max(through,text.GetSpanEnd(span));
        }
        return through>=b;
    }

    private static void Rewrite<T>(IEditable text,IEnumerable<T> spans,int a,int b,Func<T,T> clone,
        SpanTypes flags=SpanTypes.ExclusiveExclusive) where T : JObject
    {
        foreach(var span in spans)
        {
            int lo = text.GetSpanStart(span), hi = text.GetSpanEnd(span);
            text.RemoveSpan(span);
            if (lo<a) text.SetSpan(clone(span),lo,a,flags);
            if (hi>b) text.SetSpan(clone(span),b,hi,flags);
        }
    }

    private static void ToggleTypeface(IEditable text,int a,int b,TypefaceStyle style)
    {
        var spans = Spans<StyleSpan>(text,a,b).Where(s=>((TypefaceStyle)s.Style & style)!=0).ToArray();
        bool clear = Covers(text,spans,a,b);
        foreach (var span in spans)
        {
            int lo = Math.Max(a,text.GetSpanStart(span)), hi = Math.Min(b,text.GetSpanEnd(span));
            var other = (TypefaceStyle)span.Style & ~style;
            Rewrite(text,new[]{span},a,b,s=>new StyleSpan((TypefaceStyle)s.Style));
            if(other!=TypefaceStyle.Normal) text.SetSpan(new StyleSpan(other),lo,hi,SpanTypes.ExclusiveExclusive);
        }
        if(!clear) text.SetSpan(new StyleSpan(style),a,b,SpanTypes.ExclusiveExclusive);
    }

    private async Task InsertPickedNoteImage(global::Android.Net.Uri uri)
    {
        var sink = insertNoteImage;
        if (sink == null) return;
        try
        {
            using var stream = ContentResolver!.OpenInputStream(uri) ?? throw new IOException("无法打开图片。");
            using var bytes = new MemoryStream();
            byte[] buffer = new byte[65536];
            int n;
            while ((n = await stream.ReadAsync(buffer)) > 0)
            {
                if(bytes.Length + n > 16 * 1024 * 1024) throw new IOException("单张注释图片最大为 16 MiB。");
                await bytes.WriteAsync(buffer.AsMemory(0,n));
            }
            var data = bytes.ToArray();
            if(data.Length<8) throw new InvalidDataException("图片内容不完整。");
            if (!IsNoteImageFormat(data)) data = await Task.Run(()=>AsNotePng(data));
            if (sink == insertNoteImage) sink(data);
        }
        catch(Exception ex) { Message("插图失败",ex.Message); }
    }

    private static bool IsNoteImageFormat(byte[] d) =>
        d.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10}) ||
        d.AsSpan().StartsWith(new byte[]{255,216,255}) || d.AsSpan().StartsWith("GIF87a"u8) ||
        d.AsSpan().StartsWith("GIF89a"u8) || d.AsSpan().StartsWith("BM"u8) ||
        d.AsSpan().StartsWith(new byte[]{73,73,42,0}) || d.AsSpan().StartsWith(new byte[]{77,77,0,42});

    private static byte[] AsNotePng(byte[] raw)
    {
        using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(raw,0,raw.Length,bounds);
        if(bounds.OutWidth<=0 || bounds.OutHeight<=0) throw new InvalidDataException("设备无法解码这张图片。");
        int sample=1;
        while(Math.Max(bounds.OutWidth,bounds.OutHeight)/sample>2048) sample*=2;
        using var options = new BitmapFactory.Options { InSampleSize = sample };
        using var bitmap=BitmapFactory.DecodeByteArray(raw,0,raw.Length,options) ?? throw new IOException("图片解码失败。");
        using var png=new MemoryStream();
        if(!bitmap.Compress(Bitmap.CompressFormat.Png!,100,png)) throw new IOException("无法编码 PNG。");
        return png.ToArray();
    }
}
