// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using Android.App;
using Android.Content;
using Android.Text;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private sealed record Part(string Kind,string Title,string Group);
    private static readonly Part[] Parts = {
        new("Button","Button","Input - Output"), new("Constant","Constant","Input - Output"), new("Clock","Clock","Input - Output"),
        new("Probe","Probe","Input - Output"), new("Led","LED","Input - Output"), new("Sensor","Sensor","Input - Output"),
        new("And","AND","Logic Gates"),new("Or","OR","Logic Gates"),new("Xor","XOR","Logic Gates"),
        new("Not","NOT","Logic Gates"),new("Nand","NAND","Logic Gates"),new("Nor","NOR","Logic Gates"),
        new("Xnor","XNOR","Logic Gates"),new("Buffer","Buffer","Logic Gates"),
        new("TriState1","Tri-state (enable below)","Logic Gates"),new("TriState2","Tri-state (enable above)","Logic Gates"),
        new("InputPin","Input Pin","Pins and Buses"),new("OutputPin","Output Pin","Pins and Buses"),new("Splitter","Splitter","Pins and Buses"),
        new("Ram","RAM","Memory and Displays"),new("Rom","ROM","Memory and Displays"),
        new("SevenSegment","7-Segment","Memory and Displays"),new("LedMatrix","LED Matrix","Memory and Displays"),
        new("GraphicsArray","Graphics Array","Memory and Displays"),new("Sound","Sound","Memory and Displays"),new("TextNote","Text Note","Text Notes")
    };
    private static string DisplayKind(string? k) => Parts.FirstOrDefault(p=>p.Kind==k) is {} part ? UiLanguage.Text(part.Title) : UiLanguage.Text(k ?? "Component");

    private void Palette()
    {
        if(simulation!=null)return;
        var groups=Parts.GroupBy(p=>p.Group).Select(group=>(UiLanguage.Text(group.Key),(Action)(()=>Menu(UiLanguage.Text(group.Key),
            group.Select(p=>(UiLanguage.Text(p.Title),(Action)(()=>ChoosePart(p.Kind,null)))).ToList())))).ToList();
        var sheets=document.Sheets.Where(s=>s.Id!=Sheet.Id).ToArray();
        if(sheets.Length>0) groups.Add((UiLanguage.Text("Logical Circuits"),()=>Menu(UiLanguage.Text("Insert Logical Circuit"),sheets.Select(s=>(s.Name,(Action)(()=>ChoosePart(null,s.Id)))).ToList())));
        Menu(UiLanguage.Text("Component Library"),groups);
    }

    private void ChoosePart(string? kind,Guid? child)
    {
        pasting=false; placingKind=kind; placingSheet=child;
        canvas.SelectedId=null;
        SetTool(CanvasTool.Place);
    }

    private void Place(int x,int y)
    {
        if(tool!=CanvasTool.Place)return;
        if(pasting && clipboard!=null) { IReadOnlyList<Guid>? inserted=null;Edit(()=>inserted=Sheet.PasteSelection(clipboard,new(x,y))); if(inserted!=null){SetTool(CanvasTool.Select);canvas.SetSelection(inserted);}return; }
        PlacePalettePart(placingKind,placingSheet,new(x,y));
    }

    private void DeleteSelection()
    {
        if(simulation!=null || canvas.SelectedIds.Count==0)return;
        var ids=canvas.SelectedIds.ToArray(); Edit(()=>{foreach(var id in ids) Sheet.Remove(id);});
    }

    private sealed record Field(string Key,string Name,string Default="",string[]? Options=null)
    {
        internal string DisplayName => UiLanguage.Text(Name);
    }
    private static Field Bool(string key,string name,bool value=false) => new(key,name,value?"True":"False",new[]{"False","True"});
    private static Field Side(string value) => new("PinSide","Pin side",value,new[]{"Left","Top","Right","Bottom"});

    private static List<Field> Fields(CircuitElement e)
    {
        var f=new List<Field>();
        void Text(string key,string label,string value="")=>f.Add(new(key,label,value));
        switch(e.Kind)
        {
            case "And": case "Or": case "Xor":
                Text("InputCount","Number of inputs (2–18)",e.InputCount.ToString()); goto case "Not";
            case "Not": f.Add(Bool("Inverted","Inverted output",e.Inverted)); break;
            case "InputPin": case "OutputPin":
                Text("Name","Pin name",e.Label); Text("JamNotation","Pin notation"); Text("BitWidth","Bit width","1");
                f.Add(Side(e.Kind=="InputPin"?"Left":"Right")); Text("Index","Pin order","0");break;
            case "Button":
                Text("Notation","Button text",e.Label);f.Add(Bool("IsToggle","Is Toggle"));
                f.Add(Side("Right"));Text("Width","Width","2");Text("Height","Height","2"); break;
            case "Probe": Text("Name","Probe name");f.Add(Side("Left"));break;
            case "Constant": Text("Value","Value","0");Text("BitWidth","Bit width","1");f.Add(Side("Right"));break;
            case "Splitter": Text("BitWidth","Bus bit width","2");Text("PinCount","Split Pins","2");f.Add(Bool("Clockwise","Clockwise"));break;
            case "Memory":
                Text("AddressBitWidth","Address bit width","1");Text("DataBitWidth","Data bit width","1");
                f.Add(Bool("Writable","Writable"));f.Add(Bool("DualPort","Dual port"));f.Add(Bool("WriteOn1","Write on rising edge"));
                f.Add(new("OnStart","On start fill","Random",new[]{"Random","Zeros","Ones","Data"}));break;
            case "LedMatrix":
                Text("Rows","Rows","1");Text("Columns","Columns","1");Text("Colors","Colors","1");
                f.Add(new("MatrixType","Type","Individual",new[]{"Individual","Selector"}));
                f.Add(new("CellShape","Cell shape","Round",new[]{"Round","Rectangle"}));break;
            case "GraphicsArray":
                f.Add(Bool("WriteOn1","Write on rising edge"));
                f.Add(new("OnStart","On start fill","Zeros",new[]{"Random","Zeros","Ones"}));
                Text("Width","Screen width","160");Text("Height","Screen height","120");Text("Zoom","Zoom","1");
                f.Add(new("BitsPerPixel","Bits per pixel","1",new[]{"1","2","4","8"}));
                f.Add(new("DataBitWidth","Data bit width","8",new[]{"1","2","4","8","16","32"}));break;
            case "Sensor":
                Text("Notation","Notation");Text("BitWidth","Bit width","1");f.Add(Side("Right"));
                f.Add(new("SensorType","Sensor type","Random",new[]{"Series","Loop","Manual","Random","Sequence","Clock","ASCII","KeyCode"}));
                Text("Data","Sensor data");break;
            case "Sound": Text("Notation","Notation");Text("Note","Description"); f.Add(Side("Left"));break;
            case "Subcircuit":Text("Notation","Symbol notation",e.Label);break;
            case "TextNote":Text("Width","Width","10");Text("Height","Height","4");break;
        }
        return f;
    }

    private void Properties()
    {
        if(simulation!=null || canvas.SelectedIds.Count==0)return;
        if(canvas.SelectedIds.Count>1){ShowSelectionSettings();return;}
        Guid id=canvas.SelectedIds.First();
        if (Sheet.Wires.FirstOrDefault(w=>w.Id==id) is { } wire)
        {
            WireSettings(wire);return;
        }
        var e=Sheet.Elements.FirstOrDefault(item=>item.Id==id);
        if(e!=null)ElementPropertiesMenu(e);
    }

    private void ElementPropertiesMenu(CircuitElement e)
    {
        var id=e.Id;
        var options=new List<(string,Action)>();
        if(e.Kind=="TextNote") options.Add((UiLanguage.Text("Edit Text and Images…"),()=>EditRichNote(e)));
        if(Fields(e).Count>0) options.Add((UiLanguage.Text("Edit Properties…"),()=>EditFields(e)));
        if(e.Kind=="Memory") {
            options.Add((UiLanguage.Text("Edit Memory Data…"),()=>MemoryEditor(e)));
            options.Add((UiLanguage.Text("Import Binary Startup Image…"),()=>PickMemoryFile(e,true)));
            options.Add((UiLanguage.Text("Export Binary Image…"),()=>PickMemoryFile(e,false)));
        }
        if(e.Kind=="Subcircuit" && document.FindSheet(e.DefinitionId) is { } child) options.Add((UiLanguage.Text("Open Logical Circuit"),()=>SelectSheet(child)));
        options.Add((UiLanguage.Text("Rotate Clockwise 90°"),()=>Edit(()=>Sheet.Rotate(id))));
        options.Add((UiLanguage.Text("Move to Coordinates…"),()=>EditPosition(e)));
        options.Add((UiLanguage.Text("Delete Component"),()=>Edit(()=>Sheet.Remove(id))));
        Menu(e.Label,options);
    }

    private LinearLayout Form()
    {
        var box=new LinearLayout(this){Orientation=Orientation.Vertical};
        box.SetPadding(Dp(20),Dp(8),Dp(20),Dp(8)); return box;
    }

    private EditText Input(LinearLayout box,string label,string value,bool multiline=false)
    {
        box.AddView(Label(label,13,Muted));
        var input=new EditText(this){Text=value,TextSize=16};
        input.SetSingleLine(!multiline);
        input.SetSelectAllOnFocus(true);
        input.ContentDescription=label;
        box.AddView(input,new LinearLayout.LayoutParams(-1,-2));return input;
    }

    private AlertDialog FormDialog(string title,LinearLayout form,Action apply,bool selectionSettings=false)
    {
        var scroll=new ScrollView(this);
        scroll.AddView(form);
        var dialog=new AlertDialog.Builder(this).SetTitle(title)!.SetView(scroll)!.SetPositiveButton(UiLanguage.Key("TitleApply", "Apply"),(_,_)=>{})!.SetNegativeButton(UiLanguage.Key("TitleCancel", "Cancel"),(_,_)=>{})!.Create()!;
        dialog.Show();
        if(selectionSettings)
        {
            var previous=selectionSettingsDialog;
            selectionSettingsDialog=dialog;
            dialog.DismissEvent+=(_,_)=>{
                if(ReferenceEquals(selectionSettingsDialog,dialog)) selectionSettingsDialog=previous?.IsShowing==true?previous:null;
            };
        }
        dialog.Window!.SetSoftInputMode(SoftInput.StateAlwaysHidden|SoftInput.AdjustResize);
        dialog.GetButton((int)DialogButtonType.Positive)!.Click+=(_,_)=>{
            try {apply(); dialog.Dismiss();} catch(Exception ex){Notify(ex.Message);}
        };
        return dialog;
    }

    private void EditPosition(CircuitElement e)
    {
        var box=Form();var x=Input(box,"X",e.Position.X.ToString());var y=Input(box,"Y",e.Position.Y.ToString());
        FormDialog(UiLanguage.Text("Component Position"),box,()=>{
            if(!int.TryParse(x.Text,out int gx)||!int.TryParse(y.Text,out int gy))throw new FormatException(UiLanguage.Text("Enter whole numbers for grid coordinates."));
            Edit(()=>Sheet.Move(e.Id,new(gx,gy)));
        },selectionSettings:true);
    }

    private void EditFields(CircuitElement e)
    {
        var box=Form();
        var updates=new List<(Field Field,string Original,Func<string> Read)>();
        foreach(var field in Fields(e))
        {
            string initial=field.Key is "InputCount" or "Inverted" && e.Definition==null ? field.Default :
                field.Key=="Label" ? e.Label : e.Get(field.Key,field.Default);
            if(field.Options!=null)
            {
                var items=field.Options.ToList();
                int position=items.FindIndex(x=>string.Equals(x,initial,StringComparison.OrdinalIgnoreCase));
                if(position<0){position=items.Count;items.Add(initial);}
                initial=items[position]; box.AddView(Label(field.DisplayName,13,Muted));
                var spinner=new Spinner(this){ContentDescription=field.DisplayName};
                var captions=items.Select((item,i)=>i<field.Options.Length ? UiLanguage.Text(item) : item).ToArray();
                var adapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleSpinnerItem,captions);
                adapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
                spinner.Adapter=adapter;spinner.SetSelection(position);
                box.AddView(spinner,new LinearLayout.LayoutParams(-1,Dp(46)));
                updates.Add((field,initial,()=>items[spinner.SelectedItemPosition]));
            }
            else
            {
                var input=Input(box,field.DisplayName,initial,field.Key is "Label" or "Data");
                updates.Add((field,initial,()=>input.Text??""));
            }
        }
        FormDialog(e.Label,box,()=>Edit(()=>{
            var changed=updates.Select(u=>(u.Field,u.Original,New:u.Read())).Where(v=>v.Original!=v.New).ToList();
            if(e.Kind=="Splitter" && changed.Any(v=>v.Field.Key=="BitWidth" && int.TryParse(v.New,out int n) && n<int.Parse(v.Original)))
                changed=changed.OrderBy(v=>v.Field.Key=="PinCount"?0:1).ToList();
            foreach(var item in changed) Sheet.SetProperty(e.Id,item.Field.Key,item.New);
        }),selectionSettings:true);
    }

    private void MemoryEditor(CircuitElement e)
    {
        try {
            var memory=new DeviceMemory(e,editSavedData:true);
            var box=Form();
            box.AddView(Label(FormatUiText("Addresses: {0:N0} · Bits per address: {1}",memory.CellCount,memory.DataBitWidth),14,Muted));
            var address=Input(box,UiLanguage.Text("Start address (hexadecimal)"),"0");
            var values=Input(box,UiLanguage.Text("Consecutive values (hexadecimal, separated by spaces)"),"",true);
            bool ram=bool.TryParse(e.Get("Writable"),out bool writable)&&writable;
            var startup=new CheckBox(this){Text=UiLanguage.Text("Load saved data when RAM starts"),Checked=e.Get("OnStart")=="Data"};
            if(ram)box.AddView(startup);
            uint ParseHex(string s) => uint.Parse(s.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?s.Substring(2):s,NumberStyles.HexNumber,CultureInfo.InvariantCulture);
            void Read(){
                var start=ParseHex((address.Text??"0").Trim());
                if(start>=memory.CellCount)throw new ArgumentOutOfRangeException("address",UiLanguage.Text("The start address is outside the memory range."));
                int count=Math.Min(16,memory.CellCount-(int)start);
                values.Text=string.Join(" ",Enumerable.Range(0,count).Select(i=>memory.Read(start+(uint)i).ToString("X")));
            }
            var read=ActionButton(UiLanguage.Text("Read from Address"),UiLanguage.Text("Read from Address"),()=>{try{Read();}catch(Exception ex){Notify(ex.Message);}});
            box.AddView(read);Read();
            FormDialog(UiLanguage.Text("Memory Data"),box,()=>{
                var start=ParseHex((address.Text??"").Trim());
                var cells=(values.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Select(ParseHex).ToArray();
                if(cells.Length==0 || (ulong)start+(ulong)cells.Length>(ulong)memory.CellCount)throw new ArgumentException(UiLanguage.Text("Enter at least one value and keep the data within the address range."));
                if(memory.DataBitWidth<32 && cells.Any(n=>n>=(1u<<memory.DataBitWidth)))throw new ArgumentException(UiLanguage.Text("One or more values exceed the data bit width."));
                for(int i=0;i<cells.Length;i++)memory.SetCell(start+(uint)i,cells[i]);
                Edit(()=>{
                    Sheet.SetProperty(e.Id,"Data",memory.EncodeData());
                    if(ram && startup.Checked)Sheet.SetProperty(e.Id,"OnStart","Data");
                    else if(ram && e.Get("OnStart")=="Data")Sheet.SetProperty(e.Id,"OnStart","Zeros");
                });
            });
        } catch(Exception ex){Message(UiLanguage.Text("Cannot Open Memory Data"),ex.Message);}
    }
}
