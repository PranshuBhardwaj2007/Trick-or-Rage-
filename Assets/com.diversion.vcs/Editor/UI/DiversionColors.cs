#nullable enable

using UnityEngine;

namespace Diversion.Editor.UI
{
    /// <summary>
    /// Centralized color definitions for Diversion UI elements.
    /// These colors are also duplicated in DiversionStyles.uss - keep them in sync.
    /// </summary>
    public static class DiversionColors
    {
        // File status colors (used in Project window overlays and changelist badges)
        public static readonly Color Added = new Color32(27, 65, 164, 255);      // #1B41A4 - Blue
        public static readonly Color Modified = new Color32(180, 100, 30, 255);  // #B4641E - Orange
        public static readonly Color Deleted = new Color32(210, 77, 77, 255);    // #D24D4D - Red
        public static readonly Color Moved = new Color32(77, 210, 114, 255);    // #4DD272 - Green
        public static readonly Color Clash = new Color32(140, 78, 210, 255);     // #8C4ED2 - Purple

        // Status text colors
        public static readonly Color SyncedText = new Color32(46, 125, 50, 255); // #2E7D32 - Dark green
    }
}
