# LogicCircuit Android 使用与构建指南

LogicCircuit Android 可以在手机上打开、编辑、运行和保存桌面版的 `.CircuitProject` 电路工程。目标设备为 Android 13（API 33）及以上、支持 `arm64-v8a` 的手机或平板。安装后可以在本机离线运行。已有工程第一次在手机上编辑时，可以用 **File → Save As…** 另存副本。

## 用半加器熟悉界面

首次打开时，空白工程 **Circuit Project** 中有一张名为 **Main** 的图纸。下次启动会恢复本地草稿。菜单紧靠工作区上方，窄屏时可在菜单行左右滑动。点左侧的 **Project** 标题收起侧栏，点图纸名旁的 **Project ›** 展开。运行时，同一位置显示 **Running Circuit**。拖动侧栏右边缘可调整宽度。在 **Tools → Options** 中可选择 **Landscape**（横屏）、**Portrait**（竖屏）或 **Follow system**（跟随系统）。应用会记住方向和侧栏设置。

1. 点 **File → Examples → 半加器**。画布左侧是输入按钮 A、B，右侧是和 S、进位 C。
2. 点右下角电源按钮开始仿真，依次点 A、B、A、B。下表列出每次点按后的预期结果。
3. 再点电源按钮停止仿真。用 **Edit → Selection Tool** 拖动门的中部，松手后元件对齐网格，已连接的线端随之移动。单指拖动空白处可平移。双指捏合或拖动右下角 **Zoom** 滑杆可缩放，点百分比恢复 100%，点 **Tools → Zoom to Fit** 查看整张图。
4. 点 **File → Save As…**，在 Android 文件选择器中选目录和文件名。下次从 **File → Open** 重新打开即可继续编辑。

| 动作 | A | B | S | C |
| --- | --- | --- | --- | --- |
| 刚打开示例 | 0 | 0 | 0 | 0 |
| 点 A | 1 | 0 | 1 | 0 |
| 点 B | 1 | 1 | 0 | 1 |
| 再点 A | 0 | 1 | 1 | 0 |
| 再点 B | 0 | 0 | 0 | 0 |

## 绘图与多页工程

| 操作 | 在手机上如何完成 |
| --- | --- |
| 添加元件 | 在左侧库中长按元件，拖到网格上的目标位置后松手。也可先点元件，再点画布确定位置。面板收起时可用 **Edit → Place Component…**。 |
| 续接导线 | 从引脚拖出一段线后，按住末端的空心圆，再拖到下一处或目标引脚。每次松手新增一段，原来的线段和拐角都会保留。用 **Edit → Wire Tool** 也可依次点线端、拐点和目标引脚；要在空白处收笔，再点一次最后的拐点。 |
| 移动已有端点 | 在选择模式中选中一段线，长按自由端，点 **Move endpoint…** 后指定新位置。需要精确修改两个端点时，可通过长按菜单的 **Settings…** 输入网格坐标。 |
| 改属性与朝向 | 选中元件后点 **Edit → Properties…**，或双击元件。**Edit** 内还有旋转（**Rotate**）、框选（**Rectangle Selection**）、剪切、复制、粘贴、撤销和重做。 |
| 用手指框选 | 在选择工具下轻点空白处，紧接着在同一位置按下第二次并拖动，松手完成框选。矩形碰到的元件会被选中，两端都落在框内的导线也会被选中。单指直接拖动空白处可平移画布。 |
| 对选区操作 | 长按任一已选元件或线段，点 **Settings…**（设置）或 **Delete**（删除）。单选可改元件属性或导线两端的网格坐标，多选可整体移动或批量修改所选元件共有的属性。删除后点 **Edit → Undo** 可恢复内容和选区。 |
| 查看层级 | 点左侧 **Circuit Project** 中的图纸名可切换图纸。用 **Circuit → New Logical Circuit** 新建子图，放好输入、输出引脚后切回父图。长按子图名称拖入父图即可插入一个实例，双击该实例可打开子图。 |
| 从其他工程取用子电路 | 停止仿真，点 **File → Import…**，选择源文件和图纸。依赖图纸会一起加入当前工程，随后可在父图中放置。重名图纸会获得编号，一次撤销可移除这一批导入。 |
| 编辑图文注释 | 选中注释，点 **Edit → Properties… → 编辑富文本与插图…**。选中文字可调整粗体、斜体、下划线、字号、颜色和段落对齐，也可以插入图片。 |
| 查找与保存 | 用 **Circuit → Find** 定位元件或图纸。应用会保留本地草稿。需要把工程传回电脑时，用 **File → Save** 或 **Save As…** 写入所选文件。 |

