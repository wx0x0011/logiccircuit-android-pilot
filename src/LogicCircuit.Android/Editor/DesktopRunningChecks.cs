// SPDX-License-Identifier: Apache-2.0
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
        DesktopControl("Sheet "+child.Name).PerformClick();
        RequireDesktop(Sheet.Id==child.Id && sheetCaption.Text==child.Name &&
            sheetCaption.StateDescription?.Contains(doc.Name)==true,"编辑侧栏切换图纸后标题或项目名错误");
        DesktopControl("Sheet "+sheet.Name).PerformClick();
        RequireDesktop(Sheet.Id==sheet.Id && sheetCaption.Text==sheet.Name,"编辑侧栏没有返回原图纸");
        var sim = PowerOnForChecks();
        var first = sim.RootInstance.Children[0];
        var second = sim.RootInstance.Children[1];
        try
        {
            await WaitForRuntimeLayout(runTree);
            var settings=runSidebar.GetChildAt(1)!;
            RequireDesktop(settings.Height>0 && settings.Top-runTree.Bottom is >=0 and <=2,
                "频率设置没有紧接运行树，或被挤出面板");
            RequireDesktop(DesktopControl("Frequency") is SeekBar && DesktopControl("Actual frequency") is TextView,
                "运行时钟控制或实际频率不可见");
            RequireDesktop(DesktopControl("Maximum speed") is CheckBox, "最高速度开关不可见");
            await ShowTestInstance(first);
            TapPanelButton(button);
            RequireDesktop(sim.ReadSymbol(button.Id)=="1","第一个实例的按钮未置位");
            await ShowTestInstance(second);
            RequireDesktop(sim.ReadSymbol(button.Id)=="0","重复实例共享了按钮状态");
            await SelectTestOrientation("Landscape",ScreenOrientation.SensorLandscape,AndroidOrientation.Landscape);
            RequireDesktop(ReferenceEquals(sim,simulation) && ReferenceEquals(second,sim.CurrentInstance),"旋转重置了运行实例");
            await ToggleTestSidebar("Running Circuit",true);
            RequireDesktop(projectPanel.Visibility==ViewStates.Gone && !displayPreferences.GetBoolean("sidebar-visible",true),
                "运行中的侧栏未隐藏或未记录选择");
            await SelectTestOrientation("Portrait",ScreenOrientation.SensorPortrait,AndroidOrientation.Portrait);
            RequireDesktop(projectPanel.Visibility==ViewStates.Gone && ReferenceEquals(second,sim.CurrentInstance),"旋转丢失隐藏状态或当前实例");
            await ToggleTestSidebar("Running Circuit",false);
            RequireDesktop(projectPanel.Visibility==ViewStates.Visible && displayPreferences.GetBoolean("sidebar-visible",false),
                "侧栏未恢复");
            await ShowTestInstance(first);
            RequireDesktop(sim.ReadSymbol(button.Id)=="1","返回初始实例后丢失自锁按钮值");
        }
        finally
        {
            DesktopControl("Simulation power").PerformClick();
            await SelectTestOrientation("Follow system",ScreenOrientation.Unspecified,null);
        }
        RequireDesktop(simulation==null && ReferenceEquals(Sheet,sheet),"关机后未返回编辑图纸");
    }

    private CircuitSimulation PowerOnForChecks()
    {
        DesktopControl("Simulation power").PerformClick();
        return simulation ?? throw new InvalidOperationException("工作台电源未启动仿真");
    }

    private static async Task WaitForRuntimeLayout(View view)
    {
        for (int frame=0; frame<32; frame++)
        {
            await Task.Delay(32);
            if (view.IsShown && !view.IsLayoutRequested && view.Width>0 && view.Height>0) return;
        }
        throw new InvalidOperationException("运行面板尚未布局");
    }

    private async Task ShowTestInstance(Instance target)
    {
        var list=(ListView)DesktopControl("Running circuit instances");
        await WaitForRuntimeLayout(list);
        string description = target.Symbol is { } symbol
            ? $"Running instance {target.Sheet.Name} ({symbol.Position.X}, {symbol.Position.Y})"
            : "Running instance "+target.Sheet.Name;
        View? FindVisible() => Enumerable.Range(0,list.ChildCount).Select(list.GetChildAt)
            .FirstOrDefault(row=>row?.ContentDescription==description);
        var row=FindVisible();
        for(int position=0; row==null && position<list.Count; position++)
        {
            list.SetSelection(position);
            await WaitForRuntimeLayout(list);
            row=FindVisible();
        }
        RequireDesktop(row!=null,"运行树未显示 "+description);
        row!.PerformClick();
        await WaitForRuntimeLayout(canvas);
        RequireDesktop(ReferenceEquals(simulation?.CurrentInstance,target) && sheetCaption.Text!.Contains(target.Sheet.Name),
            "未进入运行实例 "+description);
    }

    private async Task SelectTestOrientation(string name, ScreenOrientation mode, AndroidOrientation? expected)
    {
        var previous=RequestedOrientation;
        var saved=displayPreferences.GetString("orientation","System");
        async Task SelectOption(bool apply)
        {
            ChooseSelectionCommand(OpenDesktopCheckMenu("Tools"),"Options");
            var dialog=desktopOptionsDialog ?? throw new InvalidOperationException("Tools → Options 对话框未打开");
            await WaitForRuntimeLayout(dialog.Window!.DecorView);
            var spinner=(Spinner)DesktopControl(dialog.Window.DecorView,"Screen orientation");
            var choices=Enumerable.Range(0,spinner.Count).Select(i=>spinner.GetItemAtPosition(i)?.ToString()).ToArray();
            RequireDesktop(choices.SequenceEqual(new[]{"Follow system","Portrait","Landscape"}),"方向选项不完整");
            spinner.SetSelection(Array.IndexOf(choices,name));
            RequireDesktop(RequestedOrientation==previous && displayPreferences.GetString("orientation","System")==saved,
                "应用前方向设置已生效");
            dialog.GetButton((int)(apply?DialogButtonType.Positive:DialogButtonType.Negative))!.PerformClick();
            for(int frame=0;frame<20 && dialog.IsShowing;frame++) await Task.Delay(25);
            RequireDesktop(!dialog.IsShowing,"Options 未关闭");
        }
        if (name=="Landscape")
        {
            await SelectOption(false);
            RequireDesktop(RequestedOrientation==previous && displayPreferences.GetString("orientation","System")==saved,
                "取消后方向发生改变");
        }
        await SelectOption(true);
        RequireDesktop(RequestedOrientation==mode && displayPreferences.GetString("orientation","System")==
            (expected==null?"System":name),"Options 未保存或应用 "+name);

        if (expected==null || Resources!.Configuration!.SmallestScreenWidthDp>=600) return;
        for(int n=0;n<40 && (Resources.Configuration.Orientation!=expected ||
            (expected==AndroidOrientation.Landscape)!=(Window!.DecorView.Width>Window.DecorView.Height));n++)
            await Task.Delay(100);
        RequireDesktop(Resources.Configuration.Orientation==expected && (expected==AndroidOrientation.Landscape)==
            (Window!.DecorView.Width>Window.DecorView.Height),"窗口实际未旋转 "+name);
        await Task.Delay(140);
    }

    private void TapPanelButton(CircuitElement symbol)
    {
        var point=canvas.TestSymbolCenter(symbol);
        RequireDesktop(point.X>=0 && point.X<canvas.Width && point.Y>=0 && point.Y<canvas.Height,"运行按钮不在可见画布："+symbol.Label);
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

