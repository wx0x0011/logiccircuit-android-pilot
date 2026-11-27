// SPDX-License-Identifier: Apache-2.0
#if DEBUG
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using LogicCircuit.Editor;

namespace LogicCircuit.AndroidPilot;

public sealed partial class CircuitCanvas
{
    // Runs in the Android process, with real MotionEvents and the same dispatch path as the editor.
    public static string RunGestureChecks(Context context)
    {
        var results = new List<string>();
        int passed = 0;
        void Check(string name, Action<GestureFixture> action)
        {
            try
            {
                using var f = new GestureFixture(context);
                action(f); results.Add("PASS · " + name); passed++;
            }
            catch (Exception ex) { results.Add($"FAIL · {name} · {ex.Message}"); }
        }
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        Check("单指拖放只提交一次", f =>
        {
            var p = f.Center(); float step = f.View.view.Scale;
            var start = f.Source.Position;
            f.Single(MotionEventActions.Down,p.X,p.Y);
            f.Single(MotionEventActions.Move,p.X+step,p.Y+step);
            f.Single(MotionEventActions.Move,p.X+2*step,p.Y+step);
            Require(f.Moves == 0 && f.Source.Position == start,"拖动预览写入了工程");
            f.Single(MotionEventActions.Up,p.X+2*step,p.Y+step);
            Require(f.Moves == 1 && f.Source.Position == new GridPoint(start.X+2,start.Y+1),"松手提交错误");
        });
        Check("双指接管、缩放焦点和余指平移", f =>
        {
            var p=f.Center(); float distance=Math.Max(60,3*f.View.touchSlop), x=p.X+distance, y=p.Y+8;
            f.Single(MotionEventActions.Down,p.X,p.Y);
            f.Single(MotionEventActions.Move,x,y);
            f.Dual(MotionEventActions.PointerDown,1,x,y,x+100,y);
            float gx=f.View.view.GridX(x+50),gy=f.View.view.GridY(y), oldScale=f.View.view.Scale;
            f.Dual(MotionEventActions.Move,0,x+10,y+13,x+150,y+13);
            Require(f.View.view.Scale > oldScale && Math.Abs(f.View.view.X(gx)-(x+80))<.1f &&
                Math.Abs(f.View.view.Y(gy)-(y+13))<.1f,"缩放焦点漂移");
            f.Dual(MotionEventActions.PointerUp,0,x+10,y+13,x+150,y+13);
            float offset=f.View.view.OffsetX;
            f.Single(MotionEventActions.Move,x+161,y+19,13);
            Require(Math.Abs(f.View.view.OffsetX-offset-11)<.1f,"抬起主指导致跳动");
            f.Single(MotionEventActions.Up,x+161,y+19,13);
            Require(f.Moves==0 && f.Connections==0,"双指产生了编辑提交");
            int changes=0;
            f.View.ZoomPercentChanged+=_=>changes++;
            float cx=f.View.Width/2f,cy=f.View.Height/2f, anchorX=f.View.view.GridX(cx),anchorY=f.View.view.GridY(cy);
            f.View.SetZoomPercent(900);
            Require(Math.Abs(f.View.ZoomPercent-300)<.01f && changes==1 &&
                Math.Abs(f.View.view.X(anchorX)-cx)<.1f && Math.Abs(f.View.view.Y(anchorY)-cy)<.1f,"桌面缩放上限或中心错误");
            f.View.SetZoomPercent(100);
            Require(Math.Abs(f.View.view.Scale-18*f.View.density)<.05f,"100% 比例未对齐桌面网格");
            var bar=f.View.ScrollLayout(true);
            float thumb=bar.ThumbStart+bar.ThumbSize/2, bottom=f.View.Height-4*f.View.density;
            float before=f.View.view.OffsetX;
            f.Single(MotionEventActions.Down,thumb,bottom);
            f.Single(MotionEventActions.Move,thumb+40,bottom);
            f.Single(MotionEventActions.Up,thumb+40,bottom);
            Require(f.View.view.OffsetX<before && f.Moves==0,"拖动滚动条未正确平移");
            var snapped=f.View.PaletteGridPoint(f.View.view.X(6.3f),f.View.view.Y(3.7f));
            f.View.PreviewPaletteDrop(f.Source,f.View.view.X(6.3f),f.View.view.Y(3.7f));
            Require(snapped==new GridPoint(6,4) && f.View.palettePoint==snapped && f.Sheet.Elements.Count==2,"拖放预览改变电路或网格位置");
            f.View.PreviewPaletteDrop(null);
        });
        Check("系统取消手势保留原位", f =>
        {
            var p=f.Center(); var start=f.Source.Position;
            f.Single(MotionEventActions.Down,p.X,p.Y);
            f.Single(MotionEventActions.Move,p.X+f.View.view.Scale*2,p.Y);
            f.Single(MotionEventActions.Cancel,p.X+f.View.view.Scale*2,p.Y);
            Require(f.Moves==0 && f.Source.Position==start && f.View.gesture==Gesture.None,"取消后仍有拖动");
        });
        Check("拖线吸附两个真实引脚", f =>
        {
            var a=CircuitGeometry.Pins(f.Source).Single().Point;
            var b=CircuitGeometry.Pins(f.Sink).Single().Point;
            float x=f.View.view.X(a.X),y=f.View.view.Y(a.Y),ex=f.View.view.X(b.X),ey=f.View.view.Y(b.Y);
            f.Single(MotionEventActions.Down,x,y);
            f.Single(MotionEventActions.Move,(x+ex)/2,(y+ey)/2);
            f.Single(MotionEventActions.Up,ex+1,ey-1);
            Require(f.Connections==1 && f.Sheet.Wires.Any(w=>w.A==a && w.B==b),"导线端点不匹配");
        });
        Check("框选后整体移动", f =>
        {
            f.View.Tool=CanvasTool.Marquee;
            var left=CircuitGeometry.Bounds(f.Source); var right=CircuitGeometry.Bounds(f.Sink);
            float x=f.View.view.X(left.X-1), y=f.View.view.Y(Math.Min(left.Y,right.Y)-1);
            float ex=f.View.view.X(right.X+right.Width+1), ey=f.View.view.Y(Math.Max(left.Y+left.Height,right.Y+right.Height)+1);
            f.Single(MotionEventActions.Down,x,y); f.Single(MotionEventActions.Move,ex,ey); f.Single(MotionEventActions.Up,ex,ey);
            Require(f.View.SelectedIds.Count==2,"框内元件未全部选中");
            int edits=0;
            f.View.MoveSelectionRequested+=(ids,dx,dy)=> { if(ids.Count==2 && dx==1 && dy==0) edits++; };
            var p=f.Center(); float step=f.View.view.Scale;
            f.Single(MotionEventActions.Down,p.X,p.Y); f.Single(MotionEventActions.Move,p.X+step,p.Y); f.Single(MotionEventActions.Up,p.X+step,p.Y);
            Require(edits==1 && f.Moves==0,"多选未作为单次编辑提交");
        });
        Check("折线以一次事务提交，取消不落线", f =>
        {
            f.View.Tool=CanvasTool.Wire;
            var a=CircuitGeometry.Pins(f.Source).Single().Point;
            var b=CircuitGeometry.Pins(f.Sink).Single().Point;
            var bend=new GridPoint(a.X+2,b.Y+2);
            int edits=0;
            f.View.PolylineRequested+=p=> { if (p.SequenceEqual(new[]{a,bend,b})) edits++; };
            void Tap(GridPoint g)
            {
                float x=f.View.view.X(g.X),y=f.View.view.Y(g.Y);
                f.Single(MotionEventActions.Down,x,y); f.Single(MotionEventActions.Up,x,y);
            }
            Tap(a); Tap(bend);
            Require(edits==0 && f.Connections==0 && f.View.route.Count==2,"折线预览提前提交");
            f.View.Tool=CanvasTool.Select;
            Require(f.View.route.Count==0 && edits==0 && f.Connections==0,"取消折线产生提交");
            f.View.Tool=CanvasTool.Wire; Tap(a); Tap(bend); Tap(b);
            Require(edits==1 && f.Connections==0 && f.View.route.Count==0,"折线的点或事务数错误");
        });
        Check("旋转显示面板的按钮实例隔离",f=>
        {
            var child=f.Document.AddSheet("Front panel");
            child.SetSheetProperty("CircuitShape","Display");
            var button=child.Add("Button",new GridPoint(3,5),"push");
            child.Add("Led",new GridPoint(6,9));
            var first=f.Sheet.AddSubcircuit(child.Id,new GridPoint(1,10));
            var second=f.Sheet.AddSubcircuit(child.Id,new GridPoint(10,10));
            f.Sheet.Rotate(second.Id);
            var sim=new CircuitSimulation(f.Document,f.Sheet.Id);
            Require(sim.IsValid,sim.Error ?? "面板编译失败");
            Guid id1=sim.ResolveDisplayChild(first.Id,button.Id) ?? throw new InvalidOperationException("找不到面板一");
            Guid id2=sim.ResolveDisplayChild(second.Id,button.Id) ?? throw new InvalidOperationException("找不到面板二");
            var part=CircuitGeometry.DisplayParts(second).Single(p=>p.Element.Id==button.Id);
            // Child button is unrotated. Project its visual center through the parent's 90° turn.
            var box=CircuitGeometry.Bounds(second);
            float px=box.X+box.Width-(float)part.Y-part.Height/2f, py=box.Y+(float)part.X+part.Width/2f;
            f.View.SetScene(f.Document,f.Sheet,sim); f.View.FitToContent();
            f.View.Tool=CanvasTool.Simulate;
            Guid? hit=null;
            f.View.InputChanged+=(id,down)=> { hit=id; sim.SetButtonPressed(id,down); };
            string initial=sim.ReadSymbol(id1);
            float x=f.View.view.X(px), y=f.View.view.Y(py);
            f.Single(MotionEventActions.Down,x,y); f.Dual(MotionEventActions.PointerDown,1,x,y,x+100,y);
            f.Dual(MotionEventActions.PointerUp,1,x,y,x+100,y); f.Single(MotionEventActions.Up,x,y);
            Require(hit==null && sim.ReadSymbol(id2)==initial,"双指在开关上开始时误按");
            f.Single(MotionEventActions.Down,x,y); f.Single(MotionEventActions.Up,x,y);
            Require(id1!=id2 && hit==id2 && sim.ReadSymbol(id2)!=initial && sim.ReadSymbol(id1)==initial,"按钮命中其他面板实例");
            sim.Stop();
        });
        Check("整图 PNG、稀疏电路标签与密集全图", f =>
        {
            f.View.SelectedId=f.Source.Id; f.View.ZoomBy(2);
            float scale=f.View.view.Scale, x=f.View.view.OffsetX;
            using var output=new MemoryStream();
            WritePng(context,f.Document,f.Sheet,null,output);
            byte[] bytes=output.ToArray();
            using var decoded=BitmapFactory.DecodeByteArray(bytes,0,bytes.Length);
            Require(decoded is { Width:>0, Height:>0 } && f.View.SelectedId==f.Source.Id &&
                f.View.view.Scale==scale && f.View.view.OffsetX==x,"导出失败或变更了视区");
            var bottomRow=new int[decoded!.Width];
            decoded.GetPixels(bottomRow,0,decoded.Width,0,decoded.Height-2,decoded.Width,1);
            Require(bottomRow.Count(pixel=>pixel==Paper.ToArgb())>bottomRow.Length/2,"导出底色错误或包含滚动条");
            var doc=CircuitDocument.New("Port labels");
            var sheet=doc.ActiveSheet;
            var a=sheet.Add("Button",new(1,3),"A");
            var b=sheet.Add("Button",new(1,13),"B");
            var s=sheet.Add("Probe",new(23,3),"S");
            var carry=sheet.Add("Probe",new(23,13),"C");
            sheet.AddWire(CircuitGeometry.Pins(a).Single().Point,CircuitGeometry.Pins(s).Single().Point);
            sheet.AddWire(CircuitGeometry.Pins(b).Single().Point,CircuitGeometry.Pins(carry).Single().Point);
            var sim=new CircuitSimulation(doc,sheet.Id);
            sim.SetButtonPressed(a.Id,true); sim.SetButtonPressed(a.Id,false);
            using var small=new CircuitCanvas(context,1);
            small.Layout(0,0,375,520);
            using var target=Bitmap.CreateBitmap(375,520,Bitmap.Config.Argb8888!)!;
            using var native=new Canvas(target);
            small.SetScene(doc,sheet,sim);
            small.OnDraw(native);
            var captions=small.portLabels.ToDictionary(p=>p.Name,p=>p.Value);
            Require(captions.Count==4 && captions["A"]=="1" && captions["B"]=="0" &&
                captions["S"]=="1" && captions["C"]=="0" && small.labelFont>=13,"全图端口与信号未清楚显示");
            sim.Stop();
            for (int i=0;i<64;i++) sheet.Add("Probe",new(4*(i%8),5*(i/8)),"P"+i);
            small.SetScene(doc,sheet);
            small.FitToContent(); small.OnDraw(native);
            Require(small.portLabels.Count==0,"密集全图仍有多余端口标签");
        });
        Check("富文本段落和嵌入图像原生绘制",f=>
        {
            using var sample=Bitmap.CreateBitmap(4,4,Bitmap.Config.Argb8888!)!;
            sample.EraseColor(Color.Magenta);
            using var encoded=new MemoryStream();
            Require(sample.Compress(Bitmap.CompressFormat.Png!,100,encoded),"图像编码失败");
            var content=new CircuitNoteContent("A\nB",[encoded.ToArray()]) {
                Markup="<Section><Paragraph TextAlignment='Center'><Bold>A</Bold></Paragraph><Paragraph><Italic>B</Italic><Image Width='9' Height='9'/></Paragraph></Section>"
            };
            using var note=f.View.BuildNote(content,120,70);
            Require(note.Layout?.LineCount==2 && note.Text.ToString()=="A\nB\uFFFC","段落或图像位置与原文不同");
            using var paper=Bitmap.CreateBitmap(120,70,Bitmap.Config.Argb8888!)!;
            using var surface=new Canvas(paper);
            note.Layout!.Draw(surface);
            var pixels=new int[120*70];
            paper.GetPixels(pixels,0,120,0,0,120,70);
            Require(pixels.Contains(Color.Magenta.ToArgb()),"内嵌图像没有绘制到画布");
        });
        return $"触屏与导出：{passed}/{results.Count} 通过\n" + string.Join("\n",results);
    }

