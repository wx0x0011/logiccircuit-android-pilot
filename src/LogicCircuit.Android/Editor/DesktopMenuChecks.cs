// SPDX-License-Identifier: GPL-3.0-only
#if DEBUG
using Android.OS;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Views.Inspectors;
using Android.Widget;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private static readonly (string Heading,string[] Rows)[] DesktopMenuReference =
    [
        ("File",["New","Open","Open Recent","|","Save","Save As...","|","Import...","Export Image","Export HDL...","|","Exit"]),
        ("Edit",["Undo","Redo","|","Cut","Copy","Paste","Delete","|","Select","|","Rotate","Align"]),
        ("Circuit",["Project","Logical Circuit","New Logical Circuit","Delete Current Circuit","Used By...","Find","|","Truth Table","Switch Power"]),
        ("Tools",["Project Report","Oscilloscope","IronPython Console","Options"]),
        ("Help",["View Help","|","About"])
    ];

    private async Task CheckDesktopMenuViews()
    {
        foreach(var (heading,expected) in DesktopMenuReference)
        {
            var (_,rows)=await OpenDesktopRows(heading,expected);
            try
            {
                if(heading=="Circuit") CheckCircuitRows(rows);
                if(heading=="Edit")
                {
                    await ClickMenuRow(rows[8]);
                    var child=await FindDesktopRows(MenuCaptions(BuildDesktopMenu(heading)[8].Children!,["Select All","Select All Wires","Select Free Wires","Select Hidden Wires",
                        "Select Floating Symbols","Select All But Wires","Unselect All Wires","Unselect All But Wires","|",
                        "Select All Probes","Select All Probes and Connected Wire"]));
                    var back=WalkDesktopViews(child.Popup).Single(view=>view.ContentDescription==UiLanguage.Text("Back"));
                    await ClickMenuRow(back);
                    await FindDesktopRows(MenuCaptions(BuildDesktopMenu(heading),expected));
                }
            }
            finally { CloseDesktopMenu(); }
        }
    }

    private async Task CheckCircuitMenuState()
    {
        var (_,rows)=await OpenDesktopRows("Circuit",DesktopMenuReference[2].Rows);
        try { CheckCircuitRows(rows); }
        finally { CloseDesktopMenu(); }
    }

    private void CheckCircuitRows(View[] rows)
    {
        string?[] commands=["CommandCircuitProject","CommandCircuitCurrent","CommandCircuitNew",null,"CommandCircuitUsage",
            "CommandFind",null,"CommandTruthTable","CommandPower"];
        int? labelEdge=null,shortcutEdge=null;
        var captions=MenuCaptions(BuildDesktopMenu("Circuit"),DesktopMenuReference[2].Rows);
        var activeInk=WalkDesktopViews(rows[^1]).OfType<TextView>().Single(v=>v.Text==captions[^1]).CurrentTextColor;
        for(int i=0;i<rows.Length;i++)
        {
            if(i==6) continue;
            string caption=captions[i];
            var labels=WalkDesktopViews(rows[i]).OfType<TextView>().ToArray();
            var text=labels.Single(v=>v.Tag?.ToString()=="desktop-menu-label" && v.Text==caption);
            bool enabled=i>=7 || simulation==null && (i!=3 || document.Sheets.Count>1);
            RequireDesktop(rows[i].Enabled==enabled,"Unexpected enabled state for Circuit command "+caption);
            if(!enabled) RequireDesktop(text.CurrentTextColor!=activeInk || text.Alpha<1 || rows[i].Alpha<1,
                "The disabled command has no visible color or opacity change: "+caption);
            var origin=new int[2]; text.GetLocationOnScreen(origin);
            bool rtl=rows[i].LayoutDirection==LayoutDirection.Rtl;
            int start=rtl?origin[0]+text.Width:origin[0];
            labelEdge??=start;
            RequireDesktop(Math.Abs(start-labelEdge.Value)<=1 && text.Width>0 && text.Height>0,"The label is misaligned with the icon gutter: "+caption);
            var icon=WalkDesktopViews(rows[i]).OfType<ImageView>().Single();
            var gutter=(ViewGroup)icon.Parent!;
            bool verticalRule=Enumerable.Range(0,gutter.ChildCount).Select(gutter.GetChildAt)
                .Any(v=>v!=null && v!=icon && v.Width>0 && v.Width<=Dp(2) && v.Height>=rows[i].Height-1);
            RequireDesktop(gutter.Width==Dp(32) && verticalRule,"Incorrect icon gutter width or vertical divider for "+caption);
            if(commands[i] is { } command)
            {
                using var baseline=GetDrawable(DesktopMenuIcons.ForCommand(command)) as BitmapDrawable;
                var actual=(icon.Drawable as BitmapDrawable)?.Bitmap;
                RequireDesktop(icon.Width==Dp(16) && icon.Height==Dp(16) && actual!=null && baseline?.Bitmap!=null &&
                    actual.SameAs(baseline.Bitmap),"The icon differs from the desktop original for "+caption);
            }
            else RequireDesktop(icon.Drawable==null,"Delete Current Circuit should have an empty icon gutter.");
            string? key=i switch { 5=>"Ctrl+F",7=>"Ctrl+T",8=>"Ctrl+W",_=>null };
            var shortcuts=labels.Where(v=>v.Text?.StartsWith("Ctrl+",StringComparison.Ordinal)==true).ToArray();
            if(key==null) RequireDesktop(shortcuts.Length==0,"Unexpected keyboard shortcut for "+caption);
            else
            {
                var shortcut=shortcuts.Single(); var position=new int[2]; shortcut.GetLocationOnScreen(position);
                int end=rtl?position[0]:position[0]+shortcut.Width;
                shortcutEdge??=end;
                bool separate=rtl?position[0]+shortcut.Width<=origin[0]+1:origin[0]+text.Width<=position[0]+1;
                RequireDesktop(shortcut.Text==key && Math.Abs(end-shortcutEdge.Value)<=1 && separate,
                    "The shortcut is incorrect or overlaps the label for "+caption);
            }
        }
    }

    private async Task ChooseDesktopCommand(string heading,string command)
    {
        var spec=DesktopMenuReference.Single(menu=>menu.Heading==heading);
        var (_,rows)=await OpenDesktopRows(heading,spec.Rows);
        await ClickMenuRow(rows[Array.IndexOf(spec.Rows,command)]);
    }

    private async Task<(View Popup,View[] Rows)> OpenDesktopRows(string heading,string[] expected)
    {
        var anchor=DesktopControl(heading);
        RevealDesktopControl(anchor);
        RequireDesktop(anchor.PerformClick(),"Could not open the menu "+heading);
        var result=await FindDesktopRows(MenuCaptions(BuildDesktopMenu(heading),expected));
        RequireDesktop(anchor.Selected,"The open menu heading is not selected: "+heading);
        return result;
    }

    private static string[] MenuCaptions(IReadOnlyList<DesktopMenuEntry> entries,string[] expected)
    {
        RequireDesktop(entries.Select(e=>e.IsDivider?"|":e.Label).SequenceEqual(expected),
            "The command order or grouping differs from the desktop menu.");
        return entries.Select(e=>e.IsDivider?"|":e.DisplayLabel).ToArray();
    }

    private async Task<(View Popup,View[] Rows)> FindDesktopRows(string[] expected)
    {
        string[] actual=[];
        for(int frame=0;frame<32;frame++)
        {
            await Task.Delay(25);
            if(navigationPopup is not {IsShowing:true,ContentView:{ } root} || root.Tag?.ToString()!="desktop-menu-popup")continue;
            var rows=WalkDesktopViews(root).Where(view=>(view.Tag?.ToString() is "desktop-menu-row" or "desktop-menu-divider") &&
                view.ContentDescription!=UiLanguage.Text("Back")).ToArray();
            actual=rows.Select(v=>v.Tag?.ToString()=="desktop-menu-divider"?"|":v.ContentDescription??"").ToArray();
            if(!expected.SequenceEqual(actual) || rows.Any(v=>v.Height==0))continue;
            for(int i=0;i<rows.Length;i++)
            {
                if(expected[i]=="|")RequireDesktop(rows[i].Height<rows[0].Height && rows[i].Width>rows[i].Height,"The menu divider is not a horizontal line.");
            }
            var viewport=WalkDesktopViews(root).OfType<ScrollView>().First();
            var bounds=new int[2]; viewport.GetLocationOnScreen(bounds);
            using var screen=new Rect(); Window!.DecorView.GetWindowVisibleDisplayFrame(screen);
            RequireDesktop(viewport.Width>0 && viewport.Height>0 && bounds[0]>=screen.Left-Dp(2) &&
                bounds[0]+viewport.Width<=screen.Right+Dp(2) && bounds[1]>=screen.Top-Dp(2) &&
                bounds[1]+viewport.Height<=screen.Bottom+Dp(2),"The menu extends beyond the visible window.");
            return (root,rows);
        }
        throw new InvalidOperationException("Unexpected menu order or grouping. Displayed items: "+string.Join(" · ",actual));
    }

    private static async Task ClickMenuRow(View row)
    {
        RevealDesktopControl(row);
        await Task.Delay(32);
        using var visible=new Rect();
        RequireDesktop(row.Enabled && row.GetGlobalVisibleRect(visible) && !visible.IsEmpty,"The menu item is not clickable: "+row.ContentDescription);
        var window=row.RootView!;
        var rootPosition=new int[2]; window.GetLocationInWindow(rootPosition);
        var rowPosition=new int[2]; row.GetLocationInWindow(rowPosition);
        TapDesktopView(window,rowPosition[0]-rootPosition[0]+row.Width/2f,rowPosition[1]-rootPosition[1]+row.Height/2f);
        await Task.Delay(40);
    }


    private async Task CheckMenuDismissOnCanvas()
    {
        var anchor=DesktopControl("Help");
        var (popup,_)=await OpenDesktopRows("Help",DesktopMenuReference[4].Rows);
        var origin=new int[2]; canvas.GetLocationOnScreen(origin);
        var menuOrigin=new int[2]; popup.GetLocationOnScreen(menuOrigin);
        using var menuBounds=new Rect(menuOrigin[0],menuOrigin[1],menuOrigin[0]+popup.Width,menuOrigin[1]+popup.Height);
        int margin=Dp(4); menuBounds.Inset(-margin,-margin);
        var points=from y in new[]{.85f,.5f,.15f} from x in new[]{.65f,.25f,.9f}
            select (X:origin[0]+(int)(canvas.Width*x),Y:origin[1]+(int)(canvas.Height*y));
        var target=points.First(p=>!menuBounds.Contains(p.X,p.Y));
        string before=document.Xml.ToString();
        try
        {
            RequireDesktop(popup.HasWindowFocus && DesktopWorkspaceChecks.Match(Intent)!=null,"The menu under test is not in the foreground.");
            await Task.Run(()=>
            {
                using var instrumentation=new global::Android.App.Instrumentation();
                long down=SystemClock.UptimeMillis();
                foreach(var action in new[]{MotionEventActions.Down,MotionEventActions.Up})
                {
                    using var ev=MotionEvent.Obtain(down,SystemClock.UptimeMillis(),action,target.X,target.Y,0)!;
                    ev.SetSource(InputSourceType.Touchscreen);
                    instrumentation.SendPointerSync(ev);
                }
            });
            await WaitForRuntimeLayout(canvas);
            RequireDesktop(navigationPopup==null && !anchor.Selected && tool==CanvasTool.Place &&
                document.Xml.ToString()==before,"Tapping the canvas outside the menu did not dismiss it cleanly or placed a component.");
        }
        finally { CloseDesktopMenu(); }
    }

    private void CheckPowerShortcut()
    {
        CurrentFocus?.ClearFocus();
        foreach(bool turnOn in new[]{true,false})
        {
            long downTime=SystemClock.UptimeMillis();
            bool Send(KeyEventActions action,int repeat=0)
            {
                using var key=new KeyEvent(downTime,SystemClock.UptimeMillis(),action,Keycode.W,repeat,MetaKeyStates.CtrlOn);
                return DispatchKeyEvent(key);
            }
            RequireDesktop(Send(KeyEventActions.Down) && (simulation!=null)==turnOn,"Ctrl+W did not switch the power.");
            var after=simulation;
            Send(KeyEventActions.Down,1);
            Send(KeyEventActions.Up);
            RequireDesktop(ReferenceEquals(after,simulation),"Holding or releasing Ctrl+W switched the power a second time.");
        }
    }


    // App-only dialogs are reachable through the same Tools long press an Android user performs.
    private async Task ChooseAndroidTool(string group,string command)
    {
        var tools=DesktopControl("Tools");
        RevealDesktopControl(tools);
        RequireDesktop(tools.PerformLongClick(),"Long-pressing Tools did not open Android tools.");
        await ChooseVisibleDialogItem(group);
        await ChooseVisibleDialogItem(command);
    }

    private async Task ChooseVisibleDialogItem(string label)
    {
        for(int frame=0;frame<40;frame++)
        {
            await Task.Delay(25);
            foreach(var root in WindowInspector.GlobalWindowViews.Reverse())
            {
                if(!root.HasWindowFocus || root==Window!.DecorView)continue;
                foreach(var list in WalkDesktopViews(root).OfType<ListView>())
                {
                    int index=Enumerable.Range(0,list.Count).FirstOrDefault(i=>list.GetItemAtPosition(i)?.ToString()==UiLanguage.Text(label),-1);
                    if(index<0)continue;
                    list.SetSelection(index);
                    await WaitForRuntimeLayout(list);
                    var row=list.GetChildAt(index-list.FirstVisiblePosition);
                    RequireDesktop(row!=null && list.PerformItemClick(row,index,list.GetItemIdAtPosition(index)),
                        "The list item is not clickable: "+label);
                    return;
                }
            }
        }
        throw new InvalidOperationException("The list does not show the command "+label);
    }

    private static IEnumerable<View> WalkDesktopViews(View view)
    {
        yield return view;
        if(view is not ViewGroup group) yield break;
        for(int i=0;i<group.ChildCount;i++)
            foreach(var child in WalkDesktopViews(group.GetChildAt(i)!)) yield return child;
    }
}
#endif
