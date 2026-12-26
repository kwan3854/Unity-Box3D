# Unity-Box3D

MIT-licensed C17 bridge and low-level Unity bindings for the pinned [Box3D](https://github.com/erincatto/box3d) engine. The package targets Unity 6 and later on desktop. The native library links Box3D statically. No other physics wrapper is required.

## Build and verify

Use CMake 3.22+, a C17/C++17 toolchain and Bash (Git Bash with Visual Studio 2022 on Windows). On macOS the build uses Xcode and makes a universal binary when the Intel target is available.

```sh
git submodule update --init --recursive
scripts/build-native.sh
ctest --test-dir build/macOS -C Release --output-on-failure
build/macOS/box3d_unity_bench
unity test unity-test-project --mode EditMode
```

For Linux use `build/Linux`. For Windows use `build/Windows` and `build/Windows/Release/box3d_unity_bench.exe`. Stage the native plug-in **before** opening the local host in Unity 6000.3.30f1. The host references `Packages/com.kwanjoong.box3d` by relative path. Generated native binaries stay out of Git. The Linux and Windows importer files are staged from `scripts/plugin-meta` with their binaries to avoid orphan assets on the Mac host.

The CI matrix builds, tests and benchmarks the same sources on each desktop OS. A matching `v<package version>` tag runs that matrix and assembles all three binaries and importer files into a GitHub Release tarball. Install the downloaded tarball through Unity Package Manager. An OpenUPM listing is separate from release publication.

## ABI v1

[box3d_unity.h](native/bridge/include/box3d_unity.h) and [Native.cs](Packages/com.kwanjoong.box3d/Runtime/Native.cs) define the C and C# layouts. All entry points use cdecl. A world has a 32-bit ID. Bodies and joints have 64-bit generational handles checked against a live slot before access. Zero signals a failed create, invalid operation or empty read. Use one owning thread for API calls. Box3D runs its own workers when requested.

- Create the world with explicit gravity. Use one worker and fixed inputs for repeatable stepping. Values from 2 to 32 enable Box3D's built-in pool. Configure capacities up front. Defaults are 1,024 bodies, 256 joints, 4,096 concurrent shape pairs and 8,192 contact events. Creation fails on exhausted body or joint slots.
- Add one or more shapes per body. Set layer and mask bits explicitly, for example `1` and `ulong.MaxValue`. Use positive density for mass. The cylinder is a centered 12-sided unit hull scaled to the requested radius and half-height. A capsule's half-height is half the distance between cap centers. Meshes are static. Vertex and index buffers can be released immediately after adding a shape.
- Step with `dt` from 1 µs to 1 s and 1–128 substeps. Pin a reusable array or span and call `b3u_world_step_and_read_states` to step and receive all non-static bodies in one transition. Supply a non-empty buffer large enough for the world. Reads include sleeping bodies, in slot order. Output is truncated at capacity. The bridge allocates no memory during stepping, readback or casts. The upstream solver may grow its own storage as contacts and islands change.
- Each contact reader starts with a zero cursor. Each event summarizes one shape pair. The point and normal come from the strongest point, speeds use pre-step velocities at that point, and impulse sums the normal impulses across the pair. Sensors have no contact manifold. Ended retains the last point, normal and tags. An overrun advances the cursor to the oldest retained event. Monitor `dropped_pairs` for pair-table saturation.
- Positive joint thresholds break on force or torque magnitude after a step. Read the broken-handle FIFO once per consumer group. Its capacity equals the joint limit, and overflow discards the oldest entry and increments `dropped_breaks`. Destroying a body invalidates its attached joints without reporting overloads. Destroy the world to free remaining bodies, joints, mesh data and workers.

## Coordinates and alpha guards

Unity callers use +X right, +Y up, +Z forward, metres and radians. Box3D uses right-handed cross products and has no fixed up axis. The bridge keeps Y up and reflects Z. Positions, linear velocities, forces, impulses and normals map to `(x,y,-z)`. Angular velocities and torques map to `(-x,-y,z)`. XYZW quaternions map to `(-x,-y,z,w)`. Mesh winding reverses once. Local joint frames follow the same mapping. Prismatic motion and wheel translation use frame X. Revolute, wheel spin and spherical twist use frame Z.

For dynamic/kinematic changes the helper wakes, disables, changes type, re-enables and wakes the body. This uses Box3D's disabled-body path, resets velocities and rebuilds contact proxies. Reapply velocity or a kinematic target after switching. Static bodies cannot switch. Near a 180° swing the spherical solver divides by `z²+w²` of the relative joint quaternion. The bridge temporarily disables the twist limit when that denominator is at most `1e-6`, then restores it. Invalid post-step states recover the last pose with zero velocities and increment `sanitized_bodies`.
