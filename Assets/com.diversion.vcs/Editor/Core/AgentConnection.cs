#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Diversion.Editor.Api;
using Diversion.Editor.Api.AgentApi.Model;
using Diversion.Editor.Core.Paths;
using Diversion.Editor.Services.Logging;
using UnityEditor;

namespace Diversion.Editor.Core
{
    /// <summary>
    /// Connection states for the Diversion agent.
    /// </summary>
    public enum ConnectionState
    {
        /// <summary>Initial state, checking connection.</summary>
        Checking,

        /// <summary>Agent port file not found or agent not responding.</summary>
        AgentNotRunning,

        /// <summary>Agent running but current project is not a Diversion workspace.</summary>
        NotAWorkspace,

        /// <summary>Connected to agent and workspace detected.</summary>
        Connected
    }

    /// <summary>
    /// Manages connection state to the local Diversion agent.
    /// This class is non-polling - it checks connection state on demand via TryConnectAsync().
    /// Polling is implemented by DiversionVersionControlProvider.
    /// </summary>
    public class AgentConnection : IDisposable
    {
        /// <summary>
        /// Timeout for agent API requests (health checks and fast operations).
        /// Workspace status fetches use a longer timeout configured in AgentApiClient.
        /// </summary>
        private const int ApiTimeoutSeconds = 15;

        // Ensures only one connection attempt runs at a time to prevent race conditions
        private readonly SemaphoreSlim _connectionLock = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();
        private bool _disposed;

        private readonly string? _portFileOverride;
        private readonly Func<string, TimeSpan, IAgentApiClient>? _apiClientFactory;

        private IAgentApiClient? _apiClient;

        /// <summary>
        /// Cached repo ID from the last successful connection.
        /// Used to detect workspace reinitialization to a different repository.
        /// </summary>
        private string? _cachedRepoId;

        /// <summary>
        /// Creates a new AgentConnection using default paths from DiversionPaths.
        /// </summary>
        public AgentConnection()
        {
        }

        /// <summary>
        /// Creates a new AgentConnection with custom paths for testing.
        /// </summary>
        /// <param name="portFile">Override for port file path.</param>
        /// <param name="apiClientFactory">Optional factory for creating API clients (for testing).</param>
        internal AgentConnection(
            string? portFile,
            Func<string, TimeSpan, IAgentApiClient>? apiClientFactory = null)
        {
            _portFileOverride = portFile;
            _apiClientFactory = apiClientFactory;
        }

        private string PortFilePath => _portFileOverride ?? DiversionPaths.PortFile;

        /// <summary>
        /// Fired when the connection state changes.
        /// Always fired on the main thread via EditorApplication.delayCall.
        /// </summary>
        public event Action<ConnectionState>? OnConnectionStateChanged;

        /// <summary>
        /// Current connection state.
        /// </summary>
        public ConnectionState State { get; private set; } = ConnectionState.Checking;

        /// <summary>
        /// The discovered agent API base URL (e.g., "http://127.0.0.1:8797/v1").
        /// Null if agent URL has not been discovered.
        /// </summary>
        public string? AgentUrl { get; private set; }

        /// <summary>
        /// The agent version returned from the health check.
        /// Null if health check has not been performed or failed.
        /// </summary>
        public string? AgentVersion { get; private set; }

        /// <summary>
        /// The workspace configuration for the current project.
        /// Null if not connected or project is not a workspace.
        /// </summary>
        public WorkspaceConfiguration? WorkspaceConfig { get; private set; }

        /// <summary>
        /// The path context for converting between path types.
        /// Null if not connected, if the project is not a workspace, or if the path
        /// context could not be created (for example, due to an invalid workspace
        /// configuration or project path).
        /// </summary>
        public PathContext? PathContext { get; private set; }

