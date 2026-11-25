# LogicCircuit Android 内核移植验证工程

**状态：源码初稿；未执行 C# 编译，未生成 APK，未在手机上验证。**

本工程是把 LogicCircuit 移植到 Android 的首个小切片，针对 Android 13 及以上的 ARM64 手机设计。它使用从官方仓库提取的真实 C# 门级计算与信号传播代码，配上原生 Android Activity，验证内置半加器。

当前不是完整 LogicCircuit 移植版：不支持打开 `.CircuitProject`、绘制连线、编辑元件、保存电路、完整 CPU、RAM/ROM、示波器或 IronPython。包内也没有可安装的 APK。

## 已经编写的部分

| 部分 | 内容 | 验证状态 |
| --- | --- | --- |
| `src/LogicCircuit.Core` | 原版状态/门函数/传播引擎的最小提取；把核心的探针类型改为无界面的 `Probe`；补齐资源文本 | 源码审阅，待 .NET 编译与运行 |
| `tests/LogicCircuit.Core.Checks` | 无第三方测试库的控制台检查器，调用真实 C# 内核 | 已编写，未执行 |
| `src/LogicCircuit.Android` | A/B 触摸开关、和/进位显示、内核检查结果，横竖屏重建时恢复输入 | 已编写，未构建、未安装 |
| `build-android.ps1` / `.sh` | 先运行内核检查，再构建并签名 Debug APK | Bash 语法已静态检查；端到端构建未执行 |

实际完成的静态检查与尚未完成的运行验证，见 `VALIDATION.md`。静态检查不能替代 C# 编译或真机运行。

## 上游版本

- 官方仓库：https://github.com/eugenelepekhin/LogicCircuit
- 固定提交：`aec3418df0e5028ce9cb8fd947f2d21a3b058a5f`
- 此提交的版本字段：`2.26.09.10`，目标框架 `net10.0-windows`，主程序 `UseWPF=true`。
- 当前上游 `Sources/License.txt` 标注 Apache License 2.0。保留上游许可与来源，详见 `LICENSE`、`NOTICE` 和 `upstream` 目录。

这个提交的许可证文件与旧论坛内容可能不同；本工程以固定提交内的文件为来源。该工程是非官方的实验性派生工程，不代表原作者发布了 Android 版。

## 为什么先拆内核

原版有可复用的 C# 算法，但项目实体和运行器也引用 WPF。例子包括探针直接操作 `TextBlock`、元件生成 `FrameworkElement`，以及运行器依赖 `Editor/Dispatcher`。WPF 只能在 Windows 运行，因此要把显示、输入和平台服务从计算逻辑中拆开。

本阶段保留原版 `State.Off/On0/On1` 三种信号状态以及门逻辑与更新传播算法，不把整个引擎改成二值布尔计算。`HalfAdderSession` 的布尔参数只是这个内置示例的用户输入接口。

最终编辑器可考虑 Avalonia Android，但这个小验证壳直接用 .NET Android 控件，减少首阶段依赖；不代表已经完成 WPF 到 Avalonia 的迁移。

## 在 Windows 构建

可将源码解压到 `D:\ChatGPT\LogicCircuit-Android-Pilot`。以下命令在工程根目录执行。

### 1. 安装 .NET 10 SDK

从微软官方页面安装 .NET 10 **SDK**：https://dotnet.microsoft.com/en-us/download/dotnet/10.0

工程的 `global.json` 选择稳定版 .NET 10。只有较新主版本的 SDK 时，也需要安装 10。

```powershell
dotnet --version
dotnet workload install android
```

### 2. 安装 Android SDK 和 JDK

如果电脑已有可用的 SDK/JDK，可复用其绝对路径。否则，微软提供的构建目标可以按项目安装所需组件：

```powershell
dotnet build .\src\LogicCircuit.Android\LogicCircuit.Android.csproj -t:InstallAndroidDependencies -f net10.0-android "-p:AndroidSdkDirectory=D:\ChatGPT\AndroidSdk" "-p:JavaSdkDirectory=D:\ChatGPT\MicrosoftJdk21" -p:AcceptAndroidSdkLicenses=True
```

最后一个参数表示接受相应 Android SDK 许可证；依赖说明见下方微软官方文档。这里不需要下载 Android 模拟器镜像。Android 13/API 33 是本工程的最低运行系统；编译平台由 .NET 10 Android workload 决定。

### 3. 单独运行内核检查

```powershell
dotnet run --project .\tests\LogicCircuit.Core.Checks\LogicCircuit.Core.Checks.csproj -c Release
```

