// SPDX-License-Identifier: GPL-3.0-only
using Android.App;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private string? clipboard;
    private bool pasting;

    private void ExamplesMenu() => Menu(UiLanguage.Text("Examples"),new (string,Action)[]{
        (UiLanguage.Text("Half Adder"),()=>RequestReplace("example")),(UiLanguage.Text("Digital Clock"),()=>RequestReplace("digital-clock")),
        (UiLanguage.Text("Integer Calculator"),()=>RequestReplace("integer-calculator"))});

    private void SelectionMenu()
    {
        if(busy||simulation!=null)return;
        var actions=new List<(string,Action)> {
            (UiLanguage.Text("Rectangle Selection"),()=>SetTool(CanvasTool.Marquee)),
            (UiLanguage.Text("Select All in Current Circuit"),()=>{SetTool(CanvasTool.Select);canvas.SetSelection(
                Sheet.Elements.Select(s=>s.Id).Concat(Sheet.Wires.Select(w=>w.Id)));RefreshControls();})
        };
        var ids=canvas.SelectedIds.ToArray();
        if(ids.Length>0)
        {
            actions.Add((UiLanguage.Text("Copy Selection"),()=>CopySelected(false)));
            actions.Add((UiLanguage.Text("Cut Selection"),()=>CopySelected(true)));
            actions.Add((UiLanguage.Text("Rotate Selected Components 90°"),()=>Edit(()=>{
                foreach(var e in Sheet.Elements.Where(e=>ids.Contains(e.Id)).ToArray()) Sheet.Rotate(e.Id);
            })));
            actions.Add((UiLanguage.Text("Delete Selection"),DeleteSelection));
            actions.Add((UiLanguage.Text("Clear Selection"),()=>{canvas.SetSelection(Array.Empty<Guid>());SetTool(CanvasTool.Select);}));
        }
        if(clipboard!=null) actions.Add((UiLanguage.Text("Paste on Grid…"),PasteAtPoint));
        Menu(UiLanguage.Text("Selection and Editing"),actions);
    }

    private void BusInput(Guid id,string label,int width)
    {
        var sim=simulation!;
        var box=Form();
        var edit=Input(box,FormatUiText("{0}-bit input (decimal, 0x hexadecimal, or 0b binary)",width),sim.ReadSymbol(id));
        FormDialog(label,box,()=>{
            string text=(edit.Text??"").Trim();
            uint value=text.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?Convert.ToUInt32(text[2..],16):
                text.StartsWith("0b",StringComparison.OrdinalIgnoreCase)?Convert.ToUInt32(text[2..],2):uint.Parse(text);
            if(width<32 && value>=(1u<<width))throw new ArgumentException(UiLanguage.Text("The input value exceeds the bit width."));
            if(!ReferenceEquals(simulation,sim))return;
            sim.SetInput(id,value);SignalsChanged();
        });
    }

    private void ProjectProperties()
    {
        var box=Form();
        var name=Input(box,UiLanguage.Key("TitleName", "Name:"),document.Name);
        var note=Input(box,UiLanguage.Key("TitleDescription", "Description:"),document.GetProperty("Note"),true);
        var frequency=Input(box,UiLanguage.Text("Clock frequency (Hz)"),ClockFrequency.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var sheets=document.Sheets.ToArray();
        box.AddView(Label(UiLanguage.Key("TitleStartupCircuit", "Startup:"),13,Muted));
        var selector=new Spinner(this);
        var options=new[]{UiLanguage.Key("TitleCurrent", "Current logical circuit")}.Concat(sheets.Select(s=>s.Name)).ToList();
        var adapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleSpinnerItem,options);
        adapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
        selector.Adapter=adapter;
        Guid.TryParse(document.GetProperty("StartupCircuitId"),out var startup);
        selector.SetSelection(1+Array.FindIndex(sheets,s=>s.Id==startup));
        box.AddView(selector);
        FormDialog(UiLanguage.Key("CommandCircuitProject", "Project"),box,()=>{
            string nm=(name.Text??"").Trim();
            if(nm.Length==0)throw new ArgumentException(UiLanguage.Text("Enter a name."));
            if(!int.TryParse(frequency.Text,out var hz)|| hz<1 || hz>50)throw new ArgumentException(UiLanguage.Text("Enter a frequency from 1 to 50 Hz."));
            Edit(()=>{
                document.Name=nm;
                document.SetProjectProperty("Note",note.Text??"");
                document.SetProjectProperty("Frequency",hz.ToString());
                int index=selector.SelectedItemPosition;
                document.SetProjectProperty("StartupCircuitId",index<=0?Guid.Empty.ToString():sheets[index-1].Id.ToString());
            });
        });
    }

    private void SheetProperties()
    {
        var box=Form();
        var name=Input(box,UiLanguage.Key("TitleName", "Name:"),Sheet.Name);
        var notation=Input(box,UiLanguage.Key("TitleNotation", "Notation:"),Sheet.GetProperty("Notation"));
        var category=Input(box,UiLanguage.Key("TitleCategory", "Category:"),Sheet.GetProperty("Category"));
        box.AddView(Label(UiLanguage.Key("TitleSymbolShape", "Symbol shape:"),13,Muted));
        var shapes=new[]{"Rectangular","Display","Mux","Demux","Alu","FlipFlop"};
        var shape=new Spinner(this);
        var labels=new[]{UiLanguage.Key("GateShapeRectangular", "Rectangular"),UiLanguage.Key("SymbolShapeDisplay", "Display"),UiLanguage.Key("SymbolShapeMux", "Multiplexer"),UiLanguage.Key("SymbolShapeDemux", "Demultiplexer"),UiLanguage.Key("SymbolShapeAlu", "ALU"),UiLanguage.Key("SymbolShapeFlipFlop", "Flip-flop")};
        var shapeAdapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleSpinnerItem,labels);
        shapeAdapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
        shape.Adapter=shapeAdapter;shape.SetSelection(Math.Max(0,Array.IndexOf(shapes,Sheet.GetProperty("CircuitShape","Rectangular"))));box.AddView(shape);
        var note=Input(box,UiLanguage.Key("TitleDescription", "Description:"),Sheet.GetProperty("Note"),true);
        FormDialog(UiLanguage.Key("CommandCircuitCurrent", "Logical Circuit"),box,()=>{
            string nm=(name.Text??"").Trim();
            if(nm.Length==0)throw new ArgumentException(UiLanguage.Text("Enter a name."));
            Edit(()=>{
                document.RenameSheet(Sheet.Id,nm);
                Sheet.SetSheetProperty("Notation",notation.Text??"");Sheet.SetSheetProperty("Category",category.Text??"");
                Sheet.SetSheetProperty("Note",note.Text??"");
                Sheet.SetSheetProperty("CircuitShape",shapes[shape.SelectedItemPosition]);
            });
        });
    }

    private void SearchDialog()
    {
        var box=Form();var input=Input(box,UiLanguage.Key("TitleSearchPattern", "Find what:"),"");
        var list=new ListView(this);box.AddView(list,new LinearLayout.LayoutParams(-1,Dp(260)));
        var dialog=new AlertDialog.Builder(this).SetTitle(UiLanguage.Key("TitleFind", "Find circuit"))!.SetView(box)!.SetNegativeButton(UiLanguage.Key("TitleClose", "Close"),(_,_)=>{})!.Create()!;
        var hits=new List<(CircuitSheet Sheet,Guid? Id,string Title)>();
        void Find()
        {
            hits.Clear();
            string q=(input.Text??"").Trim();
            bool Matches(string s)=>s.Contains(q,StringComparison.OrdinalIgnoreCase);
            foreach(var sheet in document.Sheets.OrderBy(s=>s.Id==Sheet.Id?0:1))
            {
                if(Matches(sheet.Name))hits.Add((sheet,null,sheet.Name+"  ·  "+UiLanguage.Key("CommandCircuitCurrent","Logical Circuit")));
                if(q.Length>0)
                    foreach(var e in sheet.Elements)
                    {
                        if(Matches(e.Label)||Matches(e.Kind)||Matches(DisplayKind(e.Kind)))hits.Add((sheet,e.Id,e.Label+"  ·  "+sheet.Name));
                        if(hits.Count>=100)break;
                    }
                if(hits.Count>=100)break;
            }
            list.Adapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleListItem1,
                hits.Select(h=>h.Title).ToArray());
        }
        input.TextChanged+=(_,_)=>Find();
        list.ItemClick+=(_,e)=>{
            if(e.Position<0||e.Position>=hits.Count)return;
            var hit=hits[e.Position];dialog.Dismiss();
            if(hit.Sheet.Id!=Sheet.Id)SelectSheet(hit.Sheet);
            if(hit.Id.HasValue)canvas.Reveal(hit.Id.Value); else canvas.FitToContent();
        };
        Find();dialog.Show();
    }
}
