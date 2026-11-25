// Copyright 2026 Rui LogicCircuit mobile pilot contributors.
// SPDX-License-Identifier: Apache-2.0
// A small native Android harness for extracted upstream logic, not the full editor.
using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using LogicCircuit.MobilePilot;

namespace LogicCircuit.AndroidPilot;

[Activity(
    Label = "LogicCircuit Core Pilot",
    MainLauncher = true,
    Exported = true,
    Theme = "@android:style/Theme.Material.NoActionBar")]
public sealed class MainActivity : Activity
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
            "Android 移植的首个验证切片。内置半加器使用提取后的原版 C# 门级引擎。\n" +
            "当前还没有电路文件导入、画布编辑或存档功能。", 16);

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
        checks = AddText(body, "检查尚未执行。", 14);
        checks.SetTextIsSelectable(true);
        run.Click += (_, _) => RunChecks();

        AddText(body, "这是非官方的源码移植验证工程。原作者：LogicCircuit.org。\n上游提交：aec3418d", 12);
        EvaluateInputs();
        RunChecks();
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

    private void RunChecks()
    {
        try
        {
            var results = CoreChecks.Run();
            int passed = results.Count(result => result.Passed);
            checks.Text = $"本次检查：{passed}/{results.Count} 通过\n\n" +
                string.Join("\n\n", results.Select(result =>
                    $"{(result.Passed ? "PASS" : "FAIL")} · {result.Name}\n{result.Detail}"));
        }
        catch (Exception exception)
        {
            checks.Text = $"检查未完成：{exception.Message}";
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
