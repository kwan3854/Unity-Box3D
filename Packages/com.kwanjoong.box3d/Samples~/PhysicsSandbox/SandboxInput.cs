using UnityEngine;
#if BOX3D_SAMPLE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Box3D.Samples
{
    /// <summary>Mouse presses from whichever input backend the project has enabled.</summary>
    internal static class SandboxInput
    {
        public static bool TryGetPress(out Vector2 position, out bool secondary)
        {
#if BOX3D_SAMPLE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            position = mouse != null ? mouse.position.ReadValue() : default;
            secondary = mouse != null && mouse.rightButton.wasPressedThisFrame;
            return secondary || (mouse != null && mouse.leftButton.wasPressedThisFrame);
#elif ENABLE_LEGACY_INPUT_MANAGER
            position = Input.mousePosition;
            secondary = Input.GetMouseButtonDown(1);
            return secondary || Input.GetMouseButtonDown(0);
#else
            position = default;
            secondary = false;
            return false;
#endif
        }
    }
}
