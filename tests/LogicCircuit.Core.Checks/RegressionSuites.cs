// SPDX-License-Identifier: Apache-2.0
internal static class RegressionSuites
{
    internal static readonly (string Name, string ChineseName, Action Run)[] All =
    [
        ("Project format and wire editing", "工程格式与导线编辑", DocumentFormatChecks.Run),
        ("Cross-project subcircuit import", "跨工程导入子电路", SubcircuitImportChecks.Run),
        ("HDL export and geometry", "HDL 导出与元件几何", HdlExportChecks.Run),
        ("Hierarchy, signals and clocked simulation", "电路层级、信号与时钟仿真", SimulationChecks.Run),
        ("Memory, displays, sensors and sound", "存储、显示、传感器与声音", DeviceRegressionChecks.Run),
        ("Truth table and scripting API", "真值表与脚本接口", AnalysisChecks.Run),
    ];
}
