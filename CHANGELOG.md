# Changelog

## 0.2.0

### Added

- 18 new ABI v1 exports with matching C# bindings. Existing entry points and record layouts are unchanged. Rebuild the native plug-in before using the new calls.
- World-point forces and impulses, dynamic mass and local inertia overrides, and per-shape surface and filter changes.
- Live hinge limits, motors and springs, distance ranges for ropes, and reversible body-pair exclusions.
- Buffered AABB, sphere, capsule and oriented box overlaps, capsule mover casts, collision planes, displacement solving and velocity clipping.
- Sensor-only contact reads with independent cursors. See the [usage notes](docs/ARCHITECTURE.md#runtime-controls-and-queries-in-020) and [C17 regression suite](native/tests/expansion.c).

## [0.1.0]

### Added

- An independent Unity 6+ bridge to the pinned [Box3D C17 solver](https://github.com/erincatto/box3d/tree/804557eb957ae77454c33f09b34a23bd4ffb0708). ABI v1 uses generational handles, Unity coordinates and explicit world lifetimes.
- A C# API with `Box3DWorld`, `Box3DResult<T>` and reusable state buffers. `Box3DTransformSync` can interpolate between steps. Scene authoring components cover worlds, bodies, shapes and joints.
- Combined stepping and state readback in one P/Invoke. Contact events carry material tags, impulse, approach speed and slip speed. Independent readers track their own cursors.
- Box, sphere, capsule, convex hull, 12-sided cylinder and static triangle mesh shapes. Queries include nearest and multi-hit rays, sphere sweeps and capsule sweeps.
- Weld, distance, revolute, prismatic, spherical and wheel joints, with force and torque thresholds and a queue of broken handles.
- Guards for spherical twist near a 180° swing, sleeping-body type changes and invalid post-step poses.
- Native regression and timing suites on macOS, Linux and Windows. The desktop release workflow assembles the three plug-ins and Unity importers into one UPM archive.
- [English](README.md) and [Korean](README-KR.md) quickstarts, [replay and allocation measurements](docs/benchmarks.json) and an [OpenUPM release guide](docs/OPENUPM_RELEASE.md).

[0.1.0]: https://github.com/kwan3854/Unity-Box3D/releases/tag/v0.1.0
