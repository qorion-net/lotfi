namespace Lotfi.Unity.Editor.Tests.ModelEditor
{
    /// <summary>Where the package is on disk, for tests that read its sample files.</summary>
    internal static class TestPaths
    {
        /// <summary>The package folder, or <c>null</c> when it cannot be found.</summary>
        public static string PackageRoot
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TestPaths).Assembly)?.resolvedPath;
#else
                return System.Environment.GetEnvironmentVariable("LOTFI_PACKAGE_ROOT");
#endif
            }
        }
    }
}
