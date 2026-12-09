#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Diversion.Editor.Api.CoreApi.Client;
using Diversion.Editor.Api.CoreApi.Model;
using Diversion.Editor.Config;
using Diversion.Editor.Core;
using Diversion.Editor.Core.Paths;
using Diversion.Editor.Services.Logging;

namespace Diversion.Editor.Api
{
    /// <summary>
    /// HTTP client for the Diversion Core API.
    /// Wraps the generated ApiClient with a higher-level, domain-specific interface.
    /// </summary>
    public class CoreApiClient : ICoreApiClient
    {
        private const int DefaultTimeoutSeconds = 60;

        // Metadata headers for request tracking and diagnostics
        private const string AppNameHeaderKey = "X-DV-App-Name";
        private const string AppVersionHeaderKey = "X-DV-App-Version";
        private const string CorrelationIdHeaderKey = "X-Sentry-Correlation-ID";
        private const string HostNameHeaderKey = "X-Dv-Host-Name";
        private const string AppName = "Unity Plugin";

        private readonly ApiClient _client;
        private readonly Configuration _config;
        private bool _disposed;

        /// <summary>
        /// Resolves the current agent API client for token acquisition.
        /// Called on every authenticated request to always use the latest agent connection,
        /// handling agent restarts on different ports (similar to the desktop app's
        /// axios interceptor that re-reads the port file per request).
        /// Set once during plugin initialization.
        /// </summary>
        internal static Func<IAgentApiClient?>? AgentClientResolver { get; set; }

        /// <inheritdoc />
        public string BaseUrl { get; }

        /// <summary>
        /// Creates a new CoreApiClient.
        /// </summary>
        /// <param name="baseUrl">The Core API base URL.</param>
        /// <param name="timeout">Optional request timeout. Defaults to 60 seconds.</param>
        /// <exception cref="ArgumentException">Thrown when baseUrl is null or empty.</exception>
        public CoreApiClient(string baseUrl, TimeSpan? timeout = null)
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
        }

        /// <inheritdoc />
        public async Task<NewCommit> CommitAsync(
            string repoId,
            string workspaceId,
            string message,
            List<string>? paths = null,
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
            if (string.IsNullOrEmpty(message))
            {
                throw new ArgumentException("Commit message cannot be null or empty.", nameof(message));
            }

            var endpoint = $"/repos/{Uri.EscapeDataString(repoId)}/workspaces/{Uri.EscapeDataString(workspaceId)}/commit";
            var fullUrl = GetFullUrl(endpoint);

            var request = new CommitRequest(message, paths);
            var options = await CreateAuthenticatedOptionsAsync(ct);
            options.Data = request;

            try
            {
                var response = await _client.PostAsync<NewCommit>(
                    endpoint,
                    options,
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.Created)
                {
                    throw new DiversionApiException(
                        (int)response.StatusCode,
                        $"Commit failed with status {response.StatusCode} (POST {fullUrl})",
                        response.RawContent);
                }

                return response.Data ?? throw new DiversionApiException(
                    (int)response.StatusCode,
                    $"Commit succeeded but returned no data (POST {fullUrl})");
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Core API connection failed: POST {fullUrl} - {ex.Message}");
                throw DiversionApiException.FromCoreConnectionException(ex);
            }
            catch (ApiException ex)
            {
                HandleApiException(ex, fullUrl, "Commit");
                throw; // HandleApiException always throws, but compiler doesn't know
            }
        }

        /// <inheritdoc />
        public async Task ResetAsync(
            string repoId,
            string workspaceId,
            List<string>? paths = null,
            bool deleteAdded = true,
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

            var endpoint = $"/repos/{Uri.EscapeDataString(repoId)}/workspaces/{Uri.EscapeDataString(workspaceId)}/reset";
            var fullUrl = GetFullUrl(endpoint);

            // Build request body as a dictionary to control exactly which properties are serialized.
            // The backend requires 'all' and 'paths' to be mutually exclusive - you cannot send both.
            // Using a dictionary instead of the generated model avoids the EmitDefaultValue=true issue
            // that would always serialize 'all: false' even when not desired.
            var resetAll = paths == null || paths.Count == 0;
            var request = new Dictionary<string, object>
            {
                // writeToJournal: true ensures the reset operation is recorded in the workspace journal,
                // which is required for proper sync state tracking by the Diversion agent.
                ["write_to_journal"] = true,
                ["delete_added"] = deleteAdded
            };

            if (resetAll)
            {
                request["all"] = true;
            }
            else
            {
                request["paths"] = paths!;
            }

            var options = await CreateAuthenticatedOptionsAsync(ct);
            options.Data = request;

            try
            {
                var response = await _client.PostAsync<object>(
                    endpoint,
                    options,
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    throw new DiversionApiException(
                        (int)response.StatusCode,
                        $"Reset failed with status {response.StatusCode} (POST {fullUrl})",
                        response.RawContent);
                }
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Core API connection failed: POST {fullUrl} - {ex.Message}");
                throw DiversionApiException.FromCoreConnectionException(ex);
            }
            catch (ApiException ex)
            {
                HandleApiException(ex, fullUrl, "Reset");
                throw; // HandleApiException always throws, but compiler doesn't know
            }
        }

