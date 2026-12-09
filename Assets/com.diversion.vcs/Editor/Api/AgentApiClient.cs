#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Diversion.Editor.Api.AgentApi.Client;
using Diversion.Editor.Api.AgentApi.Model;
using Diversion.Editor.Core;
using Diversion.Editor.Core.Paths;
using Diversion.Editor.Services.Logging;

namespace Diversion.Editor.Api
{
    /// <summary>
    /// HTTP client for the local Diversion agent API.
    /// Wraps the generated ApiClient with a higher-level, domain-specific interface.
    /// </summary>
    public class AgentApiClient : IAgentApiClient
    {
        private const int DefaultTimeoutSeconds = 15;
        private const int StatusTimeoutSeconds = 120;

        /// <summary>
        /// Maximum number of items to fetch per workspace status request.
        /// </summary>
        private const int FileStatusFetchLimit = 1000;

        private readonly ApiClient _client;
        private readonly Configuration _config;
        private readonly Configuration _statusConfig;
        private bool _disposed;

        /// <inheritdoc />
        public string BaseUrl { get; }

        /// <summary>
        /// Creates a new AgentApiClient for the specified base URL.
        /// </summary>
        /// <param name="baseUrl">The agent API base URL (e.g., "http://127.0.0.1:8797").</param>
        /// <param name="timeout">Optional request timeout for most operations. Defaults to 10 seconds.</param>
        /// <exception cref="ArgumentException">Thrown when baseUrl is null or empty.</exception>
        public AgentApiClient(string baseUrl, TimeSpan? timeout = null)
        {
            if (string.IsNullOrEmpty(baseUrl))
            {
                throw new ArgumentException("Base URL cannot be null or empty.", nameof(baseUrl));
            }

            BaseUrl = baseUrl;
            _client = new ApiClient(baseUrl);
            _config = new Configuration
            {
                BasePath = baseUrl,
                Timeout = timeout ?? TimeSpan.FromSeconds(DefaultTimeoutSeconds)
            };
            _statusConfig = new Configuration
            {
                BasePath = baseUrl,
                Timeout = TimeSpan.FromSeconds(StatusTimeoutSeconds)
            };
        }

        /// <inheritdoc />
        public async Task<IsAlive200Response> GetHealthAsync(CancellationToken ct = default)
        {
            const string endpoint = "/health";
            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var response = await _client.GetAsync<IsAlive200Response>(
                    endpoint,
                    new RequestOptions(),
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    throw new DiversionApiException(
                        (int)response.StatusCode,
                        $"Health check failed with status {response.StatusCode} (GET {fullUrl})");
                }

                return response.Data ?? new IsAlive200Response();
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Agent connection failed: GET {fullUrl} - {ex.Message}");
                throw DiversionApiException.FromConnectionException(ex);
            }
            catch (ApiException ex)
            {
                DvLog.Error($"Agent health check failed: GET {fullUrl} - {ex.Message}");
                throw DiversionApiException.FromApiException(ex);
            }
        }

        /// <summary>
        /// Builds a full URL from the base URL and endpoint path for logging purposes.
        /// </summary>
        private string GetFullUrl(string endpoint)
        {
            var baseUrl = BaseUrl.TrimEnd('/');
            var path = endpoint.TrimStart('/');
            return $"{baseUrl}/{path}";
        }

        /// <inheritdoc />
        public async Task<WorkspaceConfiguration?> GetWorkspaceByPathAsync(string absPath, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(absPath))
            {
                throw new ArgumentException("Path cannot be null or empty.", nameof(absPath));
            }

            const string endpoint = "/workspace";
            var fullUrl = $"{GetFullUrl(endpoint)}?abs_path={Uri.EscapeDataString(absPath)}";

