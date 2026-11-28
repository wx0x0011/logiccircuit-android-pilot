// SPDX-License-Identifier: Apache-2.0
// Portable layout based on LogicCircuit's Circuit, Gate, PinComparer and Symbol (aec3418).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace LogicCircuit.Editor;

public readonly record struct CircuitTerminal(GridPoint Point, string Name, bool IsOutput, int BitWidth, Guid? PinId);
public readonly record struct CircuitBounds(int X, int Y, int Width, int Height);

public readonly record struct CircuitDisplayPart(CircuitElement Element, double X, double Y, int Width, int Height);

public static class CircuitGeometry
{
    private enum Side { Left, Top, Right, Bottom }
    private readonly record struct Port(string Name, Side Side, bool Output, int Bits, Guid? Id);
    private sealed class Layout
    {
        public int Width = 2, Height = 2;
        public readonly List<Port> Ports = [];
        public bool IsDisplay;
        public bool DisplayCycle;
        public IReadOnlyList<CircuitDisplayPart> Children = Array.Empty<CircuitDisplayPart>();

        public void Add(string name, Side side, bool output = false, int bits = 1, Guid? id = null)
            => Ports.Add(new Port(name, side, output, bits, id));
    }

    public static IReadOnlyList<CircuitDisplayPart> DisplayParts(CircuitElement element)
        => element.Kind == "Subcircuit" ? Describe(element, []).Children : Array.Empty<CircuitDisplayPart>();

    public static (int Width, int Height) Size(CircuitElement element)
    {
        var body = Describe(element, []);
        return (body.Width, body.Height);
    }

    public static CircuitBounds Bounds(CircuitElement element)
    {
        var body = Describe(element, []);
        return Bounds(element, body);
    }

    private static CircuitBounds Bounds(CircuitElement element, Layout body)
    {
        var a = Transform(element, body, 0, 0);
        var b = Transform(element, body, body.Width, body.Height);
        return new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
    }

    public static IReadOnlyList<CircuitTerminal> Pins(CircuitElement element)
    {
        var body = Describe(element, []);
        var result = new CircuitTerminal[body.Ports.Count];
        Span<int> counts = stackalloc int[4];
        Span<int> positions = stackalloc int[4];
        counts.Clear();
        positions.Clear();
        foreach (var port in body.Ports) counts[(int)port.Side]++;

        for (int i = 0; i < result.Length; i++)
        {
            var port = body.Ports[i];
            var side = (int)port.Side;
            var vertical = port.Side == Side.Left || port.Side == Side.Right;
            var length = vertical ? body.Height : body.Width;
            int offset = counts[side] == 1 ? length / 2 : 1 + positions[side] * ((length - 2) / (counts[side] - 1));
            positions[side]++;
            int x = vertical ? (port.Side == Side.Left ? 0 : body.Width) : offset;
            int y = vertical ? offset : (port.Side == Side.Top ? 0 : body.Height);
            result[i] = new(Transform(element, body, x, y), port.Name, port.Output, port.Bits, port.Id);
        }
        return result;
    }

    // Both dimensions odd: the center is a half-grid point. Mixed parity:
    // LogicCircuit floors both coordinates so a 90° turn still lands on the integer grid.
    private static GridPoint Transform(CircuitElement element, Layout body, int x, int y)
    {
        int cx2 = body.Width, cy2 = body.Height;
        if (((cx2 ^ cy2) & 1) != 0) { cx2 &= ~1; cy2 &= ~1; }
        (x, y) = (element.Rotation & 3) switch
        {
            1 => ((cx2 + cy2) / 2 - y, (cy2 - cx2) / 2 + x),
            2 => (cx2 - x, cy2 - y),
            3 => ((cx2 - cy2) / 2 + y, (cy2 + cx2) / 2 - x),
            _ => (x, y)
        };
        return new(element.Position.X + x, element.Position.Y + y);
    }

    private static int Number(CircuitElement e, string key, int fallback, int min, int max)
        => Math.Clamp(int.TryParse(e.Get(key), out var n) ? n : fallback, min, max);

    private static bool Flag(CircuitElement e, string key)
        => e.Get(key) is "1" || bool.TryParse(e.Get(key), out bool on) && on;

    private static Side PinSide(CircuitElement e, Side fallback)
        => Enum.TryParse<Side>(e.Get("PinSide"), true, out var side) && Enum.IsDefined(side) ? side : fallback;

