using System.Reflection;
using System.Text.Json.Nodes;
using IronPython.Hosting;
using LogicCircuit;
using LogicCircuit.Editor;
using Microsoft.Scripting.Hosting;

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
    var project = new ScriptProject(CircuitDocument.Load(circuit));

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
