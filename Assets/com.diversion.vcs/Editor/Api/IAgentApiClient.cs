#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Diversion.Editor.Api.AgentApi.Model;
using Diversion.Editor.Core.Paths;

namespace Diversion.Editor.Api
{
    /// <summary>
    /// Interface for the Diversion agent API client.
    /// Provides methods to communicate with the local Diversion sync agent.
    /// </summary>
    public interface IAgentApiClient : IDisposable
    {
        /// <summary>
        /// The base URL of the agent API (e.g., "http://127.0.0.1:8797/v1").
        /// </summary>
        string BaseUrl { get; }

        /// <summary>
        /// Performs a health check on the agent.
        /// </summary>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>Health response containing the agent version.</returns>
        /// <exception cref="DiversionApiException">Thrown when the health check fails.</exception>
        Task<IsAlive200Response> GetHealthAsync(CancellationToken ct = default);

        /// <summary>
        /// Gets the workspace configuration for the given absolute path.
        /// </summary>
        /// <param name="absPath">Absolute path to check.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>Workspace configuration if the path is a workspace, null otherwise.</returns>
        /// <exception cref="DiversionApiException">Thrown when the API call fails.</exception>
        Task<WorkspaceConfiguration?> GetWorkspaceByPathAsync(string absPath, CancellationToken ct = default);

        /// <summary>
        /// Gets the sync status for the specified workspace.
        /// </summary>
        /// <param name="repoId">The repository ID.</param>
        /// <param name="workspaceId">The workspace ID.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The sync status, or null if the request fails.</returns>
        Task<WorkspaceSyncStatus?> GetSyncStatusAsync(string repoId, string workspaceId, CancellationToken ct = default);

        /// <summary>
        /// Notifies the agent that sync is required for the specified workspace.
        /// </summary>
        /// <param name="repoId">The repository ID.</param>
        /// <param name="workspaceId">The workspace ID.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>True if the notification was sent successfully, false on error.</returns>
        Task<bool> NotifySyncRequiredAsync(string repoId, string workspaceId, CancellationToken ct = default);

        /// <summary>
        /// Gets the workspace status (changed files) for the specified workspace.
        /// </summary>
        /// <param name="repoId">The repository ID.</param>
        /// <param name="workspaceId">The workspace ID.</param>
        /// <param name="limit">Maximum number of items to return per category. Defaults to 1000.</param>
        /// <param name="skip">Number of items to skip (for pagination).</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The workspace status containing changed files, or null if the request fails.</returns>
        Task<WorkspaceStatus?> GetWorkspaceStatusAsync(
            string repoId,
            string workspaceId,
            int? limit = null,
            int? skip = null,
            CancellationToken ct = default);

        /// <summary>
        /// Gets all file statuses for the workspace, handling pagination automatically.
        /// Returns a dictionary of workspace-relative path to FileState for efficient lookups.
        /// </summary>
        /// <param name="repoId">The repository ID.</param>
        /// <param name="workspaceId">The workspace ID.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>Dictionary of file statuses keyed by workspace-relative path, or null if the request fails.</returns>
        Task<Dictionary<WorkspaceRelativePath, Core.FileState>?> GetAllFileStatusesAsync(
            string repoId,
            string workspaceId,
            CancellationToken ct = default);

        /// <summary>
        /// Gets the latest journal ID for the workspace.
        /// The journal ID increments whenever changes are synced to the workspace.
        /// </summary>
        /// <param name="repoId">The repository ID.</param>
        /// <param name="workspaceId">The workspace ID.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The journal ID, or null if the request fails.</returns>
        Task<int?> GetJournalIdAsync(string repoId, string workspaceId, CancellationToken ct = default);

        /// <summary>
        /// Gets all workspaces for the specified repository.
        /// </summary>
        /// <param name="repoId">The repository ID.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>Dictionary of workspace ID to WorkspaceConfiguration, or null if the request fails.</returns>
        Task<Dictionary<string, WorkspaceConfiguration>?> GetWorkspacesByRepoIdAsync(
            string repoId,
            CancellationToken ct = default);

        /// <summary>
        /// Gets a Core API access token from the agent.
        /// The agent handles OAuth token refresh internally.
        /// </summary>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The access token response, or null if the request fails (e.g. no authenticated user).</returns>
        Task<CoreAccessToken200Response?> GetCoreAccessTokenAsync(CancellationToken ct = default);
    }
}
