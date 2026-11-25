# LogicCircuit Android Pilot

LogicCircuit Android 移植的首阶段源码工程：提取原版 C# 门级计算与信号传播代码，配套 Android 原生验证界面。

**当前状态：源码初稿，尚未执行 C# 编译，尚未生成 APK，尚未完成手机真机验证。**

该工程是非官方的实验性移植切片。当前内置半加器，不包含完整电路编辑器、`.CircuitProject` 导入保存、RAM/ROM 或完整 CPU 支持。

## 工程内容

- `src/LogicCircuit.Core`：从固定上游提交提取的计算代码，以及无界面探针和半加器接口。
- `src/LogicCircuit.Android`：针对 Android 13 及以上 ARM64 手机的输入开关、输出显示与内核检查界面。
- `tests/LogicCircuit.Core.Checks`：五组待运行的 C# 验收检查。
- `build-android.ps1` / `build-android.sh`：运行内核检查后构建签名调试 APK。

## 构建与验证

需要 .NET 10 SDK；Android 构建另需 Android workload、Android SDK 和 JDK。

先单独运行核心检查：

```shell
dotnet run --project tests/LogicCircuit.Core.Checks/LogicCircuit.Core.Checks.csproj -c Release
```

完整安装、构建和手机验收步骤见 [中文构建说明](README.zh-CN.md)。实际已完成与尚未完成的验证见 [验证记录](VALIDATION.md)。

## 来源与许可证

上游为 [eugenelepekhin/LogicCircuit](https://github.com/eugenelepekhin/LogicCircuit)，固定提交为 `aec3418df0e5028ce9cb8fd947f2d21a3b058a5f`。摘取文件的路径、哈希和修改说明见 [来源清单](src/LogicCircuit.Core/UPSTREAM.json)。

使用 Apache License 2.0；原作者信息与修改范围见 [NOTICE](NOTICE)、[LICENSE](LICENSE) 及 [上游声明](upstream/License.txt)。