        /// <summary>
        /// Attempts to discover the agent URL by reading the port file.
        /// </summary>
        /// <returns>The discovered URL, or null if discovery failed.</returns>
        public string? DiscoverAgentUrl()
        {
            var portFile = PortFilePath;

            if (!File.Exists(portFile))
            {
                DvLog.Warning($"Port file not found: {portFile}");
                return null;
            }

            try
            {
                var content = File.ReadAllText(portFile).Trim();
                if (!int.TryParse(content, out var port))
                {
                    DvLog.Warning($"Invalid port file content: {content}");
                    return null;
                }

                if (port < 1 || port > 65535)
                {
                    DvLog.Warning($"Port number out of valid range (1-65535): {port}");
                    return null;
                }

                return $"http://127.0.0.1:{port}";
            }
            catch (Exception ex)
            {
                DvLog.Error($"Failed to read port file: {ex.Message}", ex: ex);
                return null;
            }
        }

        /// <summary>
        /// The API client for communicating with the agent.
        /// Null if not connected.
        /// </summary>
        public IAgentApiClient? ApiClient => _apiClient;

        /// <summary>
        /// Creates an API client for the given URL.
        /// </summary>
        private IAgentApiClient CreateApiClient(string baseUrl, TimeSpan timeout)
        {
            if (_apiClientFactory != null)
            {
                return _apiClientFactory(baseUrl, timeout);
            }
            return new AgentApiClient(baseUrl, timeout);
        }

