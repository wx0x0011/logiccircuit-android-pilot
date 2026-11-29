// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using Android.App;
using ColorStateList = Android.Content.Res.ColorStateList;
using Android.Graphics;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private View PaletteEditor(PalettePart part, PaletteOption field, Dictionary<string,string> values, PaletteGlyphView glyph)
    {
        string labelText=UiLanguage.Text(field.Label);
        string description=UiLanguage.Text(part.Title)+" "+labelText;
        if (field.Key=="IsToggle")
        {
            var box=new CheckBox(this)
            {
                Text=UiLanguage.Key("TitleIsToggle","Is Toggle"), TextSize=smallPalette?10:12, Checked=bool.Parse(values[field.Key]), ContentDescription=description,
                Gravity=GravityFlags.CenterVertical, ButtonTintList=ColorStateList.ValueOf(Color.Rgb(70,79,85))
            };
            box.SetTextColor(CatalogInk);
            box.SetMinHeight(0); box.SetMinimumHeight(0);
            box.SetPadding(0,0,0,0);
            box.CheckedChange+=(_,e)=>{ values[field.Key]=e.IsChecked.ToString(); glyph.UpdateSymbol(); };
            box.LayoutParameters=new LinearLayout.LayoutParams(-1,Dp(29));
            return box;
        }

        var line=new LinearLayout(this) { Orientation=Orientation.Horizontal };
        line.SetGravity(GravityFlags.CenterVertical);
        View control;
        if (field.Values!=null)
        {
            var choose=CatalogText(UiLanguage.Text(values[field.Key])+" ▾",smallPalette?11:12);
            choose.SetSingleLine(true); choose.SetPadding(Dp(3),0,0,0);
            choose.Focusable=true; choose.Clickable=true;
            choose.ContentDescription=description;
            choose.Background=CatalogBorder(Color.Rgb(235,235,235),CatalogLine);
            choose.Click+=(_,_)=>
            {
                var options=field.Values;
                if (part.Kind=="Splitter" && field.Key is "PinCount" or "BranchBits")
                {
                    int other=int.Parse(values[field.Key=="PinCount"?"BranchBits":"PinCount"],CultureInfo.InvariantCulture);
                    options=options.Where(v=>int.Parse(v,CultureInfo.InvariantCulture)*other<=32).ToArray();
                }
                using var builder=new AlertDialog.Builder(this);
                builder.SetTitle(description)!.SetItems(options.Select(UiLanguage.Text).ToArray(),(_,e)=>
                {
                    values[field.Key]=options[e.Which]; choose.Text=UiLanguage.Text(values[field.Key])+" ▾"; glyph.UpdateSymbol();
                })!.SetNegativeButton(global::Android.Resource.String.Cancel,(_,_)=>{})!.Show();
            };
            control=choose;
        }
        else
        {
            var edit=new EditText(this)
            {
                Text=values[field.Key],TextSize=smallPalette?11:12,ContentDescription=description,
                InputType=InputTypes.ClassText | InputTypes.TextFlagNoSuggestions,
                ImeOptions=ImeAction.Done,Gravity=GravityFlags.CenterVertical
            };
            edit.SetSingleLine(true);edit.SetTextColor(CatalogInk);
            edit.SetPadding(Dp(3),0,Dp(2),0);edit.SetMinimumWidth(0); edit.SetMinWidth(0);
            edit.Background=CatalogBorder(Color.White,CatalogLine);
            if(field.Key=="Value") edit.SetFilters([new InputFilterLengthFilter(8)]);
            edit.TextChanged+=(_,_)=>{
                string value=edit.Text??"";
                if (field.Key=="Value" && !uint.TryParse(value,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out _))
                {
                    invalidParts.Add(part.Kind); edit.Error=UiLanguage.Text("Hexadecimal value (0–FFFFFFFF)"); return;
                }
                invalidParts.Remove(part.Kind); edit.Error=null;
                values[field.Key]=value; glyph.UpdateSymbol();
            };
            control=edit;
        }
        int width=smallPalette?49:65;
        line.AddView(control,new LinearLayout.LayoutParams(Dp(width),Dp(smallPalette?24:26)));
        var label=CatalogText(labelText,smallPalette?10:12);
        label.SetPadding(Dp(4),0,0,0);
        line.AddView(label,new LinearLayout.LayoutParams(0,-2,1));
        line.LayoutParameters=new LinearLayout.LayoutParams(-1,-2);
        line.SetMinimumHeight(Dp(smallPalette?27:29));
        return line;
    }
}
