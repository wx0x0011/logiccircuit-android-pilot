# Android port validation

## 0.3 – Interface languages

### Build 11: Tools → Options

Build 10 could show a `Locale.toLanguageTag()` null-reference error while opening the language picker. The active display language and a list item could share a Java locale wrapper, which the old picker disposed before formatting the following item. Build 11 uses ICU's string-based display-name lookup and leaves the lifetime of Android's shared empty locale list to the runtime when selecting Follow system.

The on-device workspace checks now open, change the pending selection and cancel the Options dialog three times while editing and three times with a running simulation. They inspect the selected label and all 24 adapter rows, compare all 23 × 23 language names and check that cancelling preserves the document and simulation state.

Android Studio's ICU and Layoutlib validated every list item in all 23 display languages across four openings each (2,116 labels). An isolated locale-service test completed 69 set-and-clear cycles. The signed ARM64 APK reports `0.3` (11), uses the same certificate as build 10, and contains the string-to-string ICU calls. This fix was not retested on the physical RedMagic. APK SHA-256: `7775b092add9a74ab83defd88c0b32a4fb81341ab35c09414361de3b23a0c2f0`.

### Initial multilingual build

Tools → Options → Language offers the 23 desktop languages, followed by Follow system. The Android locale configuration and the editor, diagnostics and console use the same language tags. Language changes use Android's per-app language service. Simulator signals, pin and wire coordinates, project contents and file formats are independent of the UI language. The options dialog applies changes on confirmation.

Run `python tests/check_locales.py` to check the language order against the Android manifest resources, menu translations, native language labels and format arguments for every catalog entry.

The 0.3 catalogs contain 308 desktop entries with 23 language columns and 7,898 Android translations across the 22 non-English languages. The APK also contains native Android language-selector labels for all 23 languages. Individual diagnostic details without a translated string fall back to English.

Android Studio Layoutlib measured the multiline picker row with all 23 names in five display languages, at widths of 160, 240 and 320 px and font scales of 1, 1.5 and 2. All 1,035 cases retained the full text. Arabic and Hebrew paragraphs used right-to-left layout. The host core regression suites passed, including all 963 NibbleCPU assertions. These checks were performed on the host.

A separate host test exercised the production locale resolver with a shared test implementation of Android's locale service. It passed 231 checks and four fresh-process reads covering explicit selection, clearing the override, fallback and existing user content. A project called `Project`, a circuit called `Help`, a button marked `Delete` and mixed-script notes round-tripped unchanged across all 23 UI languages.

The signed ARM64 debug APK reports version name `0.3` and version code `10`. Its two embedded translation catalogs matched the source files byte for byte, and the signer matched the previous build. APK SHA-256: `53217bb26791bb101fbc95bb8abc78f6d3143aeb7fd3a57168ce8bff384c69d8`.

## 0.2.7 – English interface

The workbench, component and wire properties, file and import dialogs, instruments, rich-text editor, script console and on-device checks use English. New examples and documents use English defaults. Project names, component labels, notes and scripts read from an existing project remain user content. The first on-device check examines the editor's configured language and resolves Android's own Cancel resource.

On the host, 71 checks loaded a native project with Chinese names, labels, pins and rich text, saved it, reopened it, imported its circuit hierarchy into a second project and reopened that project too. Both plain WPF FlowDocument markup and a WPF XamlPackage retained their original content and formatting. The NibbleCPU suite passed all 963 assertions. This version has not been tested on the physical RedMagic.

Using Android Studio Layoutlib and API 36 framework resources, applying the English locale override to a Chinese configuration preserved 1.35× font scaling, 420 dpi and landscape orientation. The framework resolved OK, Cancel, Copy and Paste in English. The two dialog buttons fit without overlapping or truncating at a width of 320 dp. These host checks cover the resource and layout behavior.

The signed 0.2.7 (9) ARM64 APK contained 1,969 managed string literals across the Android and Core assemblies. None contained Chinese characters. The same scan passed for the 220 strings in the Android resource table, 118 strings in compiled XML and the packaged circuit examples. The signing certificate matched 0.2.6. APK SHA-256: `05e5fee59471e642c02e65e0421f40ec11221bab04f21c5ba2415b80d9088fb3`.

## 0.2.6 – Desktop navigation