        /// <summary>
        /// Performs a health check against the agent API.
        /// Requires AgentUrl to be set (call DiscoverAgentUrl first or set it directly).
        /// </summary>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>
        /// <c>true</c> if the agent is healthy and responding;
        /// <c>false</c> if <see cref="AgentUrl"/> is not set or the health check fails.
        /// </returns>
        public async Task<bool> CheckAgentHealthAsync(CancellationToken ct = default)
        {
            if (_apiClient == null)
            {
                DvLog.Warning("Cannot check health: API client is not initialized");
                return false;
            }

            try
            {
                var response = await _apiClient.GetHealthAsync(ct);
                AgentVersion = response.VarVersion;
                return true;
            }
            catch (DiversionApiException ex)
            {
                DvLog.Error($"Agent health check failed: {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                DvLog.Error($"Unexpected error during health check: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Attempts to connect to the Diversion agent and determine the connection state.
        /// This is the main entry point for checking connection status.
        /// Thread-safe: only one connection attempt runs at a time.
        /// </summary>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The resulting connection state.</returns>
        public async Task<ConnectionState> TryConnectAsync(CancellationToken ct = default)
        {
            // Link caller's token with dispose token for clean shutdown
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _disposeCts.Token);
            var linkedToken = linkedCts.Token;

            try
            {
                await _connectionLock.WaitAsync(linkedToken);
            }
            catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
            {
                // Dispose was called, exit gracefully
                return State;
            }

            var previousState = State;
            try
            {
                State = ConnectionState.Checking;

                // Step 1: Discover agent URL from port file
                AgentUrl = DiscoverAgentUrl();
                if (AgentUrl == null)
                {
                    ClearConnectionState();
                    State = ConnectionState.AgentNotRunning;
                    FireStateChangedIfNeeded(previousState);
                    return State;
                }

                // Step 2: Create or recreate API client if URL changed
                if (_apiClient == null || _apiClient.BaseUrl != AgentUrl)
                {
                    DisposeApiClient();
                    _apiClient = CreateApiClient(AgentUrl, TimeSpan.FromSeconds(ApiTimeoutSeconds));
                }
                
                // Step 3: Health check
                if (!await CheckAgentHealthAsync(linkedToken))
                {
                    ClearConnectionState();
                    State = ConnectionState.AgentNotRunning;
                    FireStateChangedIfNeeded(previousState);
                    return State;
                }

                // Step 4: Check if project is a workspace via API
                var projectRoot = DiversionPaths.ProjectRoot;
                var newWorkspaceConfig = await _apiClient.GetWorkspaceByPathAsync(projectRoot, ct);
                if (newWorkspaceConfig == null)
                {
                    ClearConnectionState();
                    State = ConnectionState.NotAWorkspace;
                    DvLog.Warning($"Project is not a workspace: {projectRoot}");
                    FireStateChangedIfNeeded(previousState);
                    return State;
                }

                // Step 5: Check for workspace configuration changes
                var newRepoId = newWorkspaceConfig.RepoID;
                var repoIdChanged = _cachedRepoId != null && _cachedRepoId != newRepoId;
                var workspacePathChanged = WorkspaceConfig?.Path != newWorkspaceConfig.Path;

                if (repoIdChanged)
                {
                    DvLog.Warning($"Workspace reinitialized: repo changed from {_cachedRepoId} to {newRepoId}");
                }

                // Update cached state
                _cachedRepoId = newRepoId;
                WorkspaceConfig = newWorkspaceConfig;

                // Step 6: Create PathContext if needed (skip on normal reconnection with no changes)
                if (PathContext == null || repoIdChanged || workspacePathChanged)
                {
                    PathContext = CreatePathContext(WorkspaceConfig, projectRoot);
                }

                State = ConnectionState.Connected;
                FireStateChangedIfNeeded(previousState);
                return State;
            }
            catch (DiversionApiException ex)
            {
                DvLog.Error($"API error during connection: {ex.Message}");
                ClearConnectionState();
                State = ConnectionState.AgentNotRunning;
                FireStateChangedIfNeeded(previousState);
                return State;
            }
            catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
            {
                // Dispose was called during operation, exit gracefully
                return State;
            }
            finally
            {
                // Release the semaphore unconditionally, handling potential races with Dispose().
                // A race exists between checking _disposed and calling Release(): Dispose() could
                // run in between, disposing the semaphore before we release it. Using try-catch
                // is safer than checking _disposed since the check itself is not atomic with Release().
                try
                {
                    _connectionLock.Release();
                }
                catch (ObjectDisposedException)
                {
                    // Semaphore was disposed by Dispose() during our operation - expected race condition
                }
                catch (SemaphoreFullException)
                {
                    // Semaphore already at max count (e.g., double-release) - safe to ignore
                }
            }
        }

        /// <summary>
        /// Disposes the current API client if it exists.
        /// </summary>
        private void DisposeApiClient()
        {
            _apiClient?.Dispose();
            _apiClient = null;
        }

        /// <summary>
        /// Clears all connection state including cached repo ID.
        /// Called when connection is lost or workspace becomes unavailable.
        /// </summary>
        private void ClearConnectionState()
        {
            DisposeApiClient();
            PathContext = null;
            WorkspaceConfig = null;
            _cachedRepoId = null;
        }

        /// <summary>
        /// Creates a PathContext from the workspace configuration and Unity project root.
        /// </summary>
        /// <param name="config">The workspace configuration.</param>
        /// <param name="unityProjectRoot">The Unity project root path.</param>
        /// <returns>The PathContext, or null if creation fails.</returns>
        private static PathContext? CreatePathContext(WorkspaceConfiguration config, string unityProjectRoot)
        {
            try
            {
                var workspaceRoot = AbsolutePath.FromNative(config.Path);
                var projectRoot = AbsolutePath.FromNative(unityProjectRoot);
                return new PathContext(workspaceRoot, projectRoot);
            }
            catch (Exception ex)
            {
                DvLog.Error($"Failed to create PathContext: {ex.Message}", ex: ex);
                return null;
            }
        }

        /// <summary>
        /// Fires the OnConnectionStateChanged event on the main thread if the state has changed.
        /// </summary>
        private void FireStateChangedIfNeeded(ConnectionState previousState)
        {
            if (State == previousState)
                return;

            // Capture state before delayCall. Use null-conditional inside the lambda
            // to handle potential race if event is unsubscribed between now and execution.
            var currentState = State;
            EditorApplication.delayCall += () => OnConnectionStateChanged?.Invoke(currentState);
        }


        /// <summary>
        /// Disposes resources used by this AgentConnection.
        /// Cancels any pending connection attempts before releasing resources.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            // Cancel pending operations first. In-flight TryConnectAsync calls will be unblocked
            // and may attempt to Release() the semaphore after we dispose it below. This race is
            // handled in TryConnectAsync's finally block by catching ObjectDisposedException.
            _disposeCts.Cancel();
            _disposeCts.Dispose();
            DisposeApiClient();
            _connectionLock.Dispose();
        }

    }
}
