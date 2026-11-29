// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private enum WorkbenchOrientation { System, Portrait, Landscape }
    private WorkbenchOrientation workbenchOrientation;
    private ISharedPreferences displayPreferences = null!;
    private string displayPreferenceName = "workbench-display";

    private void RestoreDisplaySettings(Bundle? state)
    {
#if DEBUG
        if (DesktopWorkspaceChecks.Match(Intent) is { } run)
            displayPreferenceName = "workbench-display-check-" + run.Token;
#endif
        displayPreferences = GetSharedPreferences(displayPreferenceName, FileCreationMode.Private)!;
        bool visible = displayPreferences.GetBoolean("sidebar-visible",true);
        projectPaneVisible = state?.GetBoolean("project-pane-visible",visible) ?? visible;
        float fraction = displayPreferences.GetFloat("sidebar-fraction",0);
        preferredProjectFraction = state?.GetFloat("project-pane-fraction",fraction) ?? fraction;
        if (!float.IsFinite(preferredProjectFraction) || preferredProjectFraction is <0 or >1)
            preferredProjectFraction = 0;

        var saved = displayPreferences.GetString("orientation",nameof(WorkbenchOrientation.System));
        if (!Enum.TryParse(saved, out workbenchOrientation) || !Enum.IsDefined(workbenchOrientation))
            workbenchOrientation = WorkbenchOrientation.System;
        RequestWorkbenchOrientation();
    }

    private static string OrientationTitle(WorkbenchOrientation mode) => mode switch
    {
        WorkbenchOrientation.Portrait => UiLanguage.Text("Portrait"),
        WorkbenchOrientation.Landscape => UiLanguage.Text("Landscape"),
        _ => UiLanguage.Text("Follow system")
    };

    private void SetWorkbenchOrientation(WorkbenchOrientation mode)
    {
        workbenchOrientation=mode;
        displayPreferences.Edit()!.PutString("orientation",mode.ToString())!.Apply();
        RequestWorkbenchOrientation();
    }

    private void RequestWorkbenchOrientation()
    {
        var requested = workbenchOrientation switch
        {
            WorkbenchOrientation.Portrait => ScreenOrientation.SensorPortrait,
            WorkbenchOrientation.Landscape => ScreenOrientation.SensorLandscape,
            _ => ScreenOrientation.Unspecified
        };
        if (RequestedOrientation != requested) RequestedOrientation = requested;
    }

}
