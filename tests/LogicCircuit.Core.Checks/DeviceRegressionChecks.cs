using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using LogicCircuit;
using LogicCircuit.Editor;

internal static class DeviceRegressionChecks {
    static void Equal<T>(T expected, T actual) where T : IEquatable<T> {
        if (!actual.Equals(expected)) throw new InvalidOperationException($"Expected {expected}; received {actual}");
    }

    static CircuitElement Fixture(string kind, string parameters) {
        Guid sheet = Guid.NewGuid(), definition = Guid.NewGuid();
        string xml = $"""
            <CircuitProject xmlns="http://LogicCircuit.net/2.0.0.14/CircuitProject.xsd">
            <Project ProjectId="{Guid.NewGuid()}" LogicalCircuitId="{sheet}"/>
            <LogicalCircuit LogicalCircuitId="{sheet}" Name="Fixture"/>
            <{kind} {kind}Id="{definition}" {parameters}/>
            <CircuitSymbol CircuitSymbolId="{Guid.NewGuid()}" CircuitId="{definition}" LogicalCircuitId="{sheet}"/>
            </CircuitProject>
            """;
        return CircuitDocument.Parse(xml).ActiveSheet.Elements.Single();
    }

    static void TestRom() {
        var rom = new DeviceMemory(Fixture("Memory", "AddressBitWidth='2' DataBitWidth='12' Data='vPoj' DualPort='true'"));
        Equal(0xabcu, rom.Read(0));
        Equal(0x23u, rom.Read(1));
        Equal(0u, rom.Read(3));
        rom.Evaluate(0, 1, State.On1, 1);
        var result = rom.Evaluate(0, 1, State.On0, 1);
        Equal(0xabcu, result[0]);
        Equal(0x23u, result[1]);
        rom.SetCell(3, 0xfffeu);
        Equal(0xffeu, rom.Read(3));
        Equal(0xfe, (int)Convert.FromBase64String(rom.EncodeData())[6]);
        rom.SetCell(3, 0);
        Equal("vPoj", rom.EncodeData());
        var word = new DeviceMemory(Fixture("Memory", "AddressBitWidth='1' DataBitWidth='32'"));
        word.SetCell(1, 0xfedcba98u);
        Equal(0xfedcba98u, word.Read(1));
        Equal("AAAAAJi63P4=", word.EncodeData());
        var eightBit = Fixture("Memory","AddressBitWidth='2' DataBitWidth='8' Data='ASNFZw=='");
        Equal("AQAjAEUAZw==", DeviceMemory.ResizeSavedData(eightBit, 2, 16));
        Equal("AQM=", DeviceMemory.ResizeSavedData(eightBit, 1, 4));
    }

    static void TestRam() {
        const string fields = "AddressBitWidth='2' DataBitWidth='8' Writable='true' DualPort='true' Data='Nw==' ";
        var e = Fixture("Memory", fields + "OnStart='Data'");
        // Also exercise projects in which Data is a nested XML element.
        e.Definition!.Attribute("Data")!.Remove();
        e.Definition.Add(new XElement(e.Definition.Name.Namespace + "Data", "Nw=="));
        var ram = new DeviceMemory(e);
        Equal(0x37u, ram.Evaluate(0, 0xff, State.On0, 0)[0]);
        ram.Evaluate(0, 0, State.On1, 0);
        Equal(0x37u, ram.Evaluate(0, 0xff, State.Off, 0)[0]);
        Equal(0x37u, ram.Evaluate(0, 0xff, State.On0, 0)[0]);
        ram.Evaluate(0, 0, State.On1, 1);
        var outputs = ram.Evaluate(1, 0x52, State.On0, 1);
        Equal(0x52u, outputs[0]); Equal(0x52u, outputs[1]);
        Equal(0x52u, ram.Evaluate(1, 0xfe, State.On0, 1)[1]);
        Equal("Nw==", e.Get("Data"));
        ram.SaveOnStop();
        var reloaded = CircuitDocument.Parse(e.Document.ToXml()).ActiveSheet.Elements.Single();
        Equal(0x52u, new DeviceMemory(reloaded).Read(1));
        var rising = new DeviceMemory(Fixture("Memory", fields + "OnStart='Ones' WriteOn1='true'"));
        Equal(0xffu, rising.Evaluate(0, 0x55, State.On1, 0)[0]);
        rising.Evaluate(0, 0x55, State.On0, 0);
        Equal(0x55u, rising.Evaluate(0, 0x55, State.On1, 0)[0]);
        var zeros = Fixture("Memory", fields + "OnStart='Zeros'");
        Equal(0u, new DeviceMemory(zeros).Read(0));
        Equal(0x37u, new DeviceMemory(zeros, editSavedData:true).Read(0));
    }

