using System;

namespace Lotfi.Unity.Editor
{
    /// <summary>
    /// Lets the Lotfi Model Editor, an assembly of its own that depends on this one, put its "Open in Lotfi Editor"
    /// button into the inspector of an imported model without this assembly depending on it.
    /// </summary>
    internal static class ModelEditorLink
    {
        /// <summary>Opens a model file (an asset path) in the Lotfi Model Editor; <c>null</c> when the editor is not present.</summary>
        public static Action<string> Open { get; set; }
    }
}
