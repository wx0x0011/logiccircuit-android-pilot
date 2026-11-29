// Copyright 2026 Rui LogicCircuit mobile pilot contributors.
// SPDX-License-Identifier: GPL-3.0-only
// On-device regression checks for the shared engine and the Android editor.
using System.Text;
using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using LogicCircuit.MobilePilot;

namespace LogicCircuit.AndroidPilot;

[Activity(
    Label = "LogicCircuit · Core Checks",
    MainLauncher = false,
    Exported = false,
    Theme = "@android:style/Theme.Material.NoActionBar")]
public sealed class CoreChecksActivity : LocalizedActivity
{
    private readonly HalfAdderSession session = new();
    private ToggleButton inputA = null!;
    private ToggleButton inputB = null!;
    private TextView output = null!;
    private TextView checks = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        var body = new LinearLayout(this) { Orientation = Orientation.Vertical };
        body.SetPadding(Dp(20), Dp(24), Dp(20), Dp(24));
        var scroll = new ScrollView(this) { FillViewport = true };
        scroll.AddView(body);
        SetContentView(scroll);

        Title = UiLanguage.Text("LogicCircuit · Core Checks");
        AddText(body, Title!, 24);
        AddText(body,
            UiLanguage.Text("Toggle inputs A and B to test the desktop logic engine.") + "\n" +
            UiLanguage.Text("Return to the workspace to edit and save circuits."), 16);

        var inputs = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        inputA = MakeInput("A", savedInstanceState?.GetBoolean("input-a") ?? false);
        inputB = MakeInput("B", savedInstanceState?.GetBoolean("input-b") ?? false);
        inputs.AddView(inputA, new LinearLayout.LayoutParams(0, Dp(64), 1));
        inputs.AddView(inputB, new LinearLayout.LayoutParams(0, Dp(64), 1));
        body.AddView(inputs, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent));

        output = AddText(body, "", 24);
        output.SetTypeface(global::Android.Graphics.Typeface.Monospace,
            global::Android.Graphics.TypefaceStyle.Normal);
        inputA.CheckedChange += (_, _) => EvaluateInputs();
        inputB.CheckedChange += (_, _) => EvaluateInputs();

        AddText(body, UiLanguage.Text("Sum S = A XOR B\nCarry C = A AND B\nTogether, the bits C S give the binary sum A + B."), 17);
        var run = new Button(this) { Text = UiLanguage.Text("Run Core Checks Again") };
        body.AddView(run, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(56)));
#if DEBUG
        var desktop = new Button(this) { Text = UiLanguage.Text("Check Workspace in a Separate Window") };
        body.AddView(desktop);
        var desktopResult = AddText(body, "", 14);
        desktopResult.SetTextIsSelectable(true);
        desktop.Click += async (_, _) =>
        {
            desktop.Enabled = false;
            try { desktopResult.Text = await DesktopWorkspaceChecks.Start(this); }
            finally { desktop.Enabled = true; }
        };
