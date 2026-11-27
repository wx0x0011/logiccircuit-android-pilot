// SPDX-License-Identifier: Apache-2.0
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
    private LinearLayout workspace = null!;
    private FrameLayout projectPanel = null!;
    private View divider = null!, progress = null!;
    private TextView status = null!, sheetCaption = null!, zoomValue = null!, projectTab = null!, windowTitle = null!;
    private ImageButton power = null!;
    private SeekBar zoom = null!;
    private bool projectPaneVisible = true;
    private float preferredProjectFraction;

    private void BuildWorkbench(Bundle? state)
    {
        projectPaneVisible = state?.GetBoolean("project-pane-visible", true) ?? true;
        preferredProjectFraction = state?.GetFloat("project-pane-fraction", 0) ?? 0;
        var frame = new FrameLayout(this);
        var body = new LinearLayout(this) { Orientation = Orientation.Vertical };
        body.SetBackgroundColor(Color.White);
        body.SetOnApplyWindowInsetsListener(new InsetsPadding());
        frame.AddView(body, new FrameLayout.LayoutParams(-1, -1));

        var titleBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        titleBar.SetGravity(GravityFlags.CenterVertical);
        titleBar.SetPadding(Dp(6), 0, Dp(6), 0);
        titleBar.Background = new GradientDrawable(GradientDrawable.Orientation.LeftRight,
            new[] { Color.Rgb(230,246,246).ToArgb(), Color.Rgb(248,240,240).ToArgb() });
        var icon = new ImageView(this);
        icon.SetImageResource(DesktopResources.Drawable.logiccircuit_icon);
        titleBar.AddView(icon, new LinearLayout.LayoutParams(Dp(18), Dp(18)));
        windowTitle = Label("Logical Circuit", 14, Ink);
        windowTitle.SetPadding(Dp(5), 0, 0, 0);
        windowTitle.SetSingleLine(true);
        windowTitle.Ellipsize = global::Android.Text.TextUtils.TruncateAt.End;
        titleBar.AddView(windowTitle, new LinearLayout.LayoutParams(-1, -1));
        body.AddView(titleBar, new LinearLayout.LayoutParams(-1, Dp(28)));

        var menuBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        menuBar.SetPadding(Dp(2), 0, 0, 0);
        foreach (var heading in new[] { "File", "Edit", "Circuit", "Tools", "Help" })
        {
            var item = ChromeLabel(heading, heading);
            item.Click += (_, _) => { if (!busy) ShowDesktopMenu(item, heading); };
            menuBar.AddView(item, new LinearLayout.LayoutParams(-2, -1));
        }
        body.AddView(menuBar, new LinearLayout.LayoutParams(-1, Dp(42)));

        canvas = new CircuitCanvas(this);
        workspace = new LinearLayout(this) { Orientation = Orientation.Horizontal, Tag = "desktop-workspace" };
        workspace.SetPadding(Dp(3), 0, Dp(3), Dp(2));
        var projectCaption = ChromeLabel("Project", "Project");
        projectCaption.TooltipText = "Collapse Project";
        projectCaption.Click += (_, _) => ToggleProjectPane();
        projectPanel = GroupBox(projectCaption, BuildDesktopPalette());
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
        sheetCaption.Click += (_, _) => { if (!busy) SheetMenu(); };
        canvasHeader.AddView(sheetCaption, new LinearLayout.LayoutParams(-2, -1));
        var drawing = GroupBox(canvasHeader, canvas);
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
        veil.AddView(Label("正在处理文件…", 14, Ink));
        veil.Visibility = ViewStates.Gone;
        progress = veil;
        frame.AddView(veil, new FrameLayout.LayoutParams(-1, -1));
        SetContentView(frame);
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
        panel.SetPadding(Dp(3), Dp(13), Dp(3), Dp(3));
        panel.AddView(content, new FrameLayout.LayoutParams(-1, -1));
        group.AddView(panel, new FrameLayout.LayoutParams(-1, -1) { TopMargin = Dp(14) });
        group.AddView(caption, new FrameLayout.LayoutParams(-2, Dp(28), GravityFlags.Top | GravityFlags.Left)
            { LeftMargin = Dp(2) });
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
                        owner.preferredProjectFraction = Math.Clamp((initialWidth + ev.RawX - start) / total, .08f, .85f);
                        owner.ApplyProjectWidth();
                    }
                    return true;
                case MotionEventActions.Cancel:
                    owner.preferredProjectFraction = initialFraction;
                    owner.ApplyProjectWidth();
                    goto case MotionEventActions.Up;
                case MotionEventActions.Up:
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
        bar.AddView(Label("Zoom:", 12, Ink), new LinearLayout.LayoutParams(-2, -1));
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
        windowTitle.Text = (changed ? "* " : "") + "Logical Circuit" +
            (document.Name == "Circuit Project" ? "" : " — " + document.Name);
        sheetCaption.Text = Sheet.Name;
        power.Selected = running;
        power.StateDescription = running ? "On" : "Off";
        power.TooltipText = running ? "Power off" : "Power on";
        power.ImageTintList = ColorStateList.ValueOf(running ? Color.Rgb(30,110,59) : Color.Rgb(75,89,100));
        power.Background = Rectangle(running ? Color.Rgb(218,240,222) : Color.Rgb(231,238,241),
            running ? Color.Rgb(78,140,90) : Color.Rgb(147,179,196), 3);
        status.Text = running ? "Running." : tool switch
        {
            CanvasTool.Wire => "Wire · tap a pin or bend",
            CanvasTool.Marquee => "Select area",
            CanvasTool.Place when pasting => "Paste · tap the grid",
            CanvasTool.Place => "Place " + (placingSheet is Guid id ? document.FindSheet(id)?.Name : placingKind),
            _ when canvas.SelectedIds.Count > 0 => $"{canvas.SelectedIds.Count} selected",
            _ => "Ready."
        };
        RefreshDesktopPalette();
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