## 时序、总线与外设

打开桌面工程后，点右下角电源，上电后左侧显示 **Running Circuit**。点三角展开子电路，点实例名称查看其内部接线和信号。名称旁的坐标对应它在父图中的位置，可以用来区分同一子电路的多个实例。侧栏底部可调节 **Frequency**，**Actual frequency** 显示实际测得的运行频率。

以 `NibbleCPU.CircuitProject` 为例，运行 **00 CPU Demo**，点 `RESET` 后松开，再逐次点 `STEP`。CPU 在松开按钮时推进。右侧各行从左到右为第 3 到第 0 位，第 1 步得到 PC=1、A=3，第 2、4、8、12 步的输出依次为 3、2、1、0。第 13 步 HALT 变为 1，PC 停在 6。机内时钟频率和面板 `STEP` 对应不同的输入，本工程由 `STEP` 驱动。

- **时钟与反馈**。运行时使用 **Circuit → Clock Step** 推进一拍，或勾选 **Circuit → Automatic Clock** 自动运行。多位引脚和分线器按位连接，探针可显示数值或高阻态。多个只读端口和子电路实例可用于搭建 CPU 数据通路。
- **ROM 与 RAM**。在元件属性中设置地址位宽（1–16）、数据位宽（1–32）、双读端口和写入边沿。存储数据编辑器按十六进制地址读写。ROM 从文件内容启动。RAM 可选择随机、全零、全一或文件数据，选 **Data** 时停机写回内容，再保存工程可带回桌面。
- **显示与声音**。支持单 LED、七段管、独立行或扫描式 LED 点阵，以及使用 1、2、4、8 位索引像素的图形阵列。图形阵列通过地址、写入数据和写入沿更新显存。声音元件有高电平输入时循环播放桌面版自带音效，所有声音输入均撤销时停止。
- **传感器**。支持序列、循环、随机、手动、计数与时钟模式。运行时点手动传感器输入十六进制数值。ASCII 和 KeyCode 传感器可用硬件键盘按下、松开，也可用屏幕键盘输入字符。KeyCode 采用桌面版键值，例如 A 键为 `0x2C`。屏幕键盘提交的字符以短脉冲输出。

## 测量、导出与脚本

| 工具 | 范围与用法 |
| --- | --- |
| **Circuit → Truth Table** | 对组合电路分页枚举，总输入位宽上限 16 位。带存储或反馈的电路可用时钟步进和示波器观察。 |
| **Tools → Oscilloscope** | 观察探针或输出元件的离散采样，保留最近 128 个样本。横轴为采样顺序。 |
| **File → Export Image** 和 **Export HDL…** | 前者将当前图纸存为 PNG。后者输出 Verilog 或 Nand2Tetris HDL，遇到目标语言无法表达的元件或存储配置时会显示诊断。 |
| **Tools → IronPython Console** | 使用打包的 IronPython 3.4.2 及标准库。脚本通过 `project` 和 `tester` 访问工程快照，可以设置测试输入、求值、读输出和推进时钟。Python 运行在独立应用进程中。 |

桌面测试脚本可使用 `from LogicCircuit import App` 和 `App.CreateTester("图纸名")`。需要生成报告时，可以写入 `os.getcwd()`，再从控制台右上角菜单导出生成的文件。在 Nand2Tetris 导出页面，单张图纸保存为 `.hdl`，相互引用的多张图纸会作为 ZIP 一起保存。

