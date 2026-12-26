# Contributing to Unity-Box3D

A useful physics bug report includes the smallest scene that fails, the first bad tick and what changed on that tick. Include the Unity build and runtime, desktop CPU and OS, bridge commit, Box3D pin, worker count, timestep and substeps. For a bad pose, include joint frames, shape dimensions and the relevant [world counters](docs/ARCHITECTURE.md#guards-for-the-pinned-alpha).

## Build a local plug-in

Install Git, CMake 3.22 or newer, Bash and a C17/C++17 toolchain. On macOS use Xcode. On Windows use Git Bash with Visual Studio 2022 and the C++ desktop workload. Run these commands from the checkout root **before opening the Unity host**.

```sh
git submodule update --init --recursive
scripts/build-native.sh
```

This builds Release and stages the current platform's library and importer in `Packages/com.kwanjoong.box3d/Runtime/Plugins`. The macOS build includes Intel when the toolchain supports it. Linux and Windows importers come from `scripts/plugin-meta`. Keep generated libraries and build directories out of commits.

## Reproduce the native checks

Select the two commands for your host. Use verbose CTest output to capture the T1 hash.

| Host | Regression suite | Timings as JSON |
| --- | --- | --- |
| macOS | `ctest --test-dir build/macOS -C Release -V` | `build/macOS/box3d_unity_bench` |
| Linux | `ctest --test-dir build/Linux -C Release -V` | `build/Linux/box3d_unity_bench` |
| Windows | `ctest --test-dir build/Windows -C Release -V` | `build/Windows/Release/box3d_unity_bench.exe` |

On Apple silicon run the arm64 tests locally. Verify the universal file with `lipo -verify_arch arm64 x86_64` and run the Intel slice on a native Intel runner. Check the full export set with `python3 scripts/verify_symbols.py PATH_TO_PLUGIN`. Non-Apple targets use LLVM's `llvm-readobj` and `llvm-nm`.

[T1–T5](native/tests/tests.cpp) cover paired replays, alpha regressions and stale handles, force and torque breaks, shapes and queries, and contact delivery. T1 compares the two worlds locally and checks the final hash against the v0.1.0 desktop baseline. Preserve a failing fixture when changing the engine pin.

The [C17 expansion suite](native/tests/expansion.c) calls all 18 additional exports in a 500-tick test after 50 warm-up steps. A Clang ASan build also counts allocator calls during those ticks. Both executables run under CTest.

## Run offline managed checks

With a local .NET SDK, pass the SDK root, Unity Resources directory and absolute path of the built library. Optionally append the absolute path of a separately built v0.1.0 library to test version skew in a fresh process. The script compiles the portable NUnit fixtures and the sandbox simulation with Roslyn. It exercises the real bridge and skips cases requiring the Unity player loop or engine-only quaternion helpers.

```sh
resources=/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/Resources
bash scripts/test-managed.sh /usr/local/share/dotnet "$resources" "$PWD/build/macOS/libbox3d_unity.dylib"
resources=/Applications/Unity/Hub/Editor/7000.0.0b2/Unity.app/Contents/Resources
bash scripts/test-managed.sh "$resources/Scripting/DotNetSdk" "$resources" "$PWD/build/macOS/libbox3d_unity.dylib"
```

## Run the Unity checks

Open `unity-test-project` in the Editor version recorded in [ProjectVersion.txt](unity-test-project/ProjectSettings/ProjectVersion.txt). Its [manifest](unity-test-project/Packages/manifest.json) resolves the local package and lists it under `testables`. Run the package's EditMode tests in Test Runner or use the Unity CLI.

```sh
unity test unity-test-project --mode EditMode
```

When changing the bridge, update [the C header](native/bridge/include/box3d_unity.h), [managed declarations](Packages/com.kwanjoong.box3d/Runtime/Native.cs) and layout assertions together. Exercise both Unity 6 and Unity 7 CoreCLR when changing interop. Report the exact builds, warm-up and measurement window. Keep assertions, logging and setup outside the measured loop.

## Update the documentation

Keep [English](README.md) and [한국어](README-KR.md) examples in sync. For a new measurement, preserve the raw benchmark output, record the hardware, build, source revision and engine pin, and update [benchmarks.json](docs/benchmarks.json). The native harness emits the six `step.results` rows in microseconds. Confirm the scene order, percentiles and replay hashes before updating the baseline. Use Python 3.9+ with the standard library.

```sh
bash scripts/update-docs.sh
bash scripts/update-docs.sh --check
```

The generator writes the SVGs and the content between benchmark markers in both READMEs. The read-only check validates the data, contrast, generated files and local image references, including dark-mode sources. For layout changes, inspect both modes at README width on `#ffffff` and `#0d1117`. The light logo keeps `#c82e15` inside its arrow. That colour measures 5.44:1 on white, so the outline, chart bars and text use `#c42e15` for at least 5.60:1 against the page. Dark mode uses `#ff5c39`.

In a pull request, explain the behaviour change, list the commands and hosts tested and flag any ABI or benchmark change. Release maintainers can follow the [OpenUPM guide](docs/OPENUPM_RELEASE.md).
