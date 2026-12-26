# How a Box3D step reaches Unity

Unity owns the clock and the destination buffer. A C17 shared library owns the native worlds and links [Box3D at `804557eb95`](https://github.com/erincatto/box3d/tree/804557eb957ae77454c33f09b34a23bd4ffb0708) statically. Changing that Git submodule is an explicit engine upgrade. Neither Unity's `Rigidbody` nor its collision callbacks participate in this simulation.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/arch-dark.svg" />
  <img src="images/arch-light.svg" width="100%" alt="Unity passes a buffer to libbox3d_unity. Box3D steps, then the C17 shim writes states back to that buffer." />
</picture>

## One step, one state buffer

Choose one owner for the fixed tick. A script can create a `Box3DWorld`, check the `Box3DResult<T>` and call `StepAndReadStates` itself, as in the [quickstart](../README.md#quickstart). In a scene built with components, `Box3DWorldRunner` already does that work in `FixedUpdate`. Read contacts in its `Stepped` event. A second step there would advance time twice.

`Box3DWorld` allocates a state array at world creation. Consume the returned `ReadOnlySpan<B3uBodyState>` before the next state read overwrites that array. `Box3DTransformSync.Capture` saves poses for bound transforms. `Apply()` writes the latest poses on the main thread, and `Apply(alpha)` interpolates between the previous and current captures.

1. **Before stepping**, send input on the owning thread. Set kinematic targets for the same `dt` as the upcoming step. Reserve instant placement for teleports. Box3D uses metres, seconds and radians at the bridge.
2. **Step and read** with `b3u_world_step_and_read_states`. The shim snapshots velocities and poses, guards twist limits, calls the solver, checks the result, records contacts and evaluates joint loads. It then writes states into the supplied buffer. All of this fits in one P/Invoke.
3. **Apply the returned prefix** to Unity transforms. A state carries a handle, pose, linear and angular velocities and an awake flag. Sleeping bodies are included. Static bodies are omitted. Match by handle because a free slot can be reused.
4. **Consume events** only where needed. Contact reads and joint-break reads are separate batched calls. Two independent contact readers can follow the same impact, for example to drive damage and sound.

The native call accepts `1e-6 ≤ dt ≤ 1` second and 1–128 substeps. Pass a non-null buffer with positive capacity or the combined call will skip the step. An undersized buffer truncates the output **after** advancing time. Recover a larger snapshot with `b3u_world_read_states`. Repeating the combined call would simulate a second tick.

### Ownership and capacity

Serialize API calls on one owning thread. `Box3DWorldDesc` defaults to one worker and gravity `(0, −9.81, 0)`. Counts from 2 to 32 use Box3D's own scheduler. Keep the inputs, creation order, worker count and fixed step stable for replay.

| ABI v1 resource | Default capacity | What happens at the limit |
| --- | ---: | --- |
| Body slots | 1,024 | Creation returns handle zero |
| Joint slots | 256 | Creation returns handle zero |
| Concurrent shape pairs | 4,096 | Excess pairs are lost and `dropped_pairs` increases |
| Contact event ring | 8,192 | Readers behind the oldest retained event skip ahead |
| Broken joint FIFO | Joint capacity | The oldest unread break is discarded and `dropped_breaks` increases |

The raw `B3uWorldDesc` interprets zero capacity as the default and zero workers as serial. Set gravity explicitly there. The C# wrapper accepts positive capacities and worker counts only. The shim preallocates its step and query scratch space at creation. The upstream solver can grow its own storage as contact and island counts change. A managed allocation measurement says nothing about that growth.

[Native.cs](../Packages/com.kwanjoong.box3d/Runtime/Native.cs) mirrors [box3d_unity.h](../native/bridge/include/box3d_unity.h) with sequential value types and `cdecl` calls. Desktop states occupy 64 bytes, contact events 72 and hits 40. Pin managed buffers only for the duration of a call. No caller pointer survives it. Raw mutations return 1 on success. A read returning zero can mean an empty result or invalid arguments.

World IDs are 32 bits. Bodies and joints use 64-bit handles with a generation checked on access. Destroying a body invalidates attached joints without producing a break event. Destroying a world releases its remaining shapes, meshes, bodies, joints and workers. Dispose it even on an early return.

## Coordinates and shapes

Pass Unity coordinates directly, with +X right, +Y up and +Z forward. The bridge reflects Z once. Applying another conversion in gameplay code reverses the result.

| Value | Mapping at the native boundary |
| --- | --- |
| Position, linear velocity, force, impulse, normal | `(x, y, −z)` |
| Angular velocity, torque | `(−x, −y, z)` |
| Rotation, in XYZW order | `(−x, −y, z, w)` |
| Mesh triangles | Reverse winding once during construction |

Attach multiple shapes to build a compound body. At the raw ABI, set layer and mask bits explicitly. Zero matches nothing. Give mass-bearing shapes positive density. `AddBox` takes half-extents. `AddCapsule` uses the distance from the centre to each cap centre. `AddCylinderHull` uses half the full height. Both extend along local Y. The Inspector uses full dimensions and includes the capsule caps in the height.

The [shape builder](../native/bridge/src/shapes.c) makes a **12-sided cylinder** at unit scale and scales its hull by `(radius, halfHeight, radius)`. This keeps thin faces from disappearing during hull construction. A rolling cylinder can still feel the facets. Hull and static triangle mesh inputs are copied during construction, so the caller can release the arrays immediately.

For rays and sweeps `Box3DWorld` accepts a direction and maximum distance. The C ABI takes their product as the segment translation. Results are nearest first, capped at the supplied buffer length. A capsule sweep takes two world-space cap centres. Equal centres sweep a sphere.

## Contacts and breakage

Each [contact reader](../native/bridge/src/contacts.c) starts with its own unsigned 64-bit cursor set to zero. Retain that cursor between ticks and continue reading while a batch fills the buffer. If the new cursor minus the old cursor exceeds the number of records read, the ring overwrote unread events. Increase event capacity or drain more frequently. Pair-table saturation is a separate loss mechanism.

- **Began / Stays** summarize one shape pair. The strongest point supplies the position and A-to-B normal. Approach speed and tangential slip use pre-step velocities at that point. Impulse sums normal impulses across the pair. Resting contacts asleep through the step report zero impulse.
- **Ended** retains the last position, normal, handles and material tags. Speeds and impulse reset to zero. A handle can already be stale.
- **Sensors** report overlap phases without a manifold. Use the handles and 16-bit material tags for identification.

[Joint frames](../native/bridge/src/joints.c) are body-local. Prismatic and wheel travel follow frame X. Revolute rotation, wheel spin and spherical twist use frame Z. Positive force and torque limits are independent. Exceeding either magnitude destroys the joint and queues its old handle. Drain the destructive break FIFO once and distribute the results to interested systems.

## Guards for the pinned alpha

| Case | Bridge response | What to monitor |
| --- | --- | --- |
| Spherical swing near 180° | When the relative joint quaternion has `z² + w² ≤ 1e−6`, twist is undefined. Suspend the twist limit until the denominator recovers. | `guarded_twists` |
| Sleeping body changes type | Wake, disable, call `SetType`, enable, wake. Only dynamic ↔ kinematic switches are supported. | Reapply the velocity or target after a switch |
| Non-finite velocity or invalid pose after a step | Restore the last pose and zero both velocities. | Investigate any increase in `sanitized_bodies` |

## What the measurements cover

[The timing harness](../native/tests/bench.cpp) measures only `b3u_world_step` with a monotonic clock. It stacks unit boxes over a static floor with sleep disabled, warms up, sorts the timed samples and takes nearest-rank percentiles. It checks that every box stayed awake and that no pairs were dropped or bodies sanitized. The chart excludes state copying, managed transitions and Unity rendering.

[The T1 replay](../native/tests/tests.cpp) runs a stack of 100 boxes, four welded planks and three explosions in two independent single-worker worlds. One takes the combined call. The other steps and reads separately. The test compares the raw pose and velocity bytes **at every step within a run**. To compare builds, read the **final** FNV-1a-64 digest printed by each executable. The hash covers bytes 8–59 of each state in slot order.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/arch-batch-dark.svg" />
  <img src="images/arch-batch-light.svg" width="100%" alt="Each 64-byte state contains an eight-byte handle, 52 bytes of pose and velocity data used for T1, then a four-byte awake flag." />
</picture>

The x86_64 run on Apple silicon used Rosetta. Matching digests describe this fixture and build, with no claim about arbitrary scenes or worker counts.

[The EditMode test](https://github.com/kwan3854/Unity-Box3D/blob/b45377b6f1cc86120439b2714eeca3050d522aeb/Packages/com.kwanjoong.box3d/Tests/EditMode/NativeTests.cs) uses `GC.GetAllocatedBytesForCurrentThread()` around warmed combined calls for one kinematic body. The recorded hosts ran Unity 6 and Unity 7 CoreCLR. IL2CPP is an ABI target and was outside that Editor test. The native memory checks used LLVM 22 Debug with ASan and UBSan, plus macOS `leaks`.

[Recorded measurements](benchmarks.json) · [Reproduce the tests](../CONTRIBUTING.md) · [Release packaging](OPENUPM_RELEASE.md)
