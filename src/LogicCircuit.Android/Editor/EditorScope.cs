// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;
using AView = Android.Views.View;

namespace LogicCircuit.AndroidPilot;

internal sealed partial class EditorInstruments
{
    private string[][]? visibleFrames;

    private void RefreshScope()
    {
        visibleFrames = null;
        if (scope == null) return;
        for (int i = 0; i < scope.ChildCount; i++)
            scope.GetChildAt(i)?.Invalidate();
    }

    private ListView ScopeList()
    {
        var list = new ListView(activity) { DividerHeight = 0, ContentDescription = "示波器通道" };
        list.SetBackgroundColor(Color.Rgb(20,29,38));
        list.Adapter = new ScopeAdapter(this);
        return list;
    }

    private void OpenScope()
    {
        var list = ScopeList();
        scope = list;
        var dialog = new AlertDialog.Builder(activity)
            .SetTitle($"示波器 · {channels.Length} 路 · 最近 {Capacity} 个采样")!
            .SetView(list)!.SetPositiveButton("关闭", (_, _) => {})!.Show()!;
        dialog.DismissEvent += (_, _) => { if (ReferenceEquals(scope, list)) scope = null; };
    }

    private sealed class ScopeAdapter(EditorInstruments owner) : BaseAdapter<string>
    {
        public override int Count => owner.channels.Length;
        public override string this[int position] => owner.channels[position].Label;
        public override long GetItemId(int position) => position;

        public override AView GetView(int position, AView? convertView, ViewGroup? parent)
        {
            var row = convertView as ScopeRow ?? new ScopeRow(owner.activity, owner)
            {
                LayoutParameters = new AbsListView.LayoutParams(-1, owner.Dp(48))
            };
            row.Bind(position);
            return row;
        }
    }

    private sealed class ScopeRow(Context context, EditorInstruments owner) : AView(context)
    {
        private readonly Paint paint = new(PaintFlags.AntiAlias);
        private int lane;

        internal void Bind(int position)
        {
            lane = position;
            ContentDescription = owner.channels[lane].Label;
            Invalidate();
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            float d = Resources?.DisplayMetrics?.Density ?? 1;
            float x0 = Math.Min(110*d, Width*.36f), right = Width-8*d, step = (right-x0)/Capacity;
            float high = 9*d, low = 34*d, mid = (high+low)/2;
            paint.TextSize = 12*d;
            paint.StrokeWidth = 1.4f*d;
            paint.Color = Color.Rgb(58,72,83);
            for (int t = 0; t <= Capacity; t += 16)
            {
                float x = x0 + t*step;
                canvas.DrawLine(x, 0, x, Height, paint);
            }
            paint.Color = Color.Rgb(220,231,233);
            canvas.Save();
            canvas.ClipRect(4*d, 0, x0-2*d, Height);
            canvas.DrawText(owner.channels[lane].Label, 6*d, mid, paint);
            canvas.Restore();
            var frames = owner.visibleFrames ??= owner.history.ToArray();
            int offset = Capacity - frames.Length;
            float Y(string v) => v == "1" ? high : v == "0" ? low : mid;
            string previous = "";
            for (int i = 0; i < frames.Length; i++)
            {
                string value = frames[i][lane];
                float x = x0 + (offset+i)*step;
                paint.Color = value.Contains('z', StringComparison.OrdinalIgnoreCase) || value.Contains('?')
                    ? Color.Rgb(245,185,94) : Color.Rgb(91,220,182);
                if (i > 0 && previous != value) canvas.DrawLine(x,Y(previous),x,Y(value),paint);
                canvas.DrawLine(x,Y(value),x+step,Y(value),paint);
                if (value.Length > 1 && value != previous) canvas.DrawText(value,x,high,paint);
                previous = value;
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) paint.Dispose(); base.Dispose(disposing); }
    }

#if DEBUG
    internal static string CheckLongScope(Activity context)
    {
        try
        {
            const int count = 300;
            var doc = CircuitDocument.New("示波器列表检查");
            var sheet = doc.ActiveSheet;
            var source = sheet.Add("Button", new(1, 2));
            for (int i = 0; i < count; i++)
                sheet.Add("Probe", new(12, i*4), $"通道 {i+1}");
            var last = sheet.Elements.Last();
            sheet.AddWire(CircuitGeometry.Pins(source).Single().Point, CircuitGeometry.Pins(last).Single().Point);
            var simulation = new CircuitSimulation(doc, sheet.Id);
            if (!simulation.IsValid) throw new InvalidDataException(simulation.Error);
            var instruments = new EditorInstruments(context);
            instruments.Sample(doc, sheet.Id, simulation);
            simulation.ToggleInput(source.Id);
            instruments.Sample(doc, sheet.Id, simulation);
            var frames = instruments.history.ToArray();
            if (instruments.channels.Length != count || frames[0][count-1] != "0" || frames[1][count-1] != "1")
                throw new InvalidDataException("末路采样遗漏");

            using var list = instruments.ScopeList();
            int w = instruments.Dp(320), h = instruments.Dp(144);
            void Layout()
            {
                list.Measure(AView.MeasureSpec.MakeMeasureSpec(w, MeasureSpecMode.Exactly),
                             AView.MeasureSpec.MakeMeasureSpec(h, MeasureSpecMode.Exactly));
                list.Layout(0, 0, w, h);
            }
            Layout();
            list.SetSelectionFromTop(count-1, 0);
            list.ForceLayout();
            Layout();
            if (list.LastVisiblePosition != count-1 || list.GetChildAt(list.ChildCount-1)?.ContentDescription != last.Label ||
                list.ChildCount >= count)
                throw new InvalidDataException("末路滚动或视图回收失败");
            using var bitmap = Bitmap.CreateBitmap(w, h, Bitmap.Config.Argb8888!)!;
            using var canvas = new Canvas(bitmap);
            list.Draw(canvas);
            simulation.Stop();
            return $"PASS · 示波器 {count} 路：末路 0→1、列表滚动与绘制";
        }
        catch (Exception ex) { return "FAIL · 示波器长列表：" + ex.Message; }
    }
#endif
}
