using System.Runtime.CompilerServices;

// The document layer and the view are internal: their tests need them, and so do the round-trip tests of the
// repository's test project (unity/TestProject).
[assembly: InternalsVisibleTo("Lotfi.Unity.ModelEditor.Tests")]
[assembly: InternalsVisibleTo("Lotfi.Unity.ModelEditor.Tests.UI")]
[assembly: InternalsVisibleTo("Lotfi.TestProject.Editor")]