这一步只需 .NET 10 SDK，不需要手机或 Android SDK。检查失败时程序应返回非零退出码。只有实际运行输出才能证明检查通过。

### 4. 构建 Android 验证包

```powershell
.\build-android.ps1 -AndroidSdkDirectory "D:\ChatGPT\AndroidSdk" -JavaSdkDirectory "D:\ChatGPT\MicrosoftJdk21"
```

脚本会先执行内核检查，再调用 `SignAndroidPackage`。成功后才会复制签名 APK 到：

`artifacts/logiccircuit-core-pilot-debug.apk`

使用本机的 Debug 签名，不需要发布密钥。`EmbedAssembliesIntoApk=true` 用于避免依赖调试快速部署的外置程序集。若 PowerShell 的脚本策略限制执行，可以直接使用上述内核命令和下面的构建命令，无需修改系统策略：

```powershell
dotnet build .\src\LogicCircuit.Android\LogicCircuit.Android.csproj -c Debug -f net10.0-android -t:SignAndroidPackage "-p:AndroidSdkDirectory=D:\ChatGPT\AndroidSdk" "-p:JavaSdkDirectory=D:\ChatGPT\MicrosoftJdk21"
Get-ChildItem .\src\LogicCircuit.Android\bin\Debug -Recurse -Filter '*-Signed.apk'
```

如果构建报错，保留首个错误及其上下文；本版本还没有经过实际编译，不能保证命令首次执行就成功。

### 5. 真机验收

把构建成功的签名 APK 传到手机，使用 Android 的安装界面安装；也可在电脑获得手机 USB 调试授权后用 ADB 安装。手机运行本身不需要 Root 或持续连接电脑。

打开 `LogicCircuit Core Pilot`，验收以下项目：

1. 内核检查全部通过，失败项能显示诊断信息。
2. 输入依次为 `00 → 01 → 10 → 11 → 00`，和/进位依次为 `0/0 → 1/0 → 1/0 → 0/1 → 0/0`。
3. 多次切换输入和旋转屏幕，输出持续正确，输入状态恢复。
4. 断开电脑，关闭后重新启动应用，仍能本地计算。

只有这些步骤实际完成后，才能称这个内核切片已经在目标手机运行；仍不能称完整 LogicCircuit 已经移植。

## Linux 构建

安装 .NET 10 SDK、Android workload 和相应 SDK/JDK 后：

```bash
bash ./build-android.sh /absolute/path/to/android-sdk /absolute/path/to/jdk
```

两个路径参数可省略，让 .NET 工具使用其检测到的 SDK/JDK。路径必须指向真实安装位置；脚本不会替你下载依赖。

## 继续移植的验收顺序

1. **本工程编译与真机门级验证**：确认核心可脱离 WPF。
2. **时序行为**：增加触发器、时钟、振荡诊断与 RAM/ROM；与 Windows 原版对比事件传播及状态。半加器通过不能证明时序仿真等价。
3. **电路数据与导入**：分离模型中的 WPF 类型、沿用 XML 版本转换规则，导入真实 `.CircuitProject` 并构建网表。
4. **画布与触摸**：绘制元件/连线，缩放平移、端点选择和吸附，增加运行/暂停与撤销。
5. **保存往返**：手机编辑并导出后，Windows 原版能重新打开，结构与仿真结果一致。
6. **大型项目**：用实际 8 位 CPU 等项目测试耗时、耗电、内存和触摸操作，而不是预先承诺大型电路性能。

优先保留原文件兼容性。导入器遇到未支持的元件时应明确报出，不应丢弃元件后继续保存原文件。

## 官方资料

- LogicCircuit 源码与固定提交：https://github.com/eugenelepekhin/LogicCircuit/tree/aec3418df0e5028ce9cb8fd947f2d21a3b058a5f
- WPF 平台限制：https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/
- .NET Android 安装：https://learn.microsoft.com/en-us/dotnet/android/getting-started/installation/net-android
- Android SDK/JDK 依赖：https://learn.microsoft.com/en-us/dotnet/android/getting-started/installation/dependencies
- Android 打包目标：https://learn.microsoft.com/en-us/dotnet/android/building-apps/build-targets
- Android 项目属性：https://learn.microsoft.com/en-us/dotnet/android/building-apps/build-properties
- Avalonia 平台支持：https://docs.avaloniaui.net/docs/supported-platforms
- WPF 向 Avalonia 迁移：https://docs.avaloniaui.net/docs/migration/wpf
