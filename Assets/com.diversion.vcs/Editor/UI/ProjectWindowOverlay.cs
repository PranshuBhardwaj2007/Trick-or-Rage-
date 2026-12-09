#nullable enable

using System.Collections.Generic;
using Diversion.Editor.Core;
using Diversion.Editor.Core.Paths;
using UnityEditor;
using UnityEngine;

namespace Diversion.Editor.UI
{
    /// <summary>
    /// Draws status icons on assets in the Project window.
    /// Shows added, modified, and deleted indicators.
    /// </summary>
    /// <remarks>
    /// This class does NOT use [InitializeOnLoad]. It is explicitly enabled/disabled
    /// by DiversionVersionControlProvider during its lifecycle to ensure the overlay
    /// only works when Diversion is the active VCS provider.
    /// </remarks>
    public static class ProjectWindowOverlay
    {
        // Icon sizing constants
        private const float IconSizeListView = 14f;
        private const float IconSizeScaleFactor = 0.22f;
        private const float IconSizeMin = 12f;
        private const float IconSizeMax = 32f;
        private const float IconMargin = 4f;

        // Icon textures - created lazily on first enable
        private static Texture2D? s_AddedIcon;
        private static Texture2D? s_ModifiedIcon;
        private static Texture2D? s_DeletedIcon;
        private static Texture2D? s_MovedIcon;
        private static Texture2D? s_ClashIcon;

        // Track theme for icon regeneration
        private static bool s_LastProSkinState;

        // Symbol color: black for dark theme (Pro skin), white for light theme
        private static Color SymbolColor => EditorGUIUtility.isProSkin ? Color.black : Color.white;

        private static bool s_IsEnabled;

        /// <summary>
        /// Gets whether the overlay is currently enabled.
        /// </summary>
        public static bool IsEnabled => s_IsEnabled;

        /// <summary>
        /// Enables the overlay. Called by DiversionVersionControlProvider.OnActivate().
        /// </summary>
        public static void Enable()
        {
            if (s_IsEnabled)
                return;

            s_IsEnabled = true;
            s_LastProSkinState = EditorGUIUtility.isProSkin;

            // Create icon textures if not already created
            EnsureIconTextures();

            // Subscribe to events
            EditorApplication.projectWindowItemOnGUI += OnProjectWindowItemGUI;
            EditorApplication.update += OnEditorUpdate;
            DiversionVersionControlProvider.OnFileStatusChanged += OnFileStatusChanged;
            DiversionVersionControlProvider.OnPotentialClashesChanged += OnPotentialClashesChanged;

            // Initial repaint
            EditorApplication.RepaintProjectWindow();
        }

        /// <summary>
        /// Disables the overlay. Called by DiversionVersionControlProvider.Cleanup().
        /// </summary>
        public static void Disable()
        {
            if (!s_IsEnabled)
                return;

            s_IsEnabled = false;

            // Unsubscribe from events
            EditorApplication.projectWindowItemOnGUI -= OnProjectWindowItemGUI;
            EditorApplication.update -= OnEditorUpdate;
            DiversionVersionControlProvider.OnFileStatusChanged -= OnFileStatusChanged;
            DiversionVersionControlProvider.OnPotentialClashesChanged -= OnPotentialClashesChanged;

            // Destroy icon textures to avoid leaking editor resources
            if (s_AddedIcon != null)
            {
                Object.DestroyImmediate(s_AddedIcon);
                s_AddedIcon = null;
            }
            if (s_ModifiedIcon != null)
            {
                Object.DestroyImmediate(s_ModifiedIcon);
                s_ModifiedIcon = null;
            }
            if (s_DeletedIcon != null)
            {
                Object.DestroyImmediate(s_DeletedIcon);
                s_DeletedIcon = null;
            }
            if (s_MovedIcon != null)
            {
                Object.DestroyImmediate(s_MovedIcon);
                s_MovedIcon = null;
            }
            if (s_ClashIcon != null)
            {
                Object.DestroyImmediate(s_ClashIcon);
                s_ClashIcon = null;
            }

            // Repaint to remove icons
            EditorApplication.RepaintProjectWindow();
        }

