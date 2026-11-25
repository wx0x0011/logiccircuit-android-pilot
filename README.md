# LogicCircuit for Android

A touch editor and simulator for LogicCircuit `.CircuitProject` files. Open a desktop project on an Android 13+ ARM64 phone, edit its wiring, run its logic, and save a project the desktop application can reopen. The Android app uses native views and a portable C# simulation core derived from LogicCircuit. This is an independent Android port.

[中文使用与构建指南](README.zh-CN.md)

## Try the half adder

1. Open **⋮ → 示例电路 → 半加器**. Press **运行**, then tap **A** and **B** on the canvas. One active input gives **S = 1, C = 0**. Both active inputs give **S = 0, C = 1**.
2. Press **停止**, choose **选择**, and drag the middle of a gate to move it. Attached wire endpoints follow. Drag empty space to pan, pinch to zoom, or press **全图** to fit the drawing.
3. Choose **＋ 元件**, pick a part, and tap the grid to place it. Use **连线** to connect endpoints. Use **⋮ → 另存为…** to choose where Android saves the project.

## Build and install

Use .NET 10 SDK with the Android workload, Android SDK platform 36 and build tools, JDK 21, and the included Gradle wrapper. In Android Studio, open the repository root containing `settings.gradle`, sync the project, select **Build LogicCircuit APK**, and run the configuration. By default it runs the host regression checks before signing and copying the debug APK. For on-device verification, set `logiccircuit.verificationTarget=device` in `local.properties` or run Gradle with `-PverificationTarget=device`. Install the debug APK and choose **⋮ → 运行内核检查** to run the shared suites on Android.

The same build is available from PowerShell at the repository root.

```powershell
.\gradlew.bat build
adb -d install -r .\artifacts\logiccircuit-android-debug.apk
```

The phone must have USB debugging enabled and authorize the computer for ADB installation. The APK also supports installation from a file directly on the phone.

## Editor and simulation

| Area | Features |
| --- | --- |
| Project files | Open and save native XML, multiple sheets, reusable subcircuits, import of a sheet and its dependencies from another project, named pins, and migration of older supported files. |
| Drawing | Grid placement, drag, rotation, reconnection of wire endpoints, multi-selection, clipboard, undo/redo, search, and PNG export. |
| Simulation | Three-state signals, combinational and feedback circuits, manual and automatic clocks, buses, splitters, ROM/RAM including dual read ports, sensors, displays, and sound. |
| Instruments | Probe history, paged combinational truth tables, Verilog and Nand2Tetris HDL export for representable circuits, and an IronPython console with a circuit tester. |
| Examples | A wired half adder and the upstream digital clock and integer calculator. |

Truth tables accept up to 16 total input bits. The oscilloscope retains 128 samples. A circuit with feedback or state requires stepping the simulation to observe its behavior. HDL target restrictions are reported during export. Android uses its own touch controls, storage picker, audio playback, and script host. Desktop WPF user-interface automation and Windows-specific Python modules are outside this host's API.

Run the portable regression suite without a device using the .NET 10 SDK.

```shell
dotnet run --project tests/LogicCircuit.Core.Checks/LogicCircuit.Core.Checks.csproj -c Release
```

The upstream base is `eugenelepekhin/LogicCircuit` at commit `aec3418df0e5028ce9cb8fd947f2d21a3b058a5f`. The licensing notices cover the simulation code, original example files, sound, and scripting dependencies. [Upstream source](https://github.com/eugenelepekhin/LogicCircuit/tree/aec3418df0e5028ce9cb8fd947f2d21a3b058a5f) · [NOTICE](NOTICE) · [License](LICENSE)
