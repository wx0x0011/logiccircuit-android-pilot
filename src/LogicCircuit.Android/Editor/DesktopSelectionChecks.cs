// SPDX-License-Identifier: Apache-2.0
#if DEBUG
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private async Task CheckSelectionActions()
    {
        var doc=CircuitDocument.New("Selection actions");
        var sheet=doc.ActiveSheet;
        var source=sheet.Add("Constant",new(2,2));
        sheet.SetProperty(source.Id,"BitWidth","4");
        var wire=sheet.AddWire(new(5,6),new(11,6));
        var keep=sheet.Add("Probe",new(16,10),"keep");
        Replace(doc,null);
        await WaitForRuntimeLayout(canvas);
        var at=canvas.TestSymbolCenter(source);
        TapDesktopView(canvas,at.X,at.Y);
        RequireDesktop(canvas.SelectedId==source.Id,"单击未选中常量");

        long down=SystemClock.UptimeMillis();
        TouchSelection(MotionEventActions.Down,at,down);
        TouchSelection(MotionEventActions.Move,(at.X+Dp(24),at.Y),down);
        TouchSelection(MotionEventActions.Cancel,at,down);
        await Task.Delay(ViewConfiguration.LongPressTimeout+60);
        RequireDesktop(desktopPopup==null && undo.Count==0 && source.Position==new GridPoint(2,2),"取消后的长按或移动修改了电路");

        await HoldAndChoose(at,"Settings…");
        ApplySelectionForm(("常量值","9"));
        RequireDesktop(Sheet.Elements.Single(e=>e.Id==source.Id).Get("Value")=="9","元件设置没有应用");
        var mid=canvas.TestGridLocation(8,6);
        TapDesktopView(canvas,mid.X,mid.Y);
        RequireDesktop(canvas.SelectedId==wire.Id,"单击未选中导线");
        await HoldAndChoose(mid,"Settings…");
        ApplySelectionForm(("终点 X","12"));
        var changed=Sheet.Wires.Single();
        RequireDesktop(changed.Id==wire.Id && changed.A==new GridPoint(5,6) && changed.B==new GridPoint(12,6),"导线端点设置错误");

        // Enclose the configured constant and wire while leaving a third symbol outside.
        var start=canvas.TestGridLocation(1,1); var end=canvas.TestGridLocation(13,8);
        TapDesktopView(canvas,start.X,start.Y);
        await Task.Delay(70);
        down=SystemClock.UptimeMillis();
        TouchSelection(MotionEventActions.Down,start,down);
        TouchSelection(MotionEventActions.Move,end,down);
        TouchSelection(MotionEventActions.Up,end,down);
        var expected=new HashSet<Guid>{source.Id,wire.Id};
        RequireDesktop(canvas.SelectedIds.ToHashSet().SetEquals(expected),"双击拖框没有同时选中元件和导线");
        await HoldAndChoose(mid,"Settings…");
        ApplySelectionForm(("水平位移 ΔX","1"),("垂直位移 ΔY","2"));
        var moved=Sheet.Elements.Single(e=>e.Id==source.Id);
        RequireDesktop(moved.Position==new GridPoint(3,4) && Sheet.Wires.Single().A==new GridPoint(6,8) &&
            Sheet.Wires.Single().B==new GridPoint(13,8) && canvas.SelectedIds.ToHashSet().SetEquals(expected),"混合选择设置没有整体移动并保留选择");
        string before=doc.ToXml();
        int depth=undo.Count;
        await HoldAndChoose(canvas.TestSymbolCenter(moved),"Delete");
        RequireDesktop(undo.Count==depth+1 && Sheet.Wires.Count==0 && Sheet.Elements.Single().Id==keep.Id,
            "删除没有只移除选区或产生了多个撤销步骤");
        ChooseSelectionCommand(OpenDesktopCheckMenu("Edit"),"Undo");
        RequireDesktop(undo.Count==depth && document.ToXml()==before && canvas.SelectedIds.ToHashSet().SetEquals(expected),
            "撤销没有完整恢复选区、两个对象及其配置");
    }

    private async Task CheckWireContinuation()
    {
        var doc=CircuitDocument.New("Wire continuation");
        var sheet=doc.ActiveSheet;
        GridPoint joint=new(2,4), tip=new(7,4), other=new(13,5);
        var wire=sheet.AddWire(joint,tip);
        var branch=sheet.AddWire(joint,new(2,8));
        sheet.AddWire(joint,new(2,1));
        sheet.AddWire(other,new(13,8));
        var driver=sheet.Add("Constant",new(-3,7));
        sheet.SetProperty(driver.Id,"Value","1");
        sheet.AddWire(CircuitGeometry.Pins(driver).Single().Point,new(2,8));
        var probe=sheet.Add("Probe",new(15,8),"joined");
        sheet.AddWire(new(13,8),CircuitGeometry.Pins(probe).Single().Point);
        var originals=sheet.Wires.Select(w=>(w.Id,w.A,w.B)).ToArray();
        Replace(doc,null);
        await WaitForRuntimeLayout(canvas);
        string before=document.ToXml();
        bool Segment(GridPoint a,GridPoint b) => Sheet.Wires.Any(w=>w.A==a && w.B==b || w.A==b && w.B==a);
        void CheckSignal()
        {
            var sim=new CircuitSimulation(document,Sheet.Id);
            try { RequireDesktop(sim.IsValid && sim.ReadSymbol(probe.Id)=="1","续线没有把常量的高电平送到另一端探针"); }
            finally { sim.Stop(); }
        }
        void CheckOriginals()
        {
            foreach(var source in originals)
                RequireDesktop(Sheet.Wires.Any(w=>w.Id==source.Id && w.A==source.A && w.B==source.B),
                    "续线改动了已有导线或分支");
        }
        void Undo()
        {
            RequireDesktop(undo.Count==1,"续线未作为单个编辑步骤");
            ChooseSelectionCommand(OpenDesktopCheckMenu("Edit"),"Undo");
            RequireDesktop(document.ToXml()==before && undo.Count==0,"撤销续线未恢复原始拓扑和标识");
        }
        void Tap(GridPoint p)
        {
            var point=canvas.TestGridLocation(p.X,p.Y);
            TapDesktopView(canvas,point.X,point.Y);
        }
        void Drag(GridPoint a,GridPoint b)
        {
            var from=canvas.TestGridLocation(a.X,a.Y); var to=canvas.TestGridLocation(b.X,b.Y);
            var down=SystemClock.UptimeMillis();
            TouchSelection(MotionEventActions.Down,(from.X+1,from.Y),down);
            TouchSelection(MotionEventActions.Move,to,down);
            TouchSelection(MotionEventActions.Up,(to.X,to.Y+1),down);
        }

        // The opposite end of the seed is already a junction. All three original branches must survive.
        foreach(bool select in new[]{false,true})
        {
            if(select) Tap(new(4,4));
            RequireDesktop(canvas.SelectedId==(select?wire.Id:null),"起始选择状态错误");
            var end=select?new GridPoint(10,7):other;
            Drag(tip,end);
            CheckOriginals();
            RequireDesktop(Sheet.Wires.Count==originals.Length+1 && Segment(tip,end),"自由端拖动没有精确创建新导线");
            if (end==other) CheckSignal();
            Undo();
            RequireDesktop(canvas.SelectedId==(select?wire.Id:null),"撤销未恢复原选择");
        }
        ChooseSelectionCommand(OpenDesktopCheckMenu("Edit"),"Wire Tool");
        var bend=new GridPoint(9,6);
        Tap(tip); Tap(bend);
        RequireDesktop(Sheet.Wires.Count==originals.Length && undo.Count==0,"折线预览提前修改项目");
        Tap(other);
        CheckOriginals();
        RequireDesktop(Sheet.Wires.Count==originals.Length+2 && Segment(tip,bend) && Segment(bend,other),"逐点续线未在另一端精确连接");
        CheckSignal();
        Undo();
        ChooseSelectionCommand(OpenDesktopCheckMenu("Edit"),"Selection Tool");
        Tap(new(4,4));
        await HoldAndChoose(canvas.TestGridLocation(tip.X,tip.Y),"Move endpoint…");
        var movedEnd=new GridPoint(8,7);
        Tap(movedEnd);
        RequireDesktop(Sheet.Wires.Count==originals.Length && Sheet.Wires.Any(w=>w.Id==wire.Id && w.A==joint && w.B==movedEnd) &&
            Sheet.Wires.Any(w=>w.Id==branch.Id && w.A==joint && w.B==branch.B),"显式改接没有移动指定端点或修改了支线");
        Undo();
    }


    private async Task HoldAndChoose((float X,float Y) p, string command)
    {
        long down=SystemClock.UptimeMillis();
        TouchSelection(MotionEventActions.Down,p,down);
        try
        {
            await Task.Delay(ViewConfiguration.LongPressTimeout+35);
            for(int n=0;n<20 && desktopPopup==null;n++) await Task.Delay(25);
        }
        finally { TouchSelection(MotionEventActions.Up,p,down); }
        var menu=desktopPopup?.Menu ?? throw new InvalidOperationException("长按未显示所选对象的菜单");
        ChooseSelectionCommand(menu,command);
    }

    private void TouchSelection(MotionEventActions action,(float X,float Y) p,long down)
    {
        using var e=MotionEvent.Obtain(down,SystemClock.UptimeMillis(),action,p.X,p.Y,0)!;
        e.SetSource(InputSourceType.Touchscreen);
        RequireDesktop(canvas.DispatchTouchEvent(e),"画布未接收选择手势");
    }

    private static void ChooseSelectionCommand(IMenu menu,string command)
    {
        var item=MenuItems(menu).Single(i=>i.TitleFormatted?.ToString()==command);
        RequireDesktop(item.IsEnabled && menu.PerformIdentifierAction(item.ItemId,0),"菜单命令不可用："+command);
    }

    private void ApplySelectionForm(params (string Name,string Value)[] changes)
    {
        var dialog=selectionSettingsDialog ?? throw new InvalidOperationException("设置对话框没有显示");
        RequireDesktop(dialog.IsShowing,"设置窗口已关闭");
        foreach(var (label,value) in changes)
        {
            var input=(EditText)DesktopControl(dialog.Window!.DecorView,label);
            input.Text=value;
        }
        dialog.GetButton((int)DialogButtonType.Positive)!.PerformClick();
        RequireDesktop(!dialog.IsShowing,"属性更改未被接受");
    }
}

public sealed partial class CircuitCanvas
{
    internal (float X,float Y) TestGridLocation(float x,float y) => (view.X(x),view.Y(y));
}
#endif