    static void TestGraphics() {
        foreach (int bus in new[] {1,2,4,8,16,32}) foreach (int bpp in new[] {1,2,4,8}) {
            const int width=9, height=3;
            var image = new DeviceMemory(Fixture("GraphicsArray",
                $"Width='{width}' Height='{height}' DataBitWidth='{bus}' BitsPerPixel='{bpp}' WriteOn1='true'"));
            int stride = (width*bpp+bus-1)/bus;
            uint mask = uint.MaxValue >> (32-bus);
            uint[] cells = new uint[stride*height];
            for (int i=0; i<cells.Length; i++) {
                cells[i] = unchecked(0x9bd65c1du*(uint)(i+1)) & mask;
                image.Evaluate((uint)i, cells[i], State.On0, 0);
                Equal(cells[i], image.Evaluate((uint)i, cells[i], State.On1, 0)[0]);
            }
            for (int y=0; y<height; y++) for (int x=0; x<width; x++) {
                int px=0;
                for (int bit=x*bpp;bit<(x+1)*bpp;bit++)
                    px=px*2+(int)((cells[y*stride+bit/bus]>>(bus-1-bit%bus))&1);
                Equal(px, image.Pixel(x,y));
            }
            image.SetCell((uint)cells.Length, uint.MaxValue);
            Equal(0u,image.Read((uint)cells.Length));
            Equal((long)cells.Count(v=>v!=0),image.Revision);
        }
        var img = new DeviceMemory(Fixture("GraphicsArray","Width='3' Height='1' DataBitWidth='8' BitsPerPixel='4'"));
        img.SetCell(0,0x4a); img.SetCell(1,0x60);
        Equal(unchecked((int)0xffff0000), img.PixelArgb(0,0));
        Equal(unchecked((int)0xff800000), img.PixelArgb(1,0));
        Equal(unchecked((int)0xffffff00), img.PixelArgb(2,0));
    }

    static void TestMatrix() {
        var direct = new DeviceLedMatrix(Fixture("LedMatrix","Rows='2' Columns='3' Colors='2'"));
        direct.Update(new uint[]{0b10_01_11,0b00_11_01},Array.Empty<uint>());
        Equal(3,direct.ColorIndex(0,0)); Equal(2,direct.ColorIndex(0,2)); Equal(1,direct.ColorIndex(1,0));
        var scan = new DeviceLedMatrix(Fixture("LedMatrix","Rows='2' Columns='2' Colors='3' MatrixType='Selector'"));
        scan.Update(new uint[]{1,0},new uint[]{1,4});
        scan.Update(new uint[]{0,1},new uint[]{2,3});
        Equal(1,scan.ColorIndex(0,0)); Equal(4,scan.ColorIndex(0,1));
        Equal(2,scan.ColorIndex(1,0)); Equal(3,scan.ColorIndex(1,1));
        scan.Tick(); Equal(1,scan.ColorIndex(0,0)); scan.Tick(); Equal(0,scan.ColorIndex(0,0));
        Equal(2,scan.ColorIndex(1,0));
    }

    static void TestSensors() {
        DeviceSensor Sensor(string mode,string data="") =>
            new DeviceSensor(Fixture("Sensor",$"SensorType='{mode}' Data='{data}' BitWidth='4'"));
        foreach (var mode in new[]{"Series","Loop"}) {
            var series=Sensor(mode,"0:1 2:2"); Equal(0u,series.Value);
            foreach(var n in new uint[]{1,1,2}) { series.Tick(); Equal(n,series.Value); }
            series.Tick(); Equal(mode=="Loop" ? 1u : 2u,series.Value);
        }
        var manual=Sensor("Manual","FE"); Equal(14u,manual.Value); Equal(true,manual.IsInteractive);
        manual.Value=17; manual.Tick(); Equal(1u,manual.Value);
        var seq=Sensor("Sequence"); for(uint i=1;i<19;i++){seq.Tick();Equal(i%16,seq.Value);}
        var random = Sensor("Random","2:2"); var original=random.Value;
        for(int i=0;i<2;i++){random.Tick();Equal(original,random.Value);}
        for(int i=0;i<100;i++){random.Tick();Equal(true,random.Value<16);}
        var clock = new DeviceSensor(Fixture("Sensor","SensorType='Clock' BitWidth='32'"));
        clock.Tick(); for(int shift=0;shift<32;shift+=4) Equal(true,((clock.Value>>shift)&15)<=9);
        foreach(var mode in new[]{"ASCII","KeyCode"}) {var input=Sensor(mode);Equal(true,input.IsInteractive);input.Value=12;input.Tick();Equal(12u,input.Value);}
    }

