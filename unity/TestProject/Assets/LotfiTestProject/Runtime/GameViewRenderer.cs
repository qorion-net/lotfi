#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Lotfi.TestProject
{
    /// <summary>
    /// Renders what the Game view shows – every camera and the IMGUI of <c>MonoBehaviour.OnGUI</c> – into a texture, in a
    /// batch-mode Editor with a graphics device. Uses internal Editor APIs through reflection (checked with Unity
    /// 6000.3); it is test tooling, not part of the package.
    /// </summary>
    /// <remarks>
    /// Play mode takes <c>Screen.width</c>/<c>height</c> from the Game view, which only a Game view window can set
    /// (<c>PlayModeView.targetSize</c> → <c>GUIView.SetMainPlayModeViewSize</c>); without one the screen is 640×480.
    /// <see cref="UseGameView"/> opens that window, so run the Editor where no one sees it (the capture commands run it
    /// on a separate Win32 desktop).
    /// </remarks>
    public static class GameViewRenderer
    {
        private static readonly Type GameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");

        private static readonly PropertyInfo TargetSize = GameViewType?.BaseType?.GetProperty("targetSize", BindingFlags.NonPublic | BindingFlags.Instance);

        // EditorGUIUtility.RenderPlayModeViewCamerasInternal(RenderTexture target, int targetDisplay, Vector2 mousePosition,
        // bool gizmos, bool renderIMGUI): what PlayModeView.RenderView calls to draw the game, including OnGUI.
        private static readonly MethodInfo RenderMethod = typeof(EditorGUIUtility).GetMethod(
            "RenderPlayModeViewCamerasInternal",
            BindingFlags.NonPublic | BindingFlags.Static,
            null,
            new[] { typeof(RenderTexture), typeof(int), typeof(Vector2), typeof(bool), typeof(bool) },
            null);

        /// <summary>
        /// Opens (or finds) the Game view window and selects its built-in fixed resolution of the given size (for example
        /// Full HD), so that the play mode screen has that size whatever the window's size. The selection is stored with
        /// the project's window layout in <c>Library</c>; the user's own Game view sizes are not touched.
        /// </summary>
        /// <param name="width">The width in pixels.</param>
        /// <param name="height">The height in pixels.</param>
        public static void UseGameView(int width, int height)
        {
            var selectedSizeIndex = GameViewType?.GetProperty("selectedSizeIndex", BindingFlags.Public | BindingFlags.Instance);
            var sizesType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameViewSizes");
            var sizes = sizesType?.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null);
            var group = sizes?.GetType().GetProperty("currentGroup", BindingFlags.Public | BindingFlags.Instance)?.GetValue(sizes);
            if (TargetSize == null || selectedSizeIndex == null || group == null)
            {
                throw new MissingMemberException("The Game view's size API was not found; this Unity version is not supported by the capture tool.");
            }

            var count = (int)group.GetType().GetMethod("GetTotalCount").Invoke(group, null);
            var index = -1;
            for (var i = 0; i < count && index < 0; i++)
            {
                var size = group.GetType().GetMethod("GetGameViewSize").Invoke(group, new object[] { i });
                var type = size.GetType();
                if (type.GetProperty("sizeType").GetValue(size).ToString() == "FixedResolution"
                    && (int)type.GetProperty("width").GetValue(size) == width
                    && (int)type.GetProperty("height").GetValue(size) == height)
                {
                    index = i;
                }
            }

            if (index < 0)
            {
                throw new ArgumentException($"The Game view has no built-in fixed resolution of {width}×{height} for this platform.");
            }

            var view = EditorWindow.GetWindow(GameViewType, false, "Game", false);
            if ((int)selectedSizeIndex.GetValue(view) != index)
            {
                selectedSizeIndex.SetValue(view, index);
            }

            TargetSize.SetValue(view, new Vector2(width, height));
        }

        /// <summary>Whether the Editor has a graphics device to draw with (not under <c>-nographics</c>).</summary>
        public static bool CanRender => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>
        /// Renders the game as the Game view would, including <c>OnGUI</c>, into the given target (of the screen's size),
        /// without reading it back.
        /// </summary>
        /// <param name="target">The render target.</param>
        public static void RenderInto(RenderTexture target)
        {
            if (RenderMethod == null || !CanRender)
            {
                throw new InvalidOperationException("The game cannot be drawn here (no graphics device, or an unsupported Unity version).");
            }

            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                GL.Clear(true, true, Color.black);
                RenderMethod.Invoke(null, new object[] { target, 0, new Vector2(-1f, -1f), false, true });
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        /// <summary>Renders the game as the Game view would, into a new texture (top row first, like the screen).</summary>
        /// <param name="width">The width in pixels; must match <c>Screen.width</c> so that the layout is the game's.</param>
        /// <param name="height">The height in pixels; must match <c>Screen.height</c>.</param>
        /// <returns>The image; destroy it after use.</returns>
        public static Texture2D Render(int width, int height)
        {
            if (RenderMethod == null)
            {
                throw new MissingMethodException("EditorGUIUtility.RenderPlayModeViewCamerasInternal not found; this Unity version is not supported by the capture tool.");
            }

            // Without a graphics device (-nographics) the Editor crashes inside this call instead of failing.
            if (!CanRender)
            {
                throw new InvalidOperationException("There is no graphics device (-nographics); the game cannot be drawn.");
            }

            if (Screen.width != width || Screen.height != height)
            {
                throw new InvalidOperationException($"The play mode screen is {Screen.width}×{Screen.height}, not {width}×{height}: the game would lay itself out for another size.");
            }

            // The same target as PlayModeView.ConfigureTargetTexture: LDR colour, default depth-stencil, one sample (the
            // pipelines apply the project's MSAA themselves).
            var target = new RenderTexture(width, height, SystemInfo.GetGraphicsFormat(DefaultFormat.LDR), SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil)) { antiAliasing = 1 };
            var previous = RenderTexture.active;
            try
            {
                target.Create();
                RenderTexture.active = target;
                GL.Clear(true, true, Color.black);
                RenderMethod.Invoke(null, new object[] { target, 0, new Vector2(-1f, -1f), false, true });

                RenderTexture.active = target;
                var image = new Texture2D(width, height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);

                // The Game view draws this texture flipped on graphics APIs whose texture origin is the top left.
                if (SystemInfo.graphicsUVStartsAtTop)
                {
                    FlipRows(image);
                }

                image.Apply();
                return image;
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private static void FlipRows(Texture2D image)
        {
            var pixels = image.GetPixels32();
            var width = image.width;
            var row = new Color32[width];
            for (int top = 0, bottom = image.height - 1; top < bottom; top++, bottom--)
            {
                Array.Copy(pixels, top * width, row, 0, width);
                Array.Copy(pixels, bottom * width, pixels, top * width, width);
                Array.Copy(row, 0, pixels, bottom * width, width);
            }

            image.SetPixels32(pixels);
        }
    }
}
#endif
