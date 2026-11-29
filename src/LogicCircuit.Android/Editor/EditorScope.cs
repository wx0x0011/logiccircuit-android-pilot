// SPDX-License-Identifier: GPL-3.0-only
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
    internal bool CanOpenDesktopScope(CircuitSimulation? simulation) =>
        scope == null && simulation is { IsValid: true, ConnectedProbes.Count: > 0 };

    internal void OpenDesktopProbeScope(CircuitSimulation simulation)
    {
        if (!CanOpenDesktopScope(simulation)) return;
        probeTrace = new ScopeTrace(simulation.ConnectedProbes);
        probeTrace.Sample(simulation);
        OpenScope();
    }

    private void RefreshScope()
    {
        if (scope == null) return;
        for (int i = 0; i < scope.ChildCount; i++)
            scope.GetChildAt(i)?.Invalidate();
    }

    private ListView ScopeList()
    {
        var list = new ListView(activity) { DividerHeight = 0, ContentDescription = UiLanguage.Text("Oscilloscope channels") };
        list.SetBackgroundColor(Color.Rgb(20,29,38));
        list.Adapter = new ScopeAdapter(this, DisplayedTrace, probeTrace != null);
        return list;
    }

    private void OpenScope()
    {
        var list = ScopeList();
        scope = list;
        var dialog = new AlertDialog.Builder(activity)
            .SetTitle(probeTrace != null ? UiLanguage.Key("TitleOscilloscope", "Logic Circuit Oscilloscope")
                : UiLanguage.Text("Current circuit waveforms"))!
            .SetMessage(string.Format(UiLanguage.Text("Channels: {0} · Last {1} samples"),
                DisplayedTrace.Channels.Count, Capacity))!
            .SetView(list)!.SetPositiveButton(UiLanguage.Key("TitleClose", "Close"), (_, _) => {})!.Show()!;
        dialog.DismissEvent += (_, _) => {
            if (ReferenceEquals(scope, list)) { scope = null; probeTrace = null; }
        };
    }

    private sealed class ScopeAdapter(EditorInstruments owner, ScopeTrace trace, bool showPath) : BaseAdapter<string>
    {
        public override int Count => trace.Channels.Count;
        public override string this[int position] => trace.Channels[position].Label;
        public override long GetItemId(int position) => position;

        public override AView GetView(int position, AView? convertView, ViewGroup? parent)
        {
            var row = convertView as ScopeRow ?? new ScopeRow(owner.activity, trace, showPath)
            {
                LayoutParameters = new AbsListView.LayoutParams(-1, owner.Dp(48))
            };
            row.Bind(position);
            return row;
        }
    }

    private sealed class ScopeRow(Context context, ScopeTrace trace, bool showPath) : AView(context)
    {
        private readonly Paint paint = new(PaintFlags.AntiAlias);
        private int lane;

        internal void Bind(int position)
        {
            lane = position;
            ContentDescription = trace.Channels[lane].Label;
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
            string label = trace.Channels[lane].Label;
            float labelX = showPath ? Math.Min(6*d, x0 - 4*d - paint.MeasureText(label)) : 6*d;
            canvas.DrawText(label, labelX, mid, paint);
            canvas.Restore();
            var frames = trace.Frames;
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
            var doc = CircuitDocument.New("Oscilloscope channel list test");
            var sheet = doc.ActiveSheet;
            var source = sheet.Add("Button", new(1, 2));
            for (int i = 0; i < count; i++)
                sheet.Add("Probe", new(12, i*4), $"Channel {i+1}");
            var last = sheet.Elements.Last();
            sheet.AddWire(CircuitGeometry.Pins(source).Single().Point, CircuitGeometry.Pins(last).Single().Point);
            var simulation = new CircuitSimulation(doc, sheet.Id);
            if (!simulation.IsValid) throw new InvalidDataException(simulation.Error);
            var instruments = new EditorInstruments(context);
            instruments.Sample(doc, sheet.Id, simulation);
            simulation.ToggleInput(source.Id);
            instruments.Sample(doc, sheet.Id, simulation);
            var frames = instruments.sheetTrace.History.ToArray();
            if (instruments.sheetTrace.Channels.Count != count || frames[0][count-1] != "0" || frames[1][count-1] != "1")
                throw new InvalidDataException("Samples are missing from the last channel.");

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
                throw new InvalidDataException("Could not scroll to the last channel or recycle the channel rows.");
            using var bitmap = Bitmap.CreateBitmap(w, h, Bitmap.Config.Argb8888!)!;
            using var canvas = new Canvas(bitmap);
            list.Draw(canvas);
            simulation.Stop();
            return $"PASS · Oscilloscope with {count} channels: the last channel changed from 0 to 1 and the list scrolled and rendered.";
        }
        catch (Exception ex) { return "FAIL · Oscilloscope channel list: " + ex.Message; }
    }
#endif
}
