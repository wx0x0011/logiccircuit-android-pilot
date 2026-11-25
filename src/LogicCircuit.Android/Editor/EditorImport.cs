// SPDX-License-Identifier: Apache-2.0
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
                using var file = ContentResolver!.OpenInputStream(uri) ?? throw new IOException("无法读取工程文件。");
                return CircuitDocument.Load(file);
            });
        } catch (Exception ex) {
            if (!IsDestroyed) Message("无法打开元件库工程",ex.Message);
            return;
        } finally { if (!IsDestroyed) Busy(false); }
        if (IsDestroyed) return;
        var choices = library.Sheets.OrderBy(sheet=>sheet.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
        new AlertDialog.Builder(this).SetTitle("从「"+library.Name+"」导入电路图")!
            .SetItems(choices.Select(sheet=>sheet.Name).ToArray(),(_,choice)=>{
                if ((uint)choice.Which < choices.Length) _=ImportSubcircuit(library,choices[choice.Which].Id);
            })!.SetNegativeButton("取消",(_,_)=>{})!.Show();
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
            if (!IsDestroyed) Message("未能导入电路图",ex.Message);
            return;
        } finally { if (!IsDestroyed) Busy(false); }
        if (IsDestroyed) return;
        // A single edit owns every imported dependency and keeps the destination's current sheet open.
        Edit(()=>document=imported);
        if (ReferenceEquals(document,imported))
            Notify("已导入 "+imported.FindSheet(rootId)!.Name+"。可从「＋ 元件 → 子电路」放置。");
    }
}
