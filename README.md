<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/box3d-header-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset="docs/images/box3d-header-light.svg" />
  <img src="docs/images/box3d-header-light.svg" alt="BOX3D — Native C17 physics bridge for Unity" width="100%" />
</picture>

<p>
  <a href="docs/OPENUPM_RELEASE.md"><img src="docs/images/badge-openupm.svg" alt="OpenUPM" /></a>
  <a href="https://github.com/kwan3854/Unity-Box3D/releases"><img src="docs/images/badge-release.svg" alt="GitHub Release" /></a>
  <a href="LICENSE"><img src="docs/images/badge-license.svg" alt="MIT" /></a>
  <a href="Packages/com.kwanjoong.box3d/Tests/EditMode/NativeTests.cs"><img src="docs/images/badge-unity.svg" alt="Unity 6+ | 7 CoreCLR Verified" /></a>
  <a href="https://github.com/erincatto/box3d/tree/804557eb957ae77454c33f09b34a23bd4ffb0708"><img src="docs/images/badge-submodule.svg" alt="C17 Submodule" /></a>
</p>

**English** · [한국어](README-KR.md)　 [Install](#install) · [Quickstart](#quickstart) · [Benchmarks](#benchmarks) · [Architecture](docs/ARCHITECTURE.md)

**Unity-Box3D** brings [Erin Catto’s Box3D](https://github.com/erincatto/box3d) to desktop Unity. Create an independent physics world, advance it on your own clock and read every moving or sleeping body into a reusable C# buffer.

## Why build our own bridge?

Read the poses of 512 boxes one at a time and you pay for 512 native calls every tick. We wanted to step the whole stack and get every pose back in a single call.

We pin [the upstream C17 source](https://github.com/erincatto/box3d/tree/804557eb957ae77454c33f09b34a23bd4ffb0708) as a Git submodule and link it directly into `libbox3d_unity`. That lets us choose when to upgrade the solver, keep the Unity API independent of third-party wrappers and handle three sharp edges in the alpha.

- **Spherical joints** can produce a NaN at a 180° swing. The bridge suspends the twist limit until the joint axes recover.
- **Sleeping bodies** switch between dynamic and kinematic through the disabled-body path of `SetType`. Reapply velocity or a target after switching.
- **Cylinders** use a 12-sided hull built at unit scale. Scaling it afterwards preserves thin faces.

## Architecture

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/arch-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset="docs/images/arch-light.svg" />
  <img src="docs/images/arch-light.svg" alt="Unity on Mono, IL2CPP or CoreCLR sends one step and state read through a C17 shim to the pinned multithreaded Box3D solver." width="100%" />
</picture>

`b3u_world_step_and_read_states` advances the world, records contacts and returns all non-static body states in **one P/Invoke**. Read contact events in a separate batch with a cursor per consumer. Sound and damage can both process the same impact without taking events away from each other.

See [the architecture guide](docs/ARCHITECTURE.md) for coordinates, handle lifetimes, capacities, breakable joints, rays and sweeps.

The [0.2.1 API](docs/ARCHITECTURE.md#runtime-controls-and-queries-in-020) supports point forces and impulses, live mass and surface changes, driven hinges, ropes, overlap queries, character mover planes, pair exclusions and sensor reads.

## Install

Target **Unity 6 (6000.0+)** on macOS arm64 or x86_64, Linux x86_64 or Windows x64. Offline checks for 0.2.1 used **6000.3.30f1** and **7000.0.0b2** reference assemblies with standalone .NET. See the [release checklist](docs/OPENUPM_RELEASE.md) for Editor and player verification.

**Desktop plug-ins** · Until the 0.2.1 archive is available, [build from the matching 0.2.1 source](CONTRIBUTING.md#build-a-local-plug-in) and use **Install package from disk** with `Packages/com.kwanjoong.box3d/package.json`. When [GitHub Releases](https://github.com/kwan3854/Unity-Box3D/releases) lists `com.kwanjoong.box3d-0.2.1.tgz`, download it and choose **Install package from tarball**. The 0.1.0 library lacks the 18 newer functions.

**OpenUPM** · Once the [registry lists version 0.2.1](https://openupm.com/packages/com.kwanjoong.box3d/), run this from the Unity project root.

```sh
openupm add com.kwanjoong.box3d@0.2.1
```

**UPM Git URL** · For projects that supply their own matching native plug-ins, select **Install package from git URL** and pin the source to the release tag.

```text
https://github.com/kwan3854/Unity-Box3D.git?path=/Packages/com.kwanjoong.box3d#v0.2.1
```

Git omits the compiled libraries. A Git install alone cannot load the solver. The [release guide](docs/OPENUPM_RELEASE.md) explains how OpenUPM gets the same binaries as the tarball.

## Quickstart

Attach `DropBox.cs` to a unit Cube in a new scene. Leave off Unity’s `Rigidbody`. The script creates a Box3D floor at `y = 0` and drops the cube from three metres. Its centre should settle near `y = 0.5`. If you use an assembly definition, reference `Box3D.Runtime`.

```csharp
using Box3D;
using UnityEngine;

public sealed class DropBox : MonoBehaviour
{
    Box3DWorld world;
    Box3DTransformSync sync;

    void OnEnable()
    {
        Box3DResult<Box3DWorld> result = Box3DWorld.Create(
            new Box3DWorldDesc { BodyCapacity = 2 });

        if (!result.TryGetValue(out world))
        {
            Debug.LogError(result.Error);
            enabled = false;
            return;
        }

        sync = new Box3DTransformSync(world);
        var floor = world.CreateBody(Box3DBodyDesc.Static(Vector3.down * 0.5f));
        var cube = world.CreateBody(Box3DBodyDesc.Dynamic(Vector3.up * 3f));

        if (!floor.TryGetValue(out var ground) || !cube.TryGetValue(out var body) ||
            world.AddBox(ground, new Vector3(5f, 0.5f, 5f)).IsError ||
            world.AddBox(body, Vector3.one * 0.5f).IsError ||
            sync.Bind(body, transform).IsError)
        {
            Debug.LogError("Box3D scene setup failed.");
            enabled = false;
        }
    }

    void FixedUpdate()
    {
        sync.Capture(world.StepAndReadStates(Time.fixedDeltaTime));
        sync.Apply();
    }

    void OnDisable()
    {
        world?.Dispose();
        world = null;
        sync = null;
    }
}
```

`AddBox` takes **half-extents**. The world and `Box3DTransformSync` allocate their buffers in `OnEnable`. After warm-up, `FixedUpdate` reuses them with **no per-tick managed allocations**. To add bodies, increase `BodyCapacity` and bind each moving transform once. The step still takes one Box3D P/Invoke.

For Inspector setup, put `Box3DWorldRunner` on a parent and `Box3DBodyAuthoring` on its children. The runner steps its own world. Use one owner per simulation.

Try **Samples → Physics Sandbox → Import** in Package Manager to open the [demo](Packages/com.kwanjoong.box3d/Samples~/PhysicsSandbox/README.md). Add all shapes before overriding mass. Pass only the returned `CollideMover` prefix to the solver. At 256 planes some contacts may be missing.

## Benchmarks

The measurements below are the historical baseline from [commit `b45377b`](https://github.com/kwan3854/Unity-Box3D/commit/b45377b6f1cc86120439b2714eeca3050d522aeb).

[The native benchmark](native/tests/bench.cpp) times one `b3u_world_step` on an Apple M4 Max. It includes contact collection and excludes the C# call, state readback and rendering. Bars show the median. Lower is faster.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/bench-step-dark.svg" />
  <source media="(prefers-color-scheme: light)" srcset="docs/images/bench-step-light.svg" />
  <img src="docs/images/bench-step-light.svg" alt="Median, p95 and p99 step times with one and four workers for 64, 160 and 512 awake boxes. A text table follows." width="100%" />
</picture>

<!-- benchmarks:start -->

One worker had the lower median at 64 and 160 bodies. At 512, four workers cut the median by **25.4%**, from **474.458 µs to 353.750 µs**.

<details>
<summary>All measurements in µs</summary>

[b45377b](https://github.com/kwan3854/Unity-Box3D/commit/b45377b6f1cc86120439b2714eeca3050d522aeb) · Apple M4 Max · AppleClang 17 Release · 60 Hz · 4 substeps · 120 warm-up steps · 600 samples

| Bodies | Workers | p50 | p95 | p99 |
| ---: | ---: | ---: | ---: | ---: |
| 64 | 1 | 47.375 | 52.833 | 58.750 |
| 64 | 4 | 69.375 | 99.292 | 117.667 |
| 160 | 1 | 128.541 | 153.709 | 163.875 |
| 160 | 4 | 162.459 | 198.750 | 233.250 |
| 512 | 1 | 474.458 | 531.750 | 554.916 |
| 512 | 4 | 353.750 | 413.000 | 435.417 |

</details>

### Determinism

The [T1 replay](native/tests/tests.cpp) uses 100 boxes, four welded planks and three explosions. The x86_64 run used Rosetta. [Desktop CI](https://github.com/kwan3854/Unity-Box3D/actions/runs/51995503421) also printed the same final digest on macOS, Linux and Windows.

| Architecture | Workers | Steps | Final FNV-1a-64 |
| --- | ---: | ---: | --- |
| arm64 | 1 | 600 | `80e4316b5470c9a6` |
| x86_64 | 1 | 600 | `80e4316b5470c9a6` |

Each run compared two worlds at every step. All **62,400 pairs** of body records matched byte for byte in pose, linear velocity and angular velocity. The final hash covers 104 records of 52 bytes each, excluding handles and awake flags.

### Memory checks

**Managed allocations over 120 warmed calls**

- Unity 6 (6000.3.30f1) · **0 B**
- Unity 7 (7000.0.0b2 CoreCLR) · **0 B**

ASan reported 0 errors and UBSan reported 0 in the native suite. macOS `leaks` reported **0 B** leaked.

<!-- benchmarks:end -->

The [allocation test](https://github.com/kwan3854/Unity-Box3D/blob/b45377b6f1cc86120439b2714eeca3050d522aeb/Packages/com.kwanjoong.box3d/Tests/EditMode/NativeTests.cs) measures managed bytes on the calling thread during combined step and read calls for one kinematic body. Box3D can still grow its native storage as the scene changes.

[Measurement data](docs/benchmarks.json) · [Reproduce the checks](CONTRIBUTING.md) · [Changelog](CHANGELOG.md) · [MIT license](LICENSE) · [Box3D notices](Packages/com.kwanjoong.box3d/Third-Party%20Notices.txt)
