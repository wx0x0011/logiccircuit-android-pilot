// SPDX-License-Identifier: Apache-2.0
#if DEBUG
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;

namespace LogicCircuit.AndroidPilot;

// An explicit diagnostics action opens a fresh editor with its own draft directory.
internal static class DesktopWorkspaceChecks
{
    internal sealed class Run
    {
        internal string Token { get; } = Guid.NewGuid().ToString("N");
        internal TaskCompletionSource<string> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private const string Extra = "logiccircuit.desktop-check";
    private static Run? pending;
    internal static Run? Match(Intent? intent) => pending is { } run && intent?.GetStringExtra(Extra) == run.Token ? run : null;

    internal static async Task<string> Start(Activity caller)
    {
        if (pending != null) return "验证正在进行。";
        var run = pending = new Run();
        try
        {
            using var intent = new Intent(caller, typeof(MainActivity));
            intent.PutExtra(Extra, run.Token);
            intent.AddFlags(ActivityFlags.NoAnimation);
            caller.StartActivity(intent);
            return await run.Result.Task.WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (Exception ex) { return "FAIL  " + ex.Message; }
        finally { if (ReferenceEquals(pending, run)) pending = null; }
    }
}

public sealed partial class MainActivity
{
    private Java.IO.File? desktopTestFiles;
    private bool desktopCheckStarted;
    private volatile bool desktopCheckFocused;

    public override Java.IO.File? FilesDir
    {
        get
        {
            if (desktopTestFiles != null) return desktopTestFiles;
            if (DesktopWorkspaceChecks.Match(Intent) is not { } run) return base.FilesDir;
            var dir = new Java.IO.File(CacheDir, "desktop-check-" + run.Token);
            if (!dir.Mkdirs() && !dir.IsDirectory) throw new IOException("无法创建独立验证目录。");
            return desktopTestFiles = dir;
        }
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        desktopCheckFocused = hasFocus;
        if (hasFocus && !desktopCheckStarted && DesktopWorkspaceChecks.Match(Intent) is { } run)
        {
            desktopCheckStarted = true;
            workspace.Post(() => _ = ExerciseDesktopWorkspace(run));
        }
    }

