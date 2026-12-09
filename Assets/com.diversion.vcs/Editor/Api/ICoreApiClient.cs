#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Diversion.Editor.Api.CoreApi.Model;
using Diversion.Editor.Core;
using Diversion.Editor.Core.Paths;

namespace Diversion.Editor.Api
{
    /// <summary>
    /// Interface for the Diversion Core API client.
    /// Provides methods to communicate with the Diversion cloud backend for commit/reset operations.
    /// </summary>
    public interface ICoreApiClient : IDisposable
    {
        /// <summary>
        /// The base URL of the Core API (e.g., "https://api.diversion.dev/v0").
        /// </summary>
        string BaseUrl { get; }

        /// <summary>
        /// Commits changes in the workspace.
        /// </summary>
        /// <param name="repoId">Repository ID.</param>
        /// <param name="workspaceId">Workspace ID.</param>
        /// <param name="message">Commit message.</param>
        /// <param name="paths">Optional specific paths to commit. If null, commits all changes.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The NewCommit response containing the commit ID.</returns>
        /// <exception cref="DiversionApiException">Thrown when the commit fails.</exception>
        Task<NewCommit> CommitAsync(
            string repoId,
            string workspaceId,
            string message,
            List<string>? paths = null,
            CancellationToken ct = default);

        /// <summary>
        /// Resets changes in the workspace.
        /// </summary>
        /// <param name="repoId">Repository ID.</param>
        /// <param name="workspaceId">Workspace ID.</param>
        /// <param name="paths">Optional specific paths to reset. If null, resets all changes.</param>
        /// <param name="deleteAdded">Whether to delete newly added files. Defaults to true.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <exception cref="DiversionApiException">Thrown when the reset fails.</exception>
        Task ResetAsync(
            string repoId,
            string workspaceId,
            List<string>? paths = null,
            bool deleteAdded = true,
            CancellationToken ct = default);

        /// <summary>
        /// Gets potential clashes for files in the workspace from other users.
        /// Returns information about files being edited by other users in different workspaces or branches.
        /// </summary>
        /// <param name="repoId">Repository ID.</param>
        /// <param name="workspaceId">Workspace ID.</param>
        /// <param name="paths">Optional specific paths to check. If null, checks all files.</param>
        /// <param name="recurse">Whether to recurse into subdirectories. Defaults to true.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>Dictionary mapping workspace-relative paths to their potential clashes, or null on error.</returns>
        Task<Dictionary<WorkspaceRelativePath, List<PotentialClashInfo>>?> GetPotentialClashesAsync(
            string repoId,
            string workspaceId,
            List<string>? paths = null,
            bool recurse = true,
            CancellationToken ct = default);

        /// <summary>
        /// Sends analytics events to the Core API.
        /// This is a fire-and-forget operation - failures are logged but not thrown.
        /// </summary>
        /// <param name="events">List of analytics events to send.</param>
        /// <param name="ct">Cancellation token.</param>
        Task IngestAnalyticsAsync(
            List<CoreApi.Model.AnalyticsEvent> events,
            CancellationToken ct = default);

        /// <summary>
        /// Reports an error to the backend for debugging and monitoring.
        /// This is a fire-and-forget operation - failures are logged but not thrown.
        /// </summary>
        /// <param name="source">The source of the error (e.g., "unity_plugin").</param>
        /// <param name="error">The error message.</param>
        /// <param name="stack">Optional stack trace.</param>
        /// <param name="ct">Cancellation token.</param>
        Task ReportErrorAsync(
            string source,
            string error,
            string? stack = null,
            CancellationToken ct = default);
    }
}
