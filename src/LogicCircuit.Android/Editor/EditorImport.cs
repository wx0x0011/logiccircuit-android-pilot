// SPDX-License-Identifier: GPL-3.0-only
using Android.App;
using Android.Content;
using LogicCircuit.Editor;
using AndroidUri = Android.Net.Uri;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity {
    private const int PickCircuitLibrary = 1812;

    private void PickSubcircuitProject() {
        if (busy || simulation != null) return;
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*");
        intent.AddFlags(ActivityFlags.GrantReadUriPermission);
        LaunchPicker(intent,PickCircuitLibrary);
    }

    private async Task SelectSubcircuitToImport(AndroidUri uri) {
        if (busy) return;
        Busy(true);
        CircuitDocument library;
        try {
            library = await Task.Run(()=>{
                using var file = ContentResolver!.OpenInputStream(uri) ?? throw new IOException(UiLanguage.Text("Could not read the selected project."));
                return CircuitDocument.Load(file);
            });
        } catch (Exception ex) {
            if (!IsDestroyed) Message(UiLanguage.Text("Could not open source project"),ex.Message);
            return;
        } finally { if (!IsDestroyed) Busy(false); }
        if (IsDestroyed) return;
        var choices = library.Sheets.OrderBy(sheet=>sheet.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
        var source = Label(string.Format(UiLanguage.Text("Project: {0}"), library.Name), 14, Ink);
        source.SetPadding(Dp(24), Dp(8), Dp(24), Dp(8));
        new AlertDialog.Builder(this).SetTitle(UiLanguage.Text("Import"))!.SetView(source)!
            .SetItems(choices.Select(sheet=>sheet.Name).ToArray(),(_,choice)=>{
                if ((uint)choice.Which < choices.Length) _=ImportSubcircuit(library,choices[choice.Which].Id);
            })!.SetNegativeButton(UiLanguage.Text("Cancel"),(_,_)=>{})!.Show();
    }

    private async Task ImportSubcircuit(CircuitDocument library,Guid sheetId) {
        if (busy || simulation != null) return;
        Busy(true);
        CircuitDocument imported;
        Guid rootId=Guid.Empty;
        try {
            var target=document;
            imported=await Task.Run(()=>target.WithImportedSheet(library,sheetId,out rootId));
        } catch (Exception ex) {
            if (!IsDestroyed) Message(UiLanguage.Text("Could not import circuit"),ex.Message);
            return;
        } finally { if (!IsDestroyed) Busy(false); }
        if (IsDestroyed) return;
        // A single edit owns every imported dependency and keeps the destination's current sheet open.
        Edit(()=>document=imported);
        if (ReferenceEquals(document,imported))
            Notify(string.Format(UiLanguage.Text("Imported {0}. Drag it from the Project panel onto the drawing."),
                imported.FindSheet(rootId)!.Name));
    }
}
