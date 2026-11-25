// Portable behavior adapted from LogicCircuit.org Memory, FunctionMemory, and
// FunctionGraphicsArray, upstream aec3418d. SPDX-License-Identifier: Apache-2.0
using System;
using System.Globalization;
using System.IO;

namespace LogicCircuit.Editor;

internal static class DeviceSettings {
    internal static int Number(this CircuitElement element, string field, int fallback, int min, int max) =>
        int.TryParse(element.Get(field), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? Math.Clamp(value, min, max) : fallback;

    internal static bool Flag(this CircuitElement element, string field) =>
        element.Get(field) is "1" || bool.TryParse(element.Get(field), out bool value) && value;

    internal static uint Mask(int width) => uint.MaxValue >> (32 - width);

    internal static int PowerOfTwo(int value) {
        int n = 1;
        while (n < value) n <<= 1;
        return n;
    }
}

public sealed class DeviceMemory {
    private readonly CircuitElement element;
    private readonly byte[] bytes;
    private readonly uint[] outputs = new uint[2];
    private readonly bool writable, dual, writeOn1, preserveData;
    private readonly int strideCells, strideBytes, cellBytes;
    private readonly uint mask;
    private State oldWrite = State.Off;
    public int Width { get; }
    public int Height { get; }
    public int BitsPerPixel { get; }
    public int DataBitWidth { get; }
    public int CellCount { get; }
    public bool IsGraphics => BitsPerPixel != 0;
    public long Revision { get; private set; }

    public DeviceMemory(CircuitElement element) : this(element, false) { }

    // The memory editor opens the saved image even for RAM set to randomize on power-up.
    public DeviceMemory(CircuitElement element, bool editSavedData) {
        this.element = element;
        bool graphics = element.Definition?.Name.LocalName == "GraphicsArray" || element.Kind == "GraphicsArray";
        writable = graphics || element.Flag("Writable") || element.Kind.Equals("RAM", StringComparison.OrdinalIgnoreCase);
        dual = !graphics && element.Flag("DualPort");
        writeOn1 = element.Flag("WriteOn1");
        string startup = element.Get("OnStart", graphics ? "Zeros" : "Random") switch {
            "0" => "Random", "1" => "Zeros", "2" => "Ones", "3" => "Data", var name => name
        };
        if (graphics) {
            DataBitWidth = DeviceSettings.PowerOfTwo(element.Number("DataBitWidth", 8, 1, 32));
            BitsPerPixel = DeviceSettings.PowerOfTwo(element.Number("BitsPerPixel", 1, 1, 8));
            Width = element.Number("Width", 160, 1, 640);
            Height = element.Number("Height", 120, 1, 480);
            strideCells = (Width * BitsPerPixel + DataBitWidth - 1) / DataBitWidth;
            strideBytes = (strideCells * DataBitWidth + 7) / 8;
            CellCount = strideCells * Height;
            bytes = new byte[strideBytes * Height];
        } else {
            DataBitWidth = element.Number("DataBitWidth", 1, 1, 32);
            int addressBits = element.Number("AddressBitWidth", 1, 1, 16);
            CellCount = 1 << addressBits;
            cellBytes = (DataBitWidth + 7) / 8;
            bytes = new byte[CellCount * cellBytes];
        }
        mask = DeviceSettings.Mask(DataBitWidth);
        preserveData = !graphics && writable && startup == "Data";
        if (!graphics && (!writable || preserveData || editSavedData)) {
            string data = element.Get("Data");
            if (!string.IsNullOrWhiteSpace(data)) {
                try {
                    byte[] raw = Convert.FromBase64String(data);
                    Array.Copy(raw, bytes, Math.Min(raw.Length, bytes.Length));
                } catch (FormatException ex) {
                    throw new InvalidDataException("Invalid Base64 in memory " + element.Label, ex);
                }
            }
        } else if (startup == "Random") {
            Random.Shared.NextBytes(bytes);
        } else if (startup == "Ones") {
            Array.Fill(bytes, (byte)0xff);
        }
    }

    public uint[] Evaluate(uint address, uint data, State write, uint address2) {
        State active = writeOn1 ? State.On1 : State.On0;
        State inactive = writeOn1 ? State.On0 : State.On1;
        if (writable && write == active && oldWrite == inactive) SetCell(address, data);
        oldWrite = write;
        outputs[0] = Read(address);
        outputs[1] = dual ? Read(address2) : 0u;
        return outputs;
    }

