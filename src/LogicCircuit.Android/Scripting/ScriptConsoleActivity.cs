// SPDX-License-Identifier: GPL-3.0-only
using Android.App;
using Android.Content;
using Android.Content.PM;
using Configuration = Android.Content.Res.Configuration;
using Android.Graphics;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;
using System.Text;
using Path = System.IO.Path;

namespace LogicCircuit.AndroidPilot;

[Activity(Label = "IronPython Console", Exported = false, Process = ":python",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden |
        ConfigChanges.Locale | ConfigChanges.LayoutDirection,
    Theme = "@android:style/Theme.Material.Light")]
public sealed class ScriptConsoleActivity : LocalizedActivity {
    private const int OpenRequest=72, SaveRequest=73, ExportRequest=74, OutputLimit=32000;
    private const string InitialScript = "print(project.Name)\nprint(list(project.SheetNames))\nif tester is not None:\n    print(list(tester.InputNames), list(tester.OutputNames))\n    print(tester.Evaluate())";
    private readonly StringBuilder pending = new();
    private EditText source = null!;
    private TextView output = null!, outputLabel = null!;
    private ScrollView outputScroll = null!;
    private Button run = null!,stop = null!,open = null!,saveAs = null!;
    private AlertDialog? inputDialog, exportDialog;
    private Handler ui = null!;
    private PythonSession? session;
    private string snapshot = "";
    private string outputDirectory = "";
    private string? exportFile;
    private bool running, closing, outputScheduled;

    public static void Open(Activity parent,CircuitDocument document) {
        string dir=Path.Combine(parent.CacheDir!.AbsolutePath,"python-projects");
        Directory.CreateDirectory(dir);
        foreach(var f in Directory.EnumerateFiles(dir)) {
            if(File.GetLastWriteTimeUtc(f)<DateTime.UtcNow.AddDays(-7)) File.Delete(f);
        }
        string id=Guid.NewGuid().ToString("N");
        string file=Path.Combine(dir,id+".CircuitProject");
        try {
            using (var stream=File.Create(file)) document.Save(stream);
            using var intent=new Intent(parent,typeof(ScriptConsoleActivity));
            intent.PutExtra("snapshot",id);
            parent.StartActivity(intent);
        } catch { File.Delete(file); throw; }
    }

    protected override void OnCreate(Bundle? state) {
        base.OnCreate(state);
        if(!Guid.TryParseExact(Intent?.GetStringExtra("snapshot"),"N",out Guid id)) { Finish(); return; }
        snapshot=Path.Combine(CacheDir!.AbsolutePath,"python-projects",id.ToString("N")+".CircuitProject");
        outputDirectory=Path.Combine(FilesDir!.AbsolutePath,"python-output");
        Directory.CreateDirectory(outputDirectory);
        System.Environment.CurrentDirectory=outputDirectory;
        exportFile=state?.GetString("exportFile");
        ui=new Handler(Looper.MainLooper!);
        var layout=new LinearLayout(this){Orientation=Orientation.Vertical};
        int pad=(int)(10*Resources!.DisplayMetrics!.Density);
        layout.SetPadding(pad,pad,pad,pad);
        var bar=new LinearLayout(this){Orientation=Orientation.Horizontal};
        layout.AddView(bar);
        Button AddButton(Action action) {
            var b=new Button(this);
            b.SetPadding(0,0,0,0); b.SetMinWidth(0); b.SetMinimumWidth(0);
            b.Click+=(_,_)=>action();
            bar.AddView(b,new LinearLayout.LayoutParams(0,-2,1)); return b;
        }
        run=AddButton(Execute);
        stop=AddButton(EndSession);stop.Enabled=false;
        open=AddButton(()=>ChooseFile(false));
        saveAs=AddButton(()=>ChooseFile(true));
        source=new EditText(this){Gravity=GravityFlags.Top|GravityFlags.Start,
            InputType=InputTypes.ClassText|InputTypes.TextFlagMultiLine|InputTypes.TextFlagNoSuggestions,
            Typeface=Typeface.Monospace, TextSize=15};
        source.SetHorizontallyScrolling(true);
        source.Text=File.Exists(snapshot+".py") ? File.ReadAllText(snapshot+".py") : InitialScript;
        layout.AddView(source,new LinearLayout.LayoutParams(-1,0,1));
        outputLabel=new TextView(this){TextSize=14,Typeface=Typeface.Monospace};
        layout.AddView(outputLabel,new LinearLayout.LayoutParams(-1,-2));
        outputScroll=new ScrollView(this);
        output=new TextView(this){TextSize=14,Typeface=Typeface.Monospace};
        output.SetTextIsSelectable(true);
        outputScroll.AddView(output);
        layout.AddView(outputScroll,new LinearLayout.LayoutParams(-1,0,1));
        SetContentView(layout);
        UpdateLanguage();
        layout.FocusableInTouchMode=true; layout.RequestFocus();
    }