The File, Edit, Circuit, Tools and Help menus were compared against the upstream `MainFrame.xaml`, command definitions and English resources at `aec3418`. Checks covered hierarchy, order, groups and shortcuts. The 33 original WPF icons were rendered at five Android screen densities. Seven of the eight Circuit commands have icons. The icon gutter for Delete Current Circuit is empty. Truth Table uses circuit pins as external inputs and outputs. Tools → Oscilloscope uses connected probes across circuit instances. Long-press Tools and select Core Checks for the mobile diagnostics.

Android Studio Layoutlib loaded the Android row layouts and production icons. At 190dp wide with 2× text, the popup could scroll to its last item. At the default text size, premultiplied color channel differences between the icons at each density and the original WPF renders were at most 1/255. The 17 desktop keyboard shortcuts were replayed on the host, including disabled commands, held keys and text input focus. Touch and hardware keyboard dispatch were not repeated on the RedMagic for this version.

## 0.2.5 – Compact workbench

Tap **Project** to hide the sidebar and **Project ›** beside the sheet name to show it again. While powered on, the controls read **Running Circuit** and **Running Circuit ›**. The checks exercise both states, access to the menus, sheet switching, and the modified indicator after editing and undo.

Android Studio Layoutlib measured native controls configured like the app's. The menu occupied 42dp in both a 360 × 800dp portrait window and an 800 × 360dp landscape window. With a 40dp status bar, the workspace occupied 718dp and 278dp, respectively, gaining 48dp over the previous layout. At a width of 240dp and twice the default font size, the menu scrolled to show Help in full.

The workbench layout and click handlers passed 48 host combinations of size, font scale and system insets. In the 360 × 800dp case, the canvas grew from 638dp to 686dp at normal font size. At twice the font size, group captions expanded to fit their text, and the canvas in a 760 × 360dp window grew from 198dp to 237dp. This version was not tested on the physical RedMagic.

## 0.2.4 – Wire continuation and orientation

Host replay reproduced two 0.2.3 behaviors after drawing a wire from a button pin and releasing it. In selection mode, dragging an unselected free end panned the canvas. Dragging a selected free end repositioned the existing endpoint. Each gesture left one wire segment. The new checks require a second connected segment in both cases.

All 110 host checks using the production canvas and simulation code passed. On the original NibbleCPU project's **00 CPU Demo** sheet, a wire from `STEP` could be extended to a probe starting 8dp from its free end at both 30% and 50% zoom. The probe followed 0 → 1 → 0 → 1. The connection survived saving and reopening. Two undos restored the complete project XML. Other cases covered nearby wires and pins, short wires, a second finger cancelling a gesture, and dragging back over the original wire without changing the wire or its undo history.

Eight host checks exercised the production orientation settings callbacks, including preference restoration, apply, cancel, validation and preservation of a running simulation when changing orientation. A host substitute received Android orientation requests. The debug build includes an isolated workbench check for the real Options and touch flows. This version was not retested on the RedMagic.

## 0.2.3 – Touch selection and context menus

Host tests replayed 23 gesture sequences through the canvas code, including double-tap-and-drag selection in every direction, panning, holding a mixed selection, system cancellation, multitouch and late motion events. Input and timing were supplied by the host. The activity's settings and history code was exercised to edit both wire ends, delete a mixed selection, undo and redo. Undo restored the original XML byte for byte and restored the selected wires and components. Project regressions covered swapping wire ends, rejecting a zero-length wire and making a branch by moving an endpoint onto an existing wire.

The Android debug checks include native motion events and an isolated workbench test for context menus, settings forms and mixed deletion with undo. These checks were not run on the phone for 0.2.3.

## 0.2.2 – Landscape and the running circuit panel

The host C# test used the original `NibbleCPU.CircuitProject`. All eight desktop suites (963 assertions) passed, and all 13 cycles matched the desktop baseline. The panel check operated `RESET` and `STEP` directly and read PC, A, output, HALT and ZERO from 14 probes. The readings survived switching among three `Register4` instances inside `CPU_Core` and returning to the root. A fourteenth step left the CPU halted.

The debug workbench check uses a temporary project to change orientation, collapse and restore the sidebar, and navigate two independent instances. USB was unavailable for this run. Rotation, touch and rendering on the RedMagic were not verified for this version.

## 0.2.1 – Desktop-style workbench

The Android Studio Gradle project produced a signed ARM64 debug APK for Android 13 (API 33) or later. The build ran five core checks and six project, editing and simulation suites. An additional 4,000 viewport comparisons covered zoom and pan. The signing certificate matched the 0.2.0 APK installed on the RedMagic.

