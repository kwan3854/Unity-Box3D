using UnityEngine;
using UnityEngine.InputSystem;

namespace Box3D.Samples
{
    internal static class SandboxMouse
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => SandboxInput.InputSystem = TryGetPress;

        private static bool TryGetPress(out Vector2 position, out bool secondary)
        {
            Mouse mouse = Mouse.current;
            position = mouse != null ? mouse.position.ReadValue() : default;
            secondary = mouse != null && mouse.rightButton.wasPressedThisFrame;
            return secondary || (mouse != null && mouse.leftButton.wasPressedThisFrame);
        }
    }
}