    static void TestConnectedDevices() {
        var doc = CircuitDocument.New();
        var sheet = doc.ActiveSheet;
        var ram = sheet.Add("Ram",new GridPoint(20,20));
        sheet.SetProperty(ram.Id,"DualPort","true");
        sheet.SetProperty(ram.Id,"AddressBitWidth","2");
        sheet.SetProperty(ram.Id,"DataBitWidth","8");
        sheet.SetProperty(ram.Id,"OnStart","Data");
        var matrix = sheet.Add("LedMatrix",new GridPoint(50,20));
        sheet.SetProperty(matrix.Id,"Rows","1");
        sheet.SetProperty(matrix.Id,"Columns","8");
        var terminals = CircuitGeometry.Pins(ram).ToDictionary(p=>p.Name);
        int sourceY = -18;
        CircuitElement Input(string terminal) {
            var target=terminals[terminal];
            var pin=sheet.Add("InputPin",new GridPoint(-25,sourceY),terminal);
            sourceY += 7;
            sheet.SetProperty(pin.Id,"BitWidth",target.BitWidth.ToString());
            sheet.AddWire(CircuitGeometry.Pins(pin).Single().Point,target.Point);
            return pin;
        }
        var addr=Input("Address"); var d=Input("DataIn"); var wr=Input("Write"); var addr2=Input("Address2");
        var bus=sheet.AddWire(terminals["DataOut2"].Point,CircuitGeometry.Pins(matrix).Single().Point);
        var sim=new CircuitSimulation(doc,sheet.Id);
        if (!sim.IsValid) throw new Exception(sim.Error);
        foreach(var pair in new[]{(addr,2u),(addr2,2u),(d,0xa5u),(wr,1u),(wr,0u)})
            Equal(true,sim.SetInput(pair.Item1.Id,pair.Item2));
        Equal("0xA5",sim.ReadWire(bus.Id));
        var led=sim.GetDisplayMatrix(matrix.Id)!;
        for(int column=0;column<8;column++) Equal((0xa5>>column)&1,led.ColorIndex(0,column));
        sim.Stop();
        var loaded=CircuitDocument.Parse(doc.ToXml());
        var persisted=loaded.ActiveSheet.Elements.Single(e=>e.Kind=="Memory");
        Equal(0xa5u,new DeviceMemory(persisted).Read(2));
    }

    static void TestSoundAndKeyboardFixture() {
        using var stream = typeof(DeviceRegressionChecks).Assembly.GetManifestResourceStream("PhonePeripherals.CircuitProject")
            ?? throw new FileNotFoundException("Missing peripheral fixture.");
        var doc = CircuitDocument.Load(stream);
        var sheet = doc.ActiveSheet;
        var simulation = new CircuitSimulation(doc,sheet.Id);
        if (!simulation.IsValid) throw new Exception(simulation.Error);
        var buttons = sheet.Elements.Where(e=>e.Kind=="Button").ToArray();
        Equal(false,simulation.SoundActive);
        simulation.SetButtonPressed(buttons[0].Id,true); Equal(true,simulation.SoundActive);
        simulation.SetButtonPressed(buttons[1].Id,true); Equal(true,simulation.SoundActive);
        simulation.SetButtonPressed(buttons[0].Id,true); Equal(true,simulation.SoundActive);
        simulation.SetButtonPressed(buttons[1].Id,true); Equal(false,simulation.SoundActive);
        foreach (var sensor in sheet.Elements.Where(e=>e.Kind=="Sensor")) {
            uint value = sensor.Label switch { "ASCII"=>65u, "KeyCode"=>44u, _=>0xabu };
            var probe = sheet.Elements.Single(e=>e.Label==sensor.Label+" out");
            Equal(true,simulation.SetInput(sensor.Id,value));
            Equal("0x"+value.ToString("X"),simulation.ReadSymbol(probe.Id));
        }
        simulation.SetButtonPressed(buttons[0].Id,true); simulation.Stop(); Equal(false,simulation.SoundActive);
    }

    public static void Run() {
    var cases = new (string Name, Action Check)[] {
        ("ROM and native byte order",TestRom), ("RAM edge writes, dual ports and saved contents",TestRam),
        ("Graphics array packing and palette",TestGraphics), ("LED matrix direct and row scanning",TestMatrix),
        ("Sensor modes and timing",TestSensors), ("Wired RAM to matrix, power down and reopen",TestConnectedDevices),
        ("Phone audio and keyboard fixture wiring",TestSoundAndKeyboardFixture)
    };
    foreach (var (name,check) in cases) {
        check();
        Console.WriteLine($"PASS {name}");
    }

    }
}