手机使用原生画布、系统文件选择器和屏幕键盘。依赖 WPF 窗口、桌面文件路径、Windows 原生扩展的脚本需要适配。XML 读写接受 `1.0.0.2`、`1.0.0.3` 和 `2.0.0.1` 至 `2.0.0.15`。较早格式会在读取时迁移，保存时保留当前模型和未知 XML 记录。遇到无法仿真的元件会显示诊断。

## 从 Android Studio 构建

需要 Git、稳定版 .NET 10 SDK、.NET Android workload、Android SDK Platform 36 和相应 Build Tools，以及 JDK 21。项目包含 Gradle Wrapper。首次安装 workload 和下载 Gradle 发行包时需要网络。

在 Windows 上可将源码放到自己的工作目录。

```powershell
git clone https://github.com/wx0x0011/logiccircuit-android-pilot.git D:\ChatGPT\logiccircuit-android-pilot
Set-Location D:\ChatGPT\logiccircuit-android-pilot
dotnet workload install android
```

1. Android Studio 选择 **File → Open**，打开含有 `settings.gradle` 的仓库根目录，等待 Gradle 同步。
2. 在 Studio 的 Gradle 设置中为 Gradle 选择兼容 JDK。在仓库根目录的本机文件 `local.properties` 中，可分别设置 `sdk.dir` 和 `jdk.dir` 指向 Android SDK 和构建用 JDK。Windows 路径可用正斜线。也可预先设置 `ANDROID_HOME`、`JAVA_HOME` 后启动 Studio。
3. 选择 **Build LogicCircuit APK**，点击运行。默认先执行电脑端 C# 回归，再生成签名调试 APK。若要直接在手机上执行同一组回归，在本机 `local.properties` 加入 `logiccircuit.verificationTarget=device`，或在 Gradle 命令行使用 `-PverificationTarget=device`。安装后点 **Help → Core Checks** 查看各组结果。
4. 构建成功后，文件位于 **`artifacts/logiccircuit-android-debug.apk`**。手机开启 USB 调试并授权电脑后，可在 Studio 的 Terminal 安装。随后从手机应用列表打开 **LogicCircuit**。

```powershell
adb devices -l
adb -d install -r .\artifacts\logiccircuit-android-debug.apk
```

包名为 `org.rui.logiccircuit.corepilot`。已有同包名安装且使用同一签名密钥时，`-r` 可保留应用数据更新。

### 命令行与测试

在仓库根目录选择对应命令。Android Studio 和 Gradle 的两种入口最终执行同一构建脚本。

| 环境 | 命令 |
| --- | --- |
| Windows Gradle | `.\gradlew.bat build` |
| Windows PowerShell 直接指定 SDK/JDK | `.\build-android.ps1 -AndroidSdkDirectory $env:ANDROID_HOME -JavaSdkDirectory $env:JAVA_HOME` |
| Linux / macOS Gradle | `bash ./gradlew build` |
| Linux / macOS 直接指定 SDK/JDK | `bash ./build-android.sh "$ANDROID_HOME" "$JAVA_HOME"` |
| 仅运行可移植回归检查 | `dotnet run --project tests/LogicCircuit.Core.Checks/LogicCircuit.Core.Checks.csproj -c Release` |

在手机端，**Help → Core Checks** 可检查本机运行时。工程随附用于桌面回归的音频与键盘夹具，把它复制到手机后可通过系统选择器打开。点亮 Sound A、Sound B 后依次关闭，最后一路关闭时音效停止。[PhonePeripherals.CircuitProject](tests/LogicCircuit.Device.Checks/Fixtures/PhonePeripherals.CircuitProject)

固定上游提交为 `aec3418df0e5028ce9cb8fd947f2d21a3b058a5f`。源码、示例、电路音效与脚本依赖的来源分别列在许可证声明中。[上游源码](https://github.com/eugenelepekhin/LogicCircuit/tree/aec3418df0e5028ce9cb8fd947f2d21a3b058a5f) · [NOTICE](NOTICE) · [LICENSE](LICENSE)
