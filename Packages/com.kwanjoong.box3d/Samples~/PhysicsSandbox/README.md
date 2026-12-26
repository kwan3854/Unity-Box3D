# Physics Sandbox

Open `PhysicsSandbox.unity` and press Play. The scene repeats every 1,500 fixed steps (30 seconds at 50 Hz).

| What you see | What it shows |
| --- | --- |
| Five barrels, each twice as heavy as the last | 12-sided cylinder hulls (`AddCylinderHull`) |
| Dark seams that glow red under load, then vanish | Weld joints with a `MaxForce`, read with `TryGetJointLoad` and `ReadBrokenJoints` |
| The black ball that rides over everything | A sphere sweep on every step (`SweepAll`) |
| Red sparks and knocks | Contact events that carry material tags and approach speed (`ReadContacts`) |
| The green lamp | A second simulation, compared byte by byte on every step. Red means they differ |

**Click** a body to kick it. **Right-click** for a blast. Both simulations get the same input, so the lamp stays green.

## Files

- `SandboxSimulation.cs`: the whole simulation in plain C#, without GameObjects. Start here.
- `Box3DSandboxDemo.cs`: draws it, plays impacts and handles clicks.
- `SandboxLook.cs`, `SandboxInput.cs`: generated meshes, colours, light levels and sounds, and mouse input. Not needed to use Box3D.

## Requirements

- The built-in render pipeline or URP.
- Enable Audio and Physics under Package Manager > Built-in. The sample uses Unity primitives for rendering. Keep the imported `link.xml` in Assets so stripped players retain the cube and sphere colliders.
- The legacy Input Manager works without installing another package. The optional `InputSystem` assembly registers mouse input when `com.unity.inputsystem` 1.0 or newer is installed and enabled. With both backends enabled, the adapter takes precedence.
