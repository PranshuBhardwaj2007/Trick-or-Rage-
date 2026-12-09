#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Diversion.Editor.Core;
using Diversion.Editor.Core.Paths;
using Diversion.Editor.Services.Logging;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Diversion.Editor.UI
{
    /// <summary>
    /// Editor for the extensions that skip the soft lock dialog.
    /// Nothing is written until the user saves, so closing the window changes nothing.
    /// </summary>
    public class MergeableExtensionsWindow : EditorWindow
    {
        private const string WindowTitle = "Mergeable File Types";
        private const string DiscardedMessage =
            "Mergeable file types were not saved, so your changes were discarded.";

        /// <summary>
        /// Held as one instance for the window's lifetime, because the list below draws it directly.
        /// Reset fills it in place rather than replacing it.
        /// </summary>
        private readonly List<string> _extensions = new();

        private List<string> _savedExtensions = new();
        private ReorderableList _list = null!;
        private Vector2 _scrollPosition;
        private bool _hasProjectOverride;

        private bool IsDirty => !_extensions.SequenceEqual(_savedExtensions, StringComparer.Ordinal);

        public static void ShowWindow()
        {
            // No reload here: GetWindow returns the window that is already open, and reloading it
            // would throw away edits the user has not saved. A new window loads in OnEnable.
            var window = GetWindow<MergeableExtensionsWindow>(utility: true, title: WindowTitle, focus: true);
            window.minSize = new Vector2(360, 320);
        }

        private void OnEnable()
        {
            Fill(MergeableFileTypes.Extensions);
            _savedExtensions = new List<string>(_extensions);
            _hasProjectOverride = MergeableFileTypes.HasProjectOverride;

            _list = new ReorderableList(_extensions, typeof(string),
                draggable: false, displayHeader: true, displayAddButton: true, displayRemoveButton: true)
            {
                drawHeaderCallback = rect => EditorGUI.LabelField(rect, "Extensions"),
                drawElementCallback = (rect, index, _, _) =>
                    _extensions[index] = EditorGUI.TextField(rect, _extensions[index]),
                onAddCallback = list =>
                {
                    _extensions.Add(string.Empty);
                    list.index = _extensions.Count - 1;
                },
            };
        }

        private void OnDestroy()
        {
            if (!IsDirty)
            {
                return;
            }

            DvLog.Warning(DiscardedMessage, showToUser: true);
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.HelpBox(
                "Files with these extensions merge cleanly, so Diversion does not interrupt you when someone "
                + "else is editing them. Every other file still shows the soft lock dialog, and the \"Soft "
                + "Locked\" markers in the Project window stay for all file types.",
                MessageType.Info);

            EditorGUILayout.Space(6);
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition, GUILayout.ExpandHeight(true));
            _list.DoLayoutList();
            EditorGUILayout.EndScrollView();

            // Saving drops what it cannot read, so say so before the user presses Save rather than
            // letting the entry disappear on close.
            var unusable = _extensions
                .Where(e => e.Trim().Length > 0 && PathNormalizer.NormalizeExtension(e).Length == 0)
                .ToList();

            if (unusable.Count > 0)
            {
                EditorGUILayout.HelpBox(
                    "These are not file extensions, so they will not be saved: "
                    + string.Join(", ", unusable) + ". Write one extension per row, for example .cs.",
                    MessageType.Warning);
            }

            EditorGUILayout.Space(10);
            DrawFooter();
        }

        private void DrawFooter()
        {
            if (_hasProjectOverride)
            {
                EditorGUILayout.LabelField(
                    "This project uses its own list. It is saved in ProjectSettings, so it is shared with your team.",
                    EditorStyles.wordWrappedMiniLabel);
            }

            var close = false;
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("Reset to Defaults"))
            {
                Fill(MergeableFileTypes.DefaultExtensions);
                GUI.FocusControl(null);
            }

            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Cancel", GUILayout.Width(80)))
            {
                close = !IsDirty || ConfirmDiscard();
            }

            if (GUILayout.Button("Save", GUILayout.Width(80)))
            {
                // Blanks and duplicates are dropped on the way in, so an empty row left behind by
                // the add button costs nothing.
                MergeableFileTypes.Save(_extensions);
                Fill(MergeableFileTypes.Extensions);
                _savedExtensions = new List<string>(_extensions);
                close = true;
            }

            EditorGUILayout.EndHorizontal();

            if (close)
            {
                Close();
            }
        }

        private void Fill(IEnumerable<string> extensions)
        {
            _extensions.Clear();
            _extensions.AddRange(extensions);
        }

        private static bool ConfirmDiscard() =>
            DiversionUI.DisplayDialog(WindowTitle, DiscardedMessage + "\n\nClose the window anyway?",
                "Discard", "Keep Editing", batchModeResult: true);
    }
}