        private static void OnEditorUpdate()
        {
            // Detect theme changes and regenerate icons with correct symbol colors
            if (EditorGUIUtility.isProSkin != s_LastProSkinState)
            {
                s_LastProSkinState = EditorGUIUtility.isProSkin;
                RegenerateIconTextures();
                EditorApplication.RepaintProjectWindow();
            }
        }

        private static void RegenerateIconTextures()
        {
            if (s_AddedIcon != null) { Object.DestroyImmediate(s_AddedIcon); s_AddedIcon = null; }
            if (s_ModifiedIcon != null) { Object.DestroyImmediate(s_ModifiedIcon); s_ModifiedIcon = null; }
            if (s_DeletedIcon != null) { Object.DestroyImmediate(s_DeletedIcon); s_DeletedIcon = null; }
            if (s_MovedIcon != null) { Object.DestroyImmediate(s_MovedIcon); s_MovedIcon = null; }
            if (s_ClashIcon != null) { Object.DestroyImmediate(s_ClashIcon); s_ClashIcon = null; }
            EnsureIconTextures();
        }

        private static void EnsureIconTextures()
        {
            if (s_AddedIcon == null)
                s_AddedIcon = CreateIconTexture(DiversionColors.Added, "+");
            if (s_ModifiedIcon == null)
                s_ModifiedIcon = CreateIconTexture(DiversionColors.Modified, "o");
            if (s_DeletedIcon == null)
                s_DeletedIcon = CreateIconTexture(DiversionColors.Deleted, "-");
            if (s_MovedIcon == null)
                s_MovedIcon = CreateIconTexture(DiversionColors.Moved, ">>");
            if (s_ClashIcon == null)
                s_ClashIcon = CreateCircleClashTexture(DiversionColors.Clash);
        }

        private static Texture2D CreateIconTexture(Color color, string symbol)
        {
            const int size = 16;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.hideFlags = HideFlags.HideAndDontSave;

            var pixels = new Color[size * size];
            const int padding = 1;
            const float cornerRadius = 3f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float alpha = GetRoundedRectAlpha(x, y, padding, padding, size - padding * 2, size - padding * 2, cornerRadius);
                    if (alpha > 0)
                    {
                        pixels[y * size + x] = new Color(color.r, color.g, color.b, alpha);
                    }
                    else
                    {
                        pixels[y * size + x] = Color.clear;
                    }
                }
            }

            // Draw symbol in center
            if (!string.IsNullOrEmpty(symbol))
            {
                DrawSymbol(pixels, size, symbol, SymbolColor);
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static Texture2D CreateCircleClashTexture(Color color)
        {
            const int size = 16;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.hideFlags = HideFlags.HideAndDontSave;

            var pixels = new Color[size * size];
            float center = size / 2f;
            float radius = (size - 2) / 2f;

            // Draw circle
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - center;
                    float dy = y + 0.5f - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(radius - dist + 0.5f);
                    pixels[y * size + x] = alpha > 0 ? new Color(color.r, color.g, color.b, alpha) : Color.clear;
                }
            }

            // Draw "!" (y=0 is bottom of texture, so bar at high y, dot at low y)
            var sc = SymbolColor;
            int cx = size / 2;
            int thick = 2;
            // Dot: y=3-4
            for (int y = 3; y <= 4; y++)
                for (int t = 0; t < thick; t++)
                {
                    int x = cx - 1 + t;
                    if (x >= 0 && x < size)
                        pixels[y * size + x] = sc;
                }
            // Bar: y=6 to y=11 (1px gap from dot)
            for (int y = 6; y <= 11; y++)
                for (int t = 0; t < thick; t++)
                {
                    int x = cx - 1 + t;
                    if (x >= 0 && x < size)
                        pixels[y * size + x] = sc;
                }

            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static float GetRoundedRectAlpha(int px, int py, int rectX, int rectY, int rectW, int rectH, float radius)
        {
            float x = px + 0.5f;
            float y = py + 0.5f;

            // Inside main rectangle (excluding corners)
            if (x >= rectX + radius && x <= rectX + rectW - radius && y >= rectY && y <= rectY + rectH)
                return 1f;
            if (x >= rectX && x <= rectX + rectW && y >= rectY + radius && y <= rectY + rectH - radius)
                return 1f;

            // Check each corner for rounded edge with anti-aliasing
            float dist = CheckCornerDistance(x, y, rectX + radius, rectY + radius);
            if (dist <= radius) return Mathf.Clamp01(radius - dist + 0.5f);

            dist = CheckCornerDistance(x, y, rectX + rectW - radius, rectY + radius);
            if (dist <= radius) return Mathf.Clamp01(radius - dist + 0.5f);

            dist = CheckCornerDistance(x, y, rectX + radius, rectY + rectH - radius);
            if (dist <= radius) return Mathf.Clamp01(radius - dist + 0.5f);

            dist = CheckCornerDistance(x, y, rectX + rectW - radius, rectY + rectH - radius);
            if (dist <= radius) return Mathf.Clamp01(radius - dist + 0.5f);

            return 0f;
        }