    public override void OnConfigurationChanged(Configuration newConfig) {
        base.OnConfigurationChanged(newConfig);
        if(outputLabel==null) return;
        UpdateLanguage();
        InvalidateOptionsMenu();
    }

    private void UpdateLanguage() {
        Title=UiLanguage.Text("IronPython Console");
        run.Text=UiLanguage.Text("Run");
        stop.Text=UiLanguage.Text("Stop");
        open.Text=UiLanguage.Text("Open");
        saveAs.Text=UiLanguage.Text("Save As");
        source.Hint=UiLanguage.Text("Python script");
        outputLabel.Text=UiLanguage.Text("Output");
        if(inputDialog?.IsShowing==true) {
            inputDialog.SetTitle(UiLanguage.Text("Script Input"));
            inputDialog.GetButton((int)DialogButtonType.Positive)!.Text=UiLanguage.Text("Submit");
            inputDialog.GetButton((int)DialogButtonType.Negative)!.Text=UiLanguage.Text("End Input");
        }
        if(exportDialog?.IsShowing==true) exportDialog.SetTitle(UiLanguage.Text("Export Output File"));
    }

    private void Execute() {
        if(running||closing) return;
        string code=source.Text??"";
        if(string.IsNullOrWhiteSpace(code)) return;
        running=true;run.Enabled=false;stop.Enabled=true;
        Append("▶\n");
        _=Task.Run(()=>{
            try {
                if(session==null) {
                    using var projectFile=File.OpenRead(snapshot);
                    var doc=CircuitDocument.Load(projectFile);
                    session=new PythonSession(StandardLibrary(),doc,new ConsoleInputStream(ReadLine),new ConsoleOutputStream(Append),Append);
                }
                session.Execute(code);
            } catch(Exception ex) { Append(ex.ToString()+"\n"); }
            finally {
                ui.Post(()=>{
                    if(closing) return;
                    running=false;run.Enabled=true;stop.Enabled=false;
                    Append(UiLanguage.Text("Finished")+"\n");
                });
            }
        });
    }

    private string StandardLibrary() {
        string cache=Path.Combine(CacheDir!.AbsolutePath,"IPyLib-3.4.2-6555210E.zip");
        if(File.Exists(cache)) return cache;
        string temp=cache+"."+Guid.NewGuid().ToString("N");
        try {
            using (var asset=Assets!.Open("python/IPyLib.zip"))
            using (var outputFile=File.Create(temp)) asset.CopyTo(outputFile);
            File.Move(temp,cache,true); return cache;
        } finally { File.Delete(temp); }
    }

    private void Append(string text) {
        lock(pending) {
            if(closing) return;
            if(text.Length>OutputLimit) text=text[^OutputLimit..];
            pending.Append(text);
            if(pending.Length>OutputLimit) pending.Remove(0,pending.Length-OutputLimit);
            if(outputScheduled) return;
            outputScheduled=true;
        }
        ui.PostDelayed(FlushOutput,50);
    }

    private void FlushOutput() {
        string part;
        lock(pending) { part=pending.ToString();pending.Clear();outputScheduled=false; }
        if(closing) return;
        string text=output.Text+part;
        output.Text=text.Length>OutputLimit ? text[^OutputLimit..] : text;
        outputScroll.Post(()=>outputScroll.FullScroll(FocusSearchDirection.Down));
    }

    private string? ReadLine() {
        var reply=new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        ui.Post(()=>{
            if(closing||IsFinishing) {reply.TrySetResult(null);return;}
            var line=new EditText(this);
            line.SetSingleLine(true);
            var dialog=new AlertDialog.Builder(this)!.SetTitle(UiLanguage.Text("Script Input"))!.SetView(line)!
                .SetPositiveButton(UiLanguage.Text("Submit"),(_,_)=>reply.TrySetResult(line.Text??""))!
                .SetNegativeButton(UiLanguage.Text("End Input"),(_,_)=>reply.TrySetResult(null))!.Create()!;
            dialog.CancelEvent+=(_,_)=>reply.TrySetResult(null);
            inputDialog=dialog;
            dialog.DismissEvent+=(_,_)=>{ if(ReferenceEquals(inputDialog,dialog)) inputDialog=null; };
            dialog.Show();
        });
        return reply.Task.GetAwaiter().GetResult();
    }

