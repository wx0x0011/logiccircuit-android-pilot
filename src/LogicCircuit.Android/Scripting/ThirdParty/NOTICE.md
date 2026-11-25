# IronPython runtime used by LogicCircuit on Android

The managed interpreter assemblies and the Python standard library archive were taken unmodified from the installed Windows release of LogicCircuit. The managed files are the portable IL payloads of that release's .NET single-file bundle. IPyLib.zip is its companion library archive.

| Files | Source and license |
| --- | --- |
| IronPython.dll, IronPython.Modules.dll, IronPython.SQLite.dll | IronLanguages/ironpython3 v3.4.2, Apache License 2.0. See Licenses/IronPython-LICENSE.txt. |
| Microsoft.Dynamic.dll, Microsoft.Scripting.dll, Microsoft.Scripting.Metadata.dll | IronLanguages/dlr v1.3.5, Apache License 2.0. See Licenses/DLR-LICENSE.txt. |
| Mono.Unix.dll | Mono.Unix 7.1.0-final.1.21458.1, mono/mono.posix, MIT. See Licenses/MonoUnix-LICENSE.txt. |
| System.CodeDom.dll | Portable implementation distributed in Microsoft.Android.Sdk.Windows 36.1.69, file version 9.0.825.36511, dotnet/runtime, MIT. See Licenses/DotNet-LICENSE.txt. |
| IPyLib.zip | LogicCircuit's packaged IronPython standard library derived from CPython. See Licenses/Python-LICENSE.txt and the notices in individual modules. |

Sources

- https://github.com/IronLanguages/ironpython3/tree/v3.4.2
- https://github.com/IronLanguages/dlr/tree/v1.3.5
- https://github.com/mono/mono.posix
- https://github.com/dotnet/runtime
- https://github.com/python/cpython
- https://www.logiccircuit.org/

The Android script console runs in a separate app process. Python has access to the app's normal Android permissions and .NET interop. Run scripts obtained from sources you trust.