        private static float CheckCornerDistance(float x, float y, float cornerX, float cornerY)
        {
            float dx = x - cornerX;
            float dy = y - cornerY;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static void DrawSymbol(Color[] pixels, int size, string symbol, Color symbolColor)
        {
            int center = size / 2;
            int thickness = 2;
            int length = 6;

            if (symbol == "+")
            {
                // Horizontal bar
                for (int x = center - length / 2; x < center + length / 2; x++)
                {
                    for (int t = -thickness / 2; t < thickness / 2; t++)
                    {
                        int y = center + t;
                        if (x >= 0 && x < size && y >= 0 && y < size)
                            pixels[y * size + x] = symbolColor;
                    }
                }
                // Vertical bar
                for (int y = center - length / 2; y < center + length / 2; y++)
                {
                    for (int t = -thickness / 2; t < thickness / 2; t++)
                    {
                        int x = center + t;
                        if (x >= 0 && x < size && y >= 0 && y < size)
                            pixels[y * size + x] = symbolColor;
                    }
                }
            }
            else if (symbol == "-")
            {
                // Horizontal bar only
                for (int x = center - length / 2; x < center + length / 2; x++)
                {
                    for (int t = -thickness / 2; t < thickness / 2; t++)
                    {
                        int y = center + t;
                        if (x >= 0 && x < size && y >= 0 && y < size)
                            pixels[y * size + x] = symbolColor;
                    }
                }
            }
            else if (symbol == "!")
            {
                // Vertical bar (top part of !)
                int barTop = center - length / 2;
                int barBottom = center + 1;
                for (int y = barTop; y < barBottom; y++)
                {
                    for (int t = -thickness / 2; t < thickness / 2; t++)
                    {
                        int x = center + t;
                        if (x >= 0 && x < size && y >= 0 && y < size)
                            pixels[y * size + x] = symbolColor;
                    }
                }
                // Dot at bottom
                int dotY = center + length / 2 - 1;
                for (int t = -thickness / 2; t < thickness / 2; t++)
                {
                    for (int t2 = -thickness / 2; t2 < thickness / 2; t2++)
                    {
                        int x = center + t;
                        int y = dotY + t2;
                        if (x >= 0 && x < size && y >= 0 && y < size)
                            pixels[y * size + x] = symbolColor;
                    }
                }
            }
            else if (symbol == ">>")
            {
                // Double chevron ">>" with sharp 90-degree angles
                // Each chevron: 3px wide, 6px tall (3 up + 3 down)
                int chevHeight = 3;
                // First chevron, tip at x=center-1
                int tip1 = center - 1;
                for (int i = 0; i < chevHeight; i++)
                {
                    int x = tip1 - i;
                    if (x >= 0 && x < size)
                    {
                        int y1 = center - i;
                        int y2 = center + i;
                        if (y1 >= 0 && y1 < size) pixels[y1 * size + x] = symbolColor;
                        if (y2 >= 0 && y2 < size) pixels[y2 * size + x] = symbolColor;
                    }
                }
                // Second chevron, tip at x=center+2
                int tip2 = center + 2;
                for (int i = 0; i < chevHeight; i++)
                {
                    int x = tip2 - i;
                    if (x >= 0 && x < size)
                    {
                        int y1 = center - i;
                        int y2 = center + i;
                        if (y1 >= 0 && y1 < size) pixels[y1 * size + x] = symbolColor;
                        if (y2 >= 0 && y2 < size) pixels[y2 * size + x] = symbolColor;
                    }
                }
            }
            else if (symbol == "o")
            {
                // Draw inner circle
                float innerRadius = length / 2f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x - center + 0.5f;
                        float dy = y - center + 0.5f;
                        float distance = Mathf.Sqrt(dx * dx + dy * dy);
                        if (distance <= innerRadius)
                            pixels[y * size + x] = symbolColor;
                    }
                }
            }
        }

        private static void OnFileStatusChanged(IReadOnlyDictionary<WorkspaceRelativePath, FileState>? statuses)
        {
            // Force Project window repaint when file statuses change
            EditorApplication.RepaintProjectWindow();
        }

        private static void OnPotentialClashesChanged(IReadOnlyDictionary<WorkspaceRelativePath, List<PotentialClashInfo>>? clashes)
        {
            // Force Project window repaint when potential clashes change
            EditorApplication.RepaintProjectWindow();
        }

        private static void OnProjectWindowItemGUI(string guid, Rect selectionRect)
        {
            if (!s_IsEnabled)
                return;

            // Check connection state
            if (DiversionVersionControlProvider.ConnectionState != ConnectionState.Connected)
                return;

            // Get the asset path from GUID
            var assetPath = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(assetPath))
                return;

            // Convert to workspace-relative path
            var ctx = DiversionVersionControlProvider.PathContext;
            if (ctx == null)
                return;

            if (!UnityAssetPath.TryCreate(assetPath, out var unityPath))
                return;

            var wsPath = ctx.ToWorkspaceRelative(unityPath);

            // Get merged file state (includes both change type and potential clashes)
            var fileState = DiversionVersionControlProvider.GetFileState(wsPath);

            // Skip if no status and no clashes
            if (fileState == null)
                return;

            bool isListView = selectionRect.height < 20;
            float iconSize = isListView
                ? IconSizeListView
                : Mathf.Clamp(selectionRect.width * IconSizeScaleFactor, IconSizeMin, IconSizeMax);

            // Get the appropriate icon for change type
            Texture2D? changeIcon = fileState.ChangeType switch
            {
                FileChangeType.Added => s_AddedIcon,
                FileChangeType.Modified => s_ModifiedIcon,
                FileChangeType.Deleted => s_DeletedIcon,
                FileChangeType.Moved => s_MovedIcon,
                _ => null
            };

            // Calculate icon positions
            // Change icon on left, clash icon on right (can show both)
            if (changeIcon != null)
            {
                var leftIconRect = isListView
                    // List view - place icon on the left
                    ? new Rect(
                        selectionRect.x,
                        selectionRect.y + (selectionRect.height - iconSize) / 2,
                        iconSize,
                        iconSize
                    )
                    // Icon view - place icon at bottom-left of thumbnail, above the text label
                    : new Rect(
                        selectionRect.x + IconMargin,
                        selectionRect.y + selectionRect.width - iconSize - IconMargin,
                        iconSize,
                        iconSize
                    );

                GUI.DrawTexture(leftIconRect, changeIcon, ScaleMode.ScaleToFit);
            }

            // Draw clash icon if there are potential clashes
            if (fileState.HasPotentialClashes && s_ClashIcon != null)
            {
                var rightIconRect = isListView
                    // List view - place clash icon to the right of change icon or at left if no change
                    ? new Rect(
                        changeIcon != null ? selectionRect.x + iconSize + 2 : selectionRect.x,
                        selectionRect.y + (selectionRect.height - iconSize) / 2,
                        iconSize,
                        iconSize
                    )
                    // Icon view - place clash icon at bottom-right of thumbnail, above the text label
                    : new Rect(
                        selectionRect.xMax - iconSize - IconMargin,
                        selectionRect.y + selectionRect.width - iconSize - IconMargin,
                        iconSize,
                        iconSize
                    );

                GUI.DrawTexture(rightIconRect, s_ClashIcon, ScaleMode.ScaleToFit);
            }
        }
    }
}
