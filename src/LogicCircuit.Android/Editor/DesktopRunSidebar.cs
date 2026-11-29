// SPDX-License-Identifier: GPL-3.0-only
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;
using System.Globalization;
using Instance = LogicCircuit.Editor.CircuitSimulation.Instance;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity {
    private View editSidebar=null!;
    private RuntimePanel runSidebar=null!;
    private TextView sidebarCaption=null!, frequencyCaption=null!, frequencyValue=null!, actualFrequency=null!, cpuWarning=null!;
    private ListView runTree=null!;
    private SeekBar requestedFrequency=null!;
    private CheckBox maximumSpeed=null!;
    private RunTreeAdapter runRows=null!;
    private CircuitSimulation? treeSession;
    private Instance? selectedRunRow;
    private readonly HashSet<Instance> expandedRuns=new();
    private CircuitSheet VisibleSheet => simulation?.CurrentInstance.Sheet ?? Sheet;
    private int ClockFrequency => int.TryParse(document.GetProperty("Frequency"),out var hz)?Math.Clamp(hz,1,50):10;
    private bool RunAtMaximum => document.GetProperty("IsMaximumSpeed","false") is "1" ||
        bool.TryParse(document.GetProperty("IsMaximumSpeed"),out bool value) && value;

    private View BuildRunAndEditSidebar() {
        var pages=new FrameLayout(this);
        editSidebar=BuildDesktopPalette();
        pages.AddView(editSidebar,new FrameLayout.LayoutParams(-1,-1));
        runSidebar=new RuntimePanel(this) { Orientation=Orientation.Vertical,Visibility=ViewStates.Gone };
        runTree=new ListView(this){ Divider=null,DividerHeight=0};
        runTree.SetBackgroundColor(CatalogFill);
        runRows=new RunTreeAdapter(this);runTree.Adapter=runRows;
        runSidebar.AddView(runTree,new LinearLayout.LayoutParams(-1,-2));
        var settings=new LinearLayout(this){Orientation=Orientation.Vertical};
        settings.SetPadding(Dp(3),0,Dp(3),Dp(3));
        var rule=new View(this);rule.SetBackgroundColor(Outline);
        settings.AddView(rule,new LinearLayout.LayoutParams(-1,Dp(1)));
        var line=new LinearLayout(this){Orientation=Orientation.Horizontal};line.SetGravity(GravityFlags.CenterVertical);
        frequencyCaption=Label("",12,Ink);
        line.AddView(frequencyCaption,new LinearLayout.LayoutParams(-2,-2));
        var range=new LinearLayout(this){Orientation=Orientation.Horizontal};range.SetGravity(GravityFlags.CenterVertical);
        requestedFrequency=new SeekBar(this){Max=49};
        requestedFrequency.SetPadding(Dp(7),0,Dp(7),0);
        requestedFrequency.ProgressChanged+=(_,e)=>{
            if(e.FromUser && simulation!=null) SetRunClockSetting("Frequency",(e.Progress+1).ToString(CultureInfo.InvariantCulture));
        };
        range.AddView(requestedFrequency,new LinearLayout.LayoutParams(0,Dp(36),1));
        frequencyValue=Label("",12,Ink);range.AddView(frequencyValue,new LinearLayout.LayoutParams(-2,-1));
        line.AddView(range,new LinearLayout.LayoutParams(0,-2,1));settings.AddView(line,new LinearLayout.LayoutParams(-1,-2));
        // Stack the slider under its caption when the user narrows the splitter.
        settings.LayoutChange+=(_,e)=>{
            bool narrow=e.Right-e.Left<Dp(158);
            var orientation=narrow?Orientation.Vertical:Orientation.Horizontal;
            if(line.Orientation==orientation)return;
            line.Orientation=orientation;
            range.LayoutParameters=new LinearLayout.LayoutParams(narrow?-1:0,-2,narrow?0:1);
        };
        maximumSpeed=new CheckBox(this){TextSize=12};
        maximumSpeed.SetTextColor(Ink);maximumSpeed.SetPadding(0,0,0,0);
        maximumSpeed.CheckedChange+=(_,e)=>{
            if(simulation!=null && e.IsChecked!=RunAtMaximum)
                SetRunClockSetting("IsMaximumSpeed",e.IsChecked?"true":"false");
        };
        settings.AddView(maximumSpeed,new LinearLayout.LayoutParams(-1,-2));
        cpuWarning=Label("",11,Ink);
        cpuWarning.SetPadding(Dp(8),0,0,0);settings.AddView(cpuWarning,new LinearLayout.LayoutParams(-1,-2));
        actualFrequency=Label("",12,Ink);
        actualFrequency.SetPadding(Dp(3),Dp(3),0,Dp(3));
        settings.AddView(actualFrequency,new LinearLayout.LayoutParams(-1,-2));
        var scroll=new ScrollView(this);
        scroll.AddView(settings,new ScrollView.LayoutParams(-1,-2));
        runSidebar.AddView(scroll,new LinearLayout.LayoutParams(-1,-2));
        pages.AddView(runSidebar,new FrameLayout.LayoutParams(-1,-1));
        RefreshRunLabels();
        return pages;
    }

    private void RefreshRunLabels()
    {
        runTree.ContentDescription=UiLanguage.Text("Running circuit instances");
        frequencyCaption.Text=UiLanguage.Key("TitleFrequency","Frequency:");
        requestedFrequency.ContentDescription=UiLanguage.Text("Frequency");
        maximumSpeed.Text=UiLanguage.Key("TitleIsMaximumSpeed1","Run at maximum speed");
        maximumSpeed.ContentDescription=UiLanguage.Text("Maximum speed");
        cpuWarning.Text=UiLanguage.Key("MessageWarning","Warning!")+" "+UiLanguage.Key("TitleIsMaximumSpeed2","High CPU load");
        actualFrequency.ContentDescription=UiLanguage.Text("Actual frequency");
        UpdateActualFrequency(lastMeasuredFrequency);
    }

    private void RefreshLocalizedSidebar()
    {
        if (paletteScroll != null) paletteScroll.ContentDescription=UiLanguage.Text("Component palette");
        BuildPaletteGroups();
        RefreshRunLabels();
        runRows.NotifyDataSetChanged();
        RefreshRunSidebar();
    }

    private sealed class RuntimePanel(MainActivity owner) : LinearLayout(owner) {
        protected override void OnMeasure(int widthMeasureSpec,int heightMeasureSpec) {
            if(ChildCount==2 && MeasureSpec.GetMode(heightMeasureSpec)!=MeasureSpecMode.Unspecified) {
                int height=MeasureSpec.GetSize(heightMeasureSpec),width=MeasureSpec.GetSize(widthMeasureSpec);
                var tree=GetChildAt(0)!;var options=(ScrollView)GetChildAt(1)!;
                var body=options.GetChildAt(0)!;
                body.Measure(MeasureSpec.MakeMeasureSpec(width,MeasureSpecMode.Exactly),MeasureSpec.MakeMeasureSpec(0,MeasureSpecMode.Unspecified));
                int optionsHeight=Math.Min(body.MeasuredHeight,Math.Max(0,height-Math.Min(owner.Dp(37),height/2)));
                options.LayoutParameters!.Height=optionsHeight;
                tree.LayoutParameters!.Height=Math.Max(0,height-optionsHeight);
            }
            base.OnMeasure(widthMeasureSpec,heightMeasureSpec);
        }
    }

    private sealed class RunTreeAdapter(MainActivity owner) : BaseAdapter<string> {
        private readonly List<(Instance node,int depth)> rows=new();
        public override int Count=>rows.Count;
        public override string this[int position]=>rows[position].node.Sheet.Name;
        public override long GetItemId(int position)=>position;
        internal int Rebuild(Instance? root,Instance? current) {
            rows.Clear();
            if(root!=null)Visit(root,0);
            void Visit(Instance node,int depth) {
                rows.Add((node,depth));
                if(owner.expandedRuns.Contains(node))
                    foreach(var child in node.Children)Visit(child,depth+1);
            }
            NotifyDataSetChanged();
            return rows.FindIndex(row=>ReferenceEquals(row.node,current));
        }
        public override View GetView(int position,View? recycled,ViewGroup? parent) {
            var row=recycled as RunRow ?? new RunRow(owner);
            row.Bind(rows[position].node,rows[position].depth);
            return row;
        }
    }

    private sealed class RunRow : LinearLayout {
        private readonly MainActivity owner;
        private readonly TextView disclosure,name;
        private readonly PaletteGlyphView glyph;
        private Instance? node;
        public RunRow(MainActivity owner) : base(owner) {
            this.owner=owner;Orientation=Orientation.Horizontal;SetGravity(GravityFlags.CenterVertical);
            LayoutParameters=new AbsListView.LayoutParams(-1,owner.Dp(36));
            disclosure=owner.Label("",14,Ink);disclosure.Gravity=GravityFlags.Center;
            AddView(disclosure,new LinearLayout.LayoutParams(owner.Dp(22),-1));
            glyph=new PaletteGlyphView(owner,()=>node!.Sheet.PreviewSymbol());
            AddView(glyph,new LinearLayout.LayoutParams(owner.Dp(34),owner.Dp(30)));
            name=owner.Label("",12,Ink);name.SetSingleLine(true);name.Ellipsize=global::Android.Text.TextUtils.TruncateAt.End;
            name.SetPadding(owner.Dp(4),0,0,0);
            AddView(name,new LinearLayout.LayoutParams(0,-1,1));
            Clickable=Focusable=true;
            Click+=(_,_)=>{if(node!=null)owner.OpenRunningInstance(node);};
            disclosure.Click+=(_,_)=>{
                if(node==null || node.Children.Count==0)return;
                if(!owner.expandedRuns.Remove(node))owner.expandedRuns.Add(node);
                owner.RebuildRunTree(false);
            };
        }
        internal void Bind(Instance inst,int depth) {
            if(node?.Sheet.Id!=inst.Sheet.Id){node=inst;glyph.UpdateSymbol();} else node=inst;
            var point=inst.Symbol?.Position;
            string coords=point is GridPoint p ? $" ({p.X}, {p.Y})" : "";
            string notation=inst.Sheet.GetProperty("Notation");
            name.Text=(string.IsNullOrEmpty(notation)?inst.Sheet.Name:notation)+coords;
            TooltipText=inst.Sheet.Name+coords;
            ContentDescription=string.Format(UiLanguage.Text("Running instance {0}"),inst.Sheet.Name+coords);
            bool open=owner.expandedRuns.Contains(inst),any=inst.Children.Count!=0;
            disclosure.Text=any?(open?"▾":"▸"):"";
            disclosure.Clickable=disclosure.Focusable=any;
            disclosure.ContentDescription=any?string.Format(UiLanguage.Text(open?"Collapse {0}":"Expand {0}"),inst.Sheet.Name):null;
            SetPadding(owner.Dp(Math.Min(7,depth)*9),0,0,0);
            bool selected=inst==owner.simulation?.CurrentInstance;
            Background=owner.Rectangle(selected?CurrentSheetFill:CatalogFill,selected?CurrentSheetOutline:null);
            Selected=selected;
        }
    }

    private void RebuildRunTree(bool scrollToCurrent) {
        int index=runRows.Rebuild(simulation?.RootInstance,simulation?.CurrentInstance);
        runSidebar.RequestLayout();
        if(scrollToCurrent && index>=0 && (index<runTree.FirstVisiblePosition || index>runTree.LastVisiblePosition))
            runTree.SetSelection(index);
    }
    private void ShowActiveCircuitBrowser() {
        if(simulation==null){SheetMenu();return;}
        if(!projectPaneVisible)ToggleProjectPane();
        RebuildRunTree(true);
        runTree.RequestFocus();
    }
    private void OpenRunningInstance(Instance instance) {
        var session=simulation;
        if(session==null || busy)return;
        canvas.CancelRuntimeTouch();
        if(!ReferenceEquals(session,simulation) || !session.SelectInstance(instance))return;
        devices.SetAudio(resumed && session.SoundActive);
        RefreshScene();
        instruments.Sample(document,instance.Sheet.Id,session);
    }
    private void RefreshRunSidebar() {
        bool running=simulation!=null;
        editSidebar.Visibility=running?ViewStates.Gone:ViewStates.Visible;
        runSidebar.Visibility=running?ViewStates.Visible:ViewStates.Gone;
        string caption=running?UiLanguage.Key("TitleRunningCircuit","Running Circuit"):UiLanguage.Key("CommandCircuitProject","Project");
        sidebarCaption.Text=sidebarCaption.ContentDescription=caption;
        sidebarCaption.TooltipText=string.Format(UiLanguage.Text("Collapse {0}"),caption);
        projectTab.Text=caption+" ›";
        projectTab.ContentDescription=caption;
        projectTab.TooltipText=string.Format(UiLanguage.Text("Show {0}"),caption);
        if(treeSession!=simulation) {
            expandedRuns.Clear();
            if(running)expandedRuns.Add(simulation!.RootInstance);
            treeSession=simulation;selectedRunRow=null;
            if(!running)RebuildRunTree(false);
        }
        if(!running)return;
        if(selectedRunRow!=simulation!.CurrentInstance) {
            selectedRunRow=simulation.CurrentInstance;
            for(Instance? node=selectedRunRow;node!=null;node=node.Parent)expandedRuns.Add(node);
            RebuildRunTree(true);
        }
        frequencyValue.Text=ClockFrequency.ToString(CultureInfo.InvariantCulture);
        requestedFrequency.Progress=ClockFrequency-1;
        maximumSpeed.Checked=RunAtMaximum;
    }

    private bool clockSettingsEdited;
    private Java.Lang.Runnable? pendingClockDraft;
    private long frequencyStarted,frequencyTicks;
    private void SetRunClockSetting(string key,string value) {
        if(simulation==null || document.GetProperty(key)==value)return;
        if(!clockSettingsEdited) {
            Remember(undo,CaptureHistory());
            redo.Clear();clockSettingsEdited=true;
        }
        document.SetProjectProperty(key,value);revision=++nextRevision;
        pendingClockDraft ??= new Java.Lang.Runnable(FlushClockSettings);
        clockHandler.RemoveCallbacks(pendingClockDraft);clockHandler.PostDelayed(pendingClockDraft,350);
        RefreshControls();ScheduleClock();
    }
    private void FlushClockSettings() {
        if(pendingClockDraft==null)return;
        clockHandler.RemoveCallbacks(pendingClockDraft);pendingClockDraft=null;
        SaveDraft();
    }
    private double lastMeasuredFrequency;
    private void UpdateActualFrequency(double hz) {
        lastMeasuredFrequency=hz;
        string value=hz.ToString("0.0",CultureInfo.CurrentUICulture);
        actualFrequency.Text=UiLanguage.Key("TitleActualFrequency","Actual frequency:")+" "+value;
        actualFrequency.StateDescription=value+" Hz";
    }
    private void ResetFrequencyMeter() {
        frequencyStarted=0;frequencyTicks=0;
        if(actualFrequency!=null) UpdateActualFrequency(0);
    }
    private void CountClockTicks(int ticks) {
        long now=SystemClock.ElapsedRealtime();
        if(frequencyStarted==0)frequencyStarted=now;
        frequencyTicks+=ticks;
        long elapsed=now-frequencyStarted;
        if(elapsed<500)return;
        double hz=500.0*frequencyTicks/elapsed;
        UpdateActualFrequency(hz);
        frequencyStarted=now;frequencyTicks=0;
    }
}
