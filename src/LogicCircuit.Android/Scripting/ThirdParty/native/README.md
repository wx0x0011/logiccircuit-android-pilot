# Android native runtime for Mono.Unix

`arm64-v8a/libMono.Unix.so` is the native half of the Mono.Unix 7.1.0-final.1.21458.1 assembly shipped with the script console. It was built from the same revision reported in the managed assembly's ProductVersion. IronPython reaches this library during Unix stream initialization and uses its functions for managed POSIX calls.

| Source/build input | Value |
| --- | --- |
| Upstream | [mono/mono.posix at 58686c26e7f5b6234a87ccd05ca0448015933564](https://github.com/mono/mono.posix/tree/58686c26e7f5b6234a87ccd05ca0448015933564) |
| Native source and configuration | `src/native/`, `cmake/`, `eng/Versions.props` from the pinned revision, unchanged |
| License | Copyright (c) 2021 Mono Project, [MIT](../Licenses/MonoUnix-LICENSE.txt) |
| Toolchain used | Android NDK r27c (27.2.12479018), Android Clang 18.0.3, CMake 4.3.1-msvc1 and Ninja 1.13.2 |
| ELF | AArch64 shared object, minimum native API 21, three load segments aligned to 16 KiB |
| System dependencies | `libc.so`, `libm.so`, `libdl.so` |
| Included binary SHA-256 | `62690982c67c8be37749f596be1fc2152db2834c61551ceca28d5c1ac24d2168` |

## Rebuild with the Android NDK

Run this in a build directory with Git, CMake, and Ninja on PATH. Set `ANDROID_NDK_HOME` to the NDK r27c directory. The commands compile the upstream CMake target using the Android toolchain and enable flexible page sizes.

```powershell
git clone https://github.com/mono/mono.posix.git mono-posix
git -C mono-posix checkout --detach 58686c26e7f5b6234a87ccd05ca0448015933564

$ndk = (Resolve-Path $env:ANDROID_NDK_HOME).Path
$ninja = (Get-Command ninja -CommandType Application).Source
cmake -S mono-posix/src/native -B mono-unix-arm64 -G Ninja `
  "-DCMAKE_MAKE_PROGRAM=$ninja" "-DANDROID_NDK=$ndk" `
  "-DCMAKE_TOOLCHAIN_FILE=$ndk/build/cmake/android.toolchain.cmake" `
  -DTARGET_PLATFORM=android -DMPH_ANDROID_ABI=arm64-v8a `
  -DCMAKE_BUILD_TYPE=Release -DANDROID_SUPPORT_FLEXIBLE_PAGE_SIZES=ON -DUSE_CCACHE=OFF
cmake --build mono-unix-arm64 --target Mono.Unix --parallel 8
```

The resulting file is `mono-unix-arm64/lib/libMono.Unix.so`. The upstream post-build step strips the library and retains a separate debug file. This Android project packages the stripped shared library under `lib/arm64-v8a/libMono.Unix.so` in the APK. The ELF build ID and debug link can change with compiler versions and debug paths.

Use the NDK's `llvm-readelf -h -l -d` to inspect the architecture, segment alignment, dependencies, and SONAME. The shipped library exports all 294 `Mono_*` symbols in the corresponding upstream Android ARM64 binary, including `Mono_Unix_VersionString` and `Mono_Posix_Syscall_L_ctermid`. These checks cover the binary interface. The script console's on-device self-test exercises loading and running the interpreter.
