// SPDX-License-Identifier: GPL-3.0-only
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;
using Orientation = Android.Widget.Orientation;
using DesktopResources = global::LogicCircuit.Android.Resource;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private static readonly string[] DesktopHeadings = ["File", "Edit", "Circuit", "Tools", "Help"];
    private readonly Dictionary<string, TextView> menuHeadings = new();
    private LinearLayout workspace = null!;
    private FrameLayout projectPanel = null!;
    private View divider = null!, progress = null!;
    private TextView status = null!, sheetCaption = null!, zoomValue = null!, projectTab = null!;
    private TextView zoomCaption = null!, progressCaption = null!;
    private string? renderedLanguageTag;
    private ImageButton power = null!;
    private SeekBar zoom = null!;
    private bool projectPaneVisible = true;
    private float preferredProjectFraction;

    private void BuildWorkbench(Bundle? state)
    {
        RestoreDisplaySettings(state);
        var frame = new FrameLayout(this);
        var body = new LinearLayout(this) { Orientation = Orientation.Vertical };
        body.SetBackgroundColor(Color.White);
        body.SetOnApplyWindowInsetsListener(new InsetsPadding());
        frame.AddView(body, new FrameLayout.LayoutParams(-1, -1));

        var menuBar = new HorizontalScrollView(this) { FillViewport = true, Tag = "desktop-menu-bar" };
        menuBar.SetPadding(Dp(2), 0, 0, 0);
        var menuItems = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        foreach (var heading in DesktopHeadings)
        {
            var item = ChromeLabel(heading, heading);
            item.Tag = "desktop-heading-" + heading;
            item.SetMinWidth(Dp(48));
            var states = new StateListDrawable();
            var highlight = Rectangle(Color.Rgb(204,232,255), Color.Rgb(0,120,215));
            states.AddState([global::Android.Resource.Attribute.StateSelected], new InsetDrawable(highlight, 0, Dp(4), 0, Dp(4)));
            states.AddState([global::Android.Resource.Attribute.StateFocused], Rectangle(Color.Rgb(230,243,255), Color.Rgb(102,167,215)));
            states.AddState([], new ColorDrawable(Color.White));
            item.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(40,0,120,215)), states, null);
            item.Click += (_, _) => { if (!busy) ShowDesktopMenu(item, heading); };
            if (heading == "Tools") item.LongClick += (_, e) => { e.Handled = true; ShowAndroidTools(); };
            menuHeadings[heading] = item;
            menuItems.AddView(item, new LinearLayout.LayoutParams(-2, -1));
        }
        menuBar.AddView(menuItems, new FrameLayout.LayoutParams(-2, -1));
        body.AddView(menuBar, new LinearLayout.LayoutParams(-1, Dp(42)));

        canvas = new CircuitCanvas(this);
        workspace = new LinearLayout(this) { Orientation = Orientation.Horizontal, Tag = "desktop-workspace" };
        workspace.SetPadding(Dp(3), 0, Dp(3), Dp(2));
        sidebarCaption = ChromeLabel("Project", "Project");
        sidebarCaption.Click += (_, _) => ToggleProjectPane();
        projectPanel = GroupBox(sidebarCaption, BuildRunAndEditSidebar());
        projectPanel.Tag = "desktop-project-panel";
        workspace.AddView(projectPanel, new LinearLayout.LayoutParams(InitialProjectWidth(), -1));
        divider = new View(this) { ContentDescription = "Resize Project panel", Focusable = true };
        divider.SetOnTouchListener(new SplitDrag(this));
        workspace.AddView(divider, new LinearLayout.LayoutParams(Dp(8), -1));
        var canvasHeader = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        projectTab = ChromeLabel("Project ›", "Project");
        projectTab.TooltipText = "Show Project";
        projectTab.Click += (_, _) => ToggleProjectPane();
        canvasHeader.AddView(projectTab, new LinearLayout.LayoutParams(-2, -1));
        sheetCaption = ChromeLabel("", "Current circuit");
        sheetCaption.SetMaxEms(24);
        sheetCaption.TooltipText = "Switch circuit";
        sheetCaption.Click += (_, _) => { if (!busy) ShowActiveCircuitBrowser(); };
        canvasHeader.AddView(sheetCaption, new LinearLayout.LayoutParams(-2, -1));
        var drawing = GroupBox(canvasHeader, canvas);
        drawing.LayoutChange += (_, e) =>
        {
            int width = e.Right - e.Left;
            if (width > 0 && width != e.OldRight - e.OldLeft)
                projectTab.SetMaxWidth(Math.Max(1, (width - Dp(2)) / 2));
        };
        workspace.AddView(drawing, new LinearLayout.LayoutParams(0, -1, 1));
        body.AddView(workspace, new LinearLayout.LayoutParams(-1, 0, 1));
        BindPaletteDrop(canvas);
        workspace.LayoutChange += (_, e) =>
        {
            if (e.Right - e.Left != e.OldRight - e.OldLeft) ApplyProjectWidth();
        };
        ApplyProjectVisibility();

        BuildStatusBar(body);
        canvas.ZoomPercentChanged += SyncZoom;
        var veil = new LinearLayout(this) { Orientation = Orientation.Vertical, Clickable = true, Focusable = true };
        veil.SetGravity(GravityFlags.Center);
        veil.SetBackgroundColor(Color.Argb(220, 249, 249, 249));
        veil.AddView(new ProgressBar(this), new LinearLayout.LayoutParams(Dp(34), Dp(34)));
        progressCaption = Label("", 14, Ink);
        veil.AddView(progressCaption);
        veil.Visibility = ViewStates.Gone;
        progress = veil;
        frame.AddView(veil, new FrameLayout.LayoutParams(-1, -1));
        SetContentView(frame);
    }

    // Relabel the live controls without replacing the canvas or its current scene.
    private void RefreshWorkbenchLanguage()
    {
        if (canvas == null || zoomCaption == null || renderedLanguageTag == UiLanguage.CurrentTag) return;
        renderedLanguageTag = UiLanguage.CurrentTag;
        CloseDesktopMenu();
        desktopPopup?.Dismiss();
        foreach (var (heading, item) in menuHeadings)
            item.Text = item.ContentDescription = UiLanguage.Key("MenuHeader" + heading, heading);
        divider.ContentDescription = UiLanguage.Text("Resize Project panel");
        sheetCaption.ContentDescription = UiLanguage.Text("Current circuit");
        progressCaption.Text = UiLanguage.Text("Processing file…");
        zoomCaption.Text = UiLanguage.Key("TitleZoom", "Zoom:");
        zoom.ContentDescription = UiLanguage.Text("Zoom");
        zoomValue.ContentDescription = UiLanguage.Text("Reset zoom to 100%");
        power.ContentDescription = UiLanguage.Text("Simulation power");
        canvas.RefreshLanguage();
        RefreshLocalizedSidebar();
        RefreshControls();
    }

    private void ShowDesktopMenuByHeading(string heading)
    {
        if (busy || !menuHeadings.TryGetValue(heading, out var item)) return;
        using var bounds = new Rect(0, 0, item.Width, item.Height);
        item.RequestRectangleOnScreen(bounds, true);
        ShowDesktopMenu(item, heading);
    }

    private static void SetDesktopMenuHighlight(View? anchor, bool selected)
    {
        if (anchor != null) anchor.Selected = selected;
    }

    private TextView ChromeLabel(string text, string description)
    {
        var label = Label(text, 14, Ink);
        label.Gravity = GravityFlags.Center;
        label.SetSingleLine(true);
        label.Ellipsize = global::Android.Text.TextUtils.TruncateAt.End;
        label.ContentDescription = description;
        label.Clickable = label.Focusable = true;
        label.SetPadding(Dp(9), 0, Dp(9), 0);
        label.SetMinWidth(Dp(42));
        label.Background = new RippleDrawable(ColorStateList.ValueOf(Color.Argb(38, 48, 116, 151)),
            new ColorDrawable(Color.White), null);
        return label;
    }

    private FrameLayout GroupBox(View caption, View content)
    {
        var group = new FrameLayout(this);
        var panel = new FrameLayout(this) { Background = Rectangle(Color.White, Outline, 2) };
        int normalHeight = Dp(28);
        caption.SetMinimumHeight(normalHeight);
        caption.Measure(0, 0); // UNSPECIFIED measures the natural single-line font height, including font padding.
        int captionHeight = caption.MeasuredHeight;
        var panelSize = new FrameLayout.LayoutParams(-1, -1);
        void FitPanel(int height)
        {
            bool normal = height == normalHeight;
            panelSize.TopMargin = normal ? Dp(14) : height / 2;
            panel.SetPadding(Dp(3), normal ? Dp(13) : height - panelSize.TopMargin, Dp(3), Dp(3));
        }
        FitPanel(captionHeight);
        panel.AddView(content, new FrameLayout.LayoutParams(-1, -1));
        group.AddView(panel, panelSize);
        group.AddView(caption, new FrameLayout.LayoutParams(-2, -2, GravityFlags.Top | GravityFlags.Start)
            { MarginStart = Dp(2) });
        caption.LayoutChange += (_, e) =>
        {
            int height = e.Bottom - e.Top;
            if (height <= 0 || height == captionHeight) return;
            captionHeight = height;
            FitPanel(height);
            panel.LayoutParameters = panelSize;
        };
        return group;
    }

    private int InitialProjectWidth()
    {
        var dp = Resources!.Configuration!.ScreenWidthDp;
        return ProjectWidth(Dp(dp > 0 ? dp : 360));
    }

    private int ProjectWidth(int width)
    {
        float fraction = preferredProjectFraction > 0 ? preferredProjectFraction :
            width < Dp(540) ? 0.42f : width < Dp(900) ? 0.31f : 0.25f;
        int min = Math.Min(Dp(144), width / 2);
        int max = Math.Max(min, width - Math.Min(Dp(142), width / 2));
        return Math.Clamp((int)Math.Round(width * fraction), min, max);
    }

    private void ApplyProjectWidth()
    {
        int available = workspace.Width - workspace.PaddingLeft - workspace.PaddingRight - Dp(8);
        if (available <= 0 || !projectPaneVisible) return;
        var layout = projectPanel.LayoutParameters!;
        int width = ProjectWidth(available);
        if (width != layout.Width) { layout.Width = width; projectPanel.LayoutParameters = layout; }
    }

    private void ToggleProjectPane()
    {
        projectPaneVisible = !projectPaneVisible;
        displayPreferences.Edit()!.PutBoolean("sidebar-visible",projectPaneVisible)!.Apply();
        ApplyProjectVisibility();
    }

    private void ApplyProjectVisibility()
    {
        projectPanel.Visibility = divider.Visibility = projectPaneVisible ? ViewStates.Visible : ViewStates.Gone;
        projectTab.Visibility = projectPaneVisible ? ViewStates.Gone : ViewStates.Visible;
        ApplyProjectWidth();
    }

    private sealed class SplitDrag(MainActivity owner) : Java.Lang.Object, View.IOnTouchListener
    {
        private float start, initialWidth, initialFraction;
        public bool OnTouch(View? handle, MotionEvent? ev)
        {
            if (ev == null || handle == null) return false;
            switch (ev.ActionMasked)
            {
                case MotionEventActions.Down:
                    start = ev.RawX;
                    initialWidth = owner.projectPanel.Width;
                    initialFraction = owner.preferredProjectFraction;
                    handle.Parent?.RequestDisallowInterceptTouchEvent(true);
                    handle.SetBackgroundColor(Outline);
                    return true;
                case MotionEventActions.Move:
                    int total = owner.workspace.Width - owner.workspace.PaddingLeft - owner.workspace.PaddingRight - handle.Width;
                    if (total > 0)
                    {
                        float delta = ev.RawX - start;
                        if (owner.workspace.LayoutDirection == LayoutDirection.Rtl) delta = -delta;
                        owner.preferredProjectFraction = Math.Clamp((initialWidth + delta) / total, .08f, .85f);
                        owner.ApplyProjectWidth();
                    }
                    return true;
                case MotionEventActions.Cancel:
                    owner.preferredProjectFraction = initialFraction;
                    owner.ApplyProjectWidth();
                    handle.SetBackgroundColor(Color.Transparent);
                    handle.Parent?.RequestDisallowInterceptTouchEvent(false);
                    return true;
                case MotionEventActions.Up:
                    if (owner.preferredProjectFraction != initialFraction)
                        owner.displayPreferences.Edit()!.PutFloat("sidebar-fraction",owner.preferredProjectFraction)!.Apply();
                    handle.SetBackgroundColor(Color.Transparent);
                    handle.Parent?.RequestDisallowInterceptTouchEvent(false);
                    return true;
                default: return false;
            }
        }
    }

    private void BuildStatusBar(LinearLayout body)
    {
        var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        bar.SetGravity(GravityFlags.CenterVertical);
        bar.SetPadding(Dp(8), 0, Dp(3), 0);
        bar.SetBackgroundColor(Color.Rgb(241,239,239));
        status = Label("Ready.", 12, Ink);
        status.SetSingleLine(true);
        status.Ellipsize = global::Android.Text.TextUtils.TruncateAt.End;
        bar.AddView(status, new LinearLayout.LayoutParams(0, -1, 1));
        zoomCaption = Label("", 12, Ink);
        bar.AddView(zoomCaption, new LinearLayout.LayoutParams(-2, -1));
        zoom = new SeekBar(this) { Max = 290, Progress = 90, ContentDescription = "Zoom" };
        zoom.ProgressChanged += (_, e) => { if (e.FromUser) canvas.SetZoomPercent(e.Progress + 10); };
        bar.AddView(zoom, new LinearLayout.LayoutParams(Dp(100), -1));
        zoomValue = Label("100%", 12, Ink);
        zoomValue.Gravity = GravityFlags.Center;
        zoomValue.SetSingleLine(true);
        zoomValue.Clickable = zoomValue.Focusable = true;
        zoomValue.ContentDescription = "Reset zoom to 100%";
        zoomValue.Click += (_, _) => canvas.SetZoomPercent(100);
        bar.AddView(zoomValue, new LinearLayout.LayoutParams(Dp(44), -1));
        power = new ImageButton(this) { ContentDescription = "Simulation power" };
        power.SetImageResource(DesktopResources.Drawable.desktop_power);
        power.SetPadding(Dp(5), Dp(5), Dp(5), Dp(5));
        power.Click += (_, _) => RunOrStop();
        var powerSize = new LinearLayout.LayoutParams(Dp(42), -1) { TopMargin = Dp(3), BottomMargin = Dp(3) };
        bar.AddView(power, powerSize);
        body.AddView(bar, new LinearLayout.LayoutParams(-1, Dp(40)));
    }

    private void SyncZoom(float value)
    {
        int percent = (int)Math.Round(value);
        zoom.Progress = Math.Clamp(percent - 10, 0, zoom.Max);
        zoomValue.Text = percent + "%";
        zoom.StateDescription = zoomValue.Text;
    }

    private void RefreshControls()
    {
        if (power == null || canvas == null || document == null) return;
        bool running = simulation != null;
        string sheetName = VisibleSheet.Name;
        sheetCaption.Text = changed ? sheetName + " *" : sheetName;
        sheetCaption.Ellipsize = changed ? global::Android.Text.TextUtils.TruncateAt.Middle : global::Android.Text.TextUtils.TruncateAt.End;
        sheetCaption.StateDescription = document.Name + " · " + sheetName + (changed ? " · " + UiLanguage.Text("Unsaved changes") : "");
        sheetCaption.TooltipText = document.Name + " · " + (running ? UiLanguage.Text("Show running circuit") : UiLanguage.Text("Switch circuit"));
        power.Selected = running;
        power.StateDescription = running ? UiLanguage.Text("On") : UiLanguage.Text("Off");
        power.TooltipText = running ? UiLanguage.Text("Power off") : UiLanguage.Text("Power on");
        power.ImageTintList = ColorStateList.ValueOf(running ? Color.Rgb(215,18,24) : Color.Rgb(85,85,85));
        power.Background = Rectangle(running ? Color.Rgb(252,238,238) : Color.Rgb(238,238,238),
            running ? Color.Rgb(211,118,118) : Color.Rgb(160,160,160), 3);
        status.Text = running ? UiLanguage.Text("Power On") : tool switch
        {
            CanvasTool.Wire => UiLanguage.Text("Wire · tap a pin or bend"),
            CanvasTool.Marquee => UiLanguage.Text("Select area"),
            CanvasTool.Place when pasting => UiLanguage.Text("Paste · tap the grid"),
            CanvasTool.Place => FormatUiText("Place {0}", placingSheet is Guid id ? document.FindSheet(id)?.Name : DisplayKind(placingKind)),
            _ when canvas.SelectedIds.Count > 0 => FormatUiText("{0} selected", canvas.SelectedIds.Count),
            _ => UiLanguage.Text("Ready.")
        };
        RefreshRunSidebar();
        if(!running)RefreshDesktopPalette();
        SyncZoom(canvas.ZoomPercent);
    }

    private sealed class InsetsPadding : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View? view, WindowInsets? insets)
        {
            if (view != null && insets != null)
            {
                var padding = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
                view.SetPadding(padding.Left, padding.Top, padding.Right, padding.Bottom);
            }
            return insets!;
        }
    }
}
