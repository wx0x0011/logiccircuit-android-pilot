// SPDX-License-Identifier: GPL-3.0-only
using LogicCircuit.Editor;

namespace LogicCircuit;

/// <summary>Desktop-compatible import target for Python's "from LogicCircuit import App".</summary>
public static class App {
    internal static readonly AsyncLocal<ScriptProject?> SessionProject = new();
    private static ScriptProject Project => SessionProject.Value ??
        throw new InvalidOperationException("No circuit is open in this script context.");

    public static CircuitTester CreateTester(string circuitName) => Project.Tester(circuitName);
    public static CircuitTester CreateTester() => Project.Tester();
}
