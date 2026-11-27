using System.Reflection;
using System.Text.Json.Nodes;
using IronPython.Hosting;
using LogicCircuit;
using LogicCircuit.Editor;
using Microsoft.Scripting.Hosting;
using LogicCircuit.MobilePilot;

if (args.Length != 1) {
    Console.Error.WriteLine("Usage: dotnet run --project tests/LogicCircuit.NibbleCpu.Checks -- <NibbleCPU directory>");
    return 2;
}

try {
    string folder = Path.GetFullPath(args[0]);
    string suiteFile = Path.Combine(folder,"test_native.py");
    string suite = File.ReadAllText(suiteFile);
    var baseline = JsonNode.Parse(File.ReadAllText(Path.Combine(folder,"native-test-results.json")))?.AsObject()
        ?? throw new InvalidDataException("Missing desktop results.");
    if ((string?)baseline["status"] != "PASS" || (int?)baseline["assertions"] is not > 0)
        throw new InvalidDataException("A passing desktop baseline is required.");
    using var circuit = File.OpenRead(Path.Combine(folder,"NibbleCPU.CircuitProject"));
    var document = CircuitDocument.Load(circuit);
    var project = new ScriptProject(document);
    var demo = new NibbleDemoChecks(document);
    var runtime = new CircuitSimulation(document,demo.Sheet.Id);
    try {
        NibbleDemoChecks.Require(runtime.IsValid,runtime.Error ?? "Demo setup failed.");
        NibbleDemoChecks.Pulse(runtime,demo.Reset);
        NibbleDemoChecks.Require(demo.Read(runtime) == new NibbleDemoChecks.Values(0,0,0,0,1),"RESET did not clear PC/A/OUT.");
        foreach (var row in baseline["trace"]!.AsArray()) {
            NibbleDemoChecks.Pulse(runtime,demo.Step);
            var expected = new NibbleDemoChecks.Values((int)row!["PC"]!, (int)row["A"]!, (int)row["OUT"]!,
                (int)row["HALT"]!, (int)row["A"]! == 0 ? 1 : 0);
            var actual = demo.Read(runtime);
            NibbleDemoChecks.Require(actual == expected,$"STEP {row["cycle"]}: expected {expected}, got {actual}.");
            if ((int)row["cycle"]! == 2) {
                NibbleDemoChecks.CheckRunningInstances(runtime);
                NibbleDemoChecks.Require(demo.Read(runtime) == expected,"Inspecting physical registers changed the CPU state.");
            }
        }
        var halt = demo.Read(runtime);
        NibbleDemoChecks.Pulse(runtime,demo.Step);
        NibbleDemoChecks.Require(halt.Halt == 1 && demo.Read(runtime) == halt,"STEP changed a halted CPU.");
        Console.WriteLine("PASS  NibbleCPU panel RESET, 13 STEP cycles, three live Register4 instances, HALT hold");
    } finally { runtime.Stop(); }

    var engine = Python.CreateEngine(new Dictionary<string,object> { ["InterpretedMode"] = true });
    engine.Runtime.LoadAssembly(Assembly.Load("IronPython.Modules"));
    engine.Runtime.LoadAssembly(typeof(CircuitTester).Assembly);
    engine.Runtime.LoadAssembly(typeof(App).Assembly);
    engine.SetSearchPaths(new[] { Path.Combine(AppContext.BaseDirectory,"IPyLib.zip") });
    var scope = engine.CreateScope();
    scope.SetVariable("suite_source",suite);
    scope.SetVariable("suite_file",suiteFile);
    App.SessionProject.Value = project;
    using var script = Assembly.GetExecutingAssembly().GetManifestResourceStream("RunSuite.py")!;
    using var reader = new StreamReader(script);
    try {
        engine.Execute(reader.ReadToEnd(),scope);
    } catch (Exception ex) {
        Console.Error.WriteLine(engine.GetService<ExceptionOperations>().FormatException(ex));
        return 1;
    } finally {
        App.SessionProject.Value = null;
    }

    var result = JsonNode.Parse(scope.GetVariable<string>("report_json"))!.AsObject();
    foreach (string field in new[] { "assertions","groups","trace","output_sequence" }) {
        if (baseline[field] == null || !JsonNode.DeepEquals(baseline[field],result[field]))
            throw new InvalidDataException($"Desktop comparison failed for '{field}'.");
    }
    foreach (var group in result["groups"]!.AsArray())
        Console.WriteLine($"PASS  {group!["assertions"],3}  {group["name"]}");
    Console.WriteLine($"PASS  {result["assertions"]} assertions, {result["trace"]!.AsArray().Count} cycles, OUT {result["output_sequence"]!.ToJsonString()}");
    return 0;
} catch (Exception ex) {
    Console.Error.WriteLine(ex.Message);
    return 1;
}
