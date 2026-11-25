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

    private void ExamplesMenu() => Menu("示例电路",new (string,Action)[]{
        ("半加器",()=>RequestReplace("example")),("数字时钟",()=>RequestReplace("digital-clock")),
        ("整数计算器",()=>RequestReplace("integer-calculator"))});

    private void SelectionMenu()
    {
        if(busy||simulation!=null)return;
        var actions=new List<(string,Action)> {
            ("矩形框选",()=>SetTool(CanvasTool.Marquee)),
            ("全选当前图",()=>{SetTool(CanvasTool.Select);canvas.SetSelection(
                Sheet.Elements.Select(s=>s.Id).Concat(Sheet.Wires.Select(w=>w.Id)));RefreshControls();})
        };
        var ids=canvas.SelectedIds.ToArray();
        if(ids.Length>0)
        {
            void Copy(){clipboard=Sheet.CopySelection(ids);Notify($"已复制 {ids.Length} 个对象");}
            actions.Add(("复制所选",Copy));
            actions.Add(("剪切所选",()=>{Copy();DeleteSelection();}));
            actions.Add(("旋转所选元件 90°",()=>Edit(()=>{
                foreach(var e in Sheet.Elements.Where(e=>ids.Contains(e.Id)).ToArray()) Sheet.Rotate(e.Id);
            })));
            actions.Add(("删除所选",DeleteSelection));
            actions.Add(("取消选择",()=>{canvas.SetSelection(Array.Empty<Guid>());SetTool(CanvasTool.Select);}));
        }
        if(clipboard!=null) actions.Add(("粘贴到网格…",()=>{
            placingKind=null;placingSheet=null;pasting=true;
            canvas.SetSelection(Array.Empty<Guid>());SetTool(CanvasTool.Place);
        }));
        Menu("选择与编辑",actions);
    }

    private void BusInput(Guid id,string label,int width)
    {
        var sim=simulation!;
        var box=Form();
        var edit=Input(box,$"{width} 位输入（十进制、0x 十六进制或 0b 二进制）",sim.ReadSymbol(id));
        FormDialog(label,box,()=>{
            string text=(edit.Text??"").Trim();
            uint value=text.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?Convert.ToUInt32(text[2..],16):
                text.StartsWith("0b",StringComparison.OrdinalIgnoreCase)?Convert.ToUInt32(text[2..],2):uint.Parse(text);
            if(width<32 && value>=(1u<<width))throw new ArgumentException("输入值超出位宽。");
            if(!ReferenceEquals(simulation,sim))return;
            sim.SetInput(id,value);SignalsChanged();
        });
    }

    private void ProjectProperties()
    {
        var box=Form();
        var name=Input(box,"项目名称",document.Name);
        var note=Input(box,"说明",document.GetProperty("Note"),true);
        var frequency=Input(box,"时钟频率（Hz）",document.GetProperty("Frequency","2"));
        var sheets=document.Sheets.ToArray();
        box.AddView(Label("启动电路图",13,Muted));
        var selector=new Spinner(this);
        var options=new[]{"使用当前电路图"}.Concat(sheets.Select(s=>s.Name)).ToList();
        var adapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleSpinnerItem,options);
        adapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
        selector.Adapter=adapter;
        Guid.TryParse(document.GetProperty("StartupCircuitId"),out var startup);
        selector.SetSelection(1+Array.FindIndex(sheets,s=>s.Id==startup));
        box.AddView(selector);
        FormDialog("项目属性",box,()=>{
            string nm=(name.Text??"").Trim();
            if(nm.Length==0)throw new ArgumentException("请输入名称。");
            if(!int.TryParse(frequency.Text,out var hz)|| hz<1 || hz>50)throw new ArgumentException("频率须为 1–50 Hz。");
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
        var name=Input(box,"电路图名称",Sheet.Name);
        var notation=Input(box,"符号标注",Sheet.GetProperty("Notation"));
        var category=Input(box,"元件库分类",Sheet.GetProperty("Category"));
        box.AddView(Label("子电路符号形状",13,Muted));
        var shapes=new[]{"Rectangular","Display","Mux","Demux","Alu","FlipFlop"};
        var shape=new Spinner(this);
        var labels=new[]{"矩形","内嵌显示","多路选择器","解复用器","算术逻辑单元","触发器"};
        var shapeAdapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleSpinnerItem,labels);
        shapeAdapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
        shape.Adapter=shapeAdapter;shape.SetSelection(Math.Max(0,Array.IndexOf(shapes,Sheet.GetProperty("CircuitShape","Rectangular"))));box.AddView(shape);
        var note=Input(box,"说明",Sheet.GetProperty("Note"),true);
        FormDialog("电路图属性",box,()=>{
            string nm=(name.Text??"").Trim();
            if(nm.Length==0)throw new ArgumentException("请输入名称。");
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
        var box=Form();var input=Input(box,"元件名称、类型或电路图名称","");
        var list=new ListView(this);box.AddView(list,new LinearLayout.LayoutParams(-1,Dp(260)));
        var dialog=new AlertDialog.Builder(this).SetTitle("查找")!.SetView(box)!.SetNegativeButton("关闭",(_,_)=>{})!.Create()!;
        var hits=new List<(CircuitSheet Sheet,Guid? Id,string Title)>();
        void Find()
        {
            hits.Clear();
            string q=(input.Text??"").Trim();
            bool Matches(string s)=>s.Contains(q,StringComparison.OrdinalIgnoreCase);
            foreach(var sheet in document.Sheets.OrderBy(s=>s.Id==Sheet.Id?0:1))
            {
                if(Matches(sheet.Name))hits.Add((sheet,null,sheet.Name+"  ·  电路图"));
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
