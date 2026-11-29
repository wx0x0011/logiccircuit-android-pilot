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
    private AlertDialog? selectionSettingsDialog;

    private void BindSelectionContextMenu()
    {
        // A noninteractive one-pixel sibling anchors the system popup at the finger, including after zoom or pan.
        var host=(FrameLayout)canvas.Parent!;
        var anchor=new View(this){ Alpha=0, ImportantForAccessibility=ImportantForAccessibility.No };
        host.AddView(anchor,new FrameLayout.LayoutParams(1,1,GravityFlags.Top|GravityFlags.Left));
        canvas.SelectionMenuRequested+=(localX,localY)=>
        {
            if(busy || simulation!=null || canvas.SelectedIds.Count==0) return;
            var sheet=Sheet;
            var selection=canvas.SelectedIds.ToHashSet();
            anchor.TranslationX=canvas.Left-anchor.Left+Math.Clamp(localX,0,Math.Max(0,canvas.Width-1));
            anchor.TranslationY=canvas.Top-anchor.Top+Math.Clamp(localY,0,Math.Max(0,canvas.Height-1));
            desktopPopup?.Dismiss();
            var popup=new PopupMenu(new ContextThemeWrapper(this,global::Android.Resource.Style.ThemeMaterialLight),anchor);
            var menu=popup.Menu!;
            menu.Add(0,1,0,UiLanguage.Text("Settings…"));
            menu.Add(0,2,1,UiLanguage.Key("CommandEditDelete", "Delete"));
            if(canvas.CanReconnectEndpoint(localX,localY))
                menu.Add(0,3,2,UiLanguage.Text("Move endpoint…"));
            popup.MenuItemClick+=(_,e)=>
            {
                e.Handled=true;
                if(busy || simulation!=null || !ReferenceEquals(sheet,Sheet) || !selection.SetEquals(canvas.SelectedIds)) return;
                if(e.Item?.ItemId==1) ShowSelectionSettings();
                else if(e.Item?.ItemId==2) DeleteSelection();
                else if(e.Item?.ItemId==3 && canvas.BeginEndpointReconnect(localX,localY))
                    Notify(UiLanguage.Text("Tap or drag to reconnect this endpoint."));
            };
            desktopPopup=popup;
            popup.DismissEvent+=(_,_)=>{ if(ReferenceEquals(desktopPopup,popup)) desktopPopup=null; };
            popup.Show();
        };
    }

    private void ShowSelectionSettings()
    {
        if(busy || simulation!=null || canvas.SelectedIds.Count==0) return;
        var selection=canvas.SelectedIds.ToHashSet();
        var elements=Sheet.Elements.Where(e=>selection.Contains(e.Id)).ToArray();
        var wires=Sheet.Wires.Where(w=>selection.Contains(w.Id)).ToArray();
        if(elements.Length+wires.Length==1)
        {
            if(elements.Length==1) ComponentSettings(elements[0]); else WireSettings(wires[0]);
            return;
        }
        if(elements.Length+wires.Length==0) return;

        var sheet=Sheet;
        var box=Form();
        box.AddView(Label(FormatUiText("Components: {0} · Wire segments: {1}",elements.Length,wires.Length),14,Muted));
        var dx=GridInput(box,UiLanguage.Text("Horizontal offset (ΔX)"),0);
        var dy=GridInput(box,UiLanguage.Text("Vertical offset (ΔY)"),0);
        var readBatch=BatchField(box,elements);
        box.AddView(ActionButton(UiLanguage.Text("Edit Individual Item…"),UiLanguage.Text("Edit an individual item in the selection"),()=>
        {
            var members=new List<(string,Action)>();
            foreach(var e in elements) members.Add(($"{e.Label}  ({e.Position.X}, {e.Position.Y})",()=>ComponentSettings(e)));
            foreach(var w in wires) members.Add((FormatUiText("Wire  ({0}, {1}) → ({2}, {3})",w.A.X,w.A.Y,w.B.X,w.B.Y),()=>WireSettings(w)));
            Menu(UiLanguage.Text("Select an Item"),members);
        }));
        FormDialog(UiLanguage.Text("Selection Settings"),box,()=>
        {
            int x=ReadGrid(dx), y=ReadGrid(dy);
            var value=readBatch();
            if(!ReferenceEquals(sheet,Sheet) || simulation!=null) return;
            Edit(()=>
            {
                if(value is { } change)
                    foreach(var e in elements)
                    {
                        var field=Fields(e).First(f=>f.Key==change.Key);
                        var comparison=field.Options==null ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                        if(!string.Equals(FieldValue(e,field),change.Value,comparison))
                            sheet.SetProperty(e.Id,change.Key,change.Value);
                    }
                sheet.MoveSelection(selection,x,y);
            });
        },selectionSettings:true);
    }

    private void ComponentSettings(CircuitElement e)
    {
        if(e.Kind is "Memory" or "TextNote" or "Subcircuit") ElementPropertiesMenu(e);
        else if(Fields(e).Count>0) EditFields(e);
        else EditPosition(e);
    }

    private EditText GridInput(LinearLayout box,string label,int value)
    {
        var input=Input(box,label,value.ToString(CultureInfo.InvariantCulture));
        input.InputType=InputTypes.ClassNumber | InputTypes.NumberFlagSigned;
        return input;
    }

    private static int ReadGrid(EditText input)
    {
        if(int.TryParse(input.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)) return value;
        input.RequestFocus(); input.Error=UiLanguage.Text("Enter whole numbers for grid coordinates.");
        throw new FormatException(UiLanguage.Text("Enter whole numbers for grid coordinates."));
    }

    private void WireSettings(CircuitWire wire)
    {
        var sheet=Sheet;
        var box=Form();
        var ax=GridInput(box,UiLanguage.Text("Start X"),wire.A.X); var ay=GridInput(box,UiLanguage.Text("Start Y"),wire.A.Y);
        var bx=GridInput(box,UiLanguage.Text("End X"),wire.B.X); var by=GridInput(box,UiLanguage.Text("End Y"),wire.B.Y);
        FormDialog(UiLanguage.Text("Wire Settings"),box,()=>
        {
            var a=new GridPoint(ReadGrid(ax),ReadGrid(ay));
            var b=new GridPoint(ReadGrid(bx),ReadGrid(by));
            if(a==b) throw new ArgumentException(UiLanguage.Text("The two endpoints of a wire must be different."));
            if(ReferenceEquals(sheet,Sheet) && simulation==null) Edit(()=>sheet.SetWireEndpoints(wire.Id,a,b));
        },selectionSettings:true);
    }

    private Func<(string Key,string Value)?> BatchField(LinearLayout box,CircuitElement[] elements)
    {
        if(elements.Length==0) return ()=>null;
        var fieldsByElement=elements.Select(Fields).ToArray();
        var common=fieldsByElement[0].Where(f=>fieldsByElement.All(fields=>fields.Any(candidate=>
            candidate.Key==f.Key && (candidate.Options??[]).SequenceEqual(f.Options??[])))).ToList();
        // The desktop project requires unique pin names within a sheet.
        if(elements.Count(e=>e.Kind is "InputPin" or "OutputPin")>1) common.RemoveAll(f=>f.Key=="Name");
        if(common.Count==0) return ()=>null;

        box.AddView(Label(UiLanguage.Text("Apply a property to all selected components"),13,Muted));
        var fieldPicker=SettingsSpinner(box,UiLanguage.Text("Shared property"),new[]{UiLanguage.Text("Leave properties unchanged")}.Concat(common.Select(f=>f.DisplayName)).ToArray());
        var inputBox=new LinearLayout(this){ Orientation=Orientation.Vertical };
        box.AddView(inputBox);
        Func<string?>? read=null;
        int rendered=-1;
        void Render()
        {
            int selected=fieldPicker.SelectedItemPosition;
            if(selected==rendered)return;
            rendered=selected; inputBox.RemoveAllViews(); read=null;
            if(selected<=0)return;
            var field=common[selected-1];
            var originals=elements.Select((e,i)=>
            {
                var originalField=fieldsByElement[i].First(f=>f.Key==field.Key);
                return FieldValue(e,originalField);
            }).Distinct(field.Options==null ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase).ToArray();
            if(field.Options==null)
            {
                var input=Input(inputBox,field.DisplayName,originals.Length==1?originals[0]:"");
                if(originals.Length>1) input.Hint=UiLanguage.Text("Multiple values");
                bool edited=false;
                input.TextChanged+=(_,_)=>edited=true;
                read=()=>edited ? input.Text??"" : null;
            }
            else
            {
                var options=new[]{UiLanguage.Text("Choose a value…")}.Concat(field.Options).ToArray();
                var picker=SettingsSpinner(inputBox,field.DisplayName,new[]{options[0]}.Concat(field.Options.Select(UiLanguage.Text)).ToArray());
                int index=originals.Length==1?Array.FindIndex(options,s=>string.Equals(s,originals[0],StringComparison.OrdinalIgnoreCase)):-1;
                picker.SetSelection(Math.Max(index,0));
                read=()=>picker.SelectedItemPosition>0 ? options[picker.SelectedItemPosition] : null;
            }
        }
        fieldPicker.ItemSelected+=(_,_)=>Render();
        return ()=>
        {
            Render();
            string? value=read?.Invoke();
            return value==null?null:(common[rendered-1].Key,value);
        };
    }

    private static string FieldValue(CircuitElement element,Field field) =>
        element.Definition==null ? field.Default : element.Get(field.Key,field.Default);

    private Spinner SettingsSpinner(LinearLayout box,string label,string[] choices)
    {
        var picker=new Spinner(this){ ContentDescription=label };
        var adapter=new ArrayAdapter<string>(this,global::Android.Resource.Layout.SimpleSpinnerItem,choices);
        adapter.SetDropDownViewResource(global::Android.Resource.Layout.SimpleSpinnerDropDownItem);
        picker.Adapter=adapter;
        box.AddView(picker,new LinearLayout.LayoutParams(-1,Dp(46)));
        return picker;
    }
}
