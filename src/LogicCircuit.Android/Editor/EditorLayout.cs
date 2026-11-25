// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private static readonly Color Surface = Color.Rgb(18,27,41);
    private static readonly Color Panel = Color.Rgb(28,42,57);
    private static readonly Color Edge = Color.Rgb(64,82,101);
    private static readonly Color Primary = Color.Rgb(239,244,247);
    private static readonly Color Muted = Color.Rgb(166,185,200);
    private static readonly Color Mint = Color.Rgb(104,223,190);
    private TextView title = null!, status = null!;
    private Button sheetButton = null!, runButton = null!, undoButton = null!, redoButton = null!;
    private Button selectButton = null!, wireButton = null!, addButton = null!, editButton = null!, removeButton = null!;
    private FrameLayout frame = null!;
    private View progress = null!;

    private int Dp(float x) => (int)Math.Round(x*(Resources!.DisplayMetrics!.Density));
    private static LinearLayout.LayoutParams Weighted() => new(0,ViewGroup.LayoutParams.MatchParent,1);
    private GradientDrawable Shape(Color fill,int border=0)
    {
        var shape = new GradientDrawable();
        shape.SetColor(fill);
        shape.SetCornerRadius(Dp(9));
        if (border!=0) shape.SetStroke(Dp(1),Edge);
        return shape;
    }

    private TextView Label(string text,float size,Color color,bool bold=false)
    {
        var v = new TextView(this) { Text=text,TextSize=size,Gravity=GravityFlags.CenterVertical };
        v.SetTextColor(color);
        if (bold) v.SetTypeface(Typeface.Default,TypefaceStyle.Bold);
        return v;
    }

    private Button ActionButton(string text,string description, Action action)
    {
        var b = new Button(this) { Text=text,TextSize=14,ContentDescription=description,Gravity=GravityFlags.Center };
        b.SetSingleLine(true); b.SetAllCaps(false);
        b.SetMinWidth(0); b.SetMinimumWidth(0); b.SetMinHeight(0); b.SetMinimumHeight(0);
        b.SetPadding(Dp(4),0,Dp(4),0); b.StateListAnimator = null;
        Style(b,false);
        b.Click += (_,_) => { if (!busy) action(); };
        return b;
    }

    private void Style(Button b,bool active)
    {
        b.Background=Shape(active?Mint:Panel);
        b.SetTextColor(active?Surface:Primary);
    }

    private void AddButton(LinearLayout row,Button button,int width=0)
    {
        var lp=width>0 ? new LinearLayout.LayoutParams(Dp(width),-1) : Weighted();
        lp.SetMargins(Dp(2),Dp(3),Dp(2),Dp(3));
        row.AddView(button,lp);
    }

    private LinearLayout Bar(LinearLayout parent,int height)
    {
        var row = new LinearLayout(this){Orientation=Orientation.Horizontal}; row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(Dp(6),Dp(2),Dp(6),Dp(2));
        parent.AddView(row,new LinearLayout.LayoutParams(-1,Dp(height)));
        return row;
    }

    private void BuildWorkbench()
    {
        frame = new FrameLayout(this);
        var body = new LinearLayout(this){Orientation=Orientation.Vertical};
        body.SetBackgroundColor(Surface);
        body.SetOnApplyWindowInsetsListener(new InsetsPadding());
        frame.AddView(body,new FrameLayout.LayoutParams(-1,-1));

        var top = Bar(body,56);
        var brand = Label("LC",15,Surface,true);
        brand.Gravity=GravityFlags.Center; brand.Background=Shape(Mint);
        var badge = new LinearLayout.LayoutParams(Dp(35),Dp(35));
        badge.SetMargins(Dp(5),0,Dp(9),0);
        top.AddView(brand,badge);
        var heading = new LinearLayout(this){Orientation=Orientation.Vertical}; heading.SetGravity(GravityFlags.CenterVertical);
        heading.AddView(Label("LogicCircuit",16,Primary,true));
        title=Label("",12,Muted);
        title.SetSingleLine(true);title.Ellipsize=global::Android.Text.TextUtils.TruncateAt.End;
        heading.AddView(title);
        top.AddView(heading,Weighted());
        runButton=ActionButton("▶ 运行","运行电路",RunOrStop);
        AddButton(top,runButton,79);
        AddButton(top,ActionButton("⋮","项目菜单",ProjectMenu),42);

        var sheetBar=Bar(body,46);
        sheetButton=ActionButton("","切换电路图",SheetMenu);
        sheetButton.Gravity=GravityFlags.Left | GravityFlags.CenterVertical;
        sheetButton.SetPadding(Dp(10),0,Dp(6),0);
        sheetButton.Ellipsize=global::Android.Text.TextUtils.TruncateAt.End;
        AddButton(sheetBar,sheetButton);
        undoButton=ActionButton("↶","撤销",()=>UndoOrRedo(undo,redo));
        redoButton=ActionButton("↷","重做",()=>UndoOrRedo(redo,undo));
        AddButton(sheetBar,undoButton,42); AddButton(sheetBar,redoButton,42);
        AddButton(sheetBar,ActionButton("全图","缩放至全部元件",()=>canvas.FitToContent()),56);

        canvas=new CircuitCanvas(this);
        body.AddView(canvas,new LinearLayout.LayoutParams(-1,0,1));
        status=Label("",12,Muted); status.SetSingleLine(true);
        status.Ellipsize=global::Android.Text.TextUtils.TruncateAt.End;
        status.SetPadding(Dp(12),0,Dp(8),0);
        body.AddView(status,new LinearLayout.LayoutParams(-1,Dp(27)));
        var tools=Bar(body,52);
        selectButton=ActionButton("选择","选择与拖动元件",()=>SetTool(CanvasTool.Select));
        wireButton=ActionButton("连线","连接电路引脚",()=>SetTool(CanvasTool.Wire));
        addButton=ActionButton("＋ 元件","打开元件库",Palette);
        editButton=ActionButton("属性","所选对象属性",Properties);
        removeButton=ActionButton("删除","删除所选对象",DeleteSelection);
        foreach (var b in new[]{selectButton,wireButton,addButton,editButton,removeButton}) AddButton(tools,b);

        var veil=new LinearLayout(this){Orientation=Orientation.Vertical,Clickable=true,Focusable=true}; veil.SetGravity(GravityFlags.Center);
        veil.SetBackgroundColor(Color.Argb(195,18,27,41));
        veil.AddView(new ProgressBar(this),new LinearLayout.LayoutParams(Dp(38),Dp(38)));
        veil.AddView(Label("正在处理文件…",14,Primary));
        veil.Visibility=ViewStates.Gone;
        progress=veil;
        frame.AddView(veil,new FrameLayout.LayoutParams(-1,-1));
        SetContentView(frame);
    }

    private sealed class InsetsPadding : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View? view, WindowInsets? insets)
        {
            if(view!=null && insets!=null)
            {
                var pad=insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
                view.SetPadding(pad.Left,pad.Top,pad.Right,pad.Bottom);
            }
            return insets!;
        }
    }

    private void RefreshControls()
    {
        if (canvas==null || document==null) return;
        bool running = simulation!=null;
        title.Text=(changed?"●  ":"")+document.Name;
        sheetButton.Text=Sheet.Name+"  ▾";
        runButton.Text=running?"■ 停止":"▶ 运行";
        runButton.ContentDescription=running?"停止仿真":"运行电路";
        Style(runButton,!running);
        Style(selectButton,!running && tool==CanvasTool.Select);
        Style(wireButton,!running && tool==CanvasTool.Wire);
        Style(addButton,!running && tool==CanvasTool.Place);
        Enable(undoButton,!running && undo.Count>0); Enable(redoButton,!running && redo.Count>0);
        Enable(selectButton,!running); Enable(wireButton,!running); Enable(addButton,!running);
        Enable(editButton,!running && canvas.SelectedIds.Count>0);
        Enable(removeButton,!running && canvas.SelectedIds.Count>0);
        status.Text=running ? "仿真中  ·  点按输入元件切换信号" : tool switch {
            CanvasTool.Wire => "连线  ·  点空白添加拐角，点引脚或再次点末端完成",
            CanvasTool.Marquee => "框选  ·  拖出矩形选择元件和导线",
            CanvasTool.Place when pasting => "粘贴  ·  点按网格确定位置",
            CanvasTool.Place => "放置「"+(placingSheet is Guid id?document.FindSheet(id)?.Name:DisplayKind(placingKind))+"」  ·  点按网格",
            _ when canvas.SelectedIds.Count>1 => $"已选择 {canvas.SelectedIds.Count} 个对象  ·  拖动可一起移动",
            _ when canvas.SelectedId.HasValue => "已选择  ·  拖动调整位置，双击查看元件",
            _ => "拖动元件  ·  双指缩放  ·  空白处平移"
        };
    }

    private static void Enable(View v,bool enabled) { v.Enabled=enabled;v.Alpha=enabled?1f:0.40f; }

    private void Menu(string title,IReadOnlyList<(string Text,Action Click)> items)
    {
        new AlertDialog.Builder(this).SetTitle(title)!.SetItems(items.Select(x=>x.Text).ToArray(),(_,a)=>
        {
            if (a.Which >= 0 && a.Which < items.Count) items[a.Which].Click();
        })!.SetNegativeButton("关闭",(_,_)=>{})!.Show();
    }

    private void ProjectMenu()
    {
        var items = new List<(string,Action)> {
            ("打开 .CircuitProject…",()=>RequestReplace("open")),
            ("保存",()=>Save(false)), ("另存为…",()=>Save(true)),
            ("新建项目…",()=>RequestReplace("new")), ("示例电路",ExamplesMenu),
            ("查找元件或电路图…",SearchDialog), ("选择与编辑",SelectionMenu),
            ("测量工具",()=>instruments.Show(document,Sheet.Id,simulation)),
        };
        if(simulation != null) {
            items.Add(("时钟步进",()=>{simulation?.Tick(); SignalsChanged();}));
            items.Add((automaticClock?"关闭自动时钟":"启动自动时钟",()=>{automaticClock=!automaticClock;ScheduleClock();}));
        }
        if(simulation == null) items.Insert(1,("从其他工程导入子电路…",PickSubcircuitProject));
        if(simulation == null) items.Add(("项目属性…",ProjectProperties));
        items.Add(("运行内核检查",()=>StartActivity(typeof(CoreChecksActivity))));
        Menu("项目",items);
    }

    private void SheetMenu()
    {
        var items = document.Sheets.Select(sheet => ((sheet.Id==Sheet.Id?"●  ":"")+sheet.Name,(Action)(()=>SelectSheet(sheet)))).ToList();
        if(simulation == null) {
            items.Add(("＋ 新建电路图",()=>NameDialog("新建电路图","",n=>Edit(()=>{document.ActiveSheet=document.AddSheet(n);canvas.SelectedId=null;}))));
            items.Add(("重命名当前图…",()=>NameDialog("重命名电路图",Sheet.Name,n=>Edit(()=>document.RenameSheet(Sheet.Id,n)))));
            items.Add(("当前图属性…",SheetProperties));
            if(document.Sheets.Count>1) items.Add(("删除当前图…",()=>ConfirmDeletion("删除「"+Sheet.Name+"」？",()=>Edit(()=>document.DeleteSheet(Sheet.Id)))));
        }
        Menu("电路图",items);
    }

    private void NameDialog(string title,string value,Action<string> done)
    {
        var edit=new EditText(this){Text=value}; edit.SetSingleLine(true);
        edit.SelectAll();
        var box=new LinearLayout(this); box.SetPadding(Dp(20),Dp(8),Dp(20),0);box.AddView(edit,new LinearLayout.LayoutParams(-1,-2));
        var dialog=new AlertDialog.Builder(this).SetTitle(title)!.SetView(box)!.SetNegativeButton("取消",(_,_)=>{})!.SetPositiveButton("确定",(_,_)=>{})!.Create()!;
        dialog.Show();
        dialog.GetButton((int)DialogButtonType.Positive)!.Click+=(_,_)=> {
            string s=(edit.Text??"").Trim();
            if(s.Length==0) {edit.Error="请输入名称";return;}
            dialog.Dismiss(); done(s);
        };
    }

    private void ConfirmDeletion(string title,Action yes) =>
        new AlertDialog.Builder(this).SetTitle(title)!.SetNegativeButton("取消",(_,_)=>{})!.SetPositiveButton("删除",(_,_)=>yes())!.Show();
}
