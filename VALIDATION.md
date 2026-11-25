# 验证记录

日期：2026-11-25。

## 交付状态

**SOURCE ONLY / NOT COMPILED / NO APK / NOT DEVICE TESTED**

本文件记录实际完成的检查。`CoreChecks` 内含验收用例，但这些 C# 用例在制作本包的环境中没有执行。不得把源文件哈希或 XML 检查的通过当作仿真、Android 构建或手机运行成功。

## 实际完成

| 检查 | 结果与范围 |
| --- | --- |
| 上游固定版本 | `aec3418df0e5028ce9cb8fd947f2d21a3b058a5f`；官方 Git tree 返回完整、未截断 |
| 原始源文件来源 | 提取的 11 个文件逐一按原始 UTF-8 字节计算 Git blob SHA1，与 GitHub blob 身份核对一致 |
| 正文变更 | 10 个文件仅增加来源头和规范化 BOM/换行；`CircuitState.cs` 额外把 `FunctionProbe` 类型边界改为 `Probe`；传播与门函数正文保留 |
| 交付源码身份 | 清单中的 11 个本地 SHA-256 与交付源文件一致；清单的上游 blob 身份与主流程获取的固定版本树一致 |
| 核心平台依赖扫描 | 提取的核心源码无 `System.Windows` 引用；核心 csproj 无 `UseWPF` 或第三方 NuGet 包引用 |
| 项目结构 | 三个 csproj 与 Android manifest 可作为 XML 解析；ProjectReference 指向存在的工程；global.json 可解析 |
| Android 配置静态审阅 | `net10.0-android`、ARM64、最低 API 33、manifest 路径、公开 launcher Activity、系统主题和核心接口接线一致 |
| 脚本 | `bash -n build-android.sh` 通过；PowerShell 只作文本审阅，未执行 |
| 独立源码审阅 | 未发现必须修复的具体 API、可见性、初始化顺序或检查预期错误；此结论不是编译证明 |

## 尚未完成

- .NET 10 编译与依赖还原。
- 五组 `CoreChecks.Run()` 的实际执行及其通过情况。
- Android 工具链构建、签名和 APK 产物检查。
- 红魔 7S Pro / Android 13 安装、启动、输入切换、旋转屏幕、离线运行。
- 上游完整测试套件、原版电路文件导入/保存、时序仿真与大型 CPU 性能测试。

制作环境未找到 `dotnet`、`csc`、`mcs`、`mono`、Android SDK 或 `adb`，也没有连接目标手机。因此包内没有编译日志或 APK。

## 待运行的检查

`CoreChecks.Run()` 包括：

1. 半加器四种二进制输入与初始输出。
2. 1,280 次连续输入设置，确认返回 `00` 后状态正常。
3. 九种 `Off/On0/On1` 输入组合的 AND/XOR 行为和字符表示。
4. 九种三态组合输入的合并行为。
5. 无界面探针的注册、传播后采样、不变输入、返回快照隔离。

这些预期保留上游特殊三态语义，例如 `AND(Off, Off) = On1`。它们不是对通用四态数字仿真标准的符合性测试，也不能证明完整时序电路已经迁移。

构建及真机验收操作见 `README.zh-CN.md`。后续真正执行时，应补充 SDK 版本、构建日志、设备 Android 版本和检查输出，而不是预先勾选通过。
