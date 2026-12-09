#nullable enable

using System.Reflection;
using UnityEditor;
using UnityEngine.UIElements;

namespace Diversion.Editor.UI
{
    /// <summary>
    /// Extension methods for VisualElement.
    /// </summary>
    public static class VisualElementExtensions
    {
        /// <summary>
        /// Sets the display style of a VisualElement.
        /// </summary>
        /// <param name="element">The element to modify.</param>
        /// <param name="visible">True to show (DisplayStyle.Flex), false to hide (DisplayStyle.None).</param>
        public static void SetDisplay(this VisualElement? element, bool visible)
        {
            if (element != null)
            {
                element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        // In Unity 6 'defaultCursorId' is an internal property with no public setter.
        private static readonly PropertyInfo? s_defaultCursorIdProp =
            typeof(UnityEngine.UIElements.Cursor).GetProperty(
                "defaultCursorId",
                BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>
        /// Makes the element show the editor link (pointing hand) cursor on hover.
        /// </summary>
        public static void SetLinkCursor(this VisualElement? element)
        {
            if (element == null || s_defaultCursorIdProp == null)
                return;

            object boxed = new UnityEngine.UIElements.Cursor();
            s_defaultCursorIdProp.SetValue(boxed, (int)MouseCursor.Link);
            element.style.cursor = new StyleCursor((UnityEngine.UIElements.Cursor)boxed);
        }
    }
}
