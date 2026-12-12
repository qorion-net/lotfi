using UnityEngine;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>Destroys run-time created objects correctly in Play Mode and in Edit Mode.</summary>
    internal static class UnityObjects
    {
        /// <summary>Destroys an object if it still exists.</summary>
        public static void Release(Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(target);
            }
            else
            {
                Object.DestroyImmediate(target);
            }
        }
    }
}
