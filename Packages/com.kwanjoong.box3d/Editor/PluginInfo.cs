using UnityEditor;

namespace Box3D.Editor
{
    /// <summary>Resolve the packaged native plug-in for this Editor host.</summary>
    public static class PluginInfo
    {
#if UNITY_EDITOR_OSX
        public const string File = "macOS/libbox3d_unity.dylib";
        public const BuildTarget Target = BuildTarget.StandaloneOSX;
#elif UNITY_EDITOR_WIN
        public const string File = "Windows/box3d_unity.dll";
        public const BuildTarget Target = BuildTarget.StandaloneWindows64;
#else
        public const string File = "Linux/libbox3d_unity.so";
        public const BuildTarget Target = BuildTarget.StandaloneLinux64;
#endif

        public static PluginImporter Importer => AssetImporter.GetAtPath(
            "Packages/com.kwanjoong.box3d/Runtime/Plugins/" + File) as PluginImporter;
    }
}