    private sealed class GestureFixture : IDisposable
    {
        internal readonly CircuitDocument Document = CircuitDocument.New("Touch test");
        internal readonly CircuitSheet Sheet;
        internal readonly CircuitElement Source, Sink;
        internal readonly CircuitCanvas View;
        internal int Moves, Connections;
        private long now = SystemClock.UptimeMillis(), down;
        internal GestureFixture(Context context)
        {
            Sheet=Document.ActiveSheet;
            Source=Sheet.Add("Button",new GridPoint(2,3),"A");
            Sink=Sheet.Add("Probe",new GridPoint(10,4),"Q");
            View=new CircuitCanvas(context);
            View.Layout(0,0,960,720);
            View.SetScene(Document,Sheet);
            View.MoveRequested+=(id,x,y)=> { Moves++; Sheet.Move(id,new GridPoint(x,y)); View.SetScene(Document,Sheet); };
            View.WireRequested+=(x,y,ex,ey)=> { Connections++; Sheet.AddWire(new GridPoint(x,y),new GridPoint(ex,ey)); View.SetScene(Document,Sheet); };
        }
        internal (float X, float Y) Center()
        {
            var b=CircuitGeometry.Bounds(Source);
            return (View.view.X(b.X+b.Width/2f),View.view.Y(b.Y+b.Height/2f));
        }
        internal void Single(MotionEventActions action,float x,float y,int id=7)
            => Send(action,0,[(id,x,y)]);
        internal void Dual(MotionEventActions action,int actionIndex,float x,float y,float bx,float by)
            => Send(action,actionIndex,[(7,x,y),(13,bx,by)]);
        private void Send(MotionEventActions action,int actionIndex,(int Id,float X,float Y)[] points)
        {
            now+=16;
            if(action==MotionEventActions.Down) down=now;
            var properties=points.Select(p=>new MotionEvent.PointerProperties{Id=p.Id,ToolType=MotionEventToolType.Finger}).ToArray();
            var coords=points.Select(p=>new MotionEvent.PointerCoords{X=p.X,Y=p.Y,Pressure=1,Size=1}).ToArray();
            try
            {
                var withIndex=(MotionEventActions)((int)action | (actionIndex<<8));
                using var e=MotionEvent.Obtain(down,now,withIndex,points.Length,properties,coords,0,0,1,1,0,0,InputSourceType.Touchscreen,0)!;
                if (!View.DispatchTouchEvent(e)) throw new InvalidOperationException("画布未接收触摸事件");
            }
            finally
            {
                foreach(var p in properties) p.Dispose();
                foreach(var c in coords) c.Dispose();
            }
        }
        public void Dispose()=>View.Dispose();
    }
}
#endif