    private static Layout Describe(CircuitElement e, HashSet<Guid> parents)
    {
        var body = new Layout();
        switch (e.Kind)
        {
            case "And": case "Or": case "Xor": case "Not":
                int count = e.Kind == "Not" ? 1 : Math.Clamp(e.InputCount, 2, 18);
                body.Width = 3;
                body.Height = Math.Max(4, count + 1);
                for (int i = 1; i <= count; i++) body.Add($"x{i}", Side.Left);
                body.Add("q", Side.Right, true);
                break;
            case "TriState1": case "TriState2":
                body.Width = 3;
                body.Height = 4;
                body.Add("x1", Side.Left);
                body.Add("Enable", e.Kind == "TriState1" ? Side.Bottom : Side.Top);
                body.Add("q", Side.Right, true);
                break;
            case "Clock":
                body.Add("q", Side.Right, true);
                break;
            case "SevenSegment":
                body.Width = 3;
                body.Height = 5;
                body.IsDisplay = true;
                for (int i = 0; i < 8; i++) body.Add(i < 7 ? ((char)('a' + i)).ToString() : "dot", i < 4 ? Side.Left : Side.Right);
                break;
            case "Led":
                body.IsDisplay = true;
                body.Add("x1", Side.Left);
                break;
            case "InputPin": case "OutputPin":
                bool input = e.Kind == "InputPin";
                body.Add(input ? "q" : "x1", input ? Side.Right : Side.Left, input, Number(e, "BitWidth", 1, 1, 32));
                break;
            case "Button": case "Constant": case "Sensor":
                if (e.Kind == "Sensor")
                {
                    body.Width = 4;
                    body.Height = 3;
                    body.IsDisplay = e.Get("SensorType") is "ASCII" or "KeyCode";
                }
                else if (e.Kind == "Button")
                {
                    body.Width = Number(e, "Width", 2, 2, 20);
                    body.Height = Number(e, "Height", 2, 2, 20);
                    body.IsDisplay = true;
                }
                body.Add("q", PinSide(e, Side.Right), true, e.Kind == "Button" ? 1 : Number(e, "BitWidth", 1, 1, 32));
                break;
            case "Probe":
                body.Add("x1", PinSide(e, Side.Left), bits: 0);
                break;
            case "Sound":
                body.Width = body.Height = 3;
                body.Add("x1", PinSide(e, Side.Left));
                break;
            case "Memory": case "GraphicsArray":
                DescribeMemory(e, body);
                break;
            case "LedMatrix":
                DescribeLedMatrix(e, body);
                break;
            case "Splitter":
                DescribeSplitter(e, body);
                break;
            case "Subcircuit":
                DescribeSubcircuit(e, body, parents);
                break;
            case "TextNote":
                body.Width = Number(e, "Width", 10, 1, int.MaxValue);
                body.Height = Number(e, "Height", 10, 1, int.MaxValue);
                break;
        }
        return body;
    }

    private static void DescribeMemory(CircuitElement e, Layout body)
    {
        bool graphics = e.Kind == "GraphicsArray";
        int data = Number(e, "DataBitWidth", graphics ? 8 : 1, 1, 32);
        int address;
        if (graphics)
        {
            data = (int)BitOperations.RoundUpToPowerOf2((uint)data);
            int pixels = (int)BitOperations.RoundUpToPowerOf2((uint)Number(e, "BitsPerPixel", 1, 1, 8));
            int width = Number(e, "Width", 160, 1, 640), height = Number(e, "Height", 120, 1, 480);
            int zoom = Number(e, "Zoom", 1, 1, 4);
            int cells = ((width * pixels + data - 1) / data) * height;
            address = Math.Max(1, 32 - BitOperations.LeadingZeroCount((uint)(cells - 1)));
            body.Width = Math.Max(2, (width * zoom + 20) / 18);
            body.Height = Math.Max(3, (height * zoom + 20) / 18);
            body.IsDisplay = true;
        }
        else
        {
            address = Number(e, "AddressBitWidth", 1, 1, 16);
            body.Width = 3;
            body.Height = 4;
        }
        body.Add("Address", Side.Left, bits: address);
        body.Add("DataOut", Side.Right, true, data);
        if (graphics || Flag(e, "Writable"))
        {
            body.Add("DataIn", Side.Left, bits: data);
            body.Add("Write", Side.Bottom);
        }
        if (!graphics && Flag(e, "DualPort"))
        {
            body.Add("Address2", Side.Left, bits: address);
            body.Add("DataOut2", Side.Right, true, data);
        }
    }

