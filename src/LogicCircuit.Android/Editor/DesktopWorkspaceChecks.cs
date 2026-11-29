// SPDX-License-Identifier: GPL-3.0-only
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
        if (pending != null) return "Workspace checks are already running.";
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
            if (!dir.Mkdirs() && !dir.IsDirectory) throw new IOException("Could not create the private directory for workspace checks.");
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
            finally { CloseDesktopMenu(); desktopPopup?.Dismiss(); selectionSettingsDialog?.Dismiss(); desktopOptionsDialog?.Dismiss(); }
        }

        try
        {
            RequireDesktop(desktopTestFiles != null && desktopTestFiles.Parent == CacheDir?.AbsolutePath,
                "The test draft is outside its private directory.");
            await Check("Initial state of a new workspace", () =>
            {
                RequireDesktop(document.Name == "Circuit Project" && Sheet.Name == "Main" && Sheet.Elements.Count == 0, "Expected an empty Main circuit in Circuit Project.");
                RequireDesktop(sheetCaption.Text == Sheet.Name && status.Text == UiLanguage.Text("Ready.") && !DesktopControl("Simulation power").Selected,
                    "The active circuit or initial status is incorrect.");
                return Task.CompletedTask;
            });
            await Check("Single-row menu bar and usable canvas height", async () =>
            {
                await WaitForRuntimeLayout(workspace);
                CheckCompactWorkspaceGeometry();
                var help=DesktopControl("Help");
                RevealDesktopControl(help);
                using var visible=new Rect();
                RequireDesktop(help.GetGlobalVisibleRect(visible) && visible.Width()>=help.Width-1,"Scrolling horizontally did not bring the full Help menu into view.");
                RevealDesktopControl(DesktopControl("File"));
            });
            await Check("Five desktop menus, Circuit icons, and keyboard shortcuts", CheckDesktopMenuViews);
            await Check("Language choices, persisted selection, and cancellation", CheckLanguageChoices);
            await Check("Component palette presets", () => { VerifyPaletteDescriptors(); return Task.CompletedTask; });
            await Check("Project panel, component groups, and scrolling", async () =>
            {
                await ToggleTestSidebar("Project",true);
                await ToggleTestSidebar("Project",false);
                var header = DesktopControl("Input - Output");
                header.PerformClick();
                RequireDesktop(!header.Selected, "The component group remained expanded.");
                header.PerformClick();
                RequireDesktop(header.Selected && LocalizedControl(string.Format(UiLanguage.Text("Sheet {0}"),Sheet.Name)).IsShown, "The circuit or component group is unavailable.");
                var scroll = (ScrollView)DesktopControl("Component palette");
                scroll.ScrollTo(0, 0);
                var and = LocalizedControl(PlacementLabel("AND"));
                RevealDesktopControl(and);
                await Task.Delay(100);
                RequireDesktop(and.GetGlobalVisibleRect(new Rect()) && scroll.ScrollY > 0, "The component palette did not scroll to the AND gate.");
                scroll.ScrollTo(0, 0);
            });
            Guid buttonId = Guid.Empty;
            await Check("Tap to place a button with its selected properties", async () =>
            {
                var check = (CheckBox)LocalizedControl(UiLanguage.Text("Button")+" "+UiLanguage.Text("Toggle"));
                RevealDesktopControl(check);
                check.PerformClick();
                var row = LocalizedControl(PlacementLabel("Button"));
                row.PerformClick();
                RequireDesktop(check.Checked && tool == CanvasTool.Place && status.Text == PlacementLabel("Button"), "The placement tool or button properties are incorrect.");
                await CheckMenuDismissOnCanvas();
                var x = canvas.Width * .30f; var y = canvas.Height * .32f;
                var target = canvas.PaletteGridPoint(x,y);
                TapDesktopView(canvas,x,y);
                await Task.Delay(70);
                var element = Sheet.Elements.Single();
                RequireDesktop(element.Kind == "Button" && element.Position == target && bool.TryParse(element.Get("IsToggle"), out var toggle) && toggle,
                    "The button was placed at the wrong point or lost its toggle setting.");
                RequireDesktop(sheetCaption.Text==Sheet.Name+" *","The circuit heading did not mark the project as modified.");
                buttonId = element.Id;
            });
            await Check("Drag a constant from the palette and undo from the Edit menu", async () =>
            {
                RequireDesktop(buttonId != Guid.Empty, "The previous check must place a button first.");
                var row = LocalizedControl(PlacementLabel("Constant"));
                RevealDesktopControl(row);
                await Task.Delay(160);
                var source = new int[2]; var target = new int[2];
                row.GetLocationOnScreen(source); canvas.GetLocationOnScreen(target);
                float x = canvas.Width * .70f, y = canvas.Height * .58f;
                var point = canvas.PaletteGridPoint(x,y);
                RequireDesktop(HasWindowFocus && row.GetGlobalVisibleRect(new Rect()), "The drag source or destination is not ready.");
                await DragDesktopPointer(source[0] + Dp(18), source[1] + row.Height/2f, target[0]+x,target[1]+y);
                await Task.Delay(180);
                RequireDesktop(Sheet.Elements.Count == 2 && Sheet.Elements.Any(e => e.Kind == "Constant" && e.Position == point), "Dragging the constant did not place it at the target grid point.");
                await ChooseDesktopCommand("Edit","Undo");
                RequireDesktop(Sheet.Elements.Count == 1 && Sheet.Elements.Single().Id == buttonId, "Undo did not restore the state before the drag.");
            });
            await Check("Zoom slider and percentage stay in sync with the canvas", () =>
            {
                var slider = (SeekBar)DesktopControl("Zoom");
                TapDesktopView(slider, slider.Width * .78f, slider.Height/2f);
                var percent = (int)Math.Round(canvas.ZoomPercent);
                RequireDesktop(percent > 100 && zoomValue.Text == percent + "%" && slider.Progress == percent - 10, "The zoom slider and canvas are out of sync.");
                canvas.SetZoomPercent(82);
                RequireDesktop(slider.Progress == 72 && zoomValue.Text == "82%", "Changing the canvas zoom did not update the status bar.");
                DesktopControl("Reset zoom to 100%").PerformClick();
                RequireDesktop(zoomValue.Text == "100%" && slider.Progress == 90, "Resetting the zoom did not restore 100%.");
                return Task.CompletedTask;
            });
            await Check("Project panel sizing in narrow and wide windows", () =>
            {
                CheckDesktopWidths(); return Task.CompletedTask;
            });
            await Check("Long-press settings, deleting a mixed selection, and undo", CheckSelectionActions);
            await Check("Extending a free wire endpoint, preserving branches, and undo", CheckWireContinuation);
            await Check("Screen rotation, sidebar toggling, and instance state during simulation", CheckRunNavigation);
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

    private async Task CheckLanguageChoices()
    {
        var service=(LocaleManager)GetSystemService(Context.LocaleService)!;
        var tags=UiLanguage.Tags;
        int persisted=UiLanguage.SelectionIndex(this);
        string explicitTags=service.ApplicationLocales.ToLanguageTags();
        string deviceTags=service.SystemLocales.ToLanguageTags();
        string documentBefore=document.ToXml();
        var originalDocument=document;
        var originalSimulation=simulation;
        var originalInstance=simulation?.CurrentInstance;
        if(originalSimulation==null) CheckChooserCatalog();
        var expectedRows=UiLanguage.Names.Append(UiLanguage.Text("Follow system")).ToArray();
        RequireDesktop(tags.Length==23 && tags.Distinct().Count()==23 &&
            tags[UiLanguage.Index(this)]==UiLanguage.Match(explicitTags.Length==0?deviceTags:explicitTags) &&
            persisted==(service.ApplicationLocales.IsEmpty?tags.Length:UiLanguage.Index(this)),
            "The saved language or system fallback does not match Android's locale service.");
        foreach(var (requested,expected) in new[]{("zh-SG","zh-Hans"),("zh-Hant-TW,ja-JP","ja"),
            ("pt","pt-BR"),("pt-AO","pt-PT"),("iw-IL","he"),("xx-YY","en")})
            RequireDesktop(UiLanguage.Match(requested)==expected,"Incorrect language fallback for "+requested);
        RequireDesktop(new DesktopMenuEntry("Open","CommandOpenRecent").DisplayLabel=="Open" &&
            new DesktopMenuEntry("项目 / Projet","CommandOpenRecent").DisplayLabel=="项目 / Projet",
            "The recent file menu translated a user-supplied name.");

        // Exercise the real Settings dialog without modifying the user's per-app or system locale.
        for(int pass=0;pass<3;pass++)
        {
            await ChooseDesktopCommand("Tools","Options");
            var dialog=desktopOptionsDialog ?? throw new InvalidOperationException("The language settings dialog did not open.");
            await WaitForRuntimeLayout(dialog.Window!.DecorView);
            var spinner=WalkDesktopViews(dialog.Window.DecorView).OfType<Spinner>()
                .Single(v=>v.Tag?.ToString()=="desktop-language");
            await WaitForRuntimeLayout(spinner);
            RequireDesktop(spinner.Count==24 && spinner.SelectedItemPosition==persisted &&
                (spinner.SelectedView as TextView)?.Text==expectedRows[persisted],"The picker did not restore its language label.");
            View? recycled=null;
            for(int i=0;i<spinner.Count;i++)
            {
                recycled=spinner.Adapter!.GetDropDownView(i,recycled,spinner);
                RequireDesktop(spinner.GetItemAtPosition(i)?.ToString()==expectedRows[i] &&
                    (recycled as TextView)?.Text==expectedRows[i],"Incorrect language row at position "+i);
            }
            int choice=(persisted+pass+1)%expectedRows.Length;
            spinner.SetSelection(choice);
            await WaitForRuntimeLayout(spinner);
            RequireDesktop((spinner.SelectedView as TextView)?.Text==expectedRows[choice],"The selected language label did not update.");
            RequireDesktop(UiLanguage.SelectionIndex(this)==persisted,"Selecting a language applied it before confirmation.");
            dialog.GetButton((int)DialogButtonType.Negative)!.PerformClick();
            await WaitForRuntimeLayout(workspace);
            RequireDesktop(!dialog.IsShowing && desktopOptionsDialog==null &&
                ReferenceEquals(document,originalDocument) && ReferenceEquals(simulation,originalSimulation) &&
                ReferenceEquals(simulation?.CurrentInstance,originalInstance),"Cancel replaced the project or running circuit instance.");
        }
        RequireDesktop(service.ApplicationLocales.ToLanguageTags()==explicitTags && service.SystemLocales.ToLanguageTags()==deviceTags &&
            document.ToXml()==documentBefore,"Cancel changed the app language, device language, or project.");
    }

    private static void CheckChooserCatalog()
    {
        var tags=UiLanguage.Tags;
        foreach(string displayTag in tags)
        {
            string displayId=displayTag.Replace('-','_');
            var names=UiLanguage.ChooserNames(displayTag);
            RequireDesktop(names.Length==tags.Length,"Wrong number of language labels for "+displayTag);
            for(int i=0;i<tags.Length;i++)
            {
                string id=tags[i].Replace('-','_');
                string? native=global::Android.Icu.Util.ULocale.GetDisplayName(id,id);
                string? translated=global::Android.Icu.Util.ULocale.GetDisplayName(id,displayId);
                string label=names[i].Replace("\u2068","").Replace("\u2069","");
                bool single=tags[i]=="en" || string.Equals(native,translated,StringComparison.OrdinalIgnoreCase);
                RequireDesktop(!string.IsNullOrWhiteSpace(native) && !string.IsNullOrWhiteSpace(translated) &&
                    label==(single?native:native+" - "+translated),"Incorrect native or translated language name for "+tags[i]+" in "+displayTag);
            }
            // The spinner owns its labels. Editing one returned array must leave later openings intact.
            string first=names[0];
            try
            {
                names[0]="";
                var reopened=UiLanguage.ChooserNames(displayTag);
                RequireDesktop(reopened[0]==first && names.Skip(1).SequenceEqual(reopened.Skip(1)),
                    "Language labels changed between openings for "+displayTag);
            }
            finally { names[0]=first; }
        }
    }

    private static string PlacementLabel(string component) =>
        string.Format(UiLanguage.Text("Place {0}"),UiLanguage.Text(component));

    private View LocalizedControl(string description) => FindDesktopControl(Window!.DecorView,description);

    private View DesktopControl(string description) => DesktopHeadings.Contains(description)
        ? LocalizedControl(UiLanguage.Key("MenuHeader"+description,description))
        : DesktopControl(Window!.DecorView,description);

    private static View DesktopControl(View root,string description) => FindDesktopControl(root,UiLanguage.Text(description));

    private static View FindDesktopControl(View root,string description)
    {
        return WalkDesktopViews(root).FirstOrDefault(v => v.IsShown && v.ContentDescription == description)
            ?? throw new InvalidOperationException("Control unavailable: " + description);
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
            RequireDesktop(view.DispatchTouchEvent(ev), "The control did not receive the tap.");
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
            RequireDesktop(desktopCheckFocused, "The workspace under test is no longer in the foreground.");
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
        RequireDesktop(menu?.Tag?.ToString()=="desktop-menu-bar","The menu bar is not the first row of the workspace.");
        var headings=menu!.GetChildAt(0) as LinearLayout;
        string[] expected={"File","Edit","Circuit","Tools","Help"};
        RequireDesktop(headings?.Orientation==global::Android.Widget.Orientation.Horizontal && Enumerable.Range(0,headings.ChildCount)
            .Select(i=>headings.GetChildAt(i)!.ContentDescription).SequenceEqual(expected.Select(h=>UiLanguage.Key("MenuHeader"+h,h))),"The top row must contain exactly the five desktop menus.");
        var footer=(View)power.Parent!;
        int usable=body.Height-body.PaddingTop-body.PaddingBottom;
        int oldWorkspace=usable-Dp(48)-Dp(42)-footer.Height;
        RequireDesktop(menu.Top==body.PaddingTop && menu.Height==Dp(42) && workspace.Top==menu.Bottom &&
            workspace.Bottom==footer.Top && footer.Bottom==body.Height-body.PaddingBottom &&
            workspace.Height-oldWorkspace==Dp(48),"The menu bar leaves a gap above the workspace or fails to reclaim the 48 dp title bar.");
        using var visible=new Rect();
        var panel=(FrameLayout)canvas.Parent!;
        var drawing=(FrameLayout)panel.Parent!;
        var frame=(FrameLayout.LayoutParams)panel.LayoutParameters!;
        int drawingHeight=workspace.Height-workspace.PaddingTop-workspace.PaddingBottom;
        int panelHeight=drawingHeight-drawing.PaddingTop-drawing.PaddingBottom-frame.TopMargin-frame.BottomMargin;
        int canvasHeight=panelHeight-panel.PaddingTop-panel.PaddingBottom;
        RequireDesktop(canvasHeight>0 && drawing.Height==drawingHeight && panel.Height==panelHeight &&
            canvas.Height==canvasHeight && canvas.GetGlobalVisibleRect(visible) &&
            visible.Height()>=canvas.Height-1,"The canvas did not receive the available workspace height.");
    }

    private async Task ToggleTestSidebar(string title,bool hide)
    {
        await WaitForRuntimeLayout(workspace);
        title=UiLanguage.Key(title=="Project"?"CommandCircuitProject":"TitleRunningCircuit",title);
        var caption=(TextView)LocalizedControl(title);
        string expected=hide?title:title+" ›";
        using var visible=new Rect();
        using var sheetBounds=new Rect();
        RequireDesktop(caption.Text==expected && caption.GetGlobalVisibleRect(visible) && !visible.IsEmpty &&
            sheetCaption.GetGlobalVisibleRect(sheetBounds) && !sheetBounds.IsEmpty && !Rect.Intersects(visible,sheetBounds),
            "The sidebar or circuit heading is obscured: "+expected);
        var labelLocation=new int[2]; var workspaceLocation=new int[2];
        caption.GetLocationInWindow(labelLocation); workspace.GetLocationInWindow(workspaceLocation);
        int width=canvas.Width, height=canvas.Height;
        TapDesktopView(workspace,labelLocation[0]-workspaceLocation[0]+visible.Width()/2f,
            labelLocation[1]-workspaceLocation[1]+visible.Height()/2f);
        await WaitForRuntimeLayout(workspace);
        RequireDesktop(projectPanel.Visibility==(hide?ViewStates.Gone:ViewStates.Visible) &&
            (hide?canvas.Width>width:canvas.Width<width) && canvas.Height==height,
            "Toggling the sidebar through its heading produced the wrong sidebar state or canvas size.");
        var counterpart=(TextView)LocalizedControl(title);
        RequireDesktop(counterpart.Text==(hide?title+" ›":title),"The sidebar toggle is missing after changing the panel state.");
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
            RequireDesktop(canvas.Width > 0, "Resizing the workspace hid the canvas.");
            return projectPanel.Width;
        }
        try
        {
            int narrow = LayoutAt(Dp(360)), wide = LayoutAt(Dp(900));
            RequireDesktop(narrow > 0 && wide > narrow && narrow/(float)Dp(360) > wide/(float)Dp(900),
                "The project panel proportions did not adapt to the window width.");
        }
        finally { LayoutAt(width); workspace.RequestLayout(); }
    }
}
#endif