    private async Task ExerciseDesktopWorkspace(DesktopWorkspaceChecks.Run run)
    {
        var report = new List<string>();
        async Task Check(string label, Func<Task> exercise)
        {
            try { await exercise(); report.Add("PASS  " + label); }
            catch (Exception ex) { report.Add("FAIL  " + label + " — " + ex.Message); }
            finally { desktopPopup?.Dismiss(); selectionSettingsDialog?.Dismiss(); desktopOptionsDialog?.Dismiss(); }
        }

        try
        {
            RequireDesktop(desktopTestFiles != null && desktopTestFiles.Parent == CacheDir?.AbsolutePath,
                "验证草稿没有正确隔离");
            await Check("全新空白工作区与初始化状态", () =>
            {
                RequireDesktop(document.Name == "Circuit Project" && Sheet.Name == "Main" && Sheet.Elements.Count == 0, "预期空白 Circuit Project / Main");
                RequireDesktop(sheetCaption.Text == Sheet.Name && status.Text == "Ready." && !DesktopControl("Simulation power").Selected,
                    "活动图纸或状态栏错误");
                return Task.CompletedTask;
            });
            await Check("顶部单行菜单与画布高度", async () =>
            {
                await WaitForRuntimeLayout(workspace);
                CheckCompactWorkspaceGeometry();
                var help=DesktopControl("Help");
                RevealDesktopControl(help);
                using var visible=new Rect();
                RequireDesktop(help.GetGlobalVisibleRect(visible) && visible.Width()>=help.Width-1,"横向滚动不能完整显示 Help 菜单");
                RevealDesktopControl(DesktopControl("File"));
            });
            await Check("五个菜单及可达命令", () =>
            {
                foreach (var (heading, expected) in new (string, string[])[] {
                    ("File", ["New","Open","Save As…","Import…","Examples"]),
                    ("Edit", ["Undo","Redo","Select","Wire Tool"]),
                    ("Circuit", ["Project","Logical Circuit","Switch Power"]),
                    ("Tools", ["Project Report","Oscilloscope","IronPython Console","Zoom to Fit"]),
                    ("Help", ["View Help","About"])
                })
                {
                    var menu = OpenDesktopCheckMenu(heading);
                    foreach (var title in expected) RequireDesktop(MenuItems(menu).Any(i => i.TitleFormatted?.ToString() == title), heading + " / " + title);
                    desktopPopup!.Dismiss();
                }
                return Task.CompletedTask;
            });
            await Check("元件目录预设", () => { VerifyPaletteDescriptors(); return Task.CompletedTask; });
            await Check("项目面板、元件分组及滚动", async () =>
            {
                await ToggleTestSidebar("Project",true);
                await ToggleTestSidebar("Project",false);
                var header = DesktopControl("Input - Output");
                header.PerformClick();
                RequireDesktop(!header.Selected, "分组仍然展开");
                header.PerformClick();
                RequireDesktop(header.Selected && DesktopControl("Sheet Main").IsShown, "图纸或元件分组不可用");
                var scroll = (ScrollView)DesktopControl("Component palette");
                scroll.ScrollTo(0, 0);
                var and = DesktopControl("Place AND");
                RevealDesktopControl(and);
                await Task.Delay(100);
                RequireDesktop(and.GetGlobalVisibleRect(new Rect()) && scroll.ScrollY > 0, "未能滚动至 AND 元件");
                scroll.ScrollTo(0, 0);
            });
            Guid buttonId = Guid.Empty;
            await Check("点击放置并沿用按钮属性", async () =>
            {
                var check = (CheckBox)DesktopControl("Button Toggle");
                RevealDesktopControl(check);
                check.PerformClick();
                var row = DesktopControl("Place Button");
                row.PerformClick();
                RequireDesktop(check.Checked && tool == CanvasTool.Place && status.Text == "Place Button", "放置工具或按钮属性错误");
                var x = canvas.Width * .30f; var y = canvas.Height * .32f;
                var target = canvas.PaletteGridPoint(x,y);
                TapDesktopView(canvas,x,y);
                await Task.Delay(70);
                var element = Sheet.Elements.Single();
                RequireDesktop(element.Kind == "Button" && element.Position == target && bool.TryParse(element.Get("IsToggle"), out var toggle) && toggle,
                    "点击放置的按钮位置或自锁属性错误");
                RequireDesktop(sheetCaption.Text==Sheet.Name+" *","图纸标题未显示未保存标记");
                buttonId = element.Id;
            });
            await Check("原生拖放常量及菜单撤销", async () =>
            {
                RequireDesktop(buttonId != Guid.Empty, "需要先成功放置按钮");
                var row = DesktopControl("Place Constant");
                RevealDesktopControl(row);
                await Task.Delay(160);
                var source = new int[2]; var target = new int[2];
                row.GetLocationOnScreen(source); canvas.GetLocationOnScreen(target);
                float x = canvas.Width * .70f, y = canvas.Height * .58f;
                var point = canvas.PaletteGridPoint(x,y);
                RequireDesktop(HasWindowFocus && row.GetGlobalVisibleRect(new Rect()), "拖动源或目标未就绪");
                await DragDesktopPointer(source[0] + Dp(18), source[1] + row.Height/2f, target[0]+x,target[1]+y);
                await Task.Delay(180);
                RequireDesktop(Sheet.Elements.Count == 2 && Sheet.Elements.Any(e => e.Kind == "Constant" && e.Position == point), "原生拖放没有在目标网格生成常量");
                var menu = OpenDesktopCheckMenu("Edit");
                var item = MenuItems(menu).Single(i => i.TitleFormatted?.ToString() == "Undo");
                RequireDesktop(item.IsEnabled && menu.PerformIdentifierAction(item.ItemId, 0), "撤销命令不可用");
                RequireDesktop(Sheet.Elements.Count == 1 && Sheet.Elements.Single().Id == buttonId, "撤销没有恢复拖动前的状态");
            });
            await Check("缩放滑杆、百分比及双向同步", () =>
            {
                var slider = (SeekBar)DesktopControl("Zoom");
                TapDesktopView(slider, slider.Width * .78f, slider.Height/2f);
                var percent = (int)Math.Round(canvas.ZoomPercent);
                RequireDesktop(percent > 100 && zoomValue.Text == percent + "%" && slider.Progress == percent - 10, "滑杆与画布不同步");
                canvas.SetZoomPercent(82);
                RequireDesktop(slider.Progress == 72 && zoomValue.Text == "82%", "画布缩放未更新状态栏");
                DesktopControl("Reset zoom to 100%").PerformClick();
                RequireDesktop(zoomValue.Text == "100%" && slider.Progress == 90, "重置缩放失效");
                return Task.CompletedTask;
            });
            await Check("窄屏与宽屏项目面板响应", () =>
            {
                CheckDesktopWidths(); return Task.CompletedTask;
            });
            await Check("长按设置、混合选区删除与撤销", CheckSelectionActions);
            await Check("从自由线端续接、保留分支与撤销", CheckWireContinuation);
            await Check("运行中横竖屏、侧栏、实例导航与状态保留", CheckRunNavigation);
        }
        catch (Exception ex) { report.Add("FAIL  " + ex.Message); }
        finally
        {
            Finish();
            var result = string.Join("\n",report);
            global::Android.Util.Log.Info("DesktopWorkspaceChecks",result);
            run.Result.TrySetResult(result);
        }
    }


