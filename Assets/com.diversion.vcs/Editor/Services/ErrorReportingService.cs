#nullable enable

using System;
using System.Threading.Tasks;
using Diversion.Editor.Api;
using Diversion.Editor.Config;
using Diversion.Editor.Core;
using UnityEditor;
using UnityEngine;

namespace Diversion.Editor.Services
{
    /// <summary>
    /// Stateless service for reporting errors to the backend for debugging and monitoring.
    /// Uses a fire-and-forget pattern - errors are sent asynchronously without blocking.
    /// </summary>
    /// <remarks>
    /// Usage:
    /// <code>
    /// ErrorReportingService.ReportError("Something went wrong", exception.StackTrace);
    /// </code>
    /// </remarks>
    public static class ErrorReportingService
    {
        private const string Source = "unity_plugin";

        /// <summary>
        /// Controls whether error reporting is active. Set to false in unit tests
        /// to prevent real CoreApiClient/agent interactions during test runs.
        /// </summary>
        internal static bool Enabled { get; set; } = true;

        /// <summary>
        /// Reports an error to the backend for debugging.
        /// Error is sent asynchronously without blocking.
        /// </summary>
        /// <param name="error">The error message to report.</param>
        /// <param name="stack">Optional stack trace.</param>
        /// <param name="immediate">If true, sends immediately without EditorApplication.delayCall.
        /// Use this when the editor is quitting and delayCall may not execute.</param>
        public static void ReportError(string error, string? stack = null, bool immediate = false)
        {
            if (!Enabled || string.IsNullOrEmpty(error))
            {
                return;
            }

            if (immediate)
            {
                FireAndForget(ReportErrorAsync(error, stack), "Error report");
            }
            else
            {
                EditorApplication.delayCall += () =>
                {
                    FireAndForget(ReportErrorAsync(error, stack), "Error report");
                };
            }
        }

        private static async Task ReportErrorAsync(string error, string? stack)
        {
            if (!DiversionVersionControlProvider.IsConnected)
                return;

            using var client = new CoreApiClient(DiversionConfig.Instance.CoreApiUrl);
            await client.ReportErrorAsync(Source, error, stack);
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
                // Don't report this error (to BE) to avoid infinite loops
                // This uses Unity's Debug.LogWarning instead
                Debug.LogWarning($"[Diversion] {operationName} failed: {ex.Message}");
            }
        }
    }
}
