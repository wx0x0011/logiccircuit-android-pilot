// SPDX-License-Identifier: GPL-3.0-only
using IronPython.Hosting;
using LogicCircuit.Editor;
using Microsoft.Scripting.Hosting;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;

namespace LogicCircuit.AndroidPilot;

internal sealed class PythonSession {
    private readonly ScriptEngine engine;
    private readonly ScriptScope scope;
    private readonly ScriptProject project;

    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods,typeof(App))]
    public PythonSession(string library, CircuitDocument document, Stream input, Stream output, Action<string> log) {
        // Android can interpret DLR expressions even when generating native methods is unavailable.
        var runtime=Python.CreateRuntime(new Dictionary<string,object> { ["InterpretedMode"] = true });
        var utf8=new UTF8Encoding(false);
        // PythonContext reads SharedIO during construction. Android has no platform Console.InputEncoding.
        runtime.IO.SetInput(input,utf8);
        runtime.IO.SetOutput(output,utf8);
        runtime.IO.SetErrorOutput(output,utf8);
        engine=Python.GetEngine(runtime);
        engine.Runtime.LoadAssembly(Assembly.Load("IronPython.Modules"));
        engine.Runtime.LoadAssembly(Assembly.Load("IronPython.SQLite"));
        engine.Runtime.LoadAssembly(typeof(ScriptProject).Assembly);
        engine.Runtime.LoadAssembly(typeof(App).Assembly);
        engine.SetSearchPaths(new[] { library });
        scope = engine.CreateScope();
        project = new ScriptProject(document);
        scope.SetVariable("project", project);
        try { scope.SetVariable("tester", project.Tester()); }
        catch (InvalidOperationException ex) { scope.SetVariable("tester", null); log(ex.Message + "\n"); }
        engine.Execute("import clr, sys\nfrom LogicCircuit import App", scope);
    }

    public void Execute(string source) {
        var previous=App.SessionProject.Value;
        App.SessionProject.Value=project;
        try {
            var result = engine.Execute(source,scope);
            if (result != null) engine.Runtime.IO.OutputWriter.WriteLine(engine.Operations.Format(result));
        } catch (Exception ex) {
            engine.Runtime.IO.ErrorWriter.WriteLine(engine.GetService<ExceptionOperations>().FormatException(ex));
        } finally {
            App.SessionProject.Value=previous;
            engine.Runtime.IO.OutputWriter.Flush();
            engine.Runtime.IO.ErrorWriter.Flush();
        }
    }
}
