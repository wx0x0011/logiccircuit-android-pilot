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
    Label = "LogicCircuit · 内核验证",
    MainLauncher = false,
    Exported = false,
    Theme = "@android:style/Theme.Material.NoActionBar")]
public sealed class CoreChecksActivity : Activity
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

        AddText(body, "LogicCircuit · 内核验证", 24);
        AddText(body,
            "切换输入可验证提取自桌面版的 C# 门级引擎。\n" +
            "返回工作台可编辑和保存电路。", 16);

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

        AddText(body, "和 S = A XOR B\n进位 C = A AND B\n数值 C S 表示 A + B。", 17);
        var run = new Button(this) { Text = "重新运行内核检查" };
        body.AddView(run, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(56)));
#if DEBUG
        var desktop = new Button(this) { Text = "验证桌面工作台（独立窗口）" };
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
        checks = AddText(body, "检查尚未执行。", 14);
        checks.SetTextIsSelectable(true);
        run.Click += async (_, _) => await RunChecksAsync(run);

        AddText(body, "这是非官方的源码移植验证工程。原作者：LogicCircuit.org。\n上游提交：aec3418d", 12);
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
        ContentDescription = $"切换输入 {label}"
    };

    private void EvaluateInputs()
    {
        try
        {
            var result = session.SetInputs(inputA.Checked, inputB.Checked);
            output.Text = $"和 S = {(result.Sum ? 1 : 0)}\n进位 C = {(result.Carry ? 1 : 0)}";
        }
        catch (Exception exception)
        {
            output.Text = $"计算失败：{exception.Message}";
        }
    }

    private async Task RunChecksAsync(Button run)
    {
        if (!run.Enabled) return;
        run.Enabled = false;
        checks.Text = "正在运行内核检查…";
        try
        {
            var results = await Task.Run(CoreChecks.Run);
            if (IsFinishing || IsDestroyed) return;
            int passed = results.Count(result => result.Passed);
            var report = new StringBuilder();
#if DEBUG
            int suitesPassed = 0;
            foreach (var suite in RegressionSuites.All)
            {
                checks.Text = report + "正在运行：" + suite.ChineseName;
                var error = await Task.Run(() =>
                {
                    try { suite.Run(); return (string?)null; }
                    catch (Exception ex) { return ex.GetBaseException().Message; }
                });
                if (IsFinishing || IsDestroyed) return;
                if (error == null) { suitesPassed++; report.AppendLine("PASS · " + suite.ChineseName); }
                else report.AppendLine("FAIL · " + suite.ChineseName + " · " + error);
            }
            report.Insert(0, $"完整回归：{suitesPassed}/{RegressionSuites.All.Length} 通过\n");
            report.AppendLine();
            checks.Text = report + "正在验证 Android 文件往返…";
            report.AppendLine(await Task.Run(() => EditorDocumentChecks.Run(ContentResolver!)));
            if (IsFinishing || IsDestroyed) return;

            checks.Text = report + "正在验证触屏与原生视图…";
            await Task.Yield();
            if (IsFinishing || IsDestroyed) return;
            report.AppendLine(CircuitCanvas.RunGestureChecks(this));
            report.AppendLine(EditorInstruments.CheckLongScope(this));
            try
            {
                RichNoteSpans.Verify(this);
                report.AppendLine("PASS · 富文本选区样式、段落及嵌入图片往返");
            }
            catch (Exception ex)
            {
                report.AppendLine("FAIL · 富文本选区样式、段落及嵌入图片往返 · " + ex.Message);
            }
            report.AppendLine();
#endif
            report.Append(string.Join("\n\n", results.Select(result =>
                $"{(result.Passed ? "PASS" : "FAIL")} · {result.Name}\n{result.Detail}")));
            checks.Text = $"本次检查：{passed}/{results.Count} 通过\n\n" + report;
        }
        catch (Exception ex)
        {
            if (!IsFinishing && !IsDestroyed) checks.Text = "检查未完成：" + ex.Message;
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
