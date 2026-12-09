using Diversion.Editor.Services.Logging;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Diversion.Editor.Core
{
    /// <summary>
    /// The single entry point for UI that needs a user: dialogs and opening URLs.
    /// In batch mode (CI builds) there is no user, so every call here skips the UI.
    /// Dialogs then return the caller-provided batch mode answer.
    /// A unit test bans direct EditorUtility.DisplayDialog / Application.OpenURL
    /// calls outside this class.
    /// </summary>
    internal static class DiversionUI
    {
        /// <summary>
        /// Shows a two-button dialog. In batch mode, skips the dialog and returns
        /// <paramref name="batchModeResult"/> (the value the "user" answers when there is no user).
        /// </summary>
        public static bool DisplayDialog(string title, string message, string ok, string cancel,
            bool batchModeResult)
        {
            if (Application.isBatchMode)
            {
                DvLog.Info($"Batch mode: skipping dialog '{title}'");
                return batchModeResult;
            }
            return EditorUtility.DisplayDialog(title, message, ok, cancel);
        }

        /// <summary>
        /// Shows a single-button popup that reports an error. In batch mode, skips it and
        /// logs the full message to the Unity console (CI output) and the plugin log file.
        /// </summary>
        public static void DisplayErrorDialog(string title, string message, string ok)
        {
            if (Application.isBatchMode)
            {
                // The Unity console is what CI captures - the plugin log file is not enough.
                Debug.Log($"[Diversion] Skipping dialog in batch mode. {title}: {message}");
                DvLog.Warning($"Batch mode: skipping dialog '{title}': {message}");
                return;
            }
            EditorUtility.DisplayDialog(title, message, ok);
        }

        /// <summary>
        /// Shows a three-button dialog. In batch mode, skips the dialog and returns
        /// <paramref name="batchModeResult"/> (0 = ok, 1 = cancel, 2 = alt).
        /// </summary>
        public static int DisplayDialogComplex(string title, string message, string ok,
            string cancel, string alt, int batchModeResult)
        {
            if (Application.isBatchMode)
            {
                DvLog.Info($"Batch mode: skipping dialog '{title}'");
                return batchModeResult;
            }
            return EditorUtility.DisplayDialogComplex(title, message, ok, cancel, alt);
        }

        /// <summary>
        /// Prompts the user to save modified scenes, like
        /// EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo. In batch mode, skips
        /// the prompt and returns <paramref name="batchModeResult"/>
        /// (true = continue as if scenes were saved, false = treat as cancelled).
        /// </summary>
        public static bool SaveCurrentModifiedScenesIfUserWantsTo(bool batchModeResult)
        {
            if (Application.isBatchMode)
            {
                DvLog.Info("Batch mode: skipping the scene save prompt");
                return batchModeResult;
            }
            return EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
        }

        /// <summary>
        /// Shows or updates the editor progress bar. In batch mode, does nothing.
        /// </summary>
        public static void DisplayProgressBar(string title, string info, float progress)
        {
            if (!Application.isBatchMode)
                EditorUtility.DisplayProgressBar(title, info, progress);
        }

        /// <summary>
        /// Hides the editor progress bar. In batch mode, does nothing.
        /// </summary>
        public static void ClearProgressBar()
        {
            if (!Application.isBatchMode)
                EditorUtility.ClearProgressBar();
        }

        /// <summary>
        /// Opens a URL or deep link in the default handler. In batch mode, does nothing.
        /// </summary>
        public static void OpenURL(string url)
        {
            if (Application.isBatchMode)
            {
                DvLog.Info($"Batch mode: skipping OpenURL '{url}'");
                return;
            }
            Application.OpenURL(url);
        }
    }
}