            try
            {
                var options = new RequestOptions();
                options.QueryParameters.Add("abs_path", absPath);

                var response = await _client.GetAsync<System.Collections.Generic.Dictionary<string, WorkspaceConfiguration>>(
                    endpoint,
                    options,
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    throw new DiversionApiException(
                        (int)response.StatusCode,
                        $"Get workspace failed with status {response.StatusCode} (GET {fullUrl})");
                }

                // The API returns a dictionary with workspace path as key
                // Return the first (and typically only) workspace, or null if empty
                return response.Data?.Values.FirstOrDefault();
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Agent connection failed: GET {fullUrl} - {ex.Message}");
                throw DiversionApiException.FromConnectionException(ex);
            }
            catch (ApiException ex)
            {
                // 404 means the path is not a workspace - return null instead of throwing
                if (ex.ErrorCode == 404)
                {
                    return null;
                }

                DvLog.Error($"Get workspace by path failed: GET {fullUrl} - {ex.Message}");
                throw DiversionApiException.FromApiException(ex);
            }
        }

        /// <inheritdoc />
        public async Task<WorkspaceSyncStatus?> GetSyncStatusAsync(string repoId, string workspaceId, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(repoId))
            {
                throw new ArgumentException("Repo ID cannot be null or empty.", nameof(repoId));
            }
            if (string.IsNullOrEmpty(workspaceId))
            {
                throw new ArgumentException("Workspace ID cannot be null or empty.", nameof(workspaceId));
            }

            var endpoint = $"/repo/{Uri.EscapeDataString(repoId)}/workspace/{Uri.EscapeDataString(workspaceId)}/sync";
            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var response = await _client.GetAsync<WorkspaceSyncStatus>(
                    endpoint,
                    new RequestOptions(),
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    DvLog.Error($"Get sync status failed with status {response.StatusCode} (GET {fullUrl})");
                    return null;
                }

                return response.Data;
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Agent connection failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
            catch (ApiException ex)
            {
                DvLog.Error($"Get sync status failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
        }

        /// <inheritdoc />
        public async Task<bool> NotifySyncRequiredAsync(string repoId, string workspaceId, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(repoId))
            {
                DvLog.Warning("Cannot notify sync required: repo ID is null or empty");
                return false;
            }
            if (string.IsNullOrEmpty(workspaceId))
            {
                DvLog.Warning("Cannot notify sync required: workspace ID is null or empty");
                return false;
            }

            var endpoint = $"/repo/{Uri.EscapeDataString(repoId)}/workspace/{Uri.EscapeDataString(workspaceId)}/sync";
            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var response = await _client.PostAsync<object>(
                    endpoint,
                    new RequestOptions(),
                    _config,
                    ct);

                return response.StatusCode == HttpStatusCode.OK;
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Notify sync required failed: POST {fullUrl} - {ex.Message}");
                return false;
            }
            catch (ApiException ex)
            {
                DvLog.Error($"Notify sync required failed: POST {fullUrl} - {ex.Message}");
                return false;
            }
        }

        /// <inheritdoc />
        public async Task<WorkspaceStatus?> GetWorkspaceStatusAsync(
            string repoId,
            string workspaceId,
            int? limit = null,
            int? skip = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(repoId))
            {
                throw new ArgumentException("Repo ID cannot be null or empty.", nameof(repoId));
            }
            if (string.IsNullOrEmpty(workspaceId))
            {
                throw new ArgumentException("Workspace ID cannot be null or empty.", nameof(workspaceId));
            }

            // Note: API uses plural /repos/ and /workspaces/
            var endpoint = $"/repos/{Uri.EscapeDataString(repoId)}/workspaces/{Uri.EscapeDataString(workspaceId)}/status";
            var options = new RequestOptions();

            if (limit.HasValue)
            {
                options.QueryParameters.Add("limit", limit.Value.ToString());
            }
            if (skip.HasValue)
            {
                options.QueryParameters.Add("skip", skip.Value.ToString());
            }

            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var response = await _client.GetAsync<WorkspaceStatus>(
                    endpoint,
                    options,
                    _statusConfig,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    DvLog.Error($"Get workspace status failed with status {response.StatusCode} (GET {fullUrl})");
                    return null;
                }

                return response.Data;
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Agent connection failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
            catch (ApiException ex)
            {
                DvLog.Error($"Get workspace status failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
        }

        /// <inheritdoc />
        public async Task<Dictionary<WorkspaceRelativePath, FileState>?> GetAllFileStatusesAsync(
            string repoId,
            string workspaceId,
            CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(repoId))
            {
                throw new ArgumentException("Repo ID cannot be null or empty.", nameof(repoId));
            }
            if (string.IsNullOrEmpty(workspaceId))
            {
                throw new ArgumentException("Workspace ID cannot be null or empty.", nameof(workspaceId));
            }

            // Fetch with pagination
            var status = await FetchFullWorkspaceStatusAsync(repoId, workspaceId, ct);
            if (status == null)
                return null;

            // Build dictionary from status
            return BuildFileStatusDictionary(status);
        }

        /// <summary>
        /// Fetches workspace status with full pagination support.
        /// </summary>
        private async Task<WorkspaceStatus?> FetchFullWorkspaceStatusAsync(
            string repoId,
            string workspaceId,
            CancellationToken ct)
        {
            int skip = 0;

            // First fetch
            var result = await GetWorkspaceStatusAsync(repoId, workspaceId, FileStatusFetchLimit, skip, ct);
            if (result == null)
                return null;

            // If complete, return as-is
            if (!result.IncompleteResult)
                return result;

            // Pagination: accumulate items
            var allNew = new List<FileEntry>(result.Items?.New ?? new List<FileEntry>());
            var allModified = new List<FileEntry>(result.Items?.Modified ?? new List<FileEntry>());
            var allDeleted = new List<FileEntry>(result.Items?.Deleted ?? new List<FileEntry>());

            while (result.IncompleteResult)
            {
                int fetched = (result.Items?.New?.Count ?? 0) +
                              (result.Items?.Modified?.Count ?? 0) +
                              (result.Items?.Deleted?.Count ?? 0);
                skip += fetched;

                result = await GetWorkspaceStatusAsync(repoId, workspaceId, FileStatusFetchLimit, skip, ct);
                if (result?.Items == null)
                    break;

                allNew.AddRange(result.Items.New ?? new List<FileEntry>());
                allModified.AddRange(result.Items.Modified ?? new List<FileEntry>());
                allDeleted.AddRange(result.Items.Deleted ?? new List<FileEntry>());
            }

            // Return merged result with all items (counts come from API response)
            return new WorkspaceStatus(
                changedItemsCount: result?.ChangedItemsCount ?? 0,
                changedFilesCount: result?.ChangedFilesCount ?? 0,
                incompleteResult: false,
                items: new WorkspaceStatusItems(allNew, allModified, allDeleted)
            );
        }

        /// <summary>
        /// Builds a file status dictionary from a WorkspaceStatus response.
        /// </summary>
        private static Dictionary<WorkspaceRelativePath, FileState> BuildFileStatusDictionary(WorkspaceStatus status)
        {
            var dict = new Dictionary<WorkspaceRelativePath, FileState>();

            if (status.Items == null)
                return dict;

            foreach (var entry in status.Items.New ?? Enumerable.Empty<FileEntry>())
                AddFileState(dict, entry.Path, FileChangeType.Added);

            foreach (var entry in status.Items.Modified ?? Enumerable.Empty<FileEntry>())
            {
                var isMoved = !string.IsNullOrEmpty(entry.PrevPath) && entry.PrevPath != entry.Path;
                AddFileState(dict, entry.Path, isMoved ? FileChangeType.Moved : FileChangeType.Modified);
            }

            foreach (var entry in status.Items.Deleted ?? Enumerable.Empty<FileEntry>())
                AddFileState(dict, entry.Path, FileChangeType.Deleted);

            return dict;
        }

        /// <summary>
        /// Adds a file state to the dictionary, logging a warning if duplicate or invalid path detected.
        /// </summary>
        private static void AddFileState(Dictionary<WorkspaceRelativePath, FileState> dict, string path, FileChangeType changeType)
        {
            if (!WorkspaceRelativePath.TryCreate(path, out var wsPath))
            {
                DvLog.Warning($"Invalid workspace-relative path in status response: '{path}'");
                return;
            }

            if (dict.TryGetValue(wsPath, out var existing) && existing.ChangeType != changeType)
            {
                DvLog.Warning($"Duplicate path in workspace status: '{path}' " +
                                 $"({existing.ChangeType} -> {changeType})");
            }
            dict[wsPath] = new FileState(wsPath, changeType);
        }

        /// <inheritdoc />
        public async Task<int?> GetJournalIdAsync(string repoId, string workspaceId, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(repoId))
            {
                throw new ArgumentException("Repo ID cannot be null or empty.", nameof(repoId));
            }
            if (string.IsNullOrEmpty(workspaceId))
            {
                throw new ArgumentException("Workspace ID cannot be null or empty.", nameof(workspaceId));
            }

            var endpoint = $"/repo/{Uri.EscapeDataString(repoId)}/workspace/{Uri.EscapeDataString(workspaceId)}/journal";
            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var response = await _client.GetAsync<WorkspaceJournalID>(
                    endpoint,
                    new RequestOptions(),
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    DvLog.Error($"Get journal ID failed with status {response.StatusCode} (GET {fullUrl})");
                    return null;
                }

                return response.Data?.JournalID;
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Agent connection failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
            catch (ApiException ex)
            {
                DvLog.Error($"Get journal ID failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
        }

        /// <inheritdoc />
        public async Task<Dictionary<string, WorkspaceConfiguration>?> GetWorkspacesByRepoIdAsync(
            string repoId,
            CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(repoId))
            {
                throw new ArgumentException("Repo ID cannot be null or empty.", nameof(repoId));
            }

            var endpoint = $"/repo/{Uri.EscapeDataString(repoId)}/workspaces";
            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var response = await _client.GetAsync<Dictionary<string, WorkspaceConfiguration>>(
                    endpoint,
                    new RequestOptions(),
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    DvLog.Error($"Get workspaces by repo ID failed with status {response.StatusCode} (GET {fullUrl})");
                    return null;
                }

                return response.Data;
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Agent connection failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
            catch (ApiException ex)
            {
                DvLog.Error($"Get workspaces by repo ID failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
        }

        /// <inheritdoc />
        public async Task<CoreAccessToken200Response?> GetCoreAccessTokenAsync(CancellationToken ct = default)
        {
            const string endpoint = "/token/core";
            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var response = await _client.GetAsync<CoreAccessToken200Response>(
                    endpoint,
                    new RequestOptions(),
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    DvLog.Warning($"Get core access token failed with status {response.StatusCode} (GET {fullUrl})");
                    return null;
                }

                return response.Data;
            }
            catch (ConnectionException ex)
            {
                // Warning-only: agent-down state is already surfaced through the UI
                DvLog.Warning($"Agent connection failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
            catch (ApiException ex)
            {
                // 400 = no authenticated user - expected when not logged in
                if (ex.ErrorCode == 400)
                {
                    DvLog.Error("No authenticated user - please log in to Diversion", showToUser: true, reportError: false);
                    return null;
                }

                DvLog.Error($"Get core access token failed: GET {fullUrl} - {ex.Message}", showToUser: true, reportError: false);
                return null;
            }
            catch (UnexpectedResponseException ex)
            {
                // Unlike other methods that throw DiversionApiException on failure,
                // this method returns null for ALL errors so callers get a clear
                // "no token" signal. Must catch this to prevent deserialization
                // failures from escaping unhandled through CoreApiClient.
                DvLog.Error($"Unexpected response from agent token endpoint: GET {fullUrl} - {ex.Message}", showToUser: true, reportError: false);
                return null;
            }
        }

        /// <summary>
        /// Disposes the client and releases resources.
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                _client.Dispose();
                _disposed = true;
            }
        }
    }
}