        /// <summary>
        /// Creates request options with authentication and metadata headers.
        /// Fetches a fresh token from the local agent on every call (no caching).
        /// </summary>
        /// <remarks>
        /// Note: gzip is not enabled because UnityWebRequest has platform-specific issues with
        /// Content-Encoding handling (Windows doesn't auto-decompress, and the Accept-Encoding
        /// header is blocked by Unity on many platforms).
        /// </remarks>
        private async Task<RequestOptions> CreateAuthenticatedOptionsAsync(CancellationToken ct)
        {
            var agentClient = AgentClientResolver?.Invoke();
            if (agentClient == null)
            {
                // reportError: false to prevent cascade (error reporting itself needs a token)
                DvLog.Error("Cannot authenticate: Diversion agent is not available (port file missing or invalid)", showToUser: true, reportError: false);
                throw new DiversionApiException(
                    401,
                    "Diversion agent is not available. Please ensure the agent is running.");
            }

            var tokenResponse = await agentClient.GetCoreAccessTokenAsync(ct);
            if (tokenResponse == null || string.IsNullOrEmpty(tokenResponse.AccessToken))
            {
                // Agent already logged the specific failure reason; no reportError to avoid cascade
                DvLog.Error("Failed to get access token from agent. Please ensure you are logged in to Diversion.", showToUser: true, reportError: false);
                throw new DiversionApiException(
                    401,
                    "Failed to get access token. Please ensure you are logged in to Diversion.");
            }

            var options = new RequestOptions();

            // Authentication
            options.HeaderParameters.Add("Authorization", $"Bearer {tokenResponse.AccessToken}");
            options.HeaderParameters.Add("Content-Type", "application/json");

            // Metadata headers for request tracking and diagnostics
            options.HeaderParameters.Add(AppNameHeaderKey, AppName);
            options.HeaderParameters.Add(AppVersionHeaderKey, DiversionUtils.PackageVersion);
            options.HeaderParameters.Add(CorrelationIdHeaderKey, Guid.NewGuid().ToString());
            options.HeaderParameters.Add(HostNameHeaderKey, Environment.MachineName);

            return options;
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

        /// <summary>
        /// Handles API exceptions with appropriate error messages.
        /// </summary>
        private void HandleApiException(ApiException ex, string fullUrl, string operation)
        {
            var statusCode = ex.ErrorCode;

            if (statusCode == 401)
            {
                DvLog.Error($"{operation} failed: Authentication error (POST {fullUrl})");
                throw new DiversionApiException(
                    401,
                    "Authentication failed. Please log in again.",
                    ex,
                    ex.ErrorContent?.ToString());
            }

            if (statusCode == 409)
            {
                DvLog.Error($"{operation} failed: Conflict (POST {fullUrl})");
                throw new DiversionApiException(
                    409,
                    "Conflict detected. There may be merge conflicts to resolve.",
                    ex,
                    ex.ErrorContent?.ToString());
            }

            DvLog.Error($"{operation} failed: {ex.Message} (POST {fullUrl})");
            throw DiversionApiException.FromCoreApiException(ex);
        }

        /// <inheritdoc />
        public async Task<Dictionary<WorkspaceRelativePath, List<PotentialClashInfo>>?> GetPotentialClashesAsync(
            string repoId,
            string workspaceId,
            List<string>? paths = null,
            bool recurse = true,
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

            var endpoint = $"/repos/{Uri.EscapeDataString(repoId)}/workspaces/{Uri.EscapeDataString(workspaceId)}/other_statuses";
            var options = await CreateAuthenticatedOptionsAsync(ct);

            // Add query parameters
            if (paths != null && paths.Count > 0)
            {
                foreach (var path in paths)
                {
                    options.QueryParameters.Add("path_prefixes", path);
                }
            }
            options.QueryParameters.Add("recurse", recurse.ToString().ToLowerInvariant());

            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var response = await _client.GetAsync<RefsFilesStatus>(
                    endpoint,
                    options,
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    DvLog.Error($"Get potential clashes failed with status {response.StatusCode} (GET {fullUrl})");
                    return null;
                }

                return ConvertToPotentialClashes(response.Data);
            }
            catch (ConnectionException ex)
            {
                DvLog.Error($"Core API connection failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
            catch (ApiException ex)
            {
                DvLog.Error($"Get potential clashes failed: GET {fullUrl} - {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Converts the API response to our domain model.
        /// </summary>
        private static Dictionary<WorkspaceRelativePath, List<PotentialClashInfo>>? ConvertToPotentialClashes(RefsFilesStatus? response)
        {
            if (response?.Statuses == null)
                return null;

            var result = new Dictionary<WorkspaceRelativePath, List<PotentialClashInfo>>();

            foreach (var fileStatus in response.Statuses
                .Where(fs => !string.IsNullOrEmpty(fs.Path) && fs.FileStatuses != null))
            {
                if (!WorkspaceRelativePath.TryCreate(fileStatus.Path!, out var wsPath))
                {
                    DvLog.Warning($"Invalid workspace-relative path in potential clashes response: '{fileStatus.Path}'");
                    continue;
                }

                var clashes = fileStatus.FileStatuses!
                    .Select(s => new PotentialClashInfo(
                        commitId: s.CommitId ?? string.Empty,
                        workspaceId: s.WorkspaceId ?? string.Empty,
                        branchName: s.BranchName ?? string.Empty,
                        email: s.Author?.Email ?? string.Empty,
                        fullName: s.Author?.FullName ?? string.Empty,
                        mtime: s.Mtime))
                    .ToList();

                if (clashes.Count > 0)
                {
                    result[wsPath] = clashes;
                }
            }

            return result;
        }

        /// <inheritdoc />
        public async Task IngestAnalyticsAsync(
            List<AnalyticsEvent> events,
            CancellationToken ct = default)
        {
            if (events == null || events.Count == 0)
            {
                return;
            }

            var endpoint = "/analytics/ingest";
            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var request = new AnalyticsEvents(events);
                var options = await CreateAuthenticatedOptionsAsync(ct);
                options.Data = request;

                var response = await _client.PostAsync<object>(
                    endpoint,
                    options,
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.NoContent && response.StatusCode != HttpStatusCode.OK)
                {
                    DvLog.Warning($" Analytics ingest returned unexpected status {response.StatusCode} (POST {fullUrl})");
                }
            }
            catch (ConnectionException ex)
            {
                DvLog.Warning($" Analytics ingest connection failed: POST {fullUrl} - {ex.Message}");
            }
            catch (ApiException ex)
            {
                DvLog.Warning($" Analytics ingest failed: POST {fullUrl} - {ex.Message}");
            }
            catch (Exception ex)
            {
                DvLog.Warning($" Analytics ingest failed: {ex.Message}");
            }
        }

        /// <inheritdoc />
        public async Task ReportErrorAsync(
            string source,
            string error,
            string? stack = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(error))
            {
                return;
            }

            // Error reporting is best-effort and fully silent.
            // We bypass CreateAuthenticatedOptionsAsync to avoid its DvLog.Error(showToUser)
            // calls, which emit Debug.LogError and interfere with Unity's LogAssert in tests.
            var agentClient = AgentClientResolver?.Invoke();
            if (agentClient == null)
            {
                return;
            }

            var endpoint = "/support/error";
            var fullUrl = GetFullUrl(endpoint);

            try
            {
                var tokenResponse = await agentClient.GetCoreAccessTokenAsync(ct);
                if (tokenResponse == null || string.IsNullOrEmpty(tokenResponse.AccessToken))
                {
                    return;
                }

                var options = new RequestOptions();
                options.HeaderParameters.Add("Authorization", $"Bearer {tokenResponse.AccessToken}");
                options.HeaderParameters.Add("Content-Type", "application/json");
                options.HeaderParameters.Add(AppNameHeaderKey, AppName);
                options.HeaderParameters.Add(AppVersionHeaderKey, DiversionUtils.PackageVersion);
                options.HeaderParameters.Add(CorrelationIdHeaderKey, Guid.NewGuid().ToString());
                options.HeaderParameters.Add(HostNameHeaderKey, Environment.MachineName);

                var request = new ErrorReport(source, error, stack);
                options.Data = request;

                var response = await _client.PostAsync<object>(
                    endpoint,
                    options,
                    _config,
                    ct);

                if (response.StatusCode != HttpStatusCode.NoContent && response.StatusCode != HttpStatusCode.OK)
                {
                    DvLog.Warning($" Error report returned unexpected status {response.StatusCode} (POST {fullUrl})");
                }
            }
            catch (Exception ex)
            {
                DvLog.Warning($" Error report failed: {ex.Message}");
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