    public override bool OnCreateOptionsMenu(IMenu? menu) {
        menu?.Add(0,1,0,UiLanguage.Text("Export Output File..."));
        menu?.Add(0,2,1,UiLanguage.Text("Clear Output"));
        return true;
    }

    public override bool OnOptionsItemSelected(IMenuItem item) {
        if(item.ItemId==2) {lock(pending) pending.Clear();output.Text="";return true;}
        if(item.ItemId!=1) return base.OnOptionsItemSelected(item);
        string[] files=Directory.GetFiles(outputDirectory).OrderBy(Path.GetFileName).ToArray();
        if(files.Length==0) {Append(UiLanguage.Text("There are no script output files to export.")+"\n");return true;}
        var dialog=new AlertDialog.Builder(this)!.SetTitle(UiLanguage.Text("Export Output File"))!
            .SetItems(files.Select(f=>Path.GetFileName(f)!).ToArray(),(_,e)=>{
                exportFile=files[e.Which];
                using var intent=new Intent(Intent.ActionCreateDocument);
                intent.AddCategory(Intent.CategoryOpenable);
                intent.SetType("application/octet-stream");
                intent.PutExtra(Intent.ExtraTitle,Path.GetFileName(exportFile));
                StartActivityForResult(intent,ExportRequest);
            })!.Create()!;
        exportDialog=dialog;
        dialog.DismissEvent+=(_,_)=>{ if(ReferenceEquals(exportDialog,dialog)) exportDialog=null; };
        dialog.Show();
        return true;
    }

    protected override void OnSaveInstanceState(Bundle outState) {
        base.OnSaveInstanceState(outState);
        outState.PutString("exportFile",exportFile);
    }

    private void ChooseFile(bool save) {
        using var intent=new Intent(save?Intent.ActionCreateDocument:Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(save?"text/plain":"*/*");
        if(save) intent.PutExtra(Intent.ExtraTitle,"circuit.py");
        StartActivityForResult(intent,save?SaveRequest:OpenRequest);
    }

    protected override async void OnActivityResult(int request,Result result,Intent? data) {
        base.OnActivityResult(request,result,data);
        if(result!=Result.Ok||data?.Data==null) return;
        try {
            if(request==OpenRequest) {
                using var stream=ContentResolver!.OpenInputStream(data.Data)??throw new IOException(UiLanguage.Text("Could not read the selected file."));
                using var reader=new StreamReader(stream,Encoding.UTF8,true);
                var buffer=new char[4096];var script=new StringBuilder();
                int count;
                while((count=await reader.ReadAsync(buffer.AsMemory()))>0) {
                    if(script.Length+count>1024*1024) throw new IOException(UiLanguage.Text("Scripts can contain up to 1,048,576 characters."));
                    script.Append(buffer,0,count);
                }
                source.Text=script.ToString();
            } else if(request==SaveRequest) {
                using var stream=ContentResolver!.OpenOutputStream(data.Data,"wt")??throw new IOException(UiLanguage.Text("Could not write to the selected file."));
                using var writer=new StreamWriter(stream,new UTF8Encoding(false)); await writer.WriteAsync(source.Text);
            } else if(request==ExportRequest && exportFile!=null) {
                using var original=File.OpenRead(exportFile);
                using var stream=ContentResolver!.OpenOutputStream(data.Data,"wt")??throw new IOException(UiLanguage.Text("Could not write to the selected file."));
                await original.CopyToAsync(stream);
                exportFile=null;
            }
        } catch(Exception ex) { Append(ex.Message+"\n"); }
    }

    protected override void OnPause() {
        if(!string.IsNullOrEmpty(snapshot)&&!closing&&source!=null) {
            try {
                File.WriteAllText(snapshot+".py.new",source.Text??"");
                File.Move(snapshot+".py.new",snapshot+".py",true);
            } catch(IOException) { }
        }
        base.OnPause();
    }

    private void EndSession() {
        if(closing) return;
        closing=true;
        Finish();
        // Each console owns the secondary process; killing it also stops uncooperative scripts and user-created threads.
        if(global::Android.App.Application.ProcessName?.EndsWith(":python",StringComparison.Ordinal)==true)
            ui.PostDelayed(()=>global::Android.OS.Process.KillProcess(global::Android.OS.Process.MyPid()),100);
    }

    protected override void OnDestroy() {
        if(IsFinishing && !string.IsNullOrEmpty(snapshot)) {
            try { File.Delete(snapshot); File.Delete(snapshot+".py"); File.Delete(snapshot+".py.new"); } catch(IOException) { }
            if(!closing) EndSession();
        }
        base.OnDestroy();
    }
}
