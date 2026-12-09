#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Diversion.Editor.Core;
using Diversion.Editor.Core.Paths;
using Diversion.Editor.Services.Logging;
using UnityEditor;
using UnityEngine;

// Unity 6000.3 replaced int instance IDs with EntityId. Older versions only dispatch
// OnOpenAsset(int, int) and have no EntityId type, so the id type must follow the version.
#if UNITY_6000_3_OR_NEWER
using AssetId = UnityEngine.EntityId;
#else
using AssetId = System.Int32;
#endif

namespace Diversion.Editor.Services
{
    /// <summary>
    /// Intercepts asset open and save events to show soft lock warnings.
    /// Unity automatically calls these static methods when assets are opened or saved.
    /// </summary>
    public class DiversionAssetModificationProcessor : AssetModificationProcessor
    {
        // Track assets being opened to prevent re-entry when we call AssetDatabase.OpenAsset.
        // Thread safety: Unity Editor callbacks run on main thread only.
        // Exception safety: Add() is immediately followed by try/finally with Remove(),
        // ensuring cleanup even if OpenAsset throws. The set is bounded by open asset count.
        private static readonly HashSet<AssetId> s_OpeningAssets = new();

        /// <summary>
        /// Called when an asset is about to be opened (e.g., double-clicked in Project window).
        /// Force-checks for potential clashes and shows a confirmation dialog, allowing user to cancel.
        /// </summary>
        /// <param name="assetId">Id of the asset being opened.</param>
        /// <param name="line">Line number (for scripts, -1 otherwise).</param>
        /// <returns>True if we're handling the open (blocks Unity's default), false otherwise.</returns>
        [UnityEditor.Callbacks.OnOpenAsset(0)]
        public static bool OnOpenAsset(AssetId assetId, int line)
        {
            // Prevent re-entry when we programmatically open the asset
            if (s_OpeningAssets.Contains(assetId))
                return false;

            // Batch mode (CI builds): no user to answer the warning dialog
            if (Application.isBatchMode)
                return false;

            // Check if conflict warnings are enabled
            if (!DiversionSettings.instance.ShowPotentialConflictWarnings)
                return false;

            // Only handle when connected to Diversion
            if (DiversionVersionControlProvider.ConnectionState != ConnectionState.Connected)
                return false;

            var asset = IdToObject(assetId);
            var assetPath = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(assetPath))
                return false;

            // Convert to workspace-relative path
            var wsPath = ConvertToWorkspacePath(assetPath);
            if (wsPath == null)
                return false;

            // A file that merges on its own raises no dialog, so let Unity open it directly rather
            // than block the open, wait on a clash check, and reopen it here. The check still runs
            // in the background: opening a file is a good moment to refresh what its markers show.
            if (MergeableFileTypes.IsMergeable(assetPath))
            {
                RefreshClashesForFileInBackground(wsPath.Value);
                return false;
            }

            // Block Unity's default open - we'll handle it after the async check
            CheckClashesAndOpenAsset(assetId, line, wsPath.Value, assetPath);
            return true;
        }

        /// <summary>
        /// Re-reads the clashes for one file and puts them in the cache the markers read from.
        /// </summary>
        private static async Task<IReadOnlyList<PotentialClashInfo>?> RefreshClashesForFileAsync(WorkspaceRelativePath wsPath)
        {
            var clashes = await DiversionVersionControlProvider.CheckPotentialClashesForSingleFileAsync(wsPath);
            DiversionVersionControlProvider.UpdatePotentialClashesForFile(wsPath, clashes);
            return clashes;
        }

        /// <summary>
        /// Refreshes the clashes for one file without holding up the caller.
        /// </summary>
        private static async void RefreshClashesForFileInBackground(WorkspaceRelativePath wsPath)
        {
            try
            {
                await RefreshClashesForFileAsync(wsPath);
            }
            catch (Exception ex)
            {
                DvLog.Error($"Failed to refresh clashes on open: {ex.Message}", ex: ex);
            }
        }

