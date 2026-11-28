// SPDX-License-Identifier: Apache-2.0
using Resource = global::LogicCircuit.Android.Resource;

namespace LogicCircuit.AndroidPilot;

internal static class DesktopMenuIcons
{
    // These command names and IconPath assignments come from the desktop MainFrame and Editor.
    internal static int ForCommand(string? commandName) => commandName switch
    {
        "CommandNew" => Resource.Drawable.lc_menu_file_new,
        "CommandOpen" => Resource.Drawable.lc_menu_file_open,
        "CommandSave" => Resource.Drawable.lc_menu_file_save,
        "CommandSaveAs" => Resource.Drawable.lc_menu_file_save_as,
        "CommandImport" => Resource.Drawable.lc_menu_file_import,
        "CommandExportImage" => Resource.Drawable.lc_menu_file_export_image,
        "CommandClose" => Resource.Drawable.lc_menu_file_close,
        "CommandHelp" => Resource.Drawable.lc_menu_f1_help,
        "CommandOptions" => Resource.Drawable.lc_menu_tools_options,
        "CommandIronPython" => Resource.Drawable.lc_menu_python_console,
        "CommandUndo" => Resource.Drawable.lc_menu_edit_undo,
        "CommandRedo" => Resource.Drawable.lc_menu_edit_redo,
        "CommandCut" => Resource.Drawable.lc_menu_edit_cut,
        "CommandCopy" => Resource.Drawable.lc_menu_edit_copy,
        "CommandPaste" => Resource.Drawable.lc_menu_edit_paste,
        "CommandSelectAll" => Resource.Drawable.lc_menu_edit_select_all,
        "CommandRotateLeft" => Resource.Drawable.lc_menu_edit_rotate_left,
        "CommandRotateRight" => Resource.Drawable.lc_menu_edit_rotate_right,
        "CommandAlignTop" => Resource.Drawable.lc_menu_align_top,
        "CommandAlignMiddle" => Resource.Drawable.lc_menu_align_middle,
        "CommandAlignBottom" => Resource.Drawable.lc_menu_align_bottom,
        "CommandAlignLeft" => Resource.Drawable.lc_menu_align_left,
        "CommandAlignCenter" => Resource.Drawable.lc_menu_align_center,
        "CommandAlignRight" => Resource.Drawable.lc_menu_align_right,
        "CommandCircuitProject" => Resource.Drawable.lc_menu_circuit_project_property,
        "CommandCircuitCurrent" => Resource.Drawable.lc_menu_circuit_property,
        "CommandCircuitNew" => Resource.Drawable.lc_menu_circuit_new,
        "CommandCircuitUsage" => Resource.Drawable.lc_menu_circuit_used_by,
        "CommandFind" => Resource.Drawable.lc_menu_circuit_search,
        "CommandTruthTable" => Resource.Drawable.lc_menu_circuit_table,
        "CommandPower" => Resource.Drawable.lc_menu_circuit_power,
        "CommandReport" => Resource.Drawable.lc_menu_circuit_report,
        "CommandOscilloscope" => Resource.Drawable.lc_menu_circuit_pulse,
        _ => 0
    };
}
