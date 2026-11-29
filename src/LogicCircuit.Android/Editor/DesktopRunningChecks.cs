// SPDX-License-Identifier: GPL-3.0-only
#if DEBUG
using Android.Content;
using Android.Content.PM;
using Android.Widget;
using Android.Views;
using LogicCircuit.Editor;
using AndroidOrientation = Android.Content.Res.Orientation;
using Instance = LogicCircuit.Editor.CircuitSimulation.Instance;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private async Task CheckRunNavigation()
    {
        var doc = CircuitDocument.New("Scope test");
        var sheet = doc.ActiveSheet;
        var child = doc.AddSheet("Panel");
        var button = child.Add("Button",new(3,3),"Toggle");
        child.SetProperty(button.Id,"IsToggle","True");
        sheet.AddSubcircuit(child.Id,new(2,2));
        sheet.AddSubcircuit(child.Id,new(11,2));
        doc.ActiveSheet=sheet;
        Replace(doc,null);
        await WaitForRuntimeLayout(projectPanel);
        LocalizedControl(string.Format(UiLanguage.Text("Sheet {0}"),child.Name)).PerformClick();
        RequireDesktop(Sheet.Id==child.Id && sheetCaption.Text==child.Name &&
            sheetCaption.StateDescription?.Contains(doc.Name)==true,"Switching circuits in the editing sidebar showed the wrong circuit or project name.");
        LocalizedControl(string.Format(UiLanguage.Text("Sheet {0}"),sheet.Name)).PerformClick();
        RequireDesktop(Sheet.Id==sheet.Id && sheetCaption.Text==sheet.Name,"The editing sidebar did not return to the original circuit.");
        await CheckCircuitMenuState();
        CheckPowerShortcut();
        var sim = PowerOnForChecks();
        var first = sim.RootInstance.Children[0];
        var second = sim.RootInstance.Children[1];
        try
        {
            await CheckCircuitMenuState();
            await WaitForRuntimeLayout(runTree);
            var settings=runSidebar.GetChildAt(1)!;
            RequireDesktop(settings.Height>0 && settings.Top-runTree.Bottom is >=0 and <=2,
                "The frequency controls are misplaced below the running circuit tree or extend beyond the panel.");
            RequireDesktop(DesktopControl("Frequency") is SeekBar && DesktopControl("Actual frequency") is TextView,
                "The clock controls or actual frequency are not visible.");
            RequireDesktop(DesktopControl("Maximum speed") is CheckBox, "The Maximum speed control is missing.");
            await ShowTestInstance(first);
            TapPanelButton(button);
            RequireDesktop(sim.ReadSymbol(button.Id)=="1","The button in the first instance did not turn on.");
            await CheckLanguageChoices();
            RequireDesktop(sim.ReadSymbol(button.Id)=="1","Opening and canceling Options reset the running button.");
            await ShowTestInstance(second);
            RequireDesktop(sim.ReadSymbol(button.Id)=="0","Two instances shared the same button state.");
            await SelectTestOrientation("Landscape",ScreenOrientation.SensorLandscape,AndroidOrientation.Landscape);
            await CheckCircuitMenuState();
            RequireDesktop(ReferenceEquals(sim,simulation) && ReferenceEquals(second,sim.CurrentInstance),"Rotating the screen reset the running instance.");
            await ToggleTestSidebar("Running Circuit",true);
            RequireDesktop(projectPanel.Visibility==ViewStates.Gone && !displayPreferences.GetBoolean("sidebar-visible",true),
                "The running sidebar remained visible or its setting was not saved.");
            await SelectTestOrientation("Portrait",ScreenOrientation.SensorPortrait,AndroidOrientation.Portrait);
            await CheckCircuitMenuState();
            RequireDesktop(projectPanel.Visibility==ViewStates.Gone && ReferenceEquals(second,sim.CurrentInstance),"Rotating the screen lost the hidden sidebar setting or the current instance.");
            await ToggleTestSidebar("Running Circuit",false);
            RequireDesktop(projectPanel.Visibility==ViewStates.Visible && displayPreferences.GetBoolean("sidebar-visible",false),
                "The sidebar did not return.");
            await ShowTestInstance(first);
            RequireDesktop(sim.ReadSymbol(button.Id)=="1","Returning to the first instance lost the toggle button state.");
        }
        finally
        {
            DesktopControl("Simulation power").PerformClick();
            await SelectTestOrientation("Follow system",ScreenOrientation.Unspecified,null);
        }
        RequireDesktop(simulation==null && ReferenceEquals(Sheet,sheet),"Switching the power off did not return to the circuit being edited.");
    }

    private CircuitSimulation PowerOnForChecks()
    {
        DesktopControl("Simulation power").PerformClick();
        return simulation ?? throw new InvalidOperationException("Switching the power on did not start the simulation.");
    }

    private static async Task WaitForRuntimeLayout(View view)
    {
        for (int frame=0; frame<32; frame++)
        {
            await Task.Delay(32);
            if (view.IsShown && !view.IsLayoutRequested && view.Width>0 && view.Height>0) return;
        }
        throw new InvalidOperationException("The running circuit panel did not finish laying out.");
    }

    private async Task ShowTestInstance(Instance target)
    {
        var list=(ListView)DesktopControl("Running circuit instances");
        await WaitForRuntimeLayout(list);
        string suffix=target.Symbol is { } symbol ? $" ({symbol.Position.X}, {symbol.Position.Y})" : "";
        string description=string.Format(UiLanguage.Text("Running instance {0}"),target.Sheet.Name+suffix);
        View? FindVisible() => Enumerable.Range(0,list.ChildCount).Select(list.GetChildAt)
            .FirstOrDefault(row=>row?.ContentDescription==description);
        var row=FindVisible();
        for(int position=0; row==null && position<list.Count; position++)
        {
            list.SetSelection(position);
            await WaitForRuntimeLayout(list);
            row=FindVisible();
        }
        RequireDesktop(row!=null,"The running circuit tree did not show "+description);
        row!.PerformClick();
        await WaitForRuntimeLayout(canvas);
        RequireDesktop(ReferenceEquals(simulation?.CurrentInstance,target) && sheetCaption.Text!.Contains(target.Sheet.Name),
            "Could not open the running instance "+description);
    }

    private async Task SelectTestOrientation(string name, ScreenOrientation mode, AndroidOrientation? expected)
    {
        var previous=RequestedOrientation;
        var saved=displayPreferences.GetString("orientation","System");
        async Task SelectOption(bool apply)
        {
            await ChooseDesktopCommand("Tools","Options");
            var dialog=desktopOptionsDialog ?? throw new InvalidOperationException("The Options dialog did not open.");
            await WaitForRuntimeLayout(dialog.Window!.DecorView);
            var spinner=(Spinner)DesktopControl(dialog.Window.DecorView,"Screen orientation");
            var choices=Enumerable.Range(0,spinner.Count).Select(i=>spinner.GetItemAtPosition(i)?.ToString()).ToArray();
            RequireDesktop(choices.SequenceEqual(new[]{"Follow system","Portrait","Landscape"}.Select(UiLanguage.Text)),"The screen orientation choices are incomplete.");
            spinner.SetSelection(Array.IndexOf(choices,UiLanguage.Text(name)));
            RequireDesktop(RequestedOrientation==previous && displayPreferences.GetString("orientation","System")==saved,
                "Screen orientation changed before Apply was pressed.");
            dialog.GetButton((int)(apply?DialogButtonType.Positive:DialogButtonType.Negative))!.PerformClick();
            for(int frame=0;frame<20 && dialog.IsShowing;frame++) await Task.Delay(25);
            RequireDesktop(!dialog.IsShowing,"The Options dialog remained open.");
        }
        if (name=="Landscape")
        {
            await SelectOption(false);
            RequireDesktop(RequestedOrientation==previous && displayPreferences.GetString("orientation","System")==saved,
                "Cancel changed the screen orientation.");
        }
        await SelectOption(true);
        RequireDesktop(RequestedOrientation==mode && displayPreferences.GetString("orientation","System")==
            (expected==null?"System":name),"Options did not save or apply "+name);

        if (expected==null || Resources!.Configuration!.SmallestScreenWidthDp>=600) return;
        for(int n=0;n<40 && (Resources.Configuration.Orientation!=expected ||
            (expected==AndroidOrientation.Landscape)!=(Window!.DecorView.Width>Window.DecorView.Height));n++)
            await Task.Delay(100);
        RequireDesktop(Resources.Configuration.Orientation==expected && (expected==AndroidOrientation.Landscape)==
            (Window!.DecorView.Width>Window.DecorView.Height),"The window did not rotate to "+name);
        await Task.Delay(140);
    }

    private void TapPanelButton(CircuitElement symbol)
    {
        var point=canvas.TestSymbolCenter(symbol);
        RequireDesktop(point.X>=0 && point.X<canvas.Width && point.Y>=0 && point.Y<canvas.Height,"The running button is outside the visible canvas: "+symbol.Label);
        TapDesktopView(canvas,point.X,point.Y);
    }
}

public sealed partial class CircuitCanvas
{
    internal (float X,float Y) TestSymbolCenter(CircuitElement element)
    {
        var b=CircuitGeometry.Bounds(element);
        return (view.X(b.X+b.Width/2f),view.Y(b.Y+b.Height/2f));
    }
}
#endif

