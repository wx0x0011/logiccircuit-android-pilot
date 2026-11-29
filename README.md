# LogicCircuit for Android

A touch editor and simulator for LogicCircuit `.CircuitProject` files. Open a desktop project on an Android 13+ ARM64 phone, edit its wiring, run its logic, and save a project the desktop application can reopen. The Android app uses native views and a portable C# simulation core derived from LogicCircuit. This is an independent Android port.

Version 0.3 supports all 23 desktop interface languages. In **Tools → Options → Language**, select a language and apply it. Android remembers the choice for this app. Before a language is selected, the interface follows a supported phone language and falls back to English. Project names, circuit labels and notes keep the text you enter.

[User and build guide](docs/user-guide.md)

## Start on the touch canvas

On first launch, **Circuit Project** opens to an empty sheet named **Main**. Later launches restore your local draft. The menu row sits directly above the workspace. On narrow screens, swipe along the menu to reach the remaining commands. Tap **Project** to hide the sidebar, then tap **Project ›** beside the sheet name to bring it back. During simulation the same control reads **Running Circuit**. Drag the divider to resize the sidebar. In **Tools → Options**, choose **Landscape**, **Portrait**, or **Follow system**. These settings persist across launches.

The five menus follow the desktop command order and use its original icons. Long-press **Tools** to open **Android tools** on a touch screen. While editing, you can also open it through **Tools → Options → Android tools…**. During simulation, screen orientation is under **Android tools → Workspace → Screen orientation…**.

[Circuit menu preview from Android Studio](docs/circuit-menu.png)

1. To draw on the blank sheet, long-press a component in the panel, drag it onto the grid, and release. Drag from a pin to start a wire. Drag again from the hollow circle at the open end to add another segment and keep the bend. With **Android tools → Touch editing → Wire Tool** you can also tap the open end, any bends, then the target pin. Tap the last bend again to finish in empty space. To reposition an existing open end, select its wire, long-press the end and choose **Move endpoint…**.
2. To try a working circuit, choose **Android tools → Examples → Half Adder**. Tap the power button at the bottom right, then tap **A** and **B** on the canvas. With just one input on, **S = 1, C = 0**. With both on, **S = 0, C = 1**. Tap the power button again to edit.
3. Drag empty space with the selection tool to pan. Pinch or drag the bottom-right **Zoom** slider to change scale. Tap the percentage to return to 100%, or use **Android tools → Workspace → Zoom to Fit** to show the whole circuit. Use **File → Save As...** to pick a destination, and **File → Open** to reopen the saved project.

To select several objects, tap empty space once, then press again at the same spot and drag. Lift to select the components touching the rectangle and the wire segments with both endpoints inside it. Long-press any selected component or wire and choose **Settings…** or **Delete**. Use **Edit → Undo** to restore a deleted group and its selection.

## Build and install

Use .NET 10 SDK with the Android workload, Android SDK platform 36 and build tools, JDK 21, and the included Gradle wrapper. In Android Studio, open the repository root containing `settings.gradle`, sync the project, select **Build LogicCircuit APK**, and run the configuration. By default it runs the host regression checks before signing and copying the debug APK. For on-device verification, set `logiccircuit.verificationTarget=device` in `local.properties` or run Gradle with `-PverificationTarget=device`. Install the debug APK and choose **Android tools → Core Checks** to run the shared suites on Android.

The same build is available from PowerShell at the repository root.

```powershell
.\gradlew.bat build
adb -d install -r .\artifacts\logiccircuit-android-debug.apk
```

The phone must have USB debugging enabled and authorize the computer for ADB installation. The APK also supports installation from a file directly on the phone.

## Editor and simulation

Power on to open the **Running Circuit** tree. Expand a node and tap an instance to inspect its live wiring. Coordinates identify each copy on the parent sheet. The controls below the tree set the target clock frequency and show the measured frequency. In the NibbleCPU project, tap `RESET` and release `STEP` once per instruction on **00 CPU Demo**. The output reaches 3, 2, 1, and 0 on steps 2, 4, 8, and 12. Step 13 asserts HALT.

| Area | Features |
| --- | --- |
| Project files | Open and save native XML, multiple sheets, reusable subcircuits, import of a sheet and its dependencies from another project, named pins, and migration of older supported files. |
| Drawing | Grid placement, drag, rotation, reconnection of wire endpoints, multi-selection, clipboard, undo/redo, search, and PNG export. |
| Simulation | Three-state signals, combinational and feedback circuits, manual and automatic clocks, buses, splitters, ROM/RAM including dual read ports, sensors, displays, and sound. |
| Instruments | **Circuit → Truth Table** pages through input combinations. **Tools → Oscilloscope** samples connected probes across all running circuit instances. For the outputs, LEDs and probes on the current sheet, use **Android tools → Simulation → Current circuit waveforms**. **Tools → IronPython Console** opens a script session with a circuit tester. **File → Export HDL...** exports supported circuits as Verilog or Nand2Tetris HDL. |
| Examples | A wired half adder and the upstream digital clock and integer calculator. |

Truth tables accept up to 16 total input bits. The oscilloscope retains 128 samples. A circuit with feedback or state requires stepping the simulation to observe its behavior. HDL target restrictions are reported during export. Android uses its own touch controls, storage picker, audio playback, and script host. Desktop WPF user-interface automation and Windows-specific Python modules are outside this host's API.

Run the portable regression suite without a device using the .NET 10 SDK.

```shell
dotnet run --project tests/LogicCircuit.Core.Checks/LogicCircuit.Core.Checks.csproj -c Release
```

## License

LogicCircuit for Android is distributed under the **GNU General Public License,
version 3 only (`GPL-3.0-only`)**, starting with the licensing change dated
2026-11-29. Unless a file or component states otherwise, the Android-port
contributions in this repository use this license. See [LICENSE](LICENSE)
for the complete terms. The program is provided without warranty.

Upstream LogicCircuit code, retained adaptations and resources remain under
Apache-2.0. Other bundled components retain their own licenses. Their copyright,
source and license notices are preserved in [NOTICE](NOTICE),
[LICENSES/Apache-2.0.txt](LICENSES/Apache-2.0.txt), and the third-party license files.
Earlier revisions keep the licenses that accompanied them.

The upstream base is `eugenelepekhin/LogicCircuit` at commit
`aec3418df0e5028ce9cb8fd947f2d21a3b058a5f`.
[Upstream source](https://github.com/eugenelepekhin/LogicCircuit/tree/aec3418df0e5028ce9cb8fd947f2d21a3b058a5f)
