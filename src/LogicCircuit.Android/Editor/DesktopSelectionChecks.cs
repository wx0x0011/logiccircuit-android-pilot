// SPDX-License-Identifier: GPL-3.0-only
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
        RequireDesktop(canvas.SelectedId==source.Id,"Tapping the constant did not select it.");

        long down=SystemClock.UptimeMillis();
        TouchSelection(MotionEventActions.Down,at,down);
        TouchSelection(MotionEventActions.Move,(at.X+Dp(24),at.Y),down);
        TouchSelection(MotionEventActions.Cancel,at,down);
        await Task.Delay(ViewConfiguration.LongPressTimeout+60);
        RequireDesktop(desktopPopup==null && undo.Count==0 && source.Position==new GridPoint(2,2),"Canceling the long press or drag changed the circuit.");

        await HoldAndChoose(at,"Settings…");
        ApplySelectionForm(("Value","9"));
        RequireDesktop(Sheet.Elements.Single(e=>e.Id==source.Id).Get("Value")=="9","The component settings were not applied.");
        var mid=canvas.TestGridLocation(8,6);
        TapDesktopView(canvas,mid.X,mid.Y);
        RequireDesktop(canvas.SelectedId==wire.Id,"Tapping the wire did not select it.");
        await HoldAndChoose(mid,"Settings…");
        ApplySelectionForm(("End X","12"));
        var changed=Sheet.Wires.Single();
        RequireDesktop(changed.Id==wire.Id && changed.A==new GridPoint(5,6) && changed.B==new GridPoint(12,6),"The wire endpoint settings did not move the expected endpoint.");

        // Enclose the configured constant and wire while leaving a third symbol outside.
        var start=canvas.TestGridLocation(1,1); var end=canvas.TestGridLocation(13,8);
        TapDesktopView(canvas,start.X,start.Y);
        await Task.Delay(70);
        down=SystemClock.UptimeMillis();
        TouchSelection(MotionEventActions.Down,start,down);
        TouchSelection(MotionEventActions.Move,end,down);
        TouchSelection(MotionEventActions.Up,end,down);
        var expected=new HashSet<Guid>{source.Id,wire.Id};
        RequireDesktop(canvas.SelectedIds.ToHashSet().SetEquals(expected),"Double-tapping and dragging did not select both the component and the wire.");
        await HoldAndChoose(mid,"Settings…");
        ApplySelectionForm(("Horizontal offset (ΔX)","1"),("Vertical offset (ΔY)","2"));
        var moved=Sheet.Elements.Single(e=>e.Id==source.Id);
        RequireDesktop(moved.Position==new GridPoint(3,4) && Sheet.Wires.Single().A==new GridPoint(6,8) &&
            Sheet.Wires.Single().B==new GridPoint(13,8) && canvas.SelectedIds.ToHashSet().SetEquals(expected),"Moving the mixed selection changed its membership or did not move every selected item.");
        string before=doc.ToXml();
        int depth=undo.Count;
        await HoldAndChoose(canvas.TestSymbolCenter(moved),"Delete");
        RequireDesktop(undo.Count==depth+1 && Sheet.Wires.Count==0 && Sheet.Elements.Single().Id==keep.Id,
            "Delete did not remove exactly the selection in a single undo step.");
        await ChooseDesktopCommand("Edit","Undo");
        RequireDesktop(undo.Count==depth && document.ToXml()==before && canvas.SelectedIds.ToHashSet().SetEquals(expected),
            "Undo did not restore the selection, both objects, and their settings.");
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
            try { RequireDesktop(sim.IsValid && sim.ReadSymbol(probe.Id)=="1","Extending the wire did not carry the high signal from the constant to the probe."); }
            finally { sim.Stop(); }
        }
        void CheckOriginals()
        {
            foreach(var source in originals)
                RequireDesktop(Sheet.Wires.Any(w=>w.Id==source.Id && w.A==source.A && w.B==source.B),
                    "Extending the wire changed an existing segment or branch.");
        }
        async Task Undo()
        {
            RequireDesktop(undo.Count==1,"Extending the wire did not create exactly one undo step.");
            await ChooseDesktopCommand("Edit","Undo");
            RequireDesktop(document.ToXml()==before && undo.Count==0,"Undo did not restore the original connections and wire IDs.");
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
            RequireDesktop(canvas.SelectedId==(select?wire.Id:null),"The initial wire selection is incorrect.");
            var end=select?new GridPoint(10,7):other;
            Drag(tip,end);
            CheckOriginals();
            RequireDesktop(Sheet.Wires.Count==originals.Length+1 && Segment(tip,end),"Dragging the free endpoint did not create a wire at the expected grid points.");
            if (end==other) CheckSignal();
            await Undo();
            RequireDesktop(canvas.SelectedId==(select?wire.Id:null),"Undo did not restore the original selection.");
        }
        await ChooseAndroidTool("Touch editing","Wire Tool");
        var bend=new GridPoint(9,6);
        Tap(tip); Tap(bend);
        RequireDesktop(Sheet.Wires.Count==originals.Length && undo.Count==0,"The wire route preview changed the project.");
        Tap(other);
        CheckOriginals();
        RequireDesktop(Sheet.Wires.Count==originals.Length+2 && Segment(tip,bend) && Segment(bend,other),"Tapping out the route did not connect the bend to the intended endpoint.");
        CheckSignal();
        await Undo();
        await ChooseAndroidTool("Touch editing","Selection Tool");
        Tap(new(4,4));
        await HoldAndChoose(canvas.TestGridLocation(tip.X,tip.Y),"Move endpoint…");
        var movedEnd=new GridPoint(8,7);
        Tap(movedEnd);
        RequireDesktop(Sheet.Wires.Count==originals.Length && Sheet.Wires.Any(w=>w.Id==wire.Id && w.A==joint && w.B==movedEnd) &&
            Sheet.Wires.Any(w=>w.Id==branch.Id && w.A==joint && w.B==branch.B),"Move endpoint did not move the chosen endpoint or changed the branch.");
        await Undo();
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
        var menu=desktopPopup?.Menu ?? throw new InvalidOperationException("Long-pressing the selection did not open its context menu.");
        ChooseSelectionCommand(menu,command);
    }

    private void TouchSelection(MotionEventActions action,(float X,float Y) p,long down)
    {
        using var e=MotionEvent.Obtain(down,SystemClock.UptimeMillis(),action,p.X,p.Y,0)!;
        e.SetSource(InputSourceType.Touchscreen);
        RequireDesktop(canvas.DispatchTouchEvent(e),"The canvas did not receive the selection gesture.");
    }

    private static void ChooseSelectionCommand(IMenu menu,string command)
    {
        var item=MenuItems(menu).Single(i=>i.TitleFormatted?.ToString()==
            (command=="Delete"?UiLanguage.Key("CommandEditDelete",command):UiLanguage.Text(command)));
        RequireDesktop(item.IsEnabled && menu.PerformIdentifierAction(item.ItemId,0),"The menu command is unavailable: "+command);
    }

    private void ApplySelectionForm(params (string Name,string Value)[] changes)
    {
        var dialog=selectionSettingsDialog ?? throw new InvalidOperationException("The settings dialog did not appear.");
        RequireDesktop(dialog.IsShowing,"The settings dialog closed before the properties could be edited.");
        foreach(var (label,value) in changes)
        {
            var input=(EditText)DesktopControl(dialog.Window!.DecorView,label);
            input.Text=value;
        }
        dialog.GetButton((int)DialogButtonType.Positive)!.PerformClick();
        RequireDesktop(!dialog.IsShowing,"The dialog did not accept the property changes.");
    }
}

public sealed partial class CircuitCanvas
{
    internal (float X,float Y) TestGridLocation(float x,float y) => (view.X(x),view.Y(y));
}
#endif

