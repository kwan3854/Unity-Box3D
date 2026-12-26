using UnityEngine;

namespace Box3D.Samples
{
    public static class SandboxInput
    {
        public delegate bool ReadPress(out Vector2 position, out bool secondary);

        // Registered by the optional adapter before scene load.
        public static ReadPress InputSystem { private get; set; }

        internal static bool TryGetPress(out Vector2 position, out bool secondary)
        {
            if (InputSystem != null)
            {
                return InputSystem(out position, out secondary);
            }
#if ENABLE_LEGACY_INPUT_MANAGER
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
