#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Diversion.Editor.Api;
using Diversion.Editor.Api.AgentApi.Model;
using Diversion.Editor.Config;
using Diversion.Editor.Core.Paths;
using Diversion.Editor.Services;
using Diversion.Editor.Services.Logging;
using Diversion.Editor.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.VersionControl;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Diversion.Editor.Core
{
    /// <summary>
    /// Represents the current sync state of the workspace.
    /// </summary>
    public enum SyncState
    {
        /// <summary>No sync status available (not connected).</summary>
        Unknown,
        /// <summary>Actively syncing changes.</summary>
        Syncing,
        /// <summary>Sync is complete, workspace is up to date.</summary>
        Synced,
        /// <summary>Sync is paused.</summary>
        Paused
    }

    /// <summary>
    /// Editor activities that pause sync while they run.
    /// </summary>
    [Flags]
    internal enum SyncPauseOwner
    {
        None = 0,
        PlayMode = 1,
        Build = 2,
        Tests = 4,
    }

    /// <summary>
    /// Integrates Diversion with Unity's Version Control system.
    /// Makes Diversion appear in Edit > Project Settings > Version Control.
    /// Also serves as the main lifecycle manager for the plugin, handling connection state,
    /// workspace configuration, and editor event subscriptions.
    /// </summary>
    [VersionControl("Diversion")]
    public class DiversionVersionControlProvider : VersionControlObject
    {
        /// <summary>
        /// Called by Unity after the object is loaded/deserialized (including after domain reload).
        /// This is the reliable place to reinitialize after domain reload since OnActivate()
        /// is only called when the user first selects the VCS provider.
        /// </summary>
        private void OnEnable()
        {
            if (VersionControlSettings.mode != "Diversion")
                return;

            OnActivate();
        }

        // =====================================================================
        // POLLING INTERVALS & TIMEOUTS
        // =====================================================================
        //
        // Polling Architecture:
        // - StateRefreshIntervalSeconds: Main refresh loop in OnEditorUpdate(). Checks agent
        //   connection, workspace config, sync state, and journal changes.
        // - DiversionWindow has its own WindowRefreshIntervalSeconds (2s) for UI responsiveness.
        // - File status and potential clashes use cache TTLs to avoid redundant API calls.
        //
        // All intervals are in seconds unless noted. Not user-configurable to avoid
        // misconfiguration that could overload the agent or cause stale UI.
        // =====================================================================

        /// <summary>
        /// Main refresh loop interval. Checks agent connection, workspace config, sync state,
        /// and journal changes. Balance between responsiveness and API load.
        /// </summary>
        private const float StateRefreshIntervalSeconds = 5f;

        /// <summary>
        /// Minimum time between refresh operations. Prevents API spam from rapid UI interactions.
        /// Used in RefreshConnectionAsync() to debounce multiple refresh requests.
        /// </summary>
        private const float RefreshCooldownSeconds = 2f;

        /// <summary>
        /// Cache TTL for file statuses from agent. Prevents redundant GetAllFileStatusesAsync()
        /// calls when multiple components request file status in quick succession.
        /// </summary>
        private const float FileStatusCacheSeconds = 5f;

        /// <summary>
        /// Cache TTL for potential clashes from Core API. Longer interval because this hits
        /// the cloud backend, not the local agent. Matches UE plugin (SECONDS_TO_POLL_POTENTIAL_CLASHES).
        /// </summary>
        private const float PotentialClashesCacheSeconds = 60f;

        /// <summary>
        /// Timeout for the automatic sync pause/resume around play mode, builds and test runs.
        /// These calls block the editor, so this limits how long it can hang.
        /// </summary>
        private static readonly TimeSpan SyncPauseTimeout = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Delay before checking journal changes after reset. Gives agent time to sync.
        /// One-shot delay, not periodic. Used by PollForJournalChangeAfterDelayAsync().
        /// </summary>
        private const int PostResetJournalPollDelayMs = 1000;

        /// <summary>
        /// SessionState key to track if we've already fired the activated event this Unity session.
        /// Prevents duplicate events after domain reload.
        /// </summary>
        private const string SessionActivatedKey = "Diversion_SessionActivated";

        /// <summary>
        /// SessionState key holding the activities (SyncPauseOwner flags) that the plugin paused
        /// sync for and therefore owes a resume. Persisted across domain reloads, cleared on Unity
        /// restart. An owner is added only while sync runs or another owner already holds the
        /// pause, so a user's deliberate pause is never auto-resumed.
        /// </summary>
        internal const string SessionSyncPauseOwnersKey = "Diversion_SyncPauseOwners";

        /// <summary>
        /// SessionState key set from Test Runner RunStarted to RunFinished. Survives the domain
        /// reloads inside a test run.
        /// </summary>
        internal const string SessionTestRunActiveKey = "Diversion_TestRunActive";

        /// <summary>
        /// True from PrepareForBuild until the preprocess step, while BuildPipeline.isBuildingPlayer
        /// is still false. Static, not SessionState: if a step in between fails, the next domain
        /// reload clears it.
        /// </summary>
        internal static bool IsPreparingBuild;

        internal static SyncPauseOwner PauseOwners
        {
            get => (SyncPauseOwner)SessionState.GetInt(SessionSyncPauseOwnersKey, 0);
            set => SessionState.SetInt(SessionSyncPauseOwnersKey, (int)value);
        }

        // Singleton instance for static access
        private static DiversionVersionControlProvider? s_Instance;

        // Instance state
        // Threading: These fields are only accessed from Unity's main thread (Editor callbacks,
        // EditorApplication.update, async continuations via EditorApplication.delayCall).
        // No locking needed. See s_CacheLock comment below for the exception.
        private AgentConnection? _agentConnection;
        private WorkspaceConfiguration? _lastKnownWorkspaceConfig;
        private SyncState _syncState;
        private int? _lastJournalId;
        private double _lastRefreshTime;
        private bool _forceNextRefresh = true;
        private Dictionary<WorkspaceRelativePath, FileState>? _fileStatuses;
        private double _lastFileStatusRefreshTime;
        private bool _forceNextFileStatusRefresh = true;
        private bool _isRefreshingFileStatus;

        // Potential clashes state (from Core API, separate polling interval)
        // Threading: _potentialClashesCache uses s_CacheLock because UpdatePotentialClashesForFile
        // is public and could be called from external code. Other fields follow main-thread-only model.
        private Dictionary<WorkspaceRelativePath, List<PotentialClashInfo>>? _potentialClashesCache;
        private double _lastPotentialClashesRefreshTime;
        private bool _forceNextPotentialClashesRefresh = true;
        private bool _isRefreshingPotentialClashes;
        private CoreApiClient? _coreApiClient;

        /// <summary>
        /// Event fired when the provider is activated (user selects Diversion as VCS).
        /// </summary>
        public static event Action? OnProviderActivated;

        /// <summary>
        /// Event fired when the provider is deactivated (user switches away from Diversion VCS).
        /// </summary>
        public static event Action? OnProviderDeactivated;

        /// <summary>
        /// Event fired when workspace configuration changes.
        /// </summary>
        public static event Action<WorkspaceConfiguration?>? OnWorkspaceConfigChanged;

        /// <summary>
        /// Event fired when connection state changes.
        /// </summary>
        public static event Action<ConnectionState>? OnConnectionStateChanged;

        /// <summary>
        /// Event fired when sync state changes.
        /// </summary>
        public static event Action<SyncState>? OnSyncStateChanged;

        /// <summary>
        /// Event fired when file statuses change.
        /// </summary>
        public static event Action<IReadOnlyDictionary<WorkspaceRelativePath, FileState>?>? OnFileStatusChanged;

        /// <summary>
        /// Event fired when potential clashes cache changes.
        /// </summary>
        public static event Action<IReadOnlyDictionary<WorkspaceRelativePath, List<PotentialClashInfo>>?>? OnPotentialClashesChanged;

        /// <summary>
        /// The current workspace configuration, or null if not connected.
        /// Uses the workspace config from the agent connection.
        /// </summary>
        public static WorkspaceConfiguration? WorkspaceConfig =>
            s_Instance?._agentConnection?.WorkspaceConfig;

        /// <summary>
        /// The path context for converting between path types.
        /// Null if not connected or project is not a workspace.
        /// </summary>
        public static PathContext? PathContext =>
            s_Instance?._agentConnection?.PathContext;

        /// <summary>
        /// The agent connection instance.
        /// </summary>
        public static AgentConnection? AgentConnection => s_Instance?._agentConnection;

        /// <summary>
        /// Whether the provider has been initialized. False when Unity fails to recognize
        /// the VCS provider (e.g., starting without Library folder).
        /// </summary>
        public static bool IsInitialized => s_Instance?._agentConnection != null;

        /// <summary>
        /// Current connection state.
        /// </summary>
        public static ConnectionState ConnectionState =>
            s_Instance?._agentConnection?.State ?? ConnectionState.AgentNotRunning;

        /// <summary>
        /// Whether the plugin is fully initialized and connected.
        /// </summary>
        public static bool IsConnected =>
            s_Instance?._agentConnection?.State == ConnectionState.Connected;

        /// <summary>
        /// Current sync state.
        /// </summary>
        public static SyncState SyncState => s_Instance?._syncState ?? SyncState.Unknown;

        /// <summary>
        /// Current file statuses as a dictionary keyed by workspace-relative path.
        /// </summary>
        public static IReadOnlyDictionary<WorkspaceRelativePath, FileState>? FileStatuses =>
            s_Instance?._fileStatuses;

        /// <summary>
        /// Gets the state of a specific file by its workspace-relative path.
        /// Returns a merged FileState including both change type and potential clashes.
        /// Returns null if file has no local changes AND no potential clashes.
        /// </summary>
        /// <param name="wsPath">The workspace-relative path of the file.</param>
        /// <returns>The file state with merged data, or null if unchanged with no clashes.</returns>
        public static FileState? GetFileState(WorkspaceRelativePath wsPath)
        {
            var changeType = FileChangeType.Unchanged;
            if (s_Instance?._fileStatuses?.TryGetValue(wsPath, out var status) == true)
            {
                changeType = status.ChangeType;
            }

            List<PotentialClashInfo>? clashes = null;
            if (s_Instance != null)
            {
                lock (s_CacheLock)
                {
                    s_Instance._potentialClashesCache?.TryGetValue(wsPath, out clashes);
                }
            }

            // Return null only if no local changes AND no potential clashes
            if (changeType == FileChangeType.Unchanged && (clashes == null || clashes.Count == 0))
            {
                return null;
            }

            return new FileState(wsPath, changeType, clashes);
        }

        /// <summary>
        /// Gets the change type of a specific file by its workspace-relative path.
        /// Returns Unchanged if file is not in the change set.
        /// </summary>
        /// <param name="wsPath">The workspace-relative path of the file.</param>
        /// <returns>The change type of the file.</returns>
        public static FileChangeType GetFileChangeType(WorkspaceRelativePath wsPath)
        {
            return GetFileState(wsPath)?.ChangeType ?? FileChangeType.Unchanged;
        }

        /// <summary>
        /// Checks potential clashes for a single specific file by calling the Core API directly.
        /// This is called when opening an asset to get fresh clash data (bypasses the periodic cache).
        /// Uses the file's directory as prefix with recurse=false to minimize API response size.
        /// </summary>
        /// <param name="wsPath">The workspace-relative path of the file.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>List of potential clashes for the file, or null if none found or check failed.</returns>
        public static async Task<IReadOnlyList<PotentialClashInfo>?> CheckPotentialClashesForSingleFileAsync(
            WorkspaceRelativePath wsPath,
            CancellationToken ct = default)
        {
            if (s_Instance == null || !IsConnected)
                return null;

            var workspaceConfig = WorkspaceConfig;
            if (workspaceConfig == null)
                return null;

            var repoId = workspaceConfig.RepoID;
            var workspaceId = workspaceConfig.WorkspaceID;
            if (string.IsNullOrEmpty(repoId) || string.IsNullOrEmpty(workspaceId))
                return null;

            var coreClient = s_Instance.GetOrCreateCoreApiClient();
            if (coreClient == null)
                return null;

            try
            {
                // Extract directory from file path (like UE's GetPathsCommonPrefixes)
                // The API expects directory prefixes, not file paths
                // Use recurse=false for specific file queries (matches UE behavior)
                var directoryPath = Path.GetDirectoryName(wsPath.Value)?.Replace('\\', '/') ?? "";
                var result = await coreClient.GetPotentialClashesAsync(
                    repoId,
                    workspaceId,
                    paths: new List<string> { directoryPath },
                    recurse: false,
                    ct: ct);

                // Look up the specific file in the results
                if (result != null && result.TryGetValue(wsPath, out var clashes) && clashes.Count > 0)
                {
                    return clashes;
                }

                return null;
            }
            catch (Exception ex)
            {
                DvLog.Error($"Failed to check potential clashes for {wsPath.Value}: {ex.Message}", ex: ex);
                return null;
            }
        }

        // Lock object for thread-safe cache updates
        private static readonly object s_CacheLock = new object();

        /// <summary>
        /// Updates the potential clashes cache for a specific file with fresh data.
        /// Called after force-checking a single file to keep cache in sync.
        /// Thread-safe.
        /// </summary>
        /// <param name="wsPath">The workspace-relative path of the file.</param>
        /// <param name="clashes">The fresh clash data, or null/empty to indicate no clashes for this file.</param>
        public static void UpdatePotentialClashesForFile(WorkspaceRelativePath wsPath, IReadOnlyList<PotentialClashInfo>? clashes)
        {
            if (s_Instance == null)
                return;

            bool changed = false;
            lock (s_CacheLock)
            {
                var cache = s_Instance._potentialClashesCache;
                if (cache == null)
                {
                    cache = new Dictionary<WorkspaceRelativePath, List<PotentialClashInfo>>();
                    s_Instance._potentialClashesCache = cache;
                }

                if (clashes == null || clashes.Count == 0)
                {
                    // No clashes for this file - remove its entry from the cache
                    changed = cache.Remove(wsPath);
                }
                else
                {
                    // Update this file's clash data in the cache
                    cache[wsPath] = clashes.ToList();
                    changed = true;
                }
            }

            if (changed)
            {
                EditorApplication.delayCall += () => OnPotentialClashesChanged?.Invoke(s_Instance?._potentialClashesCache);
            }
        }

        /// <summary>
        /// Gets or creates the Core API client.
        /// </summary>
        private CoreApiClient? GetOrCreateCoreApiClient()
        {
            if (_coreApiClient == null && ConnectionState == ConnectionState.Connected)
            {
                _coreApiClient = new CoreApiClient(DiversionConfig.Instance.CoreApiUrl);
            }
            return _coreApiClient;
        }

        /// <summary>
        /// Called when the provider is activated (user selects Diversion as VCS).
        /// Also called from OnEnable after domain reload.
        /// </summary>
        public override void OnActivate()
        {
            // Guard against duplicate initialization (makes this method idempotent)
            if (_agentConnection != null)
                return;

            DvLog.Info("Version Control Provider activated");
            s_Instance = this;

            // Create agent connection
            _agentConnection = new AgentConnection();

            // Set the static agent client resolver so CoreApiClient always uses the
            // latest agent connection (handles agent restarts on different ports).
            CoreApiClient.AgentClientResolver = () => _agentConnection?.ApiClient;

            // Subscribe to agent connection events
            _agentConnection.OnConnectionStateChanged += HandleConnectionStateChanged;

            // Subscribe to editor events
            EditorApplication.update += OnEditorUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.quitting += OnEditorQuitting;
            TestRunSyncPause.Register();

            // Enable Project window overlay
            ProjectWindowOverlay.Enable();

            // Subscribe to command service events
            CommitService.OnCommitCreated += HandleCommitCreated;
            ResetService.OnResetCompleted += HandleResetCompleted;
            ResetService.OnResetFailed += HandleResetFailed;

            // Unity keeps private fields across a domain reload, so without this the refresh
            // cooldown can skip the first connection check after the reload.
            _forceNextRefresh = true;

            // Initial connection attempt - notify listeners after it completes
            FireAndForget(InitializeAsync(), "Provider initialization");
        }

        private async System.Threading.Tasks.Task InitializeAsync()
        {
            try
            {
                await RefreshConnectionAsync();
            }
            catch (Exception ex)
            {
                DvLog.Error($"Failed to refresh connection during initialization: {ex}", ex: ex);
            }
            finally
            {
                // Fire event so UI can refresh state even if initial connection fails
                OnProviderActivated?.Invoke();

                // Fire analytics session activated event (once per Unity session)
                if (!SessionState.GetBool(SessionActivatedKey, false))
                {
                    SessionState.SetBool(SessionActivatedKey, true);
                    AnalyticsService.Track(AnalyticsEventType.SessionActivated);
                }
            }
        }

        /// <summary>
        /// Called when the provider is deactivated (user switches away from Diversion VCS).
        /// </summary>
        public override void OnDeactivate()
        {
            DvLog.Info("Version Control Provider deactivated");

            // Fire analytics session deactivated event and clear session state
            if (SessionState.GetBool(SessionActivatedKey, false))
            {
                // Use immediate: true since EditorApplication.delayCall may not execute during shutdown
                AnalyticsService.Track(AnalyticsEventType.SessionDeactivated, immediate: true);
                SessionState.SetBool(SessionActivatedKey, false);
            }

            // Notify listeners before cleanup
            OnProviderDeactivated?.Invoke();

            Cleanup();
        }

        /// <summary>
        /// Refresh the version control status.
        /// </summary>
        public override void Refresh()
        {
            FireAndForget(RefreshConnectionAsync(), "Manual refresh");
        }

        /// <summary>
        /// Returns whether the provider is connected and ready.
        /// </summary>
        public override bool isConnected => IsConnected;

        /// <summary>
        /// Refreshes all plugin state atomically: connection, workspace config, sync status.
        /// Has a cooldown to prevent rapid refreshes.
        /// </summary>
        public static async System.Threading.Tasks.Task RefreshConnectionAsync()
        {
            DvLog.Debug($"RefreshConnectionAsync: s_Instance={s_Instance != null}, agentConnection={s_Instance?._agentConnection != null}");

            // Ensure provider is instantiated and activated (handles startup timing issues
            // when Unity shows "Unknown version control plugin: Diversion")
            if (s_Instance == null)
            {
                if (VersionControlSettings.mode != "Diversion")
                    return;
                s_Instance = ScriptableObject.CreateInstance<DiversionVersionControlProvider>();
            }
            if (s_Instance._agentConnection == null)
            {
                s_Instance.OnActivate();
                return; // OnActivate calls InitializeAsync which handles the initial connection
            }

            // Cooldown to prevent rapid refreshes (skipped when force flag is set)
            if (!s_Instance._forceNextRefresh)
            {
                var timeSinceLastRefresh = EditorApplication.timeSinceStartup - s_Instance._lastRefreshTime;
                if (timeSinceLastRefresh < RefreshCooldownSeconds)
                    return;
            }
            s_Instance._forceNextRefresh = false;
            s_Instance._lastRefreshTime = EditorApplication.timeSinceStartup;

            // Step 1: Check connection and fetch workspace config
            await s_Instance._agentConnection.TryConnectAsync();

            // Step 2: If not connected, clear all state and fire events
            if (s_Instance._agentConnection.State != ConnectionState.Connected)
            {
                SetSyncState(SyncState.Unknown);
                CheckWorkspaceConfigChanged();
                // Clear file status and potential clashes when disconnected
                // Force flags ensure a full refresh on reconnect
                SetFileStatuses(null);
                s_Instance._forceNextFileStatusRefresh = true;
                SetPotentialClashes(null);
                s_Instance._forceNextPotentialClashesRefresh = true;
                return;
            }

            // Step 3: Check workspace config changes
            CheckWorkspaceConfigChanged();

            // Step 4: Fetch sync status (only if connected with valid workspace)
            await RefreshSyncStateAsync();

            // Must run even when sync is not paused: this is the only place that clears a debt the
            // user already settled by resuming in the Desktop App.
            if (ResumeOwedSync(SyncPauseOwner.None))
                await RefreshSyncStateAsync();

            // The provider can be torn down while the calls above are in flight.
            if (s_Instance == null)
                return;

            // When sync is paused, only poll sync state to detect when it becomes unpaused.
            // Skip all other agent API calls as they return errors when paused.
            if (s_Instance._syncState == SyncState.Paused)
                return;

            // Step 5: Check journal ID and refresh assets if changed
            await RefreshJournalIdAsync();

            // Step 6: Fetch file status from Agent API (local, every ~5s)
            await RefreshFileStatusAsync();

            // Step 7: Fetch potential clashes from Core API (cloud, every 60s)
            await RefreshPotentialClashesAsync();
        }

        /// <summary>
        /// Refreshes sync state from the agent.
        /// Called as part of the atomic refresh cycle.
        /// </summary>
        private static async System.Threading.Tasks.Task RefreshSyncStateAsync()
        {
            if (s_Instance == null)
                return;

            var apiClient = s_Instance._agentConnection?.ApiClient;
            var workspaceConfig = s_Instance._agentConnection?.WorkspaceConfig;

            if (apiClient == null || workspaceConfig == null)
            {
                SetSyncState(SyncState.Unknown);
                return;
            }

            var repoId = workspaceConfig.RepoID;
            var workspaceId = workspaceConfig.WorkspaceID;

            if (string.IsNullOrEmpty(repoId) || string.IsNullOrEmpty(workspaceId))
            {
                SetSyncState(SyncState.Unknown);
                return;
            }

            // Fetch sync status and convert to enum
            var syncStatus = await apiClient.GetSyncStatusAsync(repoId, workspaceId);
            var newState = ToSyncState(syncStatus);
            SetSyncState(newState);
        }

        /// <summary>
        /// Refreshes journal ID from the agent and triggers asset refresh if changed.
        /// Called as part of the atomic refresh cycle.
        /// </summary>
        private static async System.Threading.Tasks.Task RefreshJournalIdAsync()
        {
            if (s_Instance == null)
                return;

            var apiClient = s_Instance._agentConnection?.ApiClient;
            var workspaceConfig = s_Instance._agentConnection?.WorkspaceConfig;
            if (apiClient == null || workspaceConfig == null)
                return;

            var repoId = workspaceConfig.RepoID;
            var workspaceId = workspaceConfig.WorkspaceID;
            if (string.IsNullOrEmpty(repoId) || string.IsNullOrEmpty(workspaceId))
                return;

            var journalId = await apiClient.GetJournalIdAsync(repoId, workspaceId);
            CheckJournalIdChanged(journalId);
        }

        /// <summary>
        /// Converts API sync status to SyncState enum.
        /// </summary>
        private static SyncState ToSyncState(WorkspaceSyncStatus? status)
        {
            if (status == null)
                return SyncState.Unknown;
            if (status.IsPaused)
                return SyncState.Paused;
            if (status.IsSyncComplete)
                return SyncState.Synced;
            return SyncState.Syncing;
        }

        /// <summary>
        /// Sets sync state and fires event if changed.
        /// </summary>
        private static void SetSyncState(SyncState newState)
        {
            if (s_Instance == null)
                return;

            var prevState = s_Instance._syncState;
            if (prevState == newState)
                return;

            s_Instance._syncState = newState;
            EditorApplication.delayCall += () => OnSyncStateChanged?.Invoke(newState);
        }

        /// <summary>
        /// Checks if the journal ID has changed and triggers an asset refresh if so.
        /// The journal ID increments whenever changes are synced to the workspace,
        /// so this ensures Unity reloads files after the agent syncs changes.
        /// </summary>
        private static void CheckJournalIdChanged(int? newJournalId)
        {
            if (s_Instance == null)
                return;

            // Skip if journal ID is null (request failed or unknown)
            if (newJournalId == null)
                return;

            var previousJournalId = s_Instance._lastJournalId;

            // If this is the first time we get a journal ID, just store it and skip refresh
            if (previousJournalId == null)
            {
                s_Instance._lastJournalId = newJournalId;
                return;
            }

            // Skip if no change
            if (previousJournalId == newJournalId)
                return;

            // Update tracked journal ID
            s_Instance._lastJournalId = newJournalId;

            // Journal ID changed - agent synced new files, force refresh Unity's asset database
            // Skip during play mode to avoid disrupting gameplay and potential errors
            if (EditorApplication.isPlaying)
            {
                DvLog.Info($"Journal ID changed to {newJournalId}, deferring asset refresh until play mode exits");
                return;
            }

            DvLog.Info($"Journal ID changed to {newJournalId}, refreshing assets");
            EditorApplication.delayCall += () =>
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

                // Reload open scenes if setting is enabled
                if (DiversionSettings.instance.AutoReloadScene)
                {
                    ReloadOpenScenes();
                }
            };
        }

        /// <summary>
        /// Reloads all currently open scenes without prompting.
        /// </summary>
        private static void ReloadOpenScenes()
        {
            var sceneCount = SceneManager.sceneCount;
            if (sceneCount == 0)
                return;

            // Check for unsaved changes and prompt user to save.
            // Batch mode: never reload scenes without a user, so answer "cancel".
            if (!DiversionUI.SaveCurrentModifiedScenesIfUserWantsTo(batchModeResult: false))
            {
                DvLog.Info("Scene reload cancelled");
                return;
            }

            // Collect scene paths before reloading (scene objects become invalid after reload)
            var scenePaths = new List<string>();
            var activeScenePath = SceneManager.GetActiveScene().path;

            for (int i = 0; i < sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!string.IsNullOrEmpty(scene.path))
                {
                    scenePaths.Add(scene.path);
                }
            }

            if (scenePaths.Count == 0)
                return;

            DvLog.Info($"Reloading {scenePaths.Count} open scene(s)");

            // Reload the first scene as Single to replace current scenes
            EditorSceneManager.OpenScene(scenePaths[0], OpenSceneMode.Single);

            // Load remaining scenes additively
            for (int i = 1; i < scenePaths.Count; i++)
            {
                EditorSceneManager.OpenScene(scenePaths[i], OpenSceneMode.Additive);
            }

            // Restore the active scene if it wasn't the first one
            if (!string.IsNullOrEmpty(activeScenePath) && activeScenePath != scenePaths[0])
            {
                var activeScene = SceneManager.GetSceneByPath(activeScenePath);
                if (activeScene.IsValid())
                {
                    SceneManager.SetActiveScene(activeScene);
                }
            }
        }

        /// <summary>
        /// Polls for journal ID changes after a delay.
        /// Used after reset operations to detect when the agent has synced the changes.
        /// </summary>
        private static async System.Threading.Tasks.Task PollForJournalChangeAfterDelayAsync(int delayMs = 1000)
        {
            if (s_Instance == null)
                return;

            var apiClient = s_Instance._agentConnection?.ApiClient;
            var workspaceConfig = s_Instance._agentConnection?.WorkspaceConfig;
            if (apiClient == null || workspaceConfig == null)
                return;

            var repoId = workspaceConfig.RepoID;
            var workspaceId = workspaceConfig.WorkspaceID;
            if (string.IsNullOrEmpty(repoId) || string.IsNullOrEmpty(workspaceId))
                return;

            // Wait for the agent to process the reset
            await System.Threading.Tasks.Task.Delay(delayMs);

            // Fetch journal ID and check if it changed
            var journalId = await apiClient.GetJournalIdAsync(repoId, workspaceId);
            CheckJournalIdChanged(journalId);
        }

        /// <summary>
        /// Refreshes file status from the agent.
        /// Called as part of the atomic refresh cycle.
        /// </summary>
        private static async System.Threading.Tasks.Task RefreshFileStatusAsync()
        {
            if (s_Instance == null)
                return;

            // Check cache validity (5 second TTL, skipped when force flag is set)
            if (!s_Instance._forceNextFileStatusRefresh)
            {
                var timeSinceLastRefresh = EditorApplication.timeSinceStartup - s_Instance._lastFileStatusRefreshTime;
                if (timeSinceLastRefresh < FileStatusCacheSeconds)
                    return;
            }

            // Prevent concurrent refresh operations (preserve force flag so it takes effect next call)
            if (s_Instance._isRefreshingFileStatus)
                return;

            s_Instance._forceNextFileStatusRefresh = false;

            s_Instance._isRefreshingFileStatus = true;
            s_Instance._lastFileStatusRefreshTime = EditorApplication.timeSinceStartup;

            try
            {
                var apiClient = s_Instance._agentConnection?.ApiClient;
                var workspaceConfig = s_Instance._agentConnection?.WorkspaceConfig;
                if (apiClient == null || workspaceConfig == null)
                {
                    SetFileStatuses(null);
                    return;
                }

                var repoId = workspaceConfig.RepoID;
                var workspaceId = workspaceConfig.WorkspaceID;
                if (string.IsNullOrEmpty(repoId) || string.IsNullOrEmpty(workspaceId))
                {
                    SetFileStatuses(null);
                    return;
                }

                // Fetch all file statuses (handles pagination internally)
                var newStatuses = await apiClient.GetAllFileStatusesAsync(repoId, workspaceId);
                SetFileStatuses(newStatuses);
            }
            finally
            {
                if (s_Instance != null)
                    s_Instance._isRefreshingFileStatus = false;
            }
        }

        /// <summary>
        /// Sets file statuses and fires event if changed.
        /// </summary>
        private static void SetFileStatuses(Dictionary<WorkspaceRelativePath, FileState>? newStatuses)
        {
            if (s_Instance == null)
                return;

            var prevStatuses = s_Instance._fileStatuses;

            if (!HasFileStatusesChanged(prevStatuses, newStatuses))
                return;

            s_Instance._fileStatuses = newStatuses;
            EditorApplication.delayCall += () => OnFileStatusChanged?.Invoke(newStatuses);
        }

        /// <summary>
        /// Efficiently compares two file status dictionaries for changes.
        /// Returns true if there are any differences between them.
        /// </summary>
        /// <remarks>
        /// TODO: For very large repos (100k+ files), consider optimizations:
        /// - Object pooling for FileState to reduce GC pressure
        /// - Reuse dictionary and update in-place instead of creating new
        /// - Store content hash/version from API for O(1) change detection
        /// </remarks>
        private static bool HasFileStatusesChanged(
            Dictionary<WorkspaceRelativePath, FileState>? prev,
            Dictionary<WorkspaceRelativePath, FileState>? next)
        {
            // Both null -> no change
            if (prev == null && next == null)
                return false;

            // One null, other not -> changed
            if (prev == null || next == null)
                return true;

            // Different counts -> changed
            if (prev.Count != next.Count)
                return true;

            // Same count: check if all keys exist with same ChangeType
            foreach (var kvp in next)
            {
                if (!prev.TryGetValue(kvp.Key, out var prevState))
                    return true; // New path appeared

                if (prevState.ChangeType != kvp.Value.ChangeType)
                    return true; // ChangeType differs
            }

            return false;
        }

        /// <summary>
        /// Forces a refresh of file status, bypassing the cache.
        /// </summary>
        public static async System.Threading.Tasks.Task ForceRefreshFileStatusAsync()
        {
            if (s_Instance == null)
                return;

            s_Instance._forceNextFileStatusRefresh = true;
            await RefreshFileStatusAsync();
        }

        /// <summary>
        /// Clears the file status cache.
        /// </summary>
        public static void ClearFileStatusCache()
        {
            if (s_Instance == null)
                return;

            s_Instance._fileStatuses = null;
            s_Instance._forceNextFileStatusRefresh = true;
        }

        /// <summary>
        /// Sets force flags so the next RefreshConnectionAsync() bypasses all cooldowns and cache TTLs,
        /// performing a full refresh including potential clashes.
        /// Call before RefreshConnectionAsync() for manual refresh (e.g. user clicks refresh button).
        /// </summary>
        public static void ForceNextRefresh()
        {
            if (s_Instance == null)
                return;

            s_Instance._forceNextRefresh = true;
            s_Instance._forceNextFileStatusRefresh = true;
            s_Instance._forceNextPotentialClashesRefresh = true;
        }

        /// <summary>
        /// Refreshes potential clashes from the Core API.
        /// Uses a separate, longer polling interval (60s) since this calls the cloud backend.
        /// </summary>
        private static async System.Threading.Tasks.Task RefreshPotentialClashesAsync()
        {
            if (s_Instance == null)
                return;

            // Check cache validity (60 second TTL, skipped when force flag is set)
            if (!s_Instance._forceNextPotentialClashesRefresh)
            {
                var timeSinceLastRefresh = EditorApplication.timeSinceStartup - s_Instance._lastPotentialClashesRefreshTime;
                if (timeSinceLastRefresh < PotentialClashesCacheSeconds)
                    return;
            }

            // Prevent concurrent refresh operations (preserve force flag so it takes effect next call)
            if (s_Instance._isRefreshingPotentialClashes)
                return;

            s_Instance._forceNextPotentialClashesRefresh = false;

            s_Instance._isRefreshingPotentialClashes = true;
            s_Instance._lastPotentialClashesRefreshTime = EditorApplication.timeSinceStartup;

            try
            {
                var workspaceConfig = WorkspaceConfig;
                if (workspaceConfig == null)
                {
                    SetPotentialClashes(null);
                    return;
                }

                var repoId = workspaceConfig.RepoID;
                var workspaceId = workspaceConfig.WorkspaceID;
                if (string.IsNullOrEmpty(repoId) || string.IsNullOrEmpty(workspaceId))
                {
                    SetPotentialClashes(null);
                    return;
                }

                var coreClient = s_Instance.GetOrCreateCoreApiClient();
                if (coreClient == null)
                {
                    SetPotentialClashes(null);
                    return;
                }

                DvLog.Info("Refreshing potential clashes from Core API...");
                // Fetch all potential clashes for the entire repo (recurse: true)
                var newClashes = await coreClient.GetPotentialClashesAsync(repoId, workspaceId, recurse: true);
                SetPotentialClashes(newClashes);
            }
            catch (Exception ex)
            {
                DvLog.Error($"Failed to refresh potential clashes: {ex.Message}", ex: ex);
            }
            finally
            {
                s_Instance._isRefreshingPotentialClashes = false;
            }
        }

        /// <summary>
        /// Sets potential clashes and fires event if changed.
        /// </summary>
        private static void SetPotentialClashes(Dictionary<WorkspaceRelativePath, List<PotentialClashInfo>>? newClashes)
        {
            if (s_Instance == null)
                return;

            // Protect read and write of _potentialClashesCache with the same lock
            lock (s_CacheLock)
            {
                var prevClashes = s_Instance._potentialClashesCache;

                if (!HasPotentialClashesChanged(prevClashes, newClashes))
                    return;

                s_Instance._potentialClashesCache = newClashes;
            }
            EditorApplication.delayCall += () => OnPotentialClashesChanged?.Invoke(newClashes);
        }

        /// <summary>
        /// Compares two potential clashes dictionaries for changes.
        /// </summary>
        private static bool HasPotentialClashesChanged(
            Dictionary<WorkspaceRelativePath, List<PotentialClashInfo>>? prev,
            Dictionary<WorkspaceRelativePath, List<PotentialClashInfo>>? next)
        {
            if (prev == null && next == null)
                return false;

            if (prev == null || next == null)
                return true;

            if (prev.Count != next.Count)
                return true;

            foreach (var kvp in next)
            {
                if (!prev.TryGetValue(kvp.Key, out var prevClashes))
                    return true;

                if (prevClashes.Count != kvp.Value.Count)
                    return true;

                // Compare actual clash content, not just counts.
                // Without this, swapping user A for user B on the same file
                // would go undetected since the count stays the same.
                var prevSet = new HashSet<(string Email, string WorkspaceId, string BranchName)>(
                    prevClashes.Select(c => (c.Email, c.WorkspaceId, c.BranchName)));
                foreach (var clash in kvp.Value)
                {
                    if (!prevSet.Contains((clash.Email, clash.WorkspaceId, clash.BranchName)))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Checks if the workspace configuration has changed and fires the event if so.
        /// The workspace config is fetched by AgentConnection.TryConnectAsync via the agent API client.
        /// </summary>
        private static void CheckWorkspaceConfigChanged()
        {
            if (s_Instance == null)
                return;

            var currentConfig = s_Instance._agentConnection?.WorkspaceConfig;
            var previousConfig = s_Instance._lastKnownWorkspaceConfig;

            if (HasConfigChanged(previousConfig, currentConfig))
            {
                s_Instance._lastKnownWorkspaceConfig = currentConfig;
                FireWorkspaceConfigChanged(currentConfig);
            }
        }

        private void HandleConnectionStateChanged(ConnectionState state)
        {
            OnConnectionStateChanged?.Invoke(state);

            // Workspace config is already fetched by TryConnectAsync, just check if it changed
            CheckWorkspaceConfigChanged();
        }

        /// <summary>
        /// Handles successful commit by notifying the agent and refreshing file status.
        /// </summary>
        private static void HandleCommitCreated(string commitId)
        {
            if (s_Instance == null)
                return;

            var workspaceConfig = WorkspaceConfig;
            var apiClient = s_Instance._agentConnection?.ApiClient;
            if (workspaceConfig == null || apiClient == null)
                return;

            var repoId = workspaceConfig.RepoID;
            var workspaceId = workspaceConfig.WorkspaceID;

            DvLog.Info($"Commit {commitId} created, notifying agent and refreshing file status");

            async System.Threading.Tasks.Task NotifyAndRefreshAsync()
            {
                await apiClient.NotifySyncRequiredAsync(repoId, workspaceId);
                await ForceRefreshFileStatusAsync();
            }
            FireAndForget(NotifyAndRefreshAsync(), "Post-commit sync notify and refresh");
        }

        /// <summary>
        /// Handles successful reset by notifying the agent, refreshing file status, and polling for asset changes.
        /// </summary>
        private static void HandleResetCompleted(int fileCount)
        {
            if (s_Instance == null)
                return;

            var workspaceConfig = WorkspaceConfig;
            var apiClient = s_Instance._agentConnection?.ApiClient;
            if (workspaceConfig == null || apiClient == null)
                return;

            var repoId = workspaceConfig.RepoID;
            var workspaceId = workspaceConfig.WorkspaceID;

            DvLog.Info($"Reset completed ({fileCount} files), notifying agent and refreshing file status");

            async System.Threading.Tasks.Task NotifyRefreshAndPollAsync()
            {
                await apiClient.NotifySyncRequiredAsync(repoId, workspaceId);
                await ForceRefreshFileStatusAsync();
                // Poll for journal changes after a delay to give the agent time to sync the reset
                await PollForJournalChangeAfterDelayAsync(PostResetJournalPollDelayMs);
            }
            FireAndForget(NotifyRefreshAndPollAsync(), "Post-reset sync notify and refresh");
        }

        /// <summary>
        /// Handles failed reset by logging the error.
        /// </summary>
        private static void HandleResetFailed(Exception ex)
        {
            DvLog.Error($"Reset failed: {ex.Message}", ex: ex);
        }

        private void OnEditorUpdate()
        {
            // Keep refreshing while a resume is owed: the retry that pays it lives in this cycle.
            if (!DiversionSettings.instance.AutoRefreshState
                && PauseOwners == SyncPauseOwner.None)
                return;

            var timeSinceLastRefresh = EditorApplication.timeSinceStartup - _lastRefreshTime;

            if (timeSinceLastRefresh >= StateRefreshIntervalSeconds)
            {
                // Don't block the editor - fire and forget with exception handling
                FireAndForget(RefreshConnectionAsync(), "Periodic connection refresh");
            }
        }

        /// <summary>
        /// Records the owner after a pause attempt. Returns true if it was recorded. Records nothing
        /// when sync was already paused and no owner holds the pause: then the user paused it, and
        /// we must not resume it later. A failed attempt is recorded, because the pause may still
        /// land and resuming a running sync is a harmless no-op.
        /// </summary>
        internal static bool RecordPauseIntent(SyncPauseOwner owner, SyncCommandResult pauseResult)
        {
            if (pauseResult == SyncCommandResult.AlreadyInState && PauseOwners == SyncPauseOwner.None)
                return false;

            PauseOwners |= owner;
            return true;
        }

        /// <summary>
        /// Whether an owed resume should run now. Never while an activity that pauses sync is
        /// running, which would defeat its pause. The auto-pause settings are not a condition: a
        /// pause the plugin took must be resumed even if the user turns the setting off first.
        /// </summary>
        internal static bool ShouldResumeOwedSync(SyncPauseOwner owners, SyncPauseOwner runningActivities)
        {
            return owners != SyncPauseOwner.None && runningActivities == SyncPauseOwner.None;
        }

        private static SyncPauseOwner RunningPauseActivities()
        {
            var running = SyncPauseOwner.None;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                running |= SyncPauseOwner.PlayMode;
            if (BuildPipeline.isBuildingPlayer || IsPreparingBuild)
                running |= SyncPauseOwner.Build;
            if (SessionState.GetBool(SessionTestRunActiveKey, false))
                running |= SyncPauseOwner.Tests;
            return running;
        }

        /// <summary>
        /// True only when the provider has already found that the agent is down. The CLI would
        /// then wait for the agent and use the whole timeout. While the connection is still
        /// being checked (batch mode right after load), the CLI runs.
        /// </summary>
        private static bool IsAgentKnownDown()
        {
            return s_Instance?._agentConnection?.State == ConnectionState.AgentNotRunning;
        }

        /// <summary>
        /// Pauses sync for the activity and blocks until the CLI exits or the timeout ends.
        /// On failure the activity runs with sync on.
        /// </summary>
        private static void PauseSyncFor(SyncPauseOwner owner)
        {
            if (IsAgentKnownDown())
            {
                DvLog.Warning($"Diversion agent is not running, cannot pause sync for {owner}", showToUser: true);
                return;
            }

            var result = WorkspaceSyncCli.Pause(DiversionPaths.ProjectRoot, SyncPauseTimeout);
            if (!RecordPauseIntent(owner, result))
            {
                DvLog.Debug($"Sync already paused, or the project is not in a workspace; skipping pause for {owner}");
                return;
            }

            // Batch mode often exits without a later editor update, so the resume must not wait for one.
            EditorApplication.quitting -= ResumeOwedSyncOnQuit;
            EditorApplication.quitting += ResumeOwedSyncOnQuit;

            if (result == SyncCommandResult.Failed)
            {
                DvLog.Warning($"Could not confirm the sync pause for {owner}; sync may still be on", showToUser: true);
                return;
            }

            DvLog.Info($"Paused sync for {owner}", showToUser: true);
            SetSyncState(SyncState.Paused);
            if (owner == SyncPauseOwner.PlayMode)
            {
                AnalyticsService.Track(AnalyticsEventType.PlayModeSyncStateChanged, new Dictionary<string, object>
                {
                    { "action", "paused" }
                });
            }
        }

        /// <summary>
        /// Pauses sync before a build or a test run. Build hooks load in every project, so this
        /// checks that Diversion is the selected VCS.
        /// </summary>
        internal static void PauseSyncForBuildOrTests(SyncPauseOwner owner)
        {
            if (VersionControlSettings.mode == "Diversion"
                && DiversionSettings.instance.AutoPauseSyncDuringBuildsAndTests)
                PauseSyncFor(owner);
        }

        /// <summary>
        /// Resumes an owed sync if no activity that pauses sync still runs, ignoring the one that
        /// just finished. Blocks until the CLI exits or the timeout ends. Returns true if a resume
        /// was owed and is now paid; on failure the refresh loop retries.
        /// </summary>
        private static bool ResumeOwedSync(SyncPauseOwner finished)
        {
            var owners = PauseOwners;
            if (!ShouldResumeOwedSync(owners, RunningPauseActivities() & ~finished))
                return false;

            if (IsAgentKnownDown())
            {
                DvLog.Debug($"Diversion agent is not running, resume for {owners} waits for it");
                return false;
            }

            var result = WorkspaceSyncCli.Resume(DiversionPaths.ProjectRoot, SyncPauseTimeout);
            if (result == SyncCommandResult.Failed)
            {
                DvLog.Warning($"Failed to resume sync paused for {owners}, will retry", showToUser: true);
                return false;
            }

            PauseOwners = SyncPauseOwner.None;
            if (result == SyncCommandResult.Done)
                DvLog.Info($"Resumed sync paused for {owners}", showToUser: true);
            else
                DvLog.Debug($"Sync paused for {owners} was already running again");
            if ((owners & SyncPauseOwner.PlayMode) != 0)
            {
                AnalyticsService.Track(AnalyticsEventType.PlayModeSyncStateChanged, new Dictionary<string, object>
                {
                    { "action", "resumed" }
                });
            }
            return true;
        }

        /// <summary>
        /// Resumes an owed sync after an activity ends, then refreshes the sync state shown in the UI.
        /// </summary>
        internal static void ResumeSyncAfter(SyncPauseOwner finished)
        {
            if (ResumeOwedSync(finished) && s_Instance != null)
            {
                s_Instance._forceNextRefresh = true;
                FireAndForget(RefreshConnectionAsync(), "Post-resume connection refresh");
            }
        }

        private static void ResumeOwedSyncOnQuit()
        {
            // Every activity ends with the editor, so none of them should hold back the resume.
            ResumeOwedSync(finished: ~SyncPauseOwner.None);
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            try
            {
                if (state == PlayModeStateChange.ExitingEditMode)
                {
                    if (DiversionSettings.instance.AutoPauseSyncInPlaymode)
                        PauseSyncFor(SyncPauseOwner.PlayMode);
                }
                // Deliberately not gated on AutoPauseSyncInPlaymode: a pause we already took out is
                // still ours to release, even if the user turned the setting off during play mode.
                else if (state == PlayModeStateChange.EnteredEditMode)
                {
                    ResumeSyncAfter(SyncPauseOwner.PlayMode);
                }
            }
            catch (Exception ex)
            {
                DvLog.Error($"Play mode state change handler failed: {ex.Message}", ex: ex);
            }
        }

        private void OnEditorQuitting()
        {
            DvLog.Info("Editor quitting, cleaning up.");

            // The quitting handler PauseSyncFor adds is lost on a domain reload, but the owners are
            // not, so resume here too. Remove that handler first, so a failing resume runs once.
            EditorApplication.quitting -= ResumeOwedSyncOnQuit;
            ResumeOwedSyncOnQuit();

            // Fire analytics session deactivated event and clear session state
            // Use immediate: true since EditorApplication.delayCall may not execute during shutdown
            if (SessionState.GetBool(SessionActivatedKey, false))
            {
                AnalyticsService.Track(AnalyticsEventType.SessionDeactivated, immediate: true);
                SessionState.SetBool(SessionActivatedKey, false);
            }

            Cleanup();
        }

        private void Cleanup()
        {
            // Disable Project window overlay
            ProjectWindowOverlay.Disable();

            // Unsubscribe from command service events
            CommitService.OnCommitCreated -= HandleCommitCreated;
            ResetService.OnResetCompleted -= HandleResetCompleted;
            ResetService.OnResetFailed -= HandleResetFailed;

            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.quitting -= OnEditorQuitting;
            TestRunSyncPause.Unregister();

            CoreApiClient.AgentClientResolver = null;

            if (_agentConnection != null)
            {
                _agentConnection.OnConnectionStateChanged -= HandleConnectionStateChanged;
                _agentConnection.Dispose();
                _agentConnection = null;
            }

            if (_coreApiClient != null)
            {
                _coreApiClient.Dispose();
                _coreApiClient = null;
            }

            _lastKnownWorkspaceConfig = null;
            _syncState = SyncState.Unknown;
            _lastJournalId = null;
            _fileStatuses = null;
            _lastFileStatusRefreshTime = 0;
            _isRefreshingFileStatus = false;
            _potentialClashesCache = null;
            _lastPotentialClashesRefreshTime = 0;
            _isRefreshingPotentialClashes = false;

            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }

        private static bool HasConfigChanged(
            WorkspaceConfiguration? previous,
            WorkspaceConfiguration? current)
        {
            if (previous == null && current == null)
                return false;
            if (previous == null || current == null)
                return true;

            return previous.WorkspaceID != current.WorkspaceID ||
                   previous.RepoID != current.RepoID ||
                   previous.BranchName != current.BranchName ||
                   previous.CommitID != current.CommitID ||
                   previous.Paused != current.Paused;
        }

        private static void FireWorkspaceConfigChanged(WorkspaceConfiguration? config)
        {
            // Fire on main thread via delayCall
            EditorApplication.delayCall += () => OnWorkspaceConfigChanged?.Invoke(config);
        }

        /// <summary>
        /// Executes an async task without awaiting, but logs any exceptions.
        /// Use this instead of discarding with _ = to ensure errors are visible.
        /// </summary>
        private static async void FireAndForget(System.Threading.Tasks.Task task, string operationName)
        {
            try
            {
                await task;
            }
            catch (Exception ex)
            {
                DvLog.Error($"{operationName} failed: {ex.Message}", ex: ex);
            }
        }
    }
}
