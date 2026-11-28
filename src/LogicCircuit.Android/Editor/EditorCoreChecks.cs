// Copyright 2026 Rui LogicCircuit mobile pilot contributors.
// SPDX-License-Identifier: Apache-2.0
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
public sealed class CoreChecksActivity : EnglishActivity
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

        AddText(body, "LogicCircuit · Core Checks", 24);
        AddText(body,
            "Toggle inputs A and B to test the desktop logic engine.\n" +
            "Return to the workspace to edit and save circuits.", 16);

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

        AddText(body, "Sum S = A XOR B\nCarry C = A AND B\nTogether, the bits C S give the binary sum A + B.", 17);
        var run = new Button(this) { Text = "Run Core Checks Again" };
        body.AddView(run, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(56)));
#if DEBUG
        var desktop = new Button(this) { Text = "Check Workspace in a Separate Window" };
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
        checks = AddText(body, "Checks have not run yet.", 14);
        checks.SetTextIsSelectable(true);
        run.Click += async (_, _) => await RunChecksAsync(run);

        AddText(body, "Unofficial port of LogicCircuit. Original project by LogicCircuit.org.\nDesktop source revision aec3418d.", 12);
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
        ContentDescription = $"Toggle input {label}"
    };

    private void EvaluateInputs()
    {
        try
        {
            var result = session.SetInputs(inputA.Checked, inputB.Checked);
            output.Text = $"Sum S = {(result.Sum ? 1 : 0)}\nCarry C = {(result.Carry ? 1 : 0)}";
        }
        catch (Exception exception)
        {
            output.Text = $"Calculation failed: {exception.Message}";
        }
    }

    private async Task RunChecksAsync(Button run)
    {
        if (!run.Enabled) return;
        run.Enabled = false;
        checks.Text = "Running core checks…";
        try
        {
            var language = Resources?.Configuration?.Locales?.Get(0)?.Language;
            var cancel = GetString(global::Android.Resource.String.Cancel);
            var results = new List<CoreCheckResult>
            {
                new("English Android resources", language == "en" && cancel == "Cancel",
                    $"Activity language = {language}, native Cancel label = {cancel}")
            };
            results.AddRange(await Task.Run(CoreChecks.Run));
            if (IsFinishing || IsDestroyed) return;
            int passed = results.Count(result => result.Passed);
            var report = new StringBuilder();
#if DEBUG
            int suitesPassed = 0;
            foreach (var suite in RegressionSuites.All)
            {
                checks.Text = report + "Running: " + suite.Name;
                var error = await Task.Run(() =>
                {
                    try { suite.Run(); return (string?)null; }
                    catch (Exception ex) { return ex.GetBaseException().Message; }
                });
                if (IsFinishing || IsDestroyed) return;
                if (error == null) { suitesPassed++; report.AppendLine("PASS · " + suite.Name); }
                else report.AppendLine("FAIL · " + suite.Name + " · " + error);
            }
            report.Insert(0, $"Regression suites: {suitesPassed}/{RegressionSuites.All.Length} passed\n");
            report.AppendLine();
            checks.Text = report + "Checking Android document save and reopen…";
            report.AppendLine(await Task.Run(() => EditorDocumentChecks.Run(ContentResolver!)));
            if (IsFinishing || IsDestroyed) return;

            checks.Text = report + "Checking touch gestures and native views…";
            await Task.Yield();
            if (IsFinishing || IsDestroyed) return;
            report.AppendLine(CircuitCanvas.RunGestureChecks(this));
            report.AppendLine(EditorInstruments.CheckLongScope(this));
            try
            {
                RichNoteSpans.Verify(this);
                report.AppendLine("PASS · Rich text round-trip for styles, paragraphs, and embedded images");
            }
            catch (Exception ex)
            {
                report.AppendLine("FAIL · Rich text round-trip for styles, paragraphs, and embedded images · " + ex.Message);
            }
            report.AppendLine();
#endif
            report.Append(string.Join("\n\n", results.Select(result =>
                $"{(result.Passed ? "PASS" : "FAIL")} · {result.Name}\n{result.Detail}")));
            checks.Text = $"Core checks: {passed}/{results.Count} passed\n\n" + report;
        }
        catch (Exception ex)
        {
            if (!IsFinishing && !IsDestroyed) checks.Text = "Checks stopped before completion: " + ex.Message;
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