        /// <summary>
        /// Performs async clash check, updates cache, shows dialog if needed, and opens asset.
        /// </summary>
        private static async void CheckClashesAndOpenAsset(AssetId assetId, int line, WorkspaceRelativePath wsPath, string assetPath)
        {
            try
            {
                var clashes = await RefreshClashesForFileAsync(wsPath);

                if (clashes != null && clashes.Count > 0)
                {
                    var message = BuildClashSummary(Path.GetFileName(assetPath), clashes);
                    message += "\n\nYour changes may conflict with theirs if you both modify this file.";

                    // Show confirmation dialog - user can cancel to abort opening.
                    // Batch mode: open anyway; never block asset opens in a headless run.
                    var userWantsToCancel = DiversionUI.DisplayDialog(
                        "Soft Lock Warning",
                        message,
                        "Cancel",       // true - don't open
                        "Open Anyway",  // false - proceed with open
                        batchModeResult: false);

                    // Track user's response to the conflict warning
                    AnalyticsService.Track(AnalyticsEventType.ConflictWarningInteraction, new Dictionary<string, object>
                    {
                        { "dialog_type", "open" },
                        { "action", userWantsToCancel ? "cancelled" : "open_anyway" }
                    });

                    if (userWantsToCancel)
                    {
                        return;
                    }
                }

                // Open the asset (no clashes or user chose to open anyway)
                s_OpeningAssets.Add(assetId);
                try
                {
                    AssetDatabase.OpenAsset(IdToObject(assetId), line);
                }
                finally
                {
                    s_OpeningAssets.Remove(assetId);
                }
            }
            catch (Exception ex)
            {
                DvLog.Error($" Failed to check clashes on open: {ex.Message}", ex: ex);
                // On error, open the asset anyway
                s_OpeningAssets.Add(assetId);
                try
                {
                    AssetDatabase.OpenAsset(IdToObject(assetId), line);
                }
                finally
                {
                    s_OpeningAssets.Remove(assetId);
                }
            }
        }

        private static UnityEngine.Object IdToObject(AssetId assetId)
        {
#if UNITY_6000_3_OR_NEWER
            return EditorUtility.EntityIdToObject(assetId);
#else
            return EditorUtility.InstanceIDToObject(assetId);
#endif
        }

        /// <summary>
        /// Called when assets are about to be saved.
        /// Shows a confirmation dialog if any files are soft locked by other users.
        /// </summary>
        /// <param name="paths">Paths of assets being saved.</param>
        /// <returns>Filtered array of paths that should actually be saved.</returns>
        public static string[] OnWillSaveAssets(string[] paths)
        {
            // Batch mode (CI builds): no user to answer the warning dialog, save everything
            if (Application.isBatchMode)
                return paths;

            // Check if conflict warnings are enabled
            if (!DiversionSettings.instance.ShowPotentialConflictWarnings)
                return paths;

            // Only handle when connected to Diversion
            if (DiversionVersionControlProvider.ConnectionState != ConnectionState.Connected)
                return paths;

            var clashingFilesWithDetails = PathsNeedingClashDialog(paths, assetPath =>
            {
                var wsPath = ConvertToWorkspacePath(assetPath);
                return wsPath.HasValue ? DiversionVersionControlProvider.GetFileState(wsPath.Value) : null;
            });

            if (clashingFilesWithDetails.Count == 0)
                return paths;

            // Build detailed message with clash information
            var message = BuildMultiFileClashSummary(clashingFilesWithDetails);
            var filesWord = clashingFilesWithDetails.Count == 1 ? "this file" : "these files";
            message += $"\n\nYour changes may conflict with theirs if you both modify {filesWord}.";

            // Show confirmation dialog.
            // Batch mode: save anyway; a headless run must not silently drop saves.
            var result = DiversionUI.DisplayDialogComplex(
                "Soft Lock Warning",
                message,
                "Save Anyway",    // Button 0
                "Cancel",         // Button 1
                "Skip Conflicted", // Button 2
                batchModeResult: 0);

            // Track user's response to the conflict warning
            var action = result switch
            {
                0 => "save_anyway",
                1 => "cancelled",
                2 => "skip_conflicted",
                _ => "unknown"
            };
            if (result > 2)
            {
                Debug.LogWarning($"[Diversion] Unexpected dialog result {result} in conflict warning");
            }
            AnalyticsService.Track(AnalyticsEventType.ConflictWarningInteraction, new Dictionary<string, object>
            {
                { "dialog_type", "save" },
                { "action", action }
            });

            var clashingPaths = clashingFilesWithDetails.Select(x => x.AssetPath).ToList();
            return result switch
            {
                0 => paths,                                  // Save all
                1 => Array.Empty<string>(),                  // Cancel all
                2 => paths.Except(clashingPaths).ToArray(), // Skip conflicted
                _ => paths
            };
        }