    private static void DescribeLedMatrix(CircuitElement e, Layout body)
    {
        int rows = Number(e, "Rows", 1, 1, 10), columns = Number(e, "Columns", 1, 1, 10);
        int colors = Number(e, "Colors", 1, 1, 3);
        body.Width = columns + 1;
        body.Height = rows + 1;
        body.IsDisplay = true;
        bool selector = e.Get("MatrixType") is "Selector" or "1";
        if (selector)
            for (int i = 0; i < columns; i++) body.Add($"Column{i}", Side.Top, bits: colors);
        for (int i = 0; i < rows; i++) body.Add($"Row{i}", Side.Left, bits: selector ? 1 : columns * colors);
    }

    private static void DescribeSplitter(CircuitElement e, Layout body)
    {
        int count = Number(e, "PinCount", 2, 2, 32);
        int bits = Number(e, "BitWidth", count, count, 32);
        bool clockwise = Flag(e, "Clockwise");
        body.Width = 1;
        body.Height = count + 1;
        for (int i = 0, first = 0; i < count; i++)
        {
            int width = bits / count + (i < bits % count ? 1 : 0);
            body.Add($"bit{first}", clockwise ? Side.Right : Side.Left, bits: width);
            first += width;
        }
        body.Add("Wide", clockwise ? Side.Left : Side.Right, bits: bits);
    }

    internal static IEnumerable<CircuitElement> OrderedPins(CircuitSheet sheet) =>
        sheet.Elements.Where(p => p.Kind is "InputPin" or "OutputPin")
            .OrderBy(p => Number(p, "Index", 0, int.MinValue, int.MaxValue))
            .ThenBy(p => p.Position.Y).ThenBy(p => p.Position.X)
            .ThenBy(p => p.Get("Name"), StringComparer.Ordinal);

    private static void DescribeSubcircuit(CircuitElement e, Layout body, HashSet<Guid> parents)
    {
        body.Width = 3;
        body.Height = 4;
        var child = e.Document.FindSheet(e.DefinitionId);
        if (child is null) return;
        var elements = child.Elements;
        foreach (var pin in OrderedPins(child))
            body.Add(pin.Get("Name", pin.Label), PinSide(pin, Side.Left), pin.Kind == "OutputPin",
                Number(pin, "BitWidth", 1, 1, 32), pin.DefinitionId);
        int minWidth = 1 + Math.Max(body.Ports.Count(p => p.Side == Side.Top), body.Ports.Count(p => p.Side == Side.Bottom));
        int minHeight = 1 + Math.Max(body.Ports.Count(p => p.Side == Side.Left), body.Ports.Count(p => p.Side == Side.Right));
        body.Width = Math.Max(3, minWidth);
        body.Height = Math.Max(4, minHeight);
        if (e.Get("CircuitShape") != "Display") return;
        if (parents.Count >= 256 || !parents.Add(child.Id)) { body.DisplayCycle = true; return; }
        CircuitBounds? union = null;
        var visible = new List<(CircuitElement Symbol,int Width,int Height)>();
        foreach (var symbol in elements)
        {
            if (symbol.Kind is not ("Button" or "Led" or "SevenSegment" or "LedMatrix" or "Sensor" or "GraphicsArray" or "Subcircuit")) continue;
            var nested = Describe(symbol, parents);
            if (nested.DisplayCycle) { body.DisplayCycle = true; break; }
            if (!nested.IsDisplay) continue;
            var r = Bounds(symbol, nested);
            visible.Add((symbol, nested.Width, nested.Height));
            if (union is { } current)
            {
                int x = Math.Min(current.X, r.X), y = Math.Min(current.Y, r.Y);
                union = new(x, y, Math.Max(current.X + current.Width, r.X + r.Width) - x,
                    Math.Max(current.Y + current.Height, r.Y + r.Height) - y);
            }
            else union = r;
        }
        parents.Remove(child.Id);
        if (!body.DisplayCycle && union is { } display)
        {
            body.Width = Math.Max(minWidth, display.Width);
            body.Height = Math.Max(minHeight, display.Height);
            double x0 = (body.Width - display.Width) / 2.0 - display.X;
            double y0 = (body.Height - display.Height) / 2.0 - display.Y;
            body.Children = visible.Select(v => new CircuitDisplayPart(v.Symbol, v.Symbol.Position.X + x0,
                v.Symbol.Position.Y + y0, v.Width, v.Height)).ToArray();
            body.IsDisplay = true;
        }
    }
}