    public uint Read(uint address) {
        if (address >= CellCount) return 0;
        int addr = (int)address;
        if (!IsGraphics) {
            uint word = 0;
            for (int n = 0; n < cellBytes; n++) word |= (uint)bytes[addr * cellBytes + n] << (8 * n);
            return word & mask;
        }
        int cellBit = addr % strideCells * DataBitWidth;
        int offset = addr / strideCells * strideBytes + cellBit / 8;
        if (DataBitWidth < 8) return (uint)(bytes[offset] >> (8 - cellBit % 8 - DataBitWidth)) & mask;
        uint result = 0;
        for (int i = 0; i < DataBitWidth / 8; i++) result = (result << 8) | bytes[offset + i];
        return result;
    }

    // Used by rising/falling-edge writes and by the editor for manually entered ROM data.
    public void SetCell(uint address, uint value) {
        if (address >= CellCount) return;
        value &= mask;
        if (Read(address) == value) return;
        int addr = (int)address;
        if (!IsGraphics) {
            for (int n = 0; n < cellBytes; n++) bytes[addr * cellBytes + n] = (byte)(value >> (n * 8));
        } else {
            int cellBit = addr % strideCells * DataBitWidth;
            int offset = addr / strideCells * strideBytes + cellBit / 8;
            if (DataBitWidth < 8) {
                int shift = 8 - cellBit % 8 - DataBitWidth;
                bytes[offset] = (byte)(((uint)bytes[offset] & ~(mask << shift)) | (value << shift));
            } else {
                for (int n = DataBitWidth / 8 - 1; n >= 0; n--) {
                    bytes[offset + n] = (byte)value;
                    value >>= 8;
                }
            }
        }
        Revision++;
    }

    public int Pixel(int x, int y) {
        if ((uint)x >= Width || (uint)y >= Height) throw new ArgumentOutOfRangeException();
        int bit = x * BitsPerPixel;
        return (bytes[y * strideBytes + bit / 8] >> (8 - BitsPerPixel - bit % 8)) & ((1 << BitsPerPixel) - 1);
    }

    private static readonly int[] Halftone16 = {
        0, 0x0000ff, 0x00ff00, 0x00ffff, 0xff0000, 0xff00ff, 0xffff00, 0xffffff,
        0xc0c0c0, 0x808080, 0x800000, 0x008000, 0x000080, 0x808000, 0x800080, 0x008080
    };

    public int PixelArgb(int x, int y) {
        int index = Pixel(x, y);
        int rgb = BitsPerPixel switch {
            1 => index * 0xffffff,
            2 => index * 0x555555,
            4 => Halftone16[index],
            _ => (((index / 32 * 255 + 3) / 7) << 16) |
                 ((((index / 4 % 8) * 255 + 3) / 7) << 8) | ((index % 4) * 85)
        };
        return unchecked((int)0xff000000) | rgb;
    }

    public string EncodeData() {
        if (IsGraphics) throw new InvalidOperationException("Graphics arrays have no saved Data field.");
        return Encode(bytes);
    }

    private static string Encode(byte[] bytes) {
        int count = bytes.Length;
        while (count > 0 && bytes[count - 1] == 0) count--;
        return Convert.ToBase64String(bytes, 0, count,
            count <= 3072 ? Base64FormattingOptions.None : Base64FormattingOptions.InsertLineBreaks);
    }

    // Resizing preserves the numeric value of each address, including when the
    // number of bytes per word changes. Truncated address space is discarded.
    public static string ResizeSavedData(CircuitElement element, int addressBits, int dataBits) {
        if (addressBits is < 1 or > 16 || dataBits is < 1 or > 32)
            throw new ArgumentOutOfRangeException();
        if (string.IsNullOrWhiteSpace(element.Get("Data"))) return "";
        var original = new DeviceMemory(element, editSavedData: true);
        if (original.IsGraphics) throw new InvalidOperationException("Only RAM and ROM have saved cells.");
        int count = 1 << addressBits;
        int size = (dataBits + 7) / 8;
        byte[] resized = new byte[count * size];
        uint mask = DeviceSettings.Mask(dataBits);
        for (int i = 0; i < Math.Min(count, original.CellCount); i++) {
            uint word = original.Read((uint)i) & mask;
            for (int b = 0; b < size; b++) resized[i * size + b] = (byte)(word >> (8 * b));
        }
        return Encode(resized);
    }

    public void SaveOnStop() {
        if (!preserveData || Revision == 0) return;
        var definition = element.Definition ?? throw new InvalidOperationException("Missing memory definition.");
        definition.Write("Data", EncodeData());
    }
}