        /// <summary>
        /// The assets whose save has to raise the soft lock dialog: someone else is editing them and
        /// they cannot merge on their own.
        /// </summary>
        internal static List<(string AssetPath, IReadOnlyList<PotentialClashInfo> Clashes)> PathsNeedingClashDialog(
            IEnumerable<string> paths,
            Func<string, FileState?> getFileState)
        {
            return paths
                .Select(path => (AssetPath: path, State: getFileState(path)))
                .Where(x => x.State?.HasPotentialClashes == true)
                .Where(x => !MergeableFileTypes.IsMergeable(x.AssetPath))
                .Select(x => (x.AssetPath, Clashes: x.State!.PotentialClashes!))
                .ToList();
        }

        /// <summary>
        /// Formats clash information for display in dialogs.
        /// </summary>
        private static string FormatClashInfo(PotentialClashInfo clash)
        {
            var info = clash.DisplayName;

            if (!string.IsNullOrEmpty(clash.BranchName))
                info += $" on branch '{clash.BranchName}'";

            if (clash.Mtime > 0)
            {
                var modifiedTime = DateTimeOffset.FromUnixTimeSeconds(clash.Mtime).LocalDateTime;
                info += $" (modified {modifiedTime:g})";
            }

            if (!string.IsNullOrEmpty(clash.WorkspaceId))
                info += " [actively editing]";

            return info;
        }

        /// <summary>
        /// Builds a detailed clash summary for a single file.
        /// </summary>
        private static string BuildClashSummary(string fileName, IReadOnlyList<PotentialClashInfo> clashes)
        {
            var summary = $"'{fileName}' is being edited by:";
            foreach (var clash in clashes)
            {
                summary += $"\n  - {FormatClashInfo(clash)}";
            }
            return summary;
        }

        /// <summary>
        /// Builds a detailed clash summary for multiple files.
        /// </summary>
        private static string BuildMultiFileClashSummary(
            IEnumerable<(string AssetPath, IReadOnlyList<PotentialClashInfo> Clashes)> clashingFiles)
        {
            // Materialize to list to avoid double enumeration
            var clashingFileList = clashingFiles as IList<(string AssetPath, IReadOnlyList<PotentialClashInfo> Clashes)>
                                   ?? clashingFiles.ToList();
            var summary = clashingFileList.Count == 1
                ? "The following file is soft locked by another user:\n"
                : "The following files are soft locked by other users:\n";
            var count = 0;
            foreach (var (assetPath, clashes) in clashingFileList)
            {
                if (count >= 5)
                {
                    var remaining = clashingFileList.Count - 5;
                    summary += $"\n...and {remaining} more file(s)";
                    break;
                }

                summary += $"\n{Path.GetFileName(assetPath)}:";
                foreach (var clash in clashes.Take(3))
                {
                    summary += $"\n  - {FormatClashInfo(clash)}";
                }
                if (clashes.Count > 3)
                {
                    summary += $"\n  ...and {clashes.Count - 3} more editor(s)";
                }
                count++;
            }
            return summary;
        }

        /// <summary>
        /// Converts Unity asset path (Assets/...) to workspace-relative path.
        /// Uses the PathContext to properly handle workspace nesting.
        /// </summary>
        private static WorkspaceRelativePath? ConvertToWorkspacePath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
                return null;

            var ctx = DiversionVersionControlProvider.PathContext;
            if (ctx == null)
                return null;

            if (!UnityAssetPath.TryCreate(assetPath, out var unityPath))
                return null;

            return ctx.ToWorkspaceRelative(unityPath);
        }
    }
}
