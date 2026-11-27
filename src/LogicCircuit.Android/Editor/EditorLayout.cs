// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private static readonly Color Ink = Color.Rgb(26, 29, 32);
    private static readonly Color Muted = Color.Rgb(82, 87, 92);
    private static readonly Color Outline = Color.Rgb(205, 210, 213);
    private static readonly Color Paper = Color.Rgb(239, 239, 239);

    private int Dp(float value) => (int)Math.Round(value * Resources!.DisplayMetrics!.Density);

    private GradientDrawable Rectangle(Color fill, Color? border = null, float radius = 0)
    {
        var shape = new GradientDrawable();
        shape.SetColor(fill);
        shape.SetCornerRadius(Dp(radius));
        if (border.HasValue) shape.SetStroke(Dp(1), border.Value);
        return shape;
    }

    private TextView Label(string text, float size, Color color, bool bold = false)
    {
        var label = new TextView(this) { Text = text, TextSize = size, Gravity = GravityFlags.CenterVertical };
        label.SetTextColor(color);
        if (bold) label.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        return label;
    }

    private Button ActionButton(string text, string description, Action action)
    {
        var button = new Button(this) { Text = text, TextSize = 14, ContentDescription = description };
        button.SetAllCaps(false);
        button.Click += (_, _) => { if (!busy) action(); };
        return button;
    }

    private void Menu(string title,IReadOnlyList<(string Text,Action Click)> items)
    {
        new AlertDialog.Builder(this).SetTitle(title)!.SetItems(items.Select(x=>x.Text).ToArray(),(_,a)=>
        {
            if (a.Which >= 0 && a.Which < items.Count) items[a.Which].Click();
        })!.SetNegativeButton("关闭",(_,_)=>{})!.Show();
    }

    private void SheetMenu()
    {
        var items = document.Sheets.Select(sheet => ((sheet.Id==Sheet.Id?"●  ":"")+sheet.Name,(Action)(()=>SelectSheet(sheet)))).ToList();
        if(simulation == null) {
            items.Add(("＋ 新建电路图",()=>NameDialog("新建电路图","",n=>Edit(()=>{document.ActiveSheet=document.AddSheet(n);canvas.SelectedId=null;}))));
            items.Add(("重命名当前图…",()=>NameDialog("重命名电路图",Sheet.Name,n=>Edit(()=>document.RenameSheet(Sheet.Id,n)))));
            items.Add(("当前图属性…",SheetProperties));
            if(document.Sheets.Count>1) items.Add(("删除当前图…",()=>ConfirmDeletion("删除「"+Sheet.Name+"」？",()=>Edit(()=>document.DeleteSheet(Sheet.Id)))));
        }
        Menu("电路图",items);
    }

    private void NameDialog(string title,string value,Action<string> done)
    {
        var edit=new EditText(this){Text=value}; edit.SetSingleLine(true);
        edit.SelectAll();
        var box=new LinearLayout(this); box.SetPadding(Dp(20),Dp(8),Dp(20),0);box.AddView(edit,new LinearLayout.LayoutParams(-1,-2));
        var dialog=new AlertDialog.Builder(this).SetTitle(title)!.SetView(box)!.SetNegativeButton("取消",(_,_)=>{})!.SetPositiveButton("确定",(_,_)=>{})!.Create()!;
        dialog.Show();
        dialog.GetButton((int)DialogButtonType.Positive)!.Click+=(_,_)=> {
            string s=(edit.Text??"").Trim();
            if(s.Length==0) {edit.Error="请输入名称";return;}
            dialog.Dismiss(); done(s);
        };
    }

    private void ConfirmDeletion(string title,Action yes) =>
        new AlertDialog.Builder(this).SetTitle(title)!.SetNegativeButton("取消",(_,_)=>{})!.SetPositiveButton("删除",(_,_)=>yes())!.Show();
}
