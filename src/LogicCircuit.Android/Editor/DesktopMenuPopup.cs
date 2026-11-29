// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using Resource = global::LogicCircuit.Android.Resource;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private PopupWindow? navigationPopup;
    private DesktopMenuSession? navigationSession;

    private void ShowDesktopMenu(View anchor, string menuName)
    {
        if (busy || !anchor.IsAttachedToWindow) return;
        bool wasOpen = navigationSession?.Anchor == anchor && navigationPopup?.IsShowing == true;
        CloseDesktopMenu();
        if (wasOpen) return;
        var entries = BuildDesktopMenu(menuName);
        if (entries.Count == 0) return;
        desktopPopup?.Dismiss();
        var session = new DesktopMenuSession(this, anchor, menuName, entries);
        navigationSession = session;
        navigationPopup = session.Window;
        session.Window.DismissEvent += (_, _) =>
        {
            if (!ReferenceEquals(navigationSession, session)) return;
            navigationPopup = null;
            navigationSession = null;
            SetDesktopMenuHighlight(anchor, false);
        };
        SetDesktopMenuHighlight(anchor, true);
        try { session.Show(); }
        catch { CloseDesktopMenu(); throw; }
    }

    private void CloseDesktopMenu()
    {
        var session = navigationSession;
        navigationSession = null;
        navigationPopup = null;
        if (session == null) return;
        SetDesktopMenuHighlight(session.Anchor, false);
        if (session.Window.IsShowing) session.Window.Dismiss();
    }

    private sealed class MenuKeyFrame(Context context, Func<KeyEvent, bool> handle) : FrameLayout(context)
    {
        public override bool DispatchKeyEvent(KeyEvent? e) =>
            (e != null && handle(e)) || base.DispatchKeyEvent(e);
    }

    private sealed class DesktopMenuSession
    {
        private sealed class Page(IReadOnlyList<DesktopMenuEntry> items)
        {
            internal IReadOnlyList<DesktopMenuEntry> Items { get; } = items;
            internal string? SelectedChild;
            internal int ScrollY;
        }

        private readonly MainActivity owner;
        internal View Anchor { get; }
        private readonly string heading;
        internal PopupWindow Window { get; }
        private readonly MenuKeyFrame root;
        private readonly ScrollView scroll;
        private readonly LinearLayout rows;
        private readonly List<Page> pages = [];
        private readonly List<(View Row, DesktopMenuEntry? Entry)> enabledRows = [];
        private int desiredWidth;
        private int keyboardRow = -1;
        private bool RightToLeft => Anchor.LayoutDirection == LayoutDirection.Rtl;

        internal DesktopMenuSession(MainActivity owner, View anchor, string heading, IReadOnlyList<DesktopMenuEntry> entries)
        {
            this.owner=owner;
            Anchor=anchor;
            this.heading=heading;
            pages.Add(new Page(entries));
            root=new MenuKeyFrame(owner, HandleKey)
            {
                Tag="desktop-menu-popup", Focusable=true, FocusableInTouchMode=true,
                AccessibilityPaneTitle=UiLanguage.Key("MenuHeader"+heading,heading), LayoutDirection=anchor.LayoutDirection
            };
            var background=new GradientDrawable();
            background.SetColor(Color.Rgb(240,240,240));
            background.SetStroke(owner.Dp(1),Color.Rgb(165,165,165));
            root.Background=background;
            int border=owner.Dp(1);
            root.SetPadding(border,border,border,border);
            scroll=new ScrollView(owner) { FillViewport=false, VerticalScrollBarEnabled=true };
            rows=new LinearLayout(owner) { Orientation=Orientation.Vertical };
            scroll.AddView(rows,new FrameLayout.LayoutParams(-1,-2));
            root.AddView(scroll,new FrameLayout.LayoutParams(-1,-1));
            Window=new PopupWindow(root,1,1,true)
            {
                OutsideTouchable=true, TouchModal=true, Elevation=owner.Dp(4)
            };
            Window.SetBackgroundDrawable(new ColorDrawable(Color.Transparent));
        }

        internal void Show() => Render(false);

        private void Render(bool returning)
        {
            var page=pages[^1];
            // Move focus off previously selected rows before replacing their native views.
            root.RequestFocus();
            rows.RemoveAllViews();
            enabledRows.Clear();
            keyboardRow=-1;
            desiredWidth=owner.Dp(246);
            if (pages.Count>1)
                AddRow(new DesktopMenuEntry((RightToLeft ? "›  " : "‹  ")+DesktopMenuEntry.SubmenuLabel(pages[^2].SelectedChild!)),true);
            foreach (var entry in page.Items)
            {
                if (entry.IsDivider)
                {
                    var separator=owner.LayoutInflater!.Inflate(Resource.Layout.lc_menu_divider,rows,false)!;
                    separator.Tag="desktop-menu-divider";
                    rows.AddView(separator);
                }
                else AddRow(entry,false);
            }

            using var screen=new Rect();
            Anchor.GetWindowVisibleDisplayFrame(screen);
            int width=Math.Min(desiredWidth,Math.Max(1,screen.Width()));
            if (width<desiredWidth)
            {
                // At large text sizes in split screen, reserve space for both columns and let either wrap.
                int shortcutLimit=Math.Max(1,(width-owner.Dp(66))/2);
                for(int i=0;i<rows.ChildCount;i++)
                {
                    var shortcut=rows.GetChildAt(i)?.FindViewById<TextView>(Resource.Id.lc_menu_shortcut);
                    if(shortcut==null) continue;
                    shortcut.SetSingleLine(false);
                    shortcut.SetMaxWidth(shortcutLimit);
                }
            }
            int border=owner.Dp(1);
            rows.Measure(View.MeasureSpec.MakeMeasureSpec(Math.Max(1,width-2*border),MeasureSpecMode.Exactly),
                View.MeasureSpec.MakeMeasureSpec(0,MeasureSpecMode.Unspecified));
            int[] where=new int[2];
            Anchor.GetLocationOnScreen(where);
            int below=screen.Bottom-where[1]-Anchor.Height;
            int above=where[1]-screen.Top;
            int height=Math.Min(rows.MeasuredHeight+2*border,Math.Max(1,Math.Max(above,below)));
            int preferredLeft=RightToLeft ? where[0]+Anchor.Width-width : where[0];
            int left=Math.Clamp(preferredLeft,screen.Left,Math.Max(screen.Left,screen.Right-width));
            int offset=left-where[0];
            if (Window.IsShowing) Window.Update(Anchor,offset,0,width,height);
            else
            {
                Window.Width=width; Window.Height=height;
                Window.ShowAsDropDown(Anchor,offset,0,GravityFlags.Left);
            }
            root.RequestFocus();
            if (returning && page.SelectedChild!=null)
            {
                int index=enabledRows.FindIndex(x=>x.Entry?.Label==page.SelectedChild);
                if (index>=0) FocusRow(index);
            }
            scroll.Post(()=>
            {
                if (Window.IsShowing && ReferenceEquals(page,pages[^1])) scroll.ScrollTo(0,page.ScrollY);
            });
        }

        private void AddRow(DesktopMenuEntry entry,bool back)
        {
            var row=owner.LayoutInflater!.Inflate(Resource.Layout.lc_menu_row,rows,false)!;
            row.Tag="desktop-menu-row";
            string displayLabel = entry.DisplayLabel;
            row.ContentDescription=back ? UiLanguage.Text("Back") : displayLabel;
            var icon=row.FindViewById<ImageView>(Resource.Id.lc_menu_icon)!;
            var label=row.FindViewById<TextView>(Resource.Id.lc_menu_label)!;
            var keys=row.FindViewById<TextView>(Resource.Id.lc_menu_shortcut)!;
            var arrow=row.FindViewById<TextView>(Resource.Id.lc_menu_arrow)!;
            icon.Tag="desktop-menu-icon"; label.Tag="desktop-menu-label";
            keys.Tag="desktop-menu-shortcut"; arrow.Tag="desktop-menu-arrow";
            int resource=DesktopMenuIcons.ForCommand(entry.Command);
            if (resource!=0) icon.SetImageResource(resource);
            else icon.Visibility=ViewStates.Invisible;
            label.Text=displayLabel;
            keys.TextDirection=TextDirection.Ltr;
            keys.Text=entry.Shortcut??"";
            arrow.TextDirection=TextDirection.Ltr;
            arrow.Text=RightToLeft ? "‹" : "›";
            keys.SetSingleLine(true);
            arrow.Visibility=entry.Children!=null ? ViewStates.Visible : ViewStates.Invisible;
            row.Enabled=row.Clickable=row.Focusable=entry.Enabled;
            if (!entry.Enabled)
            {
                var gray=Color.Rgb(128,128,128);
                label.SetTextColor(gray); keys.SetTextColor(gray); arrow.SetTextColor(gray); icon.Alpha=.45f;
            }
            else
            {
                row.Click+=(_,_)=>{if(back) Back(); else Activate(entry);};
                enabledRows.Add((row,back ? null : entry));
            }
            rows.AddView(row);
            // The XML reserves 32dp for the glyph, 8dp/6dp for the two text margins and 18dp for an arrow.
            int ink=(int)Math.Ceiling(label.Paint!.MeasureText(displayLabel)+keys.Paint!.MeasureText(entry.Shortcut??""));
            desiredWidth=Math.Max(desiredWidth,owner.Dp(66)+ink+2);
        }

        private void Activate(DesktopMenuEntry entry)
        {
            if (!entry.Enabled || owner.busy) return;
            if (entry.Children is {Count:>0} children)
            {
                pages[^1].ScrollY=scroll.ScrollY;
                pages[^1].SelectedChild=entry.Label;
                pages.Add(new Page(children));
                Render(false);
            }
            else if (entry.Execute is { } execute)
            {
                owner.CloseDesktopMenu();
                try { execute(); }
                catch(Exception ex) { owner.Message(UiLanguage.Key("MenuHeader"+heading,heading),ex.Message); }
            }
        }

        private void Back()
        {
            if(pages.Count==1) { owner.CloseDesktopMenu(); return; }
            pages.RemoveAt(pages.Count-1);
            Render(true);
        }

        private void SwitchHeading(int offset)
        {
            int index=Array.IndexOf(DesktopHeadings,heading);
            owner.ShowDesktopMenuByHeading(DesktopHeadings[(index+offset+DesktopHeadings.Length)%DesktopHeadings.Length]);
        }

        private void FocusRow(int index)
        {
            if (keyboardRow>=0) enabledRows[keyboardRow].Row.Selected=false;
            keyboardRow=index;
            var row=enabledRows[index].Row;
            row.Selected=true;
            row.RequestFocus();
            using var bounds=new Rect(0,0,row.Width,row.Height);
            row.RequestRectangleOnScreen(bounds,true);
        }

        private bool HandleKey(KeyEvent e)
        {
            if (owner.TryDesktopShortcut(e)) return true;
            var code=e.KeyCode;
            if (RightToLeft) code=code switch { Keycode.DpadLeft=>Keycode.DpadRight, Keycode.DpadRight=>Keycode.DpadLeft, _=>code };
            if (code is not (Keycode.DpadUp or Keycode.DpadDown or Keycode.DpadLeft or Keycode.DpadRight or
                Keycode.Enter or Keycode.NumpadEnter or Keycode.DpadCenter or Keycode.Escape or Keycode.Del or
                Keycode.MoveHome or Keycode.MoveEnd or Keycode.Tab)) return false;
            if (e.Action!=KeyEventActions.Down) return true;
            int current=enabledRows.FindIndex(x=>x.Row.HasFocus);
            if (current<0) current=keyboardRow;
            switch(code)
            {
                case Keycode.Escape: case Keycode.Del:
                    Back(); break;
                case Keycode.DpadLeft:
                    if(pages.Count>1) Back(); else SwitchHeading(-1);
                    break;
                case Keycode.DpadRight:
                    if(current>=0 && enabledRows[current].Entry is {Children.Count:>0} parent) Activate(parent);
                    else if(pages.Count==1) SwitchHeading(1);
                    break;
                case Keycode.Enter: case Keycode.NumpadEnter: case Keycode.DpadCenter:
                    if(e.RepeatCount==0 && current>=0) enabledRows[current].Row.PerformClick();
                    break;
                default:
                    if(enabledRows.Count==0) break;
                    int index=code switch
                    {
                        Keycode.MoveHome=>0, Keycode.MoveEnd=>enabledRows.Count-1,
                        Keycode.DpadUp=>current<0 ? enabledRows.Count-1 : (current+enabledRows.Count-1)%enabledRows.Count,
                        Keycode.Tab when e.IsShiftPressed=>current<0 ? enabledRows.Count-1 : (current+enabledRows.Count-1)%enabledRows.Count,
                        _=>(current+1)%enabledRows.Count
                    };
                    FocusRow(index);
                    break;
            }
            return true;
        }
    }
}