    private static void RequireDesktop(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private View DesktopControl(string description) => DesktopControl(Window!.DecorView,description);

    private static View DesktopControl(View root,string description)
    {
        static IEnumerable<View> Walk(View child)
        {
            yield return child;
            if (child is not ViewGroup group) yield break;
            for (int i=0; i<group.ChildCount; i++)
                foreach (var item in Walk(group.GetChildAt(i)!)) yield return item;
        }
        return Walk(root).FirstOrDefault(v => v.IsShown && v.ContentDescription == description)
            ?? throw new InvalidOperationException("控件不可用：" + description);
    }

    private IMenu OpenDesktopCheckMenu(string heading)
    {
        RequireDesktop(DesktopControl(heading).PerformClick(), "未能打开 " + heading);
        return desktopPopup?.Menu ?? throw new InvalidOperationException("未显示 " + heading);
    }

    private static IEnumerable<IMenuItem> MenuItems(IMenu menu)
    {
        for (int i=0; i<menu.Size(); i++) yield return menu.GetItem(i)!;
    }

    private static void RevealDesktopControl(View control)
    {
        using var bounds = new Rect(0,0,control.Width,control.Height);
        control.RequestRectangleOnScreen(bounds,true);
    }

    private static void TapDesktopView(View view, float x, float y)
    {
        var down = SystemClock.UptimeMillis();
        foreach (var action in new[]{ MotionEventActions.Down, MotionEventActions.Up })
        {
            using var ev = MotionEvent.Obtain(down,SystemClock.UptimeMillis(),action,x,y,0)!;
            ev.SetSource(InputSourceType.Touchscreen);
            RequireDesktop(view.DispatchTouchEvent(ev), "控件未接收点击");
        }
    }

    private Task DragDesktopPointer(float sx,float sy,float ex,float ey) => Task.Run(() =>
    {
        // The platform creates the DragEvent and its Java local state from the real long press.
        using var instrumentation = new Instrumentation();
        var down = SystemClock.UptimeMillis();
        void Send(MotionEventActions action, float x, float y)
        {
            using var ev = MotionEvent.Obtain(down,SystemClock.UptimeMillis(),action,x,y,0)!;
            ev.SetSource(InputSourceType.Touchscreen);
            RequireDesktop(desktopCheckFocused, "验证窗口已离开前台");
            instrumentation.SendPointerSync(ev);
        }
        Send(MotionEventActions.Down,sx,sy);
        try
        {
            SystemClock.Sleep(ViewConfiguration.LongPressTimeout + 180);
            for (int n=1; n<=12; n++)
            {
                Send(MotionEventActions.Move,sx+(ex-sx)*n/12,sy+(ey-sy)*n/12);
                SystemClock.Sleep(26);
            }
            Send(MotionEventActions.Up,ex,ey);
        }
        catch
        {
            if (desktopCheckFocused)
                try { Send(MotionEventActions.Cancel,ex,ey); } catch (Java.Lang.SecurityException) { }
            throw;
        }
    });

    private void CheckCompactWorkspaceGeometry()
    {
        var body=(ViewGroup)workspace.Parent!;
        var menu=body.GetChildAt(0) as HorizontalScrollView;
        RequireDesktop(menu?.Tag?.ToString()=="desktop-menu-bar","菜单不是工作台的第一行");
        var headings=menu!.GetChildAt(0) as LinearLayout;
        string[] expected={"File","Edit","Circuit","Tools","Help"};
        RequireDesktop(headings?.Orientation==global::Android.Widget.Orientation.Horizontal && Enumerable.Range(0,headings.ChildCount)
            .Select(i=>headings.GetChildAt(i)!.ContentDescription).SequenceEqual(expected),"顶行应只包含五个菜单");
        var footer=(View)power.Parent!;
        int usable=body.Height-body.PaddingTop-body.PaddingBottom;
        int oldWorkspace=usable-Dp(48)-Dp(42)-footer.Height;
        RequireDesktop(menu.Top==body.PaddingTop && menu.Height==Dp(42) && workspace.Top==menu.Bottom &&
            workspace.Bottom==footer.Top && footer.Bottom==body.Height-body.PaddingBottom &&
            workspace.Height-oldWorkspace==Dp(48),"菜单与工作区之间保留了空白，或未回收 48dp 标题高度");
        using var visible=new Rect();
        var panel=(FrameLayout)canvas.Parent!;
        var drawing=(FrameLayout)panel.Parent!;
        var frame=(FrameLayout.LayoutParams)panel.LayoutParameters!;
        int drawingHeight=workspace.Height-workspace.PaddingTop-workspace.PaddingBottom;
        int panelHeight=drawingHeight-drawing.PaddingTop-drawing.PaddingBottom-frame.TopMargin-frame.BottomMargin;
        int canvasHeight=panelHeight-panel.PaddingTop-panel.PaddingBottom;
        RequireDesktop(canvasHeight>0 && drawing.Height==drawingHeight && panel.Height==panelHeight &&
            canvas.Height==canvasHeight && canvas.GetGlobalVisibleRect(visible) &&
            visible.Height()>=canvas.Height-1,"画布未获得工作区可用的实际高度");
    }

    private async Task ToggleTestSidebar(string title,bool hide)
    {
        await WaitForRuntimeLayout(workspace);
        var caption=(TextView)DesktopControl(title);
        string expected=hide?title:title+" ›";
        using var visible=new Rect();
        using var sheetBounds=new Rect();
        RequireDesktop(caption.Text==expected && caption.GetGlobalVisibleRect(visible) && !visible.IsEmpty &&
            sheetCaption.GetGlobalVisibleRect(sheetBounds) && !sheetBounds.IsEmpty && !Rect.Intersects(visible,sheetBounds),
            "侧栏标题或图纸标题被遮挡："+expected);
        var labelLocation=new int[2]; var workspaceLocation=new int[2];
        caption.GetLocationInWindow(labelLocation); workspace.GetLocationInWindow(workspaceLocation);
        int width=canvas.Width, height=canvas.Height;
        TapDesktopView(workspace,labelLocation[0]-workspaceLocation[0]+visible.Width()/2f,
            labelLocation[1]-workspaceLocation[1]+visible.Height()/2f);
        await WaitForRuntimeLayout(workspace);
        RequireDesktop(projectPanel.Visibility==(hide?ViewStates.Gone:ViewStates.Visible) &&
            (hide?canvas.Width>width:canvas.Width<width) && canvas.Height==height,
            "点击侧栏标题后画布尺寸或侧栏状态错误");
        var counterpart=(TextView)DesktopControl(title);
        RequireDesktop(counterpart.Text==(hide?title+" ›":title),"切换后侧栏入口丢失");
        CheckCompactWorkspaceGeometry();
    }


    private void CheckDesktopWidths()
    {
        // Exercise actual layout listeners at two window widths without changing system orientation.
        int left = workspace.Left, top = workspace.Top, width = workspace.Width, height = workspace.Height;
        int LayoutAt(int px)
        {
            var w = View.MeasureSpec.MakeMeasureSpec(px, MeasureSpecMode.Exactly);
            var h = View.MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly);
            workspace.Measure(w,h);
            workspace.Layout(left,top,left+px,top+height);
            // The width listener updates the child's LayoutParams and requests a second layout.
            workspace.Measure(w,h);
            workspace.Layout(left,top,left+px,top+height);
            RequireDesktop(canvas.Width > 0, "画布在调整宽度后不可见");
            return projectPanel.Width;
        }
        try
        {
            int narrow = LayoutAt(Dp(360)), wide = LayoutAt(Dp(900));
            RequireDesktop(narrow > 0 && wide > narrow && narrow/(float)Dp(360) > wide/(float)Dp(900),
                "工作台未按屏宽调整项目面板比例");
        }
        finally { LayoutAt(width); workspace.RequestLayout(); }
    }
}
#endif
