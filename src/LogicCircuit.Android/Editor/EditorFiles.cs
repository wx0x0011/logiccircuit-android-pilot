// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using Android.App;
using Android.Content;
using Android.Views;
using AndroidUri = Android.Net.Uri;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private const int PickOpen=1807, PickSave=1808;
    private string? pending;
    private string DraftPath => Path.Combine(FilesDir!.AbsolutePath,"workspace.draft");

    private void SaveDraft()
    {
        try
        {
            string path=DraftPath;
            using (var file=new FileStream(path+".new",FileMode.Create,FileAccess.Write,FileShare.None))
            {
                using(var writer=new BinaryWriter(file,Encoding.UTF8,true))
                {
                    writer.Write("LogicCircuit Android draft 1");
                    writer.Write(sourceUri??"");
                    writer.Write(changed);
                    writer.Write(document.ActiveSheet.Id.ToString());
                    writer.Write(document.ToXml());
                }
                file.Flush(true);
            }
            File.Move(path+".new",path,true);
        }
        catch(Exception ex) { Notify(string.Format(UiLanguage.Text("Could not save the draft. {0}"), ex.Message)); }
    }

    private bool RestoreDraft()
    {
        if(!File.Exists(DraftPath)) return false;
        try
        {
            using var input=File.OpenRead(DraftPath);
            using var reader=new BinaryReader(input,Encoding.UTF8);
            if (reader.ReadString()!="LogicCircuit Android draft 1") throw new InvalidDataException(UiLanguage.Text("Unrecognized draft format."));
            string uri=reader.ReadString();
            bool dirty=reader.ReadBoolean();
            string sheetId=reader.ReadString();
            var value=CircuitDocument.Parse(reader.ReadString());
            if(Guid.TryParse(sheetId,out var id) && value.FindSheet(id) is { } sheet) value.ActiveSheet=sheet;
            document=value;
            sourceUri=uri.Length==0?null:uri;
            revision=nextRevision=dirty?1:0;
            lastSavedRevision=0;
            return true;
        }
        catch
        {
            File.Move(DraftPath,DraftPath+"."+DateTime.UtcNow.Ticks+".bak");
            throw;
        }
    }

    private void RequestReplace(string action)
    {
        if(simulation!=null){StopSimulation();RefreshScene();}
        if(changed)
        {
            new AlertDialog.Builder(this).SetTitle(UiLanguage.Text("Save changes to the current project?"))!
                .SetPositiveButton(UiLanguage.Text("Save"),(_,_)=>{pending=action;Save(false);})!
                .SetNeutralButton(UiLanguage.Text("Discard"),(_,_)=>ContinueReplace(action))!
                .SetNegativeButton(UiLanguage.Text("Cancel"),(_,_)=>{})!.Show();
        }
        else ContinueReplace(action);
    }

    private void ContinueReplace(string action)
    {
        if(action=="exit")
        {
            // A changed revision here means the user chose to discard it in RequestReplace.
            if(changed && File.Exists(DraftPath)) File.Delete(DraftPath);
            Finish();
        }
        else if(action.StartsWith("recent:",StringComparison.Ordinal))
        {
            var uri=AndroidUri.Parse(action["recent:".Length..]);
            if(uri!=null) _=ReadFile(uri);
        }
        else if(action=="open")
        {
            var intent = new Intent(Intent.ActionOpenDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("*/*");
            intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission |
                ActivityFlags.GrantPersistableUriPermission);
            LaunchPicker(intent,PickOpen);
        }
        else if(action=="example") Replace(HalfAdder(),null);
        else if(action is "digital-clock" or "integer-calculator") {
            try { using var stream=Assets!.Open("Examples/"+action+".CircuitProject"); Replace(CircuitDocument.Load(stream),null); }
            catch(Exception ex) { Message(UiLanguage.Text("Could not open example"),ex.Message); }
        }
        else NameDialog(UiLanguage.Text("New Project"),"Circuit Project",name=>Replace(CircuitDocument.New(name),null));
    }

    private void LaunchPicker(Intent intent,int request)
    {
        try { StartActivityForResult(intent,request); }
        catch(Exception ex){pending=null;Message(UiLanguage.Text("Could not open file picker"),ex.Message);}
    }

    private void Save(bool asNew)
    {
        if(!asNew && sourceUri!=null) { _=WriteFile(AndroidUri.Parse(sourceUri)!); return; }
        var create=new Intent(Intent.ActionCreateDocument);
        create.AddCategory(Intent.CategoryOpenable);
        create.SetType("application/octet-stream");
        create.PutExtra(Intent.ExtraTitle,SafeFileName(document.Name)+".CircuitProject");
        create.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission |
            ActivityFlags.GrantPersistableUriPermission);
        LaunchPicker(create,PickSave);
    }

    private static string SafeFileName(string name)
    {
        string result=string.Concat(name.Select(c=>c<' ' || "/\\:*?\"<>|".Contains(c)?'_':c)).TrimEnd('.',' ');
        return string.IsNullOrWhiteSpace(result)?"LogicCircuit":result;
    }

    protected override void OnActivityResult(int requestCode,Result resultCode,Intent? data)
    {
        base.OnActivityResult(requestCode,resultCode,data);
        if(requestCode==PickRichNoteImage) {
            if(resultCode==Result.Ok && data?.Data is { } image) _=InsertPickedNoteImage(image);
            return;
        }
        if (requestCode == PickCircuitLibrary) {
            if (resultCode == Result.Ok && data?.Data is { } uriToImport) _=SelectSubcircuitToImport(uriToImport);
            return;
        }
        if(requestCode is PickMemoryImport or PickMemoryExport) {
            if(resultCode==Result.Ok && data?.Data is { } target) _=TransferMemory(target,requestCode==PickMemoryImport);
            return;
        }
        if(requestCode is not (PickOpen or PickSave)) { instruments?.HandleActivityResult(requestCode,resultCode,data); return; }
        if(resultCode!=Result.Ok || data?.Data==null) {pending=null;return;}
        var uri=data.Data;
        var grant=data.Flags & (ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
        try {ContentResolver!.TakePersistableUriPermission(uri,grant);}
        catch(Java.Lang.SecurityException) { /* Some providers grant access only for this session. */ }
        if(requestCode==PickOpen) _=ReadFile(uri);
        else _=WriteFile(uri);
    }

    private void Busy(bool value)
    {
        busy=value;
        progress.Visibility=value?ViewStates.Visible:ViewStates.Gone;
        ScheduleClock();
    }

    private async Task ReadFile(AndroidUri uri)
    {
        if(busy)return;
        Busy(true);
        try
        {
            var opened=await Task.Run(()=>EditorDocumentIo.Load(ContentResolver!, uri));
            if(IsDestroyed)return;
            Replace(opened,uri.ToString());
            RememberRecent(uri.ToString()!);
            Notify(string.Format(UiLanguage.Text("Opened {0}"), document.Name));
        }
        catch(Exception ex) {if(!IsDestroyed) Message(UiLanguage.Text("Could not open project"),ex.Message);}
        finally {if(!IsDestroyed)Busy(false);}
    }

    private async Task WriteFile(AndroidUri uri)
    {
        if(busy)return;
        Busy(true);
        string? next=pending;
        pending=null;
        bool saved=false;
        try
        {
            StopSimulation();
            RefreshScene();
            SaveDraft();
            using var snapshot=EditorDocumentIo.Snapshot(document);
            await Task.Run(()=>EditorDocumentIo.Write(ContentResolver!, uri, snapshot));
            if(IsDestroyed)return;
            sourceUri=uri.ToString();
            RememberRecent(sourceUri!);
            lastSavedRevision=revision;
            RefreshControls(); SaveDraft();
            saved=true; Notify(string.Format(UiLanguage.Text("Saved {0}"), document.Name));
        }
        catch(Exception ex)
        {
            if(!IsDestroyed)
                new AlertDialog.Builder(this).SetTitle(UiLanguage.Text("Could not save project"))!.SetMessage(ex.Message)!
                    .SetPositiveButton(UiLanguage.Text("Save As..."),(_,_)=>{pending=next;Save(true);})!.SetNegativeButton(UiLanguage.Text("Back to Editor"),(_,_)=>{})!.Show();
        }
        finally {if(!IsDestroyed)Busy(false);}
        if(saved && next!=null && !IsDestroyed) ContinueReplace(next);
    }

    private static CircuitDocument HalfAdder()
    {
        var doc=CircuitDocument.New("Half Adder");
        var s=doc.ActiveSheet;
        doc.RenameSheet(s.Id,"Half Adder");
        var a=s.Add("Button",new(1,3),"A");
        var b=s.Add("Button",new(1,13),"B");
        var xor=s.Add("Xor",new(13,3));
        var and=s.Add("And",new(13,11));
        var sum=s.Add("Probe",new(23,4),"S");
        var carry=s.Add("Probe",new(23,12),"C");
        var pa=CircuitGeometry.Pins(a).First(p=>p.IsOutput).Point;
        var pb=CircuitGeometry.Pins(b).First(p=>p.IsOutput).Point;
        var xi=CircuitGeometry.Pins(xor).Where(p=>!p.IsOutput).ToArray();
        var ai=CircuitGeometry.Pins(and).Where(p=>!p.IsOutput).ToArray();
        void Path(params GridPoint[] points)
        {
            for(int i=1;i<points.Length;i++) if(points[i]!=points[i-1]) s.AddWire(points[i-1],points[i]);
        }
        void Fork(GridPoint from,int x,GridPoint top,GridPoint bottom)
        {
            var tap=new GridPoint(x,from.Y);
            Path(from,tap);
            Path(tap,new(x,top.Y),top);
            Path(tap,new(x,bottom.Y),bottom);
        }
        Fork(pa,8,xi[0].Point,ai[0].Point);
        Fork(pb,10,xi[1].Point,ai[1].Point);
        void Output(CircuitElement gate,CircuitElement probe)
        {
            var from=CircuitGeometry.Pins(gate).First(p=>p.IsOutput).Point;
            var to=CircuitGeometry.Pins(probe).First(p=>!p.IsOutput).Point;
            Path(from,new(20,from.Y),new(20,to.Y),to);
        }
        Output(xor,sum); Output(and,carry);
        return doc;
    }
}
