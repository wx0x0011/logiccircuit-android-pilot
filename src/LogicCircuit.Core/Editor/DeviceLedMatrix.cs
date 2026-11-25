// Portable logic for LogicCircuit.org's individual and row-selector LED matrices.
// SPDX-License-Identifier: Apache-2.0
using System;

namespace LogicCircuit.Editor;

public sealed class DeviceLedMatrix {
    public int Rows { get; }
    public int Columns { get; }
    public int ColorBits { get; }
    public bool Selector { get; }
    private readonly byte[] visible;
    private readonly byte[] remaining;
    private readonly byte[] requested;
    private readonly uint mask;
    private readonly bool[] selected;

    public DeviceLedMatrix(CircuitElement element) {
        Rows = element.Number("Rows", 1, 1, 10);
        Columns = element.Number("Columns", 1, 1, 10);
        ColorBits = element.Number("Colors", 1, 1, 3);
        Selector = element.Get("MatrixType", "Individual") is "Selector" or "1";
        mask = DeviceSettings.Mask(ColorBits);
        visible = new byte[Rows * Columns];
        remaining = new byte[visible.Length];
        requested = new byte[visible.Length];
        selected = new bool[Rows];
    }

    public void Update(uint[] rowValues, uint[] columnValues) {
        if (rowValues.Length != Rows || (Selector && columnValues.Length != Columns))
            throw new ArgumentException("LED matrix input bus count differs from its configured dimensions.");
        for (int row = 0; row < Rows; row++) {
            bool enable = (rowValues[row] & 1) != 0;
            bool rowChanged = Selector && selected[row] != enable;
            selected[row] = enable;
            for (int column = 0; column < Columns; column++) {
                uint value = Selector
                    ? (enable ? columnValues[column] : 0)
                    : rowValues[row] >> (column * ColorBits);
                int index = row * Columns + column;
                byte color = (byte)(value & mask);
                if (!rowChanged && requested[index] == color) continue;
                requested[index] = color;
                if (Selector && color == 0) remaining[index] = (byte)Rows;
                else {
                    visible[index] = color;
                    remaining[index] = 0;
                }
            }
        }
    }

    public void Tick() {
        if (!Selector) return;
        for (int i = 0; i < remaining.Length; i++)
            if (remaining[i] != 0 && --remaining[i] == 0) visible[i] = 0;
    }

    public int ColorIndex(int row, int column) {
        if ((uint)row >= Rows || (uint)column >= Columns) throw new ArgumentOutOfRangeException();
        return visible[row * Columns + column];
    }
    public int ColorArgb(int row, int column) {
        int index = ColorIndex(row, column);
        if (index == 0) return unchecked((int)0xff1f2b1f);
        int color = (index & 1) * 0xff0000 | (index & 2) / 2 * 0x00ff00 | (index & 4) / 4 * 0x0000ff;
        return unchecked((int)0xff000000) | color;
    }
}
