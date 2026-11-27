// SPDX-License-Identifier: Apache-2.0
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
        new("Button","开关 / 按钮","输入输出"), new("Constant","常量","输入输出"), new("Clock","时钟","输入输出"),
        new("Probe","探针","输入输出"), new("Led","发光二极管","输入输出"), new("Sensor","传感器","输入输出"),
        new("And","AND 与门","逻辑门"),new("Or","OR 或门","逻辑门"),new("Xor","XOR 异或门","逻辑门"),
        new("Not","NOT 非门","逻辑门"),new("Nand","NAND 与非门","逻辑门"),new("Nor","NOR 或非门","逻辑门"),
        new("Xnor","XNOR 同或门","逻辑门"),new("Buffer","缓冲器","逻辑门"),
        new("TriState1","三态缓冲器 · 下方使能","逻辑门"),new("TriState2","三态缓冲器 · 上方使能","逻辑门"),
        new("InputPin","输入引脚","总线与接口"),new("OutputPin","输出引脚","总线与接口"),new("Splitter","总线分线器","总线与接口"),
        new("Ram","RAM 随机存储器","存储与显示"),new("Rom","ROM 只读存储器","存储与显示"),
        new("SevenSegment","数码管","存储与显示"),new("LedMatrix","LED 点阵","存储与显示"),
        new("GraphicsArray","图形阵列","存储与显示"),new("Sound","声音","存储与显示"),new("TextNote","文本注释","标注")
    };
    private static string DisplayKind(string? k) => Parts.FirstOrDefault(p=>p.Kind==k)?.Title ?? k ?? "元件";

    private void Palette()
    {
        if(simulation!=null)return;
        var groups=Parts.GroupBy(p=>p.Group).Select(group=>(group.Key,(Action)(()=>Menu(group.Key,
            group.Select(p=>(p.Title,(Action)(()=>ChoosePart(p.Kind,null)))).ToList())))).ToList();
        var sheets=document.Sheets.Where(s=>s.Id!=Sheet.Id).ToArray();
        if(sheets.Length>0) groups.Add(("子电路",()=>Menu("插入子电路",sheets.Select(s=>(s.Name,(Action)(()=>ChoosePart(null,s.Id)))).ToList())));
        Menu("元件库",groups);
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

    private sealed record Field(string Key,string Name,string Default="",string[]? Options=null);
    private static Field Bool(string key,string name,bool value=false) => new(key,name,value?"True":"False",new[]{"False","True"});
    private static Field Side(string value) => new("PinSide","引脚方向",value,new[]{"Left","Top","Right","Bottom"});

    private static List<Field> Fields(CircuitElement e)
    {
        var f=new List<Field>();
        void Text(string key,string label,string value="")=>f.Add(new(key,label,value));
        switch(e.Kind)
        {
            case "And": case "Or": case "Xor":
                Text("InputCount","输入数量（2–18）",e.InputCount.ToString()); goto case "Not";
            case "Not": f.Add(Bool("Inverted","反相输出",e.Inverted)); break;
            case "InputPin": case "OutputPin":
                Text("Name","引脚名称",e.Label); Text("JamNotation","引脚标注"); Text("BitWidth","位宽","1");
                f.Add(Side(e.Kind=="InputPin"?"Left":"Right")); Text("Index","排列序号","0");break;
            case "Button":
                Text("Notation","按钮文字",e.Label);f.Add(Bool("IsToggle","自锁开关"));
                f.Add(Side("Right"));Text("Width","宽度","2");Text("Height","高度","2"); break;
            case "Probe": Text("Name","探针名称");f.Add(Side("Left"));break;
            case "Constant": Text("Value","常量值","0");Text("BitWidth","位宽","1");f.Add(Side("Right"));break;
            case "Splitter": Text("BitWidth","总线位宽","2");Text("PinCount","分支数","2");f.Add(Bool("Clockwise","顺时针"));break;
            case "Memory":
                Text("AddressBitWidth","地址位宽","1");Text("DataBitWidth","数据位宽","1");
                f.Add(Bool("Writable","允许写入"));f.Add(Bool("DualPort","双端口"));f.Add(Bool("WriteOn1","上升沿写入"));
                f.Add(new("OnStart","上电初始化","Random",new[]{"Random","Zeros","Ones","Data"}));break;
            case "LedMatrix":
                Text("Rows","行数","1");Text("Columns","列数","1");Text("Colors","颜色通道","1");
                f.Add(new("MatrixType","矩阵类型","Individual",new[]{"Individual","Selector"}));
                f.Add(new("CellShape","像素形状","Round",new[]{"Round","Rectangle"}));break;
            case "GraphicsArray":
                f.Add(Bool("WriteOn1","上升沿写入"));
                f.Add(new("OnStart","上电初始化","Zeros",new[]{"Random","Zeros","Ones"}));
                Text("Width","屏幕宽度","160");Text("Height","屏幕高度","120");Text("Zoom","像素缩放","1");
                f.Add(new("BitsPerPixel","每像素位数","1",new[]{"1","2","4","8"}));
                f.Add(new("DataBitWidth","数据位宽","8",new[]{"1","2","4","8","16","32"}));break;
            case "Sensor":
                Text("Notation","标注");Text("BitWidth","位宽","1");f.Add(Side("Right"));
                f.Add(new("SensorType","传感器类型","Random",new[]{"Series","Loop","Manual","Random","Sequence","Clock","ASCII","KeyCode"}));
                Text("Data","传感器数据");break;
            case "Sound": Text("Notation","标注");Text("Note","说明"); f.Add(Side("Left"));break;
            case "Subcircuit":Text("Notation","子电路符号标注",e.Label);break;
            case "TextNote":Text("Width","宽度","10");Text("Height","高度","4");break;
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
        if(e.Kind=="TextNote") options.Add(("编辑富文本与插图…",()=>EditRichNote(e)));
        if(Fields(e).Count>0) options.Add(("编辑属性…",()=>EditFields(e)));
        if(e.Kind=="Memory") {
            options.Add(("编辑存储数据…",()=>MemoryEditor(e)));
            options.Add(("导入二进制启动镜像…",()=>PickMemoryFile(e,true)));
            options.Add(("导出二进制镜像…",()=>PickMemoryFile(e,false)));
        }
        if(e.Kind=="Subcircuit" && document.FindSheet(e.DefinitionId) is { } child) options.Add(("打开子电路图",()=>SelectSheet(child)));
        options.Add(("顺时针旋转 90°",()=>Edit(()=>Sheet.Rotate(id))));
        options.Add(("精确移动…",()=>EditPosition(e)));
        options.Add(("删除元件",()=>Edit(()=>Sheet.Remove(id))));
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
        var dialog=new AlertDialog.Builder(this).SetTitle(title)!.SetView(scroll)!.SetPositiveButton("应用",(_,_)=>{})!.SetNegativeButton("取消",(_,_)=>{})!.Create()!;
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
        FormDialog("元件位置",box,()=>{
            if(!int.TryParse(x.Text,out int gx)||!int.TryParse(y.Text,out int gy))throw new FormatException("请输入整数网格坐标。");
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
                initial=items[position]; box.AddView(Label(field.Name,13,Muted));
                var spinner=new Spinner(this){ContentDescription=field.Name};
                var adapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleSpinnerItem,items);
                adapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
                spinner.Adapter=adapter;spinner.SetSelection(position);
                box.AddView(spinner,new LinearLayout.LayoutParams(-1,Dp(46)));
                updates.Add((field,initial,()=>items[spinner.SelectedItemPosition]));
            }
            else
            {
                var input=Input(box,field.Name,initial,field.Key is "Label" or "Data");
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
            box.AddView(Label($"{memory.CellCount:N0} 个地址 · 每个地址 {memory.DataBitWidth} 位",14,Muted));
            var address=Input(box,"起始地址（十六进制）","0");
            var values=Input(box,"连续数据（十六进制，空格分隔）","",true);
            bool ram=bool.TryParse(e.Get("Writable"),out bool writable)&&writable;
            var startup=new CheckBox(this){Text="RAM 上电载入保存的数据",Checked=e.Get("OnStart")=="Data"};
            if(ram)box.AddView(startup);
            uint ParseHex(string s) => uint.Parse(s.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?s.Substring(2):s,NumberStyles.HexNumber,CultureInfo.InvariantCulture);
            void Read(){
                var start=ParseHex((address.Text??"0").Trim());
                if(start>=memory.CellCount)throw new ArgumentOutOfRangeException("地址");
                int count=Math.Min(16,memory.CellCount-(int)start);
                values.Text=string.Join(" ",Enumerable.Range(0,count).Select(i=>memory.Read(start+(uint)i).ToString("X")));
            }
            var read=ActionButton("读取该地址","读取该地址",()=>{try{Read();}catch(Exception ex){Notify(ex.Message);}});
            box.AddView(read);Read();
            FormDialog("存储数据",box,()=>{
                var start=ParseHex((address.Text??"").Trim());
                var cells=(values.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Select(ParseHex).ToArray();
                if(cells.Length==0 || (ulong)start+(ulong)cells.Length>(ulong)memory.CellCount)throw new ArgumentException("数据超出地址范围。");
                if(memory.DataBitWidth<32 && cells.Any(n=>n>=(1u<<memory.DataBitWidth)))throw new ArgumentException("数据超出设定位宽。");
                for(int i=0;i<cells.Length;i++)memory.SetCell(start+(uint)i,cells[i]);
                Edit(()=>{
                    Sheet.SetProperty(e.Id,"Data",memory.EncodeData());
                    if(ram && startup.Checked)Sheet.SetProperty(e.Id,"OnStart","Data");
                    else if(ram && e.Get("OnStart")=="Data")Sheet.SetProperty(e.Id,"OnStart","Zeros");
                });
            });
        } catch(Exception ex){Message("无法打开存储数据",ex.Message);}
    }
}
