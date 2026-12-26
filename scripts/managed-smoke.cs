// Offline CoreCLR entry point for test-managed.sh. Use a fresh process per native library.
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Box3D;
using Box3D.Tests;
using Box3D.Samples;
using NUnit.Framework;

internal static class ManagedSmoke
{
    public static void Main(string[] args)
    {
        IntPtr plugin = NativeLibrary.Load(args[0]);
        NativeLibrary.SetDllImportResolver(typeof(Native).Assembly,
            (name, assembly, paths) => name == Native.Library ? plugin : IntPtr.Zero);
        if (args.Length == 2 && args[1] == "--v01")
        {
            Assert.That(Native.b3u_abi_version(), Is.EqualTo(1));
            Assert.That(Box3DWorld.Create().Error, Is.EqualTo(Box3DError.AbiVersionMismatch));
            Assert.That(Box3DWorld.SolvePlanes(default, default).Error, Is.EqualTo(Box3DError.AbiVersionMismatch));
            Assert.That(Box3DWorld.ClipVector(default, default).Error, Is.EqualTo(Box3DError.AbiVersionMismatch));
            Assert.That(Native.b3u_engine_bytes(), Is.Zero);
            Console.WriteLine("v0.1 rejected by Create, SolvePlanes and ClipVector");
            return;
        }

        int passed = 0;
        foreach (object suite in new object[] { new Box3DV02ExpansionTests(), new ResultTests(),
                                                new ContactTests(), new MotionAndQueryTests(), new JointTests() })
        {
            foreach (MethodInfo method in suite.GetType().GetMethods())
            {
                // Quaternion.Euler and LookRotation require Unity. Parameterized cases need the test runner.
                if (!method.IsDefined(typeof(TestAttribute)) || method.Name == "TwelveSidedCylinderRolls" ||
                    method.Name == "EveryShapeIsWhereItWasPut" || method.Name == "HingesTurnAboutZAndSlidersMoveAlongX" ||
                    method.Name == "SphericalTwistStopsAtItsLimit" || method.GetParameters().Length != 0)
                    continue;
                var fixture = suite as Fixture;
                fixture?.CountNativeMemory();
                method.Invoke(suite, null);
                fixture?.ExpectNoLeak();
                Console.WriteLine("PASS " + method.Name);
                passed++;
            }
        }
        SandboxTwins();
        Assert.That(Native.b3u_engine_bytes(), Is.Zero);
        Console.WriteLine($"{passed} passed, zero residual engine bytes");
    }

    private static void SandboxTwins()
    {
        using var a = new SandboxSimulation();
        using var b = new SandboxSimulation();
        int launches = 0;
        for (int tick = 0; tick < SandboxSimulation.StepsPerRun; tick++)
        {
            var left = a.Step(.02f);
            var right = b.Step(.02f);
            Assert.That(left.Length, Is.EqualTo(right.Length).And.Positive);
            if (a.Teleported.IsValid)
                launches++;
            for (int i = 0; i < left.Length; i++)
            {
                if (!MemoryMarshal.AsBytes(left.Slice(i, 1)).Slice(sizeof(ulong))
                    .SequenceEqual(MemoryMarshal.AsBytes(right.Slice(i, 1)).Slice(sizeof(ulong))))
                    throw new Exception($"Sandbox divergence at step {tick}, state {i}");
            }
        }
        Assert.That(launches, Is.EqualTo(5));
        Assert.That(a.World.GetStats().SanitizedBodies, Is.Zero);
        Assert.That(a.IsFinished && b.IsFinished, Is.True);
        a.Dispose();
        Assert.Throws<InvalidOperationException>(() => a.Step(.02f));
        Console.WriteLine("PASS Sandbox twins, 1500 steps, five launches, disposed step rejected");
    }
}
