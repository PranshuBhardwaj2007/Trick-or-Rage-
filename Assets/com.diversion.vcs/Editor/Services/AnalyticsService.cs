#nullable enable

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Diversion.Editor.Api;
using Diversion.Editor.Api.CoreApi.Model;
using Diversion.Editor.Config;
using Diversion.Editor.Core;
using Diversion.Editor.Services.Logging;
using UnityEditor;
using UnityEngine;

namespace Diversion.Editor.Services
{
    /// <summary>
    /// Analytics event types for the Unity plugin.
    /// Use these to ensure consistent event naming across the codebase.
    /// </summary>
    public enum AnalyticsEventType
    {
        /// <summary>Plugin session started (VCS provider activated).</summary>
        SessionActivated,

        /// <summary>Plugin session ended (VCS provider deactivated or editor quitting).</summary>
        SessionDeactivated,

        /// <summary>User responded to a conflict warning dialog.</summary>
        ConflictWarningInteraction,

        /// <summary>Sync state changed due to play mode (paused/resumed).</summary>
        PlayModeSyncStateChanged
    }

    /// <summary>
    /// Stateless service for tracking analytics events.
    /// Uses a fire-and-forget pattern - events are sent asynchronously without blocking.
    /// </summary>
    /// <remarks>
    /// Usage:
    /// <code>
    /// AnalyticsService.Track(AnalyticsEventType.SessionActivated);
    /// AnalyticsService.Track(AnalyticsEventType.SessionActivated, new Dictionary&lt;string, object&gt;
    /// {
    ///     { "file_count", 5 }
    /// });
    /// </code>
    ///
    /// Common properties are automatically included in all events:
    /// - source: "unity_plugin"
    /// - time: ISO 8601 timestamp
    /// - plugin_version: from package.json
    /// - unity_version: Application.unityVersion
    /// - os: SystemInfo.operatingSystemFamily
    /// - repo_id, workspace_id, branch_id, branch_name: from workspace config
    /// - environment: "test" or "production" based on settings
    /// </remarks>
    public static class AnalyticsService
    {
        private const string Source = "unity_plugin";
        private const string SessionEventPrefix = "UnityPluginSession";
        private const string ConflictEventPrefix = "UnityPluginConflict";

        private const string PlayModeEventPrefix = "UnityPluginPlayMode";

        /// <summary>
        /// Controls whether analytics tracking is active. Set to false in unit tests
        /// to prevent real CoreApiClient/agent interactions during test runs.
        /// </summary>
        internal static bool Enabled { get; set; } = true;

        /// <summary>
        /// Maps event types to their string names for the API.
        /// </summary>
        internal static readonly Dictionary<AnalyticsEventType, string> EventNames = new()
        {
            { AnalyticsEventType.SessionActivated, $"{SessionEventPrefix}.activated" },
            { AnalyticsEventType.SessionDeactivated, $"{SessionEventPrefix}.deactivated" },
            { AnalyticsEventType.ConflictWarningInteraction, $"{ConflictEventPrefix}.warning_interaction" },
            { AnalyticsEventType.PlayModeSyncStateChanged, $"{PlayModeEventPrefix}.sync_state_changed" }
        };

        /// <summary>
        /// Tracks an analytics event with optional extra properties.
        /// Event is sent asynchronously without blocking.
        /// </summary>
        /// <param name="eventType">The type of event to track.</param>
        /// <param name="extraProperties">Optional extra properties to include in the event.</param>
        /// <param name="immediate">If true, sends immediately without EditorApplication.delayCall.
        /// Use this when the editor is quitting and delayCall may not execute.</param>
        public static void Track(AnalyticsEventType eventType, Dictionary<string, object>? extraProperties = null, bool immediate = false)
        {
            if (!Enabled)
            {
                return;
            }

            if (!EventNames.TryGetValue(eventType, out var eventName))
            {
                DvLog.Warning($" Analytics: Unknown event type {eventType}");
                return;
            }

            if (immediate)
            {
                FireAndForget(TrackAsync(eventName, extraProperties), $"Analytics track {eventType}");
            }
            else
            {
                EditorApplication.delayCall += () =>
                {
                    FireAndForget(TrackAsync(eventName, extraProperties), $"Analytics track {eventType}");
                };
            }
        }

        private static async Task TrackAsync(string eventName, Dictionary<string, object>? extraProperties)
        {
            if (!DiversionVersionControlProvider.IsConnected)
                return;

            var analyticsEvent = CreateEvent(eventName, extraProperties);
            if (analyticsEvent == null)
            {
                return;
            }

            using var client = new CoreApiClient(DiversionConfig.Instance.CoreApiUrl);
            await client.IngestAnalyticsAsync(new List<AnalyticsEvent> { analyticsEvent });
        }

        /// <summary>
        /// Executes an async task without awaiting, logging any exceptions.
        /// </summary>
        private static async void FireAndForget(Task task, string operationName)
        {
            try
            {
                await task;
            }
            catch (Exception ex)
            {
                DvLog.Warning($" {operationName} failed: {ex.Message}");
            }
        }

        internal static AnalyticsEvent? CreateEvent(string eventName, Dictionary<string, object>? extraProperties)
        {
            var properties = new Dictionary<string, string>();

            // Common properties
            properties["plugin_version"] = DiversionUtils.PackageVersion;
            properties["unity_version"] = Application.unityVersion;
            properties["$os"] = SystemInfo.operatingSystemFamily.ToString();
            properties["$os_version"] = SystemInfo.operatingSystem;
            properties["$device"] = SystemInfo.deviceType.ToString();
            properties["environment"] = DiversionSettings.instance.UseTestEnvironment ? "test" : "production";

            // Workspace context (if available)
            var workspaceConfig = DiversionVersionControlProvider.WorkspaceConfig;
            if (workspaceConfig != null)
            {
                if (!string.IsNullOrEmpty(workspaceConfig.RepoID))
                {
                    properties["repo_id"] = workspaceConfig.RepoID;
                }
                if (!string.IsNullOrEmpty(workspaceConfig.WorkspaceID))
                {
                    properties["workspace_id"] = workspaceConfig.WorkspaceID;
                }
                if (!string.IsNullOrEmpty(workspaceConfig.BranchID))
                {
                    properties["branch_id"] = workspaceConfig.BranchID;
                }
                if (!string.IsNullOrEmpty(workspaceConfig.BranchName))
                {
                    properties["branch_name"] = workspaceConfig.BranchName;
                }
            }

            // Extra properties (convert to string)
            if (extraProperties != null)
            {
                foreach (var kvp in extraProperties)
                {
                    properties[kvp.Key] = kvp.Value?.ToString() ?? "";
                }
            }

            return new AnalyticsEvent(
                varEvent: eventName,
                source: Source,
                time: DateTime.UtcNow,
                properties: properties);
        }
    }
}
