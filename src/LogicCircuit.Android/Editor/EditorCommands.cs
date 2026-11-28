// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private string? clipboard;
    private bool pasting;

    private void ExamplesMenu() => Menu("Examples",new (string,Action)[]{
        ("Half Adder",()=>RequestReplace("example")),("Digital Clock",()=>RequestReplace("digital-clock")),
        ("Integer Calculator",()=>RequestReplace("integer-calculator"))});

    private void SelectionMenu()
    {
        if(busy||simulation!=null)return;
        var actions=new List<(string,Action)> {
            ("Rectangle Selection",()=>SetTool(CanvasTool.Marquee)),
            ("Select All in Current Circuit",()=>{SetTool(CanvasTool.Select);canvas.SetSelection(
                Sheet.Elements.Select(s=>s.Id).Concat(Sheet.Wires.Select(w=>w.Id)));RefreshControls();})
        };
        var ids=canvas.SelectedIds.ToArray();
        if(ids.Length>0)
        {
            actions.Add(("Copy Selection",()=>CopySelected(false)));
            actions.Add(("Cut Selection",()=>CopySelected(true)));
            actions.Add(("Rotate Selected Components 90°",()=>Edit(()=>{
                foreach(var e in Sheet.Elements.Where(e=>ids.Contains(e.Id)).ToArray()) Sheet.Rotate(e.Id);
            })));
            actions.Add(("Delete Selection",DeleteSelection));
            actions.Add(("Clear Selection",()=>{canvas.SetSelection(Array.Empty<Guid>());SetTool(CanvasTool.Select);}));
        }
        if(clipboard!=null) actions.Add(("Paste on Grid…",PasteAtPoint));
        Menu("Selection and Editing",actions);
    }

    private void BusInput(Guid id,string label,int width)
    {
        var sim=simulation!;
        var box=Form();
        var edit=Input(box,$"{width}-bit input (decimal, 0x hexadecimal, or 0b binary)",sim.ReadSymbol(id));
        FormDialog(label,box,()=>{
            string text=(edit.Text??"").Trim();
            uint value=text.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?Convert.ToUInt32(text[2..],16):
                text.StartsWith("0b",StringComparison.OrdinalIgnoreCase)?Convert.ToUInt32(text[2..],2):uint.Parse(text);
            if(width<32 && value>=(1u<<width))throw new ArgumentException("The input value exceeds the bit width.");
            if(!ReferenceEquals(simulation,sim))return;
            sim.SetInput(id,value);SignalsChanged();
        });
    }

    private void ProjectProperties()
    {
        var box=Form();
        var name=Input(box,"Name:",document.Name);
        var note=Input(box,"Description:",document.GetProperty("Note"),true);
        var frequency=Input(box,"Clock frequency (Hz)",ClockFrequency.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var sheets=document.Sheets.ToArray();
        box.AddView(Label("Startup:",13,Muted));
        var selector=new Spinner(this);
        var options=new[]{"Current logical circuit"}.Concat(sheets.Select(s=>s.Name)).ToList();
        var adapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleSpinnerItem,options);
        adapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
        selector.Adapter=adapter;
        Guid.TryParse(document.GetProperty("StartupCircuitId"),out var startup);
        selector.SetSelection(1+Array.FindIndex(sheets,s=>s.Id==startup));
        box.AddView(selector);
        FormDialog("Project",box,()=>{
            string nm=(name.Text??"").Trim();
            if(nm.Length==0)throw new ArgumentException("Enter a name.");
            if(!int.TryParse(frequency.Text,out var hz)|| hz<1 || hz>50)throw new ArgumentException("Enter a frequency from 1 to 50 Hz.");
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
        var name=Input(box,"Name:",Sheet.Name);
        var notation=Input(box,"Notation:",Sheet.GetProperty("Notation"));
        var category=Input(box,"Category:",Sheet.GetProperty("Category"));
        box.AddView(Label("Symbol shape:",13,Muted));
        var shapes=new[]{"Rectangular","Display","Mux","Demux","Alu","FlipFlop"};
        var shape=new Spinner(this);
        var labels=new[]{"Rectangular","Display","Multiplexer","Demultiplexer","ALU","Flip-flop"};
        var shapeAdapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleSpinnerItem,labels);
        shapeAdapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
        shape.Adapter=shapeAdapter;shape.SetSelection(Math.Max(0,Array.IndexOf(shapes,Sheet.GetProperty("CircuitShape","Rectangular"))));box.AddView(shape);
        var note=Input(box,"Description:",Sheet.GetProperty("Note"),true);
        FormDialog("Logical Circuit",box,()=>{
            string nm=(name.Text??"").Trim();
            if(nm.Length==0)throw new ArgumentException("Enter a name.");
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
        var box=Form();var input=Input(box,"Find what:","");
        var list=new ListView(this);box.AddView(list,new LinearLayout.LayoutParams(-1,Dp(260)));
        var dialog=new AlertDialog.Builder(this).SetTitle("Find circuit")!.SetView(box)!.SetNegativeButton("Close",(_,_)=>{})!.Create()!;
        var hits=new List<(CircuitSheet Sheet,Guid? Id,string Title)>();
        void Find()
        {
            hits.Clear();
            string q=(input.Text??"").Trim();
            bool Matches(string s)=>s.Contains(q,StringComparison.OrdinalIgnoreCase);
            foreach(var sheet in document.Sheets.OrderBy(s=>s.Id==Sheet.Id?0:1))
            {
                if(Matches(sheet.Name))hits.Add((sheet,null,sheet.Name+"  ·  Logical circuit"));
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
