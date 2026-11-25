// Portable sensor behavior adapted from LogicCircuit.org FunctionSensor,
// upstream aec3418d. SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Globalization;

namespace LogicCircuit.Editor;

public sealed class DeviceSensor {
    private readonly string mode;
    private readonly uint mask;
    private readonly List<(int Tick, uint Value)> points = new();
    private int nextPoint, tick;
    private int interval, minTicks = 10, maxTicks = 20;
    private uint value;

    public bool IsInteractive => mode is "Manual" or "KeyCode" or "ASCII";
    public uint Value { get => value; set => this.value = value & mask; }

    public DeviceSensor(CircuitElement element) {
        mode = element.Get("SensorType", "Random") switch {
            "0" => "Series", "1" => "Loop", "2" => "Random", "3" => "Manual",
            "4" => "KeyCode", "5" => "ASCII", "6" => "Sequence", "7" => "Clock", var name => name
        };
        mask = DeviceSettings.Mask(element.Number("BitWidth", 1, 1, 32));
        string data = element.Get("Data");
        switch (mode) {
            case "Series":
            case "Loop":
                int last = -1;
                foreach (string item in data.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) {
                    if (!ParsePair(item, out int time, out uint val) || time <= last) {
                        points.Clear();
                        break;
                    }
                    points.Add((time, val & mask));
                    last = time;
                }
                if (points.Count == 0) points.Add((0, 0));
                break;
            case "Manual":
                if (uint.TryParse(data, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var manual)) Value = manual;
                break;
            case "Random":
                if (ParsePair(data, out int min, out uint max) && min >= 1 && max >= min && max <= int.MaxValue) {
                    minTicks = min;
                    maxTicks = (int)max;
                }
                NextRandom();
                break;
        }
    }

    private static bool ParsePair(string item, out int time, out uint value) {
        time = 0;
        value = 0;
        string[] pair = item.Split(':');
        return pair.Length == 2 &&
            int.TryParse(pair[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out time) &&
            uint.TryParse(pair[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    private void NextRandom() {
        interval = Random.Shared.Next(minTicks, maxTicks);
        tick = 0;
        // The desktop 32-bit random source uses Random.Next(int.MaxValue).
        long exclusive = mask == uint.MaxValue ? int.MaxValue : (long)mask + 1;
        Value = (uint)Random.Shared.NextInt64(exclusive);
    }

    public void Tick() {
        switch (mode) {
            case "Loop":
            case "Series":
                if (nextPoint < points.Count && points[nextPoint].Tick == tick++) {
                    Value = points[nextPoint++].Value;
                    if (nextPoint == points.Count && mode == "Loop") {
                        tick = 0;
                        nextPoint = 0;
                    }
                }
                break;
            case "Sequence":
                Value = unchecked(value + 1);
                break;
            case "Random":
                if (tick++ == interval) NextRandom();
                break;
            case "Clock":
                var now = DateTime.Now;
                Value = Bcd(now.Hour) << 24 | Bcd(now.Minute) << 16 | Bcd(now.Second) << 8 | Bcd(now.Millisecond / 10);
                break;
        }
    }

    private static uint Bcd(int n) => (uint)((n / 10) * 16 + n % 10);
}