The APK was 29,364,312 bytes. Its SHA-256 was `c4279033491afc2599c87d784951cdd820e957ded84cf19bd24572498a0d9020`.

The isolated debug workbench check covers startup, menus, component configuration, placement by tapping and dragging, undo, zoom synchronization and changes in window width. It uses a separate draft directory. No physical device or emulator was available for this run.

## 0.2.0 – Device acceptance

Version 0.2.0 introduced an editable, multisheet workbench. The preceding 0.1.0 installation on the RedMagic provided the half adder. Both targeted ARM64 devices running Android 13 or later.

### Reproduce the host checks

Run `dotnet run --project tests/LogicCircuit.Core.Checks -c Release` from the root. A failed host suite causes the build script to exit with a nonzero code. During the final 0.2.0 build, Windows application control blocked the newly compiled host test program. Android Studio therefore built the signed APK in device verification mode. The phone ran the shared suites through the project's core-check command, plus Android-specific checks for touch events, document providers and drawing.

| Area | Verified behavior |
| --- | --- |
| Original logic core | Four half-adder inputs, 1,280 successive updates, upstream three-state logic and probe snapshots. |
| Project compatibility | XML round trips preserve unknown elements, cross-sheet references and display settings. Sixteen desktop samples cover historical formats. Edits include copying, pasting, wire branches and ROM data width. |
| Simulation | Bus splitting and merging, 32-bit signals, incompatible widths, three-state contention, feedback, oscillation and independent state for each subcircuit instance. |
| Peripherals | Seven checks cover ROM, dual-port RAM, edge writes, saving and reopening, LED matrices, graphics memory, sensors, sound and keyboard wiring. |
| Truth tables and scripts | Batched and named inputs, named outputs, high impedance and rejection of unsuitable sequential circuits. Desktop tests using the same IronPython implementation covered mathematics, JSON, I/O, persistent sessions, exceptions and the circuit tester API. |
| HDL | The half-adder NAND export produced the correct result for every input. An independent Verilog parser accepted the ten NibbleCPU computation sheets, including the ten-module CPU_System design. A hierarchical Nand2Tetris export included child files. Combinational feedback produced a diagnostic. |

### NibbleCPU comparison

For the 11-sheet `NibbleCPU.CircuitProject`, the host driver applied vectors from the desktop project's own `test_native.py` to the C# simulation core and compared the results with `native-test-results.json`. All **963 assertions** passed. They cover multiplexers, adders, decoders, flip-flops, registers, program ROM, CPU instructions and the full system. Every PC, accumulator, output and HALT value matched across 13 cycles. The output sequence was **3 → 2 → 1 → 0**.

Run `dotnet run -c Release --project tests/LogicCircuit.NibbleCpu.Checks -- "<directory containing the NibbleCPU project, desktop test script and baseline>"`. The driver reads the input files and compares every cycle with the baseline.

### RedMagic 7S Pro

In Android Studio's USB device mirror, the XOR gate in the half adder was dragged toward the upper right. Its two input wires and one output wire moved with it. The project was saved under its original example name in Downloads and reopened using the system picker. Component positions and wiring persisted. Tapping A and B gave successive (S, C) readings of (0, 0), (1, 0), (0, 1) and (1, 0). The Android document picker also imported the desktop NibbleCPU project and displayed **00 CPU Demo**.

After updating the APK on the same phone, all five core checks, six shared suites and nine touch/export checks passed. Native Android motion events covered multitouch, pointer handoff, system cancellation and polyline snapping. The document provider test overwrote an existing file with shorter content and read it back. A 300-channel oscilloscope check scrolled to the last row, sampled and drew its signal. Rich-text styles, paragraphs and embedded images survived a round trip.

The NibbleCPU script was loaded from Downloads in the Android Python console. Its only adaptation changed the report directory to the current working directory. IronPython 3.4.2 reported 963 passing assertions. Returning to the editor left **00 CPU Demo** open.

The tested artifact was `artifacts/logiccircuit-android-debug.apk`, 29,306,892 bytes, with SHA-256 `694d23a7c19d769a800b03ebaa992822b950638f39429c653f4ca2631d61c9ba`.

### Desktop coverage

The workbench covers native project I/O, touch editing, multisheet and hierarchical simulation, peripherals, measurements and export. WPF automation scripts require adaptation to the Android console API. Desktop plugins, custom interfaces, external hardware and third-party HDL tools have not all been tested individually. See the [user guide](docs/user-guide.md) for editing commands and gestures.
