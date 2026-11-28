// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Android.Content;
using Android.Widget;
using LogicCircuit.Editor;
using AndroidUri=Android.Net.Uri;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private const int PickMemoryImport=1810,PickMemoryExport=1811;
    private Guid memoryTarget,memorySheet;

    private void PickMemoryFile(CircuitElement e,bool import)
    {
        memoryTarget=e.Id;memorySheet=Sheet.Id;
        var intent=new Intent(import?Intent.ActionOpenDocument:Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(import?"*/*":"application/octet-stream");
        if(!import)intent.PutExtra(Intent.ExtraTitle,SafeFileName(Sheet.Name+"-"+e.Label)+".bin");
        LaunchPicker(intent,import?PickMemoryImport:PickMemoryExport);
    }

    private async Task TransferMemory(AndroidUri uri,bool import)
    {
        if(busy)return;
        var sheet=document.FindSheet(memorySheet);
        var element=sheet?.Elements.FirstOrDefault(e=>e.Id==memoryTarget && e.Kind=="Memory");
        if(element==null){Notify("The selected memory no longer exists.");return;}
        Busy(true);
        string? encoded=null;
        try
        {
            var memory=new DeviceMemory(element,editSavedData:true);
            int bytesPerWord=(memory.DataBitWidth+7)/8;
            int imageSize=checked(memory.CellCount*bytesPerWord);
            encoded=await Task.Run(()=>{
                var bytes=new byte[imageSize];
                if(import){
                    using var input=ContentResolver!.OpenInputStream(uri)??throw new IOException("Could not read the memory image.");
                    int count=0;
                    while(count<bytes.Length){
                        int read=input.Read(bytes,count,bytes.Length-count);
                        if(read==0)break;
                        count+=read;
                    }
                    if(input.ReadByte()!=-1)throw new InvalidDataException("The binary file exceeds the capacity of this memory.");
                    if(count%bytesPerWord!=0)throw new InvalidDataException($"The last word is incomplete. This memory uses {bytesPerWord}-byte little-endian words.");
                    for(int word=0;word<memory.CellCount;word++){
                        uint value=0;
                        for(int b=0;b<bytesPerWord;b++)value|=(uint)bytes[word*bytesPerWord+b]<<(8*b);
                        if(memory.DataBitWidth<32 && value>=(1u<<memory.DataBitWidth))
                            throw new InvalidDataException($"The value at address 0x{word:X} exceeds {memory.DataBitWidth} bits.");
                        memory.SetCell((uint)word,value);
                    }
                    return memory.EncodeData();
                }
                for(int word=0;word<memory.CellCount;word++){
                    uint value=memory.Read((uint)word);
                    for(int b=0;b<bytesPerWord;b++)bytes[word*bytesPerWord+b]=(byte)(value>>(8*b));
                }
                using var output=ContentResolver!.OpenOutputStream(uri,"wt")??throw new IOException("Could not write the memory image.");
                output.Write(bytes);output.Flush();
                return null;
            });
        }
        catch(Exception ex) {if(!IsDestroyed)Message("Memory image transfer failed",ex.Message);return;}
        finally{if(!IsDestroyed)Busy(false);}
        if(IsDestroyed)return;
        if(encoded!=null){
            Edit(()=>{
                sheet!.SetProperty(element.Id,"Data",encoded);
                if(bool.TryParse(element.Get("Writable"),out bool writable)&&writable)sheet.SetProperty(element.Id,"OnStart","Data");
            });
            Notify("Startup memory image imported.");
        }
        else Notify("Memory image exported.");
    }

    private void LiveMemory(Guid id,CircuitElement e)
    {
        var sim=simulation;
        var memory=sim?.GetMemory(id);
        if(sim==null||memory==null)return;
        var box=Form();
        var address=Input(box,$"Address (hex, maximum 0x{memory.CellCount-1:X})","0");
        var data=Input(box,$"Current value (hex, {memory.DataBitWidth}-bit word)",memory.Read(0).ToString("X"));
        bool editable=memory.IsGraphics || (bool.TryParse(e.Get("Writable"),out bool writable)&&writable);
        data.Enabled=editable;
        uint Hex(string text)
        {
            text=text.Trim();
            return uint.Parse(text.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?text[2..]:text,
                NumberStyles.HexNumber,CultureInfo.InvariantCulture);
        }
        uint Address(){
            uint addr=Hex(address.Text??"0");
            if(addr>=memory.CellCount)throw new ArgumentOutOfRangeException("address");
            return addr;
        }
        var read=ActionButton("Read","Read the memory cell during simulation",()=>{
            try{data.Text=memory.Read(Address()).ToString("X");}catch(Exception ex){Notify(ex.Message);}
        });
        box.AddView(read);
        if(!editable)box.AddView(Label("ROM is read-only during simulation.",13,Muted));
        FormDialog("Live Memory · "+e.Label,box,()=>{
            if(!editable || !ReferenceEquals(sim,simulation))return;
            if(!sim.SetMemoryCell(id,Address(),Hex(data.Text??"0")))throw new ArgumentException("The address or value exceeds the configured bit width.");
            SignalsChanged();
        });
    }
}