#endif
        checks = AddText(body, UiLanguage.Text("Checks have not run yet."), 14);
        checks.SetTextIsSelectable(true);
        run.Click += async (_, _) => await RunChecksAsync(run);

        AddText(body, UiLanguage.Text("Unofficial port of LogicCircuit. Original project by LogicCircuit.org.\nDesktop source revision aec3418d."), 12);
        EvaluateInputs();
        _ = RunChecksAsync(run);
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutBoolean("input-a", inputA.Checked);
        outState.PutBoolean("input-b", inputB.Checked);
        base.OnSaveInstanceState(outState);
    }

    private ToggleButton MakeInput(string label, bool value) => new(this)
    {
        TextOn = $"{label} = 1",
        TextOff = $"{label} = 0",
        Checked = value,
        ContentDescription = string.Format(UiLanguage.Text("Toggle input {0}"),label)
    };

    private void EvaluateInputs()
    {
        try
        {
            var result = session.SetInputs(inputA.Checked, inputB.Checked);
            output.Text = string.Format(UiLanguage.Text("Sum S = {0}\nCarry C = {1}"),result.Sum ? 1 : 0,result.Carry ? 1 : 0);
        }
        catch (Exception exception)
        {
            output.Text = string.Format(UiLanguage.Text("Calculation failed: {0}"),exception.Message);
        }
    }

    private async Task RunChecksAsync(Button run)
    {
        if (!run.Enabled) return;
        run.Enabled = false;
        checks.Text = UiLanguage.Text("Running core checks…");
        try
        {
            var language = UiLanguage.Match(Resources?.Configuration?.Locales?.ToLanguageTags());
            var cancel = GetString(global::Android.Resource.String.Cancel);
            var results = new List<CoreCheckResult>
            {
                new("Android interface language", language == UiLanguage.CurrentTag &&
                    UiLanguage.CurrentTag == UiLanguage.Tags[UiLanguage.Index(this)] && !string.IsNullOrWhiteSpace(cancel),
                    string.Format(UiLanguage.Text("Interface language: {0}. Native Cancel button: {1}."),language,cancel))
            };
            results.AddRange(await Task.Run(CoreChecks.Run));
            if (IsFinishing || IsDestroyed) return;
            int passed = results.Count(result => result.Passed);
            var report = new StringBuilder();
#if DEBUG
            int suitesPassed = 0;
            foreach (var suite in RegressionSuites.All)
            {
                checks.Text = report + string.Format(UiLanguage.Text("Running: {0}"),UiLanguage.Text(suite.Name));
                var error = await Task.Run(() =>
                {
                    try { suite.Run(); return (string?)null; }
                    catch (Exception ex) { return ex.GetBaseException().Message; }
                });
                if (IsFinishing || IsDestroyed) return;
                if (error == null) { suitesPassed++; report.AppendLine("PASS · " + UiLanguage.Text(suite.Name)); }
                else report.AppendLine("FAIL · " + UiLanguage.Text(suite.Name) + " · " + error);
            }
            report.Insert(0,string.Format(UiLanguage.Text("Regression suites: {0}/{1} passed"),suitesPassed,RegressionSuites.All.Length)+"\n");
            report.AppendLine();
            checks.Text = report + UiLanguage.Text("Checking Android document save and reopen…");
            report.AppendLine(await Task.Run(() => EditorDocumentChecks.Run(ContentResolver!)));
            if (IsFinishing || IsDestroyed) return;

            checks.Text = report + UiLanguage.Text("Checking touch gestures and native views…");
            await Task.Yield();
            if (IsFinishing || IsDestroyed) return;
            report.AppendLine(CircuitCanvas.RunGestureChecks(this));
            report.AppendLine(EditorInstruments.CheckLongScope(this));
            try
            {
                RichNoteSpans.Verify(this);
                report.AppendLine("PASS · "+UiLanguage.Text("Rich text round-trip for styles, paragraphs, and embedded images"));
            }
            catch (Exception ex)
            {
                report.AppendLine("FAIL · "+UiLanguage.Text("Rich text round-trip for styles, paragraphs, and embedded images")+" · " + ex.Message);
            }
            report.AppendLine();
#endif
            report.Append(string.Join("\n\n", results.Select(result =>
                $"{(result.Passed ? "PASS" : "FAIL")} · {UiLanguage.Text(result.Name)}\n{UiLanguage.Text(result.Detail)}")));
            checks.Text = string.Format(UiLanguage.Text("Core checks: {0}/{1} passed"),passed,results.Count)+"\n\n"+report;
        }
        catch (Exception ex)
        {
            if (!IsFinishing && !IsDestroyed) checks.Text = string.Format(UiLanguage.Text("Checks stopped before completion: {0}"),ex.Message);
        }
        finally
        {
            if (!IsFinishing && !IsDestroyed) run.Enabled = true;
        }
    }

    private TextView AddText(LinearLayout parent, string text, float size)
    {
        var view = new TextView(this) { Text = text, TextSize = size };
        view.SetPadding(0, Dp(8), 0, Dp(12));
        parent.AddView(view, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent));
        return view;
    }

    private int Dp(int value) => (int)Math.Round(value * (Resources?.DisplayMetrics?.Density ?? 1));
}
