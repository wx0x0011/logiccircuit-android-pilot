# LogicCircuit for Android user guide

LogicCircuit opens, edits and simulates desktop `.CircuitProject` files on Android 13 and later on ARM64. Once installed, the app works offline. To keep a separate copy of a desktop project, use **File → Save As...** on your first edit.

To change the interface language, open **Tools → Options → Language**, select a language and apply. This also works while a simulation is running. Android saves the selection for the app and its IronPython console. Select **Follow system** to use your phone's language again. Your keyboard and system file picker use their own settings. Project names, labels and notes keep the language you type.

## Try the half adder

Long-press **Tools** to open **Android tools**, then choose **Examples → Half Adder**. Tap the power button at the lower right. Tap the inputs in the order shown and read the sum (S) and carry (C) on the right.

| Action | A | B | S | C |
| --- | --- | --- | --- | --- |
| Open the example | 0 | 0 | 0 | 0 |
| Tap A | 1 | 0 | 1 | 0 |
| Tap B | 1 | 1 | 0 | 1 |
| Tap A again | 0 | 1 | 1 | 0 |
| Tap B again | 0 | 0 | 0 | 0 |

Turn power off to edit. Drag the body of a gate to move it and its attached wires. Drag empty space to pan and pinch to zoom. Tap the zoom percentage to return to 100%. Use **File → Save As...** and pick a file, then **File → Open** to reopen it. The editor also keeps a local draft.

## Edit a circuit

| Task | Instructions |
| --- | --- |
| Place a component | Long-press a component in the library, drag it to the grid, then release. You can also tap the component, then tap its location. With the sidebar closed, use **Android tools → Touch editing → Place Component…**. |
| Extend a wire | Drag from a pin to start a wire. Drag from the hollow circle at its free end to add the next segment. In **Wire Tool**, tap the start, bends and destination. Tap the last bend again to end in empty space. |
| Move a wire end | Select the wire, long-press the end and choose **Move endpoint…**. Use **Settings…** to enter precise grid coordinates. |
| Select several objects | In the selection tool, tap empty space, immediately press it again and drag a rectangle. This selects components touching the rectangle and wires with both ends inside it. |
| Edit a selection | Long-press a selected component or wire and choose **Settings…** or **Delete**. Drag a selection to move it. **Edit** includes undo, redo, cut, copy, paste and rotation. |
| Edit a note | Open the note's properties and its rich-text editor to format a selection, change paragraph alignment or insert a picture. |
| Use multiple sheets | Use **Circuit → New Logical Circuit** to create a child circuit. Add its input and output pins. Return to the parent and drag the child from the project tree onto the grid. Double-tap an instance to open it. |
| Import a subcircuit | With power off, use **File → Import...**, select the source project and choose the sheet. Its dependencies are included. Duplicate names receive a suffix. One undo removes the import. |
| Find an object | Use **Circuit → Find** to locate a component or sheet. |

Tap **Project** to hide the sidebar and **Project ›** to show it. The same control reads **Running Circuit** during simulation. Drag the divider to resize the panel. Change orientation in **Tools → Options**. During simulation, long-press **Tools** and choose **Workspace → Screen orientation…**.

## Clocks, memory and peripherals

Power on to see the running circuit tree. Expand a node and tap an instance to see its wiring. Coordinates distinguish instances of the same sheet. Set **Frequency** below the tree and read the measured **Actual frequency**. Under **Android tools → Simulation**, use **Clock Step** to advance once or **Automatic Clock** for continuous operation.

In `NibbleCPU.CircuitProject`, open **00 CPU Demo**, apply `RESET` and release `STEP` once per instruction. The right-hand rows show bits 3 through 0 from left to right. Step 1 gives PC = 1 and A = 3. Steps 2, 4, 8 and 12 produce outputs 3, 2, 1 and 0. Step 13 asserts HALT at PC = 6. This project advances on its panel button.

