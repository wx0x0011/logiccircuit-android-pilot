// SPDX-License-Identifier: GPL-3.0-only
using Android.App;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private static readonly Color CatalogInk=Color.Rgb(25,25,25), CatalogLine=Color.Rgb(172,175,178),
        CatalogFill=Color.Rgb(239,239,239), CatalogSelect=Color.Rgb(32,104,181),
        CurrentSheetFill=Color.Rgb(234,234,234), CurrentSheetOutline=Color.Rgb(233,0,233);
    private ScrollView? paletteScroll;
    private LinearLayout? paletteBody, projectEntries;
    private bool smallPalette=true;
    private readonly HashSet<string> foldedGroups = [];
    private readonly HashSet<string> invalidParts = [];
    private readonly Dictionary<string,View> partRows = [];
    private readonly Dictionary<Guid,(View Row,PaletteGlyphView Glyph)> sheetRows = [];
    private (Guid Id,string Name,string Category)[] sheetNames = [];
    private CircuitDocument? paletteDocument;
    private long paletteRevision = -1;
    private Guid? highlightedSheet;
    private string? armedKind;

    private GradientDrawable CatalogBorder(Color fill, Color? border=null, int thickness=1)
    {
        var shape=new GradientDrawable();
        shape.SetColor(fill);
        if (border is Color color) shape.SetStroke(Math.Max(1,Dp(thickness)),color);
        return shape;
    }

    private StateListDrawable CatalogTile(Color fill, Color? border=null)
    {
        var states=new StateListDrawable();
        states.AddState([global::Android.Resource.Attribute.StatePressed],CatalogBorder(Color.Rgb(211,230,248),CatalogSelect));
        states.AddState([],CatalogBorder(fill,border));
        return states;
    }

    private TextView CatalogText(string value, float size, bool bold=false)
    {
        var text=new TextView(this) { Text=value, TextSize=size, Gravity=GravityFlags.CenterVertical };
        text.SetIncludeFontPadding(false);
        text.SetTextColor(CatalogInk);
        if (bold) text.SetTypeface(Typeface.Default,TypefaceStyle.Bold);
        return text;
    }

    private View BuildDesktopPalette()
    {
        var scroll=new ScrollView(this) { FillViewport=false, VerticalScrollBarEnabled=true,
            ContentDescription=UiLanguage.Text("Component palette") };
        scroll.SetBackgroundColor(CatalogFill);
        paletteScroll=scroll;
        paletteBody=new LinearLayout(this) { Orientation=Orientation.Vertical, FocusableInTouchMode=true };
        scroll.AddView(paletteBody);
        BuildPaletteGroups();
        scroll.LayoutChange += (_,e) =>
        {
            bool compact=e.Right-e.Left<Dp(235);
            if (e.Right>e.Left && compact!=smallPalette)
            {
                smallPalette=compact;
                scroll.Post(()=>{ if (ReferenceEquals(scroll,paletteScroll)) BuildPaletteGroups(); });
            }
        };
        return scroll;
    }

    private void BuildPaletteGroups()
    {
        if (paletteBody==null || paletteScroll==null) return;
        int scrollY=paletteScroll.ScrollY;
        paletteBody.RemoveAllViews(); partRows.Clear(); sheetRows.Clear(); invalidParts.Clear();
        sheetNames=[]; paletteDocument=null; paletteRevision=-1; highlightedSheet=null; armedKind=null;
        projectEntries=PaletteGroup("Circuit Project");
        foreach (var group in PaletteParts.GroupBy(part=>part.Group))
        {
            var body=PaletteGroup(group.Key);
            foreach (var part in group) body.AddView(PaletteEntry(part));
        }
        RefreshDesktopPalette();
        if (scrollY>0) paletteScroll.Post(()=>paletteScroll?.ScrollTo(0,scrollY));
    }

    private LinearLayout PaletteGroup(string name)
    {
        string title=UiLanguage.Text(name);
        var header=new LinearLayout(this){Orientation=Orientation.Horizontal,ContentDescription=title};
        header.SetGravity(GravityFlags.CenterVertical);
        header.SetPadding(Dp(3),0,Dp(1),0);
        header.Background=CatalogTile(CatalogFill);
        header.Clickable=true; header.Focusable=true;
        var expander=new PaletteExpander(this);
        header.AddView(expander,new LinearLayout.LayoutParams(Dp(19),Dp(23)));
        var caption=CatalogText(title,13,true);
        caption.SetTextColor(Color.Rgb(100,100,100));
        caption.SetPadding(Dp(3),0,0,0);
        header.AddView(caption,new LinearLayout.LayoutParams(0,-1,1));
        var body=new LinearLayout(this) { Orientation=Orientation.Vertical };
        void SetExpanded()
        {
            bool expanded=!foldedGroups.Contains(name);
            expander.Expanded=expanded; expander.Invalidate();
            body.Visibility=expanded?ViewStates.Visible:ViewStates.Gone;
            header.Selected=expanded;
        }
        header.Click += (_,_)=>{ if(!foldedGroups.Add(name)) foldedGroups.Remove(name); SetExpanded(); };
        paletteBody!.AddView(header,new LinearLayout.LayoutParams(-1,Dp(28)));
        paletteBody.AddView(body);
        SetExpanded();
        return body;
    }

    private void RefreshDesktopPalette()
    {
        if (projectEntries==null) return;
        bool newDocument=!ReferenceEquals(paletteDocument,document);
        if (newDocument || paletteRevision!=revision)
        {
            var entries=document.Sheets.Select(s=>(s.Id,s.Name,Category:s.GetProperty("Category"))).ToArray();
            if (newDocument || !entries.SequenceEqual(sheetNames))
            {
                projectEntries.RemoveAllViews(); sheetRows.Clear();
                foreach (var group in document.Sheets.GroupBy(s=>s.GetProperty("Category")))
                {
                    if (!string.IsNullOrWhiteSpace(group.Key) && group.Key!="Circuit Project")
                    {
                        var heading=CatalogText(group.Key,12,true);
                        heading.SetPadding(Dp(14),Dp(3),0,Dp(3)); projectEntries.AddView(heading);
                    }
                    foreach (var sheet in group) projectEntries.AddView(SheetPaletteEntry(sheet));
                }
                sheetNames=entries;
                highlightedSheet=null;
            }
            else foreach (var entry in sheetRows.Values) entry.Glyph.UpdateSymbol();
            paletteDocument=document; paletteRevision=revision;
        }
        if (highlightedSheet!=Sheet.Id)
        {
            if (highlightedSheet is Guid old && sheetRows.TryGetValue(old,out var former))
                former.Row.Background=CatalogTile(CatalogFill);
            if (sheetRows.TryGetValue(Sheet.Id,out var active))
                active.Row.Background=CatalogTile(CurrentSheetFill,CurrentSheetOutline);
            highlightedSheet=Sheet.Id;
        }
        string? next = simulation==null && tool==CanvasTool.Place && !pasting ? placingKind : null;
        if (next!=armedKind)
        {
            if (armedKind!=null && partRows.TryGetValue(armedKind,out var old)) old.Background=CatalogTile(CatalogFill);
            if (next!=null && partRows.TryGetValue(next,out var current)) current.Background=CatalogTile(Color.Rgb(226,239,253),CatalogSelect);
            armedKind=next;
        }
    }

    private View SheetPaletteEntry(CircuitSheet source)
    {
        var row = PaletteRow();
        var icon = new PaletteGlyphView(this,source.PreviewSymbol);
        row.AddView(icon,new LinearLayout.LayoutParams(Dp(smallPalette?45:69),Dp(40)));
        row.AddView(CatalogText(source.Name,13),new LinearLayout.LayoutParams(0,-2,1));
        row.ContentDescription=string.Format(UiLanguage.Text("Sheet {0}"),source.Name);
        PaletteGestures(row,icon,source.Name,()=>{ if(source.Id!=Sheet.Id)SelectSheet(source); },
            ()=>source.Id==Sheet.Id ? null : new PaletteDrag(Sheet,null,source.Id,null,icon.Symbol));
        sheetRows[source.Id]=(row,icon);
        return row;
    }

    private LinearLayout PaletteRow()
    {
        var row=new LinearLayout(this){ Orientation=Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(Dp(2),Dp(1),Dp(3),Dp(1));
        row.SetMinimumHeight(Dp(40));
        row.Background=CatalogTile(CatalogFill);
        return row;
    }

    private View PaletteEntry(PalettePart part)
    {
        var row=PaletteRow();
        var values=Settings(part);
        var icon=new PaletteGlyphView(this,()=>InstantiatePalettePart(CircuitDocument.New().ActiveSheet,part,values,new(0,0)));
        string partTitle=UiLanguage.Text(part.Title);
        var name=CatalogText(partTitle,smallPalette?10:12);
        var iconColumn=new LinearLayout(this){ Orientation=Orientation.Vertical };
        iconColumn.SetGravity(GravityFlags.Center);
        int iconWidth=smallPalette?43:61;
        if (part.Kind=="TextNote")
        {
            var line1=CatalogText(UiLanguage.Key("CaptionTextNote1","Text"),15); line1.SetTypeface(Typeface.Serif,TypefaceStyle.Bold);
            var line2=CatalogText(UiLanguage.Key("CaptionTextNote2","Note"),13); line2.SetTypeface(Typeface.Serif,TypefaceStyle.Italic);
            iconColumn.AddView(line1); iconColumn.AddView(line2);
        }
        else iconColumn.AddView(icon,new LinearLayout.LayoutParams(-1,Dp(part.Options.Length>0?32:37)));
        if(smallPalette && part.Options.Length>0)
        {
            name.Gravity=GravityFlags.Center;
            iconColumn.AddView(name,new LinearLayout.LayoutParams(-1,-2));
        }
        row.AddView(iconColumn,new LinearLayout.LayoutParams(Dp(iconWidth),-2));
        if (part.Options.Length>0)
        {
            var options=new LinearLayout(this){Orientation=Orientation.Vertical};
            foreach (var field in part.Options) options.AddView(PaletteEditor(part,field,values,icon));
            row.AddView(options,new LinearLayout.LayoutParams(0,-2,1));
        }
        if (!smallPalette || part.Options.Length==0)
        {
            name.SetPadding(Dp(3),0,0,0);
            row.AddView(name,part.Options.Length==0 ? new LinearLayout.LayoutParams(0,-2,1) : new LinearLayout.LayoutParams(Dp(64),-2));
        }
        row.ContentDescription=string.Format(UiLanguage.Text("Place {0}"),partTitle);
        PaletteGestures(row,iconColumn,partTitle,()=>{
            if (simulation==null && !invalidParts.Contains(part.Kind)) ChoosePart(part.Kind,null);
        },()=>invalidParts.Contains(part.Kind) ? null :
            new PaletteDrag(Sheet,part.Kind,null,new Dictionary<string,string>(values),icon.Symbol));
        partRows[part.Kind]=row;
        return row;
    }
}
