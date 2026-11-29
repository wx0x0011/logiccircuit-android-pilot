// SPDX-License-Identifier: GPL-3.0-only
internal static class RegressionSuites
{
    internal static readonly (string Name, Action Run)[] All =
    [
        ("Project format and wire editing", DocumentFormatChecks.Run),
        ("Cross-project subcircuit import", SubcircuitImportChecks.Run),
        ("HDL export and geometry", HdlExportChecks.Run),
        ("Hierarchy, signals and clocked simulation", SimulationChecks.Run),
        ("Memory, displays, sensors and sound", DeviceRegressionChecks.Run),
        ("Truth table and scripting API", AnalysisChecks.Run),
    ];
}