- **ROM and RAM.** In the component properties, set the address width (1–16 bits), data width (1–32 bits), read ports and write edge. Edit cells by hexadecimal address. RAM can start with random bits, zeros, ones or saved data. Select **Data** to write memory back into the project when power goes off, then save.
- **Displays and sound.** The simulator supports LEDs, seven-segment displays, individual or scanned LED matrices, and graphics arrays with 1-, 2-, 4- or 8-bit indexed pixels. A high sound input plays the bundled desktop sound. Playback stops when all sound inputs go low.
- **Sensors.** Supported modes include sequence, series, random, manual, count and clock. Tap a manual sensor while running to enter hexadecimal input. ASCII and KeyCode sensors accept hardware keys or on-screen input. KeyCode uses desktop key values (`A` is `0x2C`). On-screen input produces a short pulse.

## Inspect, export and script

**Circuit → Truth Table** enumerates combinations of external input pins, up to 16 input bits. For feedback and stateful circuits, use stepping and **Tools → Oscilloscope**. The scope records up to 128 samples from connected probes across instances. For probes, output pins and LEDs on the visible sheet, open **Android tools → Simulation → Current circuit waveforms**.

Use **File → Export Image** to save a PNG. **File → Export HDL...** produces Verilog or Nand2Tetris HDL. The exporter reports unsupported elements or memory settings. A single Nand2Tetris sheet produces a `.hdl` file. A hierarchy produces a ZIP archive.

**Tools → IronPython Console** runs IronPython 3.4.2 and its standard library in a separate Android process. Use `project` and `tester` to inspect the project snapshot, set inputs, read outputs and advance clocks. Desktop scripts can use `from LogicCircuit import App` and `App.CreateTester("sheet name")`. Write reports in `os.getcwd()`, then export the generated files from the console menu. Scripts that use Windows paths, WPF windows or Windows native extensions need adaptation.

The reader supports desktop XML versions `1.0.0.2`, `1.0.0.3` and `2.0.0.1` through `2.0.0.15`. Opening an older format migrates it to the current model. The writer preserves unknown XML records.

## Build and verify

Open the repository root containing `settings.gradle` in Android Studio. Install Git, .NET 10 with the Android workload, Android SDK Platform 36 with its build tools, and JDK 21. The first workload installation and Gradle download require network access.

```powershell
git clone https://github.com/wx0x0011/logiccircuit-android-pilot.git
Set-Location logiccircuit-android-pilot
dotnet workload install android
```

Select a compatible Gradle JDK in Android Studio. In `local.properties`, set `sdk.dir` and `jdk.dir` to your Android SDK and JDK directories, or set `ANDROID_HOME` and `JAVA_HOME` before starting Studio. Run **Build LogicCircuit APK** to run the host checks and produce `artifacts/logiccircuit-android-debug.apk`. To run the shared checks on a device, set `logiccircuit.verificationTarget=device` in `local.properties`, install the APK, then long-press **Tools** and select **Core Checks**.

| Environment | Command from the repository root |
| --- | --- |
| Windows Gradle | `.\gradlew.bat build` |
| Windows PowerShell | `.\build-android.ps1 -AndroidSdkDirectory $env:ANDROID_HOME -JavaSdkDirectory $env:JAVA_HOME` |
| Linux or macOS Gradle | `bash ./gradlew build` |
| Linux or macOS shell | `bash ./build-android.sh "$ANDROID_HOME" "$JAVA_HOME"` |
| Portable regression suite | `dotnet run --project tests/LogicCircuit.Core.Checks/LogicCircuit.Core.Checks.csproj -c Release` |

With USB debugging enabled and the phone authorized, run `adb devices -l` and `adb -d install -r .\artifacts\logiccircuit-android-debug.apk`. The package name is `org.rui.logiccircuit.corepilot`. An update signed with the same key preserves app data.

For a sound and keyboard check, open the [device fixture](../tests/LogicCircuit.Device.Checks/Fixtures/PhonePeripherals.CircuitProject) on the phone. Turn on Sound A and Sound B, then turn them off one at a time. Sound should stop when both inputs are off.

[Upstream source](https://github.com/eugenelepekhin/LogicCircuit/tree/aec3418df0e5028ce9cb8fd947f2d21a3b058a5f) · [Notices](../NOTICE) · [License](../LICENSE)
