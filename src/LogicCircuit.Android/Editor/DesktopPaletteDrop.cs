// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Views;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private sealed class PaletteDrag(CircuitSheet source, string? kind, Guid? child,
        IReadOnlyDictionary<string,string>? values, CircuitElement preview) : Java.Lang.Object
    {
        internal CircuitSheet Source => source;
        internal string? Kind => kind;
        internal Guid? Child => child;
        internal IReadOnlyDictionary<string,string>? Values => values;
        internal CircuitElement Preview => preview;
    }

    private void BindPaletteDrop(CircuitCanvas target)
    {
        target.Drag += (_, args) =>
        {
            var e = args.Event;
            if (e?.LocalState is not PaletteDrag payload) { args.Handled = false; return; }
            if (e.Action is DragAction.Ended or DragAction.Exited)
            {
                target.PreviewPaletteDrop(null);
                args.Handled = true;
                return;
            }
            if (simulation != null || busy || !ReferenceEquals(Sheet, payload.Source))
            {
                target.PreviewPaletteDrop(null);
                args.Handled = false;
                return;
            }
            switch (e.Action)
            {
                case DragAction.Started:
                    args.Handled = true; break;
                case DragAction.Entered:
                case DragAction.Location:
                    target.PreviewPaletteDrop(payload.Preview,e.GetX(),e.GetY());
                    args.Handled = true; break;
                case DragAction.Drop:
                    target.PreviewPaletteDrop(null);
                    args.Handled = PlacePalettePart(payload.Kind,payload.Child,target.PaletteGridPoint(e.GetX(),e.GetY()),payload.Values);
                    break;
            }
        };
    }

    private void PaletteGestures(View handle, View thumbnail, string title, Action tap, Func<PaletteDrag?> data)
    {
        bool Start()
        {
            if (simulation != null || busy) return false;
            var drag = data();
            if (drag == null) return false;
            using var item = new ClipData.Item(title);
            using var clip = new ClipData("LogicCircuit component", ["application/vnd.logiccircuit.component"], item);
            using var shadow = new View.DragShadowBuilder(thumbnail);
            return handle.StartDragAndDrop(clip,shadow,drag,0);
        }
        handle.Clickable = true; handle.Focusable = true;
        handle.Click += (_,_) => { if (!busy) tap(); };
        handle.LongClick += (_,e) => e.Handled = Start();
        handle.SetOnTouchListener(new PaletteSlide(Start, ViewConfiguration.Get(this)!.ScaledTouchSlop));
    }

    // Horizontal departures begin a drag immediately. The ScrollView retains vertical drags.
    private sealed class PaletteSlide(Func<bool> begin,int threshold) : Java.Lang.Object, View.IOnTouchListener
    {
        private float downX, downY;
        private bool dragging;
        public bool OnTouch(View? view,MotionEvent? e)
        {
            if (e == null || view == null) return false;
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                    downX=e.GetX(); downY=e.GetY(); dragging=false; break;
                case MotionEventActions.Move:
                    float dx=e.GetX()-downX, dy=e.GetY()-downY;
                    if (!dragging && Math.Abs(dx)>threshold && Math.Abs(dx)>1.4f*Math.Abs(dy))
                    {
                        view.CancelLongPress();
                        dragging=begin();
                    }
                    return dragging;
                case MotionEventActions.Up:
                case MotionEventActions.Cancel:
                    bool consume=dragging; dragging=false;
                    if (consume) view.Pressed=false;
                    return consume;
            }
            return false;
        }
    }
}
