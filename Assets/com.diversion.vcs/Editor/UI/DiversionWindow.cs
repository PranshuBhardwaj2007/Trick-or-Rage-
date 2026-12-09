#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Diversion.Editor.Api;
using Diversion.Editor.Api.AgentApi.Model;
using Diversion.Editor.Core;
using Diversion.Editor.Core.Paths;
using Diversion.Editor.Services;
using Diversion.Editor.Services.Logging;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Diversion.Editor.UI
{
    /// <summary>
    /// Main Diversion window accessible via Window > Diversion.
    /// Displays connection status, branch info, sync state, file list, and commit UI.
    /// </summary>
    public class DiversionWindow : EditorWindow
    {
        // Cached UI elements - views
        private VisualElement? _root;
        private VisualElement? _notInstalledView;
        private VisualElement? _notSelectedView;
        private VisualElement? _notConnectedView;
        private VisualElement? _notWorkspaceView;
        private VisualElement? _loadingView;
        private VisualElement? _mainView;
        private Label? _branchName;
        private Label? _syncLabel;

        // Cached UI elements - file list and commit
        private ScrollView? _changesList;
        private Toggle? _selectAllToggle;
        private Label? _changesCount;
        private TextField? _commitMessage;
        private Button? _commitBtn;
        private Button? _resetSelectedBtn;
        private Button? _resetAllBtn;
        private VisualElement? _emptyState;
        private Button? _viewInDesktopBtn;

        // State
        private readonly HashSet<WorkspaceRelativePath> _selectedPaths = new();
        private VisualTreeAsset? _fileListItemTemplate;
        private bool _isCommitting;
        private bool _isResetting;
        private bool _isRefreshing;
        private ViewState _currentViewState = ViewState.Loading;

        [MenuItem("Window/Diversion Connect")]
        public static void ShowWindow()
        {
            var window = GetWindow<DiversionWindow>();
            window.titleContent = new GUIContent("Diversion Connect");
            window.minSize = new Vector2(320, 400);
        }

        private void OnEnable()
        {
            // Subscribe to provider events
            DiversionVersionControlProvider.OnProviderActivated += OnProviderActivated;
            DiversionVersionControlProvider.OnProviderDeactivated += OnProviderDeactivated;
            DiversionVersionControlProvider.OnConnectionStateChanged += OnConnectionStateChanged;
            DiversionVersionControlProvider.OnWorkspaceConfigChanged += OnWorkspaceConfigChanged;
            DiversionVersionControlProvider.OnSyncStateChanged += OnSyncStateChanged;
            DiversionVersionControlProvider.OnFileStatusChanged += OnFileStatusChanged;
            DiversionVersionControlProvider.OnPotentialClashesChanged += OnPotentialClashesChanged;
        }

        private void OnDisable()
        {
            // Unsubscribe from events
            DiversionVersionControlProvider.OnProviderActivated -= OnProviderActivated;
            DiversionVersionControlProvider.OnProviderDeactivated -= OnProviderDeactivated;
            DiversionVersionControlProvider.OnConnectionStateChanged -= OnConnectionStateChanged;
            DiversionVersionControlProvider.OnWorkspaceConfigChanged -= OnWorkspaceConfigChanged;
            DiversionVersionControlProvider.OnSyncStateChanged -= OnSyncStateChanged;
            DiversionVersionControlProvider.OnFileStatusChanged -= OnFileStatusChanged;
            DiversionVersionControlProvider.OnPotentialClashesChanged -= OnPotentialClashesChanged;
        }

        private void OnFocus()
        {
            // If the "not installed" view is showing, re-check on focus so the window
            // recovers automatically once Diversion is installed while it stayed open.
            if (_currentViewState == ViewState.NotInstalled && DiversionPaths.IsDiversionInstalled())
            {
                RefreshUI();
            }
        }

        private void CreateGUI()
        {
            _root = rootVisualElement;

            // Load UXML template
            var visualTree = Resources.Load<VisualTreeAsset>("DiversionWindow");
            if (visualTree == null)
            {
                DvLog.Error("Failed to load DiversionWindow.uxml");
                ShowFallbackUI();
                return;
            }
            visualTree.CloneTree(_root);

            // Load stylesheet
            var styleSheet = Resources.Load<StyleSheet>("Styles/DiversionStyles");
            if (styleSheet != null)
            {
                _root.styleSheets.Add(styleSheet);
            }

            // Load logo
            var logoImage = _root.Q<Image>("diversion-logo");
            var logoTexture = Resources.Load<Texture2D>("diversion_logo");
            if (logoImage != null && logoTexture != null)
            {
                logoImage.image = logoTexture;
            }

            // Cache element references
            CacheElementReferences();

            // Setup event handlers
            SetupEventHandlers();

            // Initial refresh
            RefreshUI();

            // Schedule a repaint to fix DPI scaling mismatch that can occur when
            // the window is created on a monitor with different scale factor
            EditorApplication.delayCall += Repaint;
        }

        private void ShowFallbackUI()
        {
            if (_root == null) return;

            var label = new Label("Failed to load Diversion UI.\nPlease check the console for errors.");
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.flexGrow = 1;
            _root.Add(label);
        }

        private void CacheElementReferences()
        {
            if (_root == null) return;

            // View containers
            _notInstalledView = _root.Q<VisualElement>("not-installed-view");
            _notSelectedView = _root.Q<VisualElement>("not-selected-view");
            _notConnectedView = _root.Q<VisualElement>("not-connected-view");
            _notWorkspaceView = _root.Q<VisualElement>("not-workspace-view");
            _loadingView = _root.Q<VisualElement>("loading-view");
            _mainView = _root.Q<VisualElement>("main-view");
            _branchName = _root.Q<Label>("branch-name");
            _syncLabel = _root.Q<Label>("sync-label");

            // File list and commit UI
            _changesList = _root.Q<ScrollView>("changes-list");
            _selectAllToggle = _root.Q<Toggle>("select-all-toggle");
            _changesCount = _root.Q<Label>("changes-count");
            _emptyState = _root.Q<VisualElement>("empty-state");
            _commitMessage = _root.Q<TextField>("commit-message");
            _commitBtn = _root.Q<Button>("commit-btn");
            _resetSelectedBtn = _root.Q<Button>("reset-selected-btn");
            _resetAllBtn = _root.Q<Button>("reset-all-btn");
            _viewInDesktopBtn = _root.Q<Button>("view-in-desktop-btn");
        }

        private void SetupEventHandlers()
        {
            if (_root == null) return;

            // Toolbar buttons
            _root.Q<Button>("refresh-button")?.RegisterCallback<ClickEvent>(_ => OnRefreshClicked());
            _root.Q<Button>("settings-button")?.RegisterCallback<ClickEvent>(_ => OpenSettings());

            // Connection view buttons
            var connectAccountBtn = _root.Q<Button>("connect-account-btn");
            connectAccountBtn?.RegisterCallback<ClickEvent>(_ => DiversionUtils.OpenLoginPage());
            connectAccountBtn?.SetLinkCursor();

            var quickstartLinkBtn = _root.Q<Button>("quickstart-link-btn");
            quickstartLinkBtn?.RegisterCallback<ClickEvent>(_ => DiversionUtils.OpenQuickstartPage());
            quickstartLinkBtn?.SetLinkCursor();

            _root.Q<Button>("select-provider-btn")?.RegisterCallback<ClickEvent>(_ => OpenVersionControlSettings());
            _root.Q<Button>("open-diversion-btn")?.RegisterCallback<ClickEvent>(_ => DiversionUtils.OpenDashboardInDesktop());
            _root.Q<Button>("install-diversion-btn")?.RegisterCallback<ClickEvent>(_ => DiversionUtils.OpenQuickstartPage());
            _root.Q<Button>("retry-connection-btn")?.RegisterCallback<ClickEvent>(_ => OnRefreshClicked());
            _root.Q<Button>("setup-workspace-btn")?.RegisterCallback<ClickEvent>(_ => DiversionUtils.OpenDashboardInDesktop());

            // File list and commit UI event handlers
            _selectAllToggle?.RegisterValueChangedCallback(OnSelectAllChanged);
            _commitBtn?.RegisterCallback<ClickEvent>(OnCommitClicked);
            _resetSelectedBtn?.RegisterCallback<ClickEvent>(OnResetSelectedClicked);
            _resetAllBtn?.RegisterCallback<ClickEvent>(OnResetAllClicked);
            _viewInDesktopBtn?.RegisterCallback<ClickEvent>(_ => OpenCurrentWorkspaceInDesktop());
            _commitMessage?.RegisterValueChangedCallback(_ => UpdateButtonStates());
        }

        private void OnProviderActivated()
        {
            // Provider just activated - do a full UI refresh
            RefreshUI();
        }

        private void OnProviderDeactivated()
        {
            // Provider deactivated (user switched away from Diversion VCS)
            UpdateChangesDisplay(null);
            // Keep the not-installed view (and focus-based recovery) when Diversion
            // is absent locally, rather than masking it with provider-selection messaging.
            if (!ShowIfNotInstalled())
                ShowView(ViewState.NotSelected);
            Repaint();
        }

        private void OnConnectionStateChanged(ConnectionState state)
        {
            UpdateViewState(state);

            // When connected, populate branch and sync info (file list will come via OnFileStatusChanged)
            if (state == ConnectionState.Connected)
            {
                UpdateBranchDisplay(DiversionVersionControlProvider.WorkspaceConfig);
                UpdateSyncDisplay(DiversionVersionControlProvider.SyncState);
            }
            // When disconnected, clear the file list
            else
            {
                UpdateChangesDisplay(null);
            }

            Repaint();
        }

        private void OnWorkspaceConfigChanged(WorkspaceConfiguration? config)
        {
            UpdateBranchDisplay(config);
            Repaint();
        }

        private void OnSyncStateChanged(SyncState state)
        {
            UpdateSyncDisplay(state);
            Repaint();
        }

        private async void OnRefreshClicked()
        {
            if (_isRefreshing)
            {
                DvLog.Info("Refresh already in progress, please wait...", showToUser: true);
                return;
            }

            if (ShowIfNotInstalled())
                return;

            // Check if Diversion is selected as VCS provider
            if (VersionControlSettings.mode != "Diversion")
            {
                DvLog.Info("Diversion is not selected as the version control provider. Select it in Edit > Project Settings > Version Control.", showToUser: true);
                ShowView(ViewState.NotSelected);
                return;
            }

            _isRefreshing = true;
            ShowView(ViewState.Loading);

            try
            {
                // Force flags bypass all cooldowns/TTLs so manual refresh always performs a full refresh
                DiversionVersionControlProvider.ForceNextRefresh();
                await DiversionVersionControlProvider.RefreshConnectionAsync();
            }
            catch (Exception ex)
            {
                DvLog.Error($"Refresh failed: {ex.Message}", ex: ex);
            }
            finally
            {
                _isRefreshing = false;
                RefreshUI();
            }
        }

        private void RefreshUI()
        {
            if (ShowIfNotInstalled())
                return;

            // Check if Diversion is selected as VCS provider
            if (VersionControlSettings.mode != "Diversion")
            {
                ShowView(ViewState.NotSelected);
                return;
            }

            // If provider not initialized, trigger initialization and show loading
            if (!DiversionVersionControlProvider.IsInitialized)
            {
                ShowView(ViewState.Loading);
                TriggerRefreshConnection();
                return;
            }

            var state = DiversionVersionControlProvider.ConnectionState;
            UpdateViewState(state);

            if (state == ConnectionState.Connected)
            {
                UpdateBranchDisplay(DiversionVersionControlProvider.WorkspaceConfig);
                UpdateSyncDisplay(DiversionVersionControlProvider.SyncState);
                UpdateChangesDisplay(DiversionVersionControlProvider.FileStatuses);
            }
        }

        private async void TriggerRefreshConnection()
        {
            if (ShowIfNotInstalled())
                return;

            // Check if Diversion is selected as VCS provider
            if (VersionControlSettings.mode != "Diversion")
            {
                DvLog.Info("Diversion is not selected as the version control provider. Select it in Edit > Project Settings > Version Control.", showToUser: true);
                ShowView(ViewState.NotSelected);
                return;
            }

            try
            {
                await DiversionVersionControlProvider.RefreshConnectionAsync();
                DvLog.Info($"Connection initialized: {DiversionVersionControlProvider.ConnectionState}", showToUser: true);
            }
            catch (Exception ex)
            {
                DvLog.Error($"Failed to initialize connection: {ex.Message}", showToUser: true, ex: ex);
            }
        }

        private enum ViewState
        {
            Loading,
            NotInstalled,
            NotSelected,
            NotConnected,
            NotWorkspace,
            Main
        }

        private void UpdateViewState(ConnectionState state)
        {
            if (ShowIfNotInstalled())
                return;

            switch (state)
            {
                case ConnectionState.Checking:
                    ShowView(ViewState.Loading);
                    break;
                case ConnectionState.AgentNotRunning:
                    ShowView(ViewState.NotConnected);
                    break;
                case ConnectionState.NotAWorkspace:
                    ShowView(ViewState.NotWorkspace);
                    break;
                case ConnectionState.Connected:
                    ShowView(ViewState.Main);
                    break;
            }
        }

        private bool ShowIfNotInstalled()
        {
            if (DiversionPaths.IsDiversionInstalled())
                return false;
            ShowView(ViewState.NotInstalled);
            return true;
        }

        private void ShowView(ViewState state)
        {
            if (_loadingView == null || _notInstalledView == null || _notSelectedView == null ||
                _notConnectedView == null || _notWorkspaceView == null || _mainView == null)
                return;

            _currentViewState = state;

            _loadingView.SetDisplay(state == ViewState.Loading);
            _notInstalledView.SetDisplay(state == ViewState.NotInstalled);
            _notSelectedView.SetDisplay(state == ViewState.NotSelected);
            _notConnectedView.SetDisplay(state == ViewState.NotConnected);
            _notWorkspaceView.SetDisplay(state == ViewState.NotWorkspace);
            _mainView.SetDisplay(state == ViewState.Main);
            _root?.Q<VisualElement>("status-info")?.SetDisplay(state == ViewState.Main);
        }

        private void UpdateBranchDisplay(WorkspaceConfiguration? config)
        {
            if (_branchName == null)
                return;

            _branchName.text = config?.BranchName ?? "Unknown";
        }

        private void UpdateSyncDisplay(SyncState state)
        {
            if (_syncLabel == null)
                return;

            // Remove all state classes
            _syncLabel.RemoveFromClassList("sync-label--synced");
            _syncLabel.RemoveFromClassList("sync-label--syncing");
            _syncLabel.RemoveFromClassList("sync-label--paused");
            _syncLabel.RemoveFromClassList("sync-label--error");

            switch (state)
            {
                case SyncState.Synced:
                    _syncLabel.text = "Synced";
                    _syncLabel.AddToClassList("sync-label--synced");
                    break;
                case SyncState.Syncing:
                    _syncLabel.text = "Syncing...";
                    _syncLabel.AddToClassList("sync-label--syncing");
                    break;
                case SyncState.Paused:
                    _syncLabel.text = "Paused";
                    _syncLabel.AddToClassList("sync-label--paused");
                    break;
                case SyncState.Unknown:
                default:
                    _syncLabel.text = "Unknown";
                    break;
            }
        }

        private void OpenSettings()
        {
            SettingsService.OpenProjectSettings("Project/Version Control");
        }

        private void OpenVersionControlSettings()
        {
            DvLog.Info("Opening Version Control settings. Select 'Diversion' from the Mode dropdown.", showToUser: true);
            SettingsService.OpenProjectSettings("Project/Version Control");
        }

        private void OpenCurrentWorkspaceInDesktop()
        {
            var config = DiversionVersionControlProvider.WorkspaceConfig;
            if (config != null)
            {
                DiversionUtils.OpenWorkspaceInDesktop(config.RepoID, config.WorkspaceID);
            }
            else
            {
                DiversionUtils.OpenDashboardInDesktop();
            }
        }

        #region File List and Commit UI

        private void OnFileStatusChanged(IReadOnlyDictionary<WorkspaceRelativePath, FileState>? statuses)
        {
            UpdateChangesDisplay(statuses);
            // Force repaint to ensure UI updates are visible
            Repaint();
        }

        private void OnPotentialClashesChanged(IReadOnlyDictionary<WorkspaceRelativePath, List<PotentialClashInfo>>? clashes)
        {
            // Update only clash badges to preserve scroll position and selection
            if (_changesList == null)
                return;

            foreach (var item in _changesList.Children())
            {
                var container = item.Q<VisualElement>("file-list-item") ?? item;
                var pathLabel = container.Q<Label>("file-path");
                if (pathLabel == null)
                    continue;

                var wsPath = new WorkspaceRelativePath(pathLabel.text);
                var fileState = DiversionVersionControlProvider.GetFileState(wsPath);
                UpdateClashBadge(container, fileState);
            }

            Repaint();
        }

        private void UpdateChangesDisplay(IReadOnlyDictionary<WorkspaceRelativePath, FileState>? statuses)
        {
            if (_changesList == null || _emptyState == null || _changesCount == null)
                return;

            // Clear existing items but preserve selections for files that still exist
            _changesList.Clear();

            // Remove selections for files that no longer exist
            if (statuses == null)
            {
                _selectedPaths.Clear();
            }
            else
            {
                _selectedPaths.RemoveWhere(path => !statuses.ContainsKey(path));
            }

            // Check if there are any changes
            if (statuses == null || statuses.Count == 0)
            {
                _changesList.SetDisplay(false);
                _emptyState.SetDisplay(true);
                // null indicates error/not loaded, 0 means no changes
                _changesCount.text = statuses == null ? "" : "(0 files)";
                UpdateButtonStates();
                UpdateSelectAllToggleState();
                return;
            }

            // Show file list, hide empty state
            _changesList.SetDisplay(true);
            _emptyState.SetDisplay(false);
            _changesCount.text = $"({statuses.Count} file{(statuses.Count == 1 ? "" : "s")})";

            // Create file list items (sorted by path)
            foreach (var kvp in statuses.OrderBy(x => x.Key.Value))
            {
                // Get merged file state (includes potential clashes)
                var fileState = DiversionVersionControlProvider.GetFileState(kvp.Key) ?? kvp.Value;
                var item = CreateFileListItem(kvp.Key, fileState);
                if (item != null)
                {
                    _changesList.Add(item);
                }
            }

            UpdateButtonStates();
            UpdateSelectAllToggleState();
        }

        private VisualElement? CreateFileListItem(WorkspaceRelativePath wsPath, FileState fileState)
        {
            // Load template if not cached
            if (_fileListItemTemplate == null)
            {
                _fileListItemTemplate = Resources.Load<VisualTreeAsset>("FileListItem");
                if (_fileListItemTemplate == null)
                {
                    DvLog.Error("Failed to load FileListItem.uxml");
                    return null;
                }
            }

            // Clone template
            var item = _fileListItemTemplate.CloneTree();
            var container = item.Q<VisualElement>("file-list-item");
            if (container == null)
            {
                container = item;
            }

            // Set file path
            var pathLabel = container.Q<Label>("file-path");
            if (pathLabel != null)
            {
                pathLabel.text = wsPath.Value;
            }

            // Set file status
            var statusLabel = container.Q<Label>("file-status");
            if (statusLabel != null)
            {
                // Remove default class
                statusLabel.RemoveFromClassList("file-status--modified");

                switch (fileState.ChangeType)
                {
                    case FileChangeType.Added:
                        statusLabel.text = "Added";
                        statusLabel.AddToClassList("file-status--added");
                        break;
                    case FileChangeType.Modified:
                        statusLabel.text = "Modified";
                        statusLabel.AddToClassList("file-status--modified");
                        break;
                    case FileChangeType.Deleted:
                        statusLabel.text = "Deleted";
                        statusLabel.AddToClassList("file-status--deleted");
                        break;
                    case FileChangeType.Moved:
                        statusLabel.text = "Moved";
                        statusLabel.AddToClassList("file-status--moved");
                        break;
                    default:
                        statusLabel.text = "Unknown";
                        break;
                }
            }

            UpdateClashBadge(container, fileState);

            // Wire up checkbox and restore selection state
            var checkbox = container.Q<Toggle>("file-checkbox");
            if (checkbox != null)
            {
                // Restore previous selection state
                if (_selectedPaths.Contains(wsPath))
                {
                    checkbox.SetValueWithoutNotify(true);
                }
                checkbox.RegisterValueChangedCallback(evt => OnFileCheckboxChanged(wsPath, evt.newValue));
            }

            // Wire up click on the item to select in Project window
            container.RegisterCallback<ClickEvent>(evt =>
            {
                // Only handle clicks on the item itself, not the checkbox
                if (evt.target is Toggle)
                    return;

                OnFileItemClicked(wsPath);
            });

            return container;
        }

        private static void UpdateClashBadge(VisualElement container, FileState? fileState)
        {
            var existing = container.Q<Label>("clash-status");
            if (fileState?.HasPotentialClashes == true)
            {
                var tooltip = BuildClashTooltip(fileState.PotentialClashes!);
                if (existing != null)
                {
                    existing.tooltip = tooltip;
                }
                else
                {
                    var clashLabel = new Label("Soft Locked") { name = "clash-status" };
                    clashLabel.AddToClassList("file-status");
                    clashLabel.AddToClassList("file-status--clash");
                    clashLabel.tooltip = tooltip;
                    container.Add(clashLabel);
                }
            }
            else
            {
                existing?.RemoveFromHierarchy();
            }
        }

        private static string BuildClashTooltip(IReadOnlyList<PotentialClashInfo> clashes)
        {
            // Group by user+branch to show workspace count per combination
            var grouped = clashes
                .GroupBy(c => (c.DisplayName, c.BranchName))
                .Select(g =>
                {
                    var name = g.Key.DisplayName;
                    var branch = g.Key.BranchName;
                    var wsCount = g.Select(c => c.WorkspaceId).Distinct().Count();
                    var parts = new List<string>();
                    if (!string.IsNullOrEmpty(branch))
                        parts.Add(branch);
                    if (wsCount > 1)
                        parts.Add($"{wsCount} workspaces");
                    var detail = parts.Count > 0 ? $" ({string.Join(", ", parts)})" : "";
                    return $"{name}{detail}";
                })
                .ToList();

            if (grouped.Count == 1)
                return $"Soft locked: {grouped[0]} is editing this file";

            var names = string.Join(", ", grouped.Take(3));
            if (grouped.Count > 3)
                names += $", +{grouped.Count - 3} more";
            return $"Soft locked: {names} are editing this file";
        }

        private void OnSelectAllChanged(ChangeEvent<bool> evt)
        {
            if (_changesList == null)
                return;

            // Update all checkboxes
            var checkboxes = _changesList.Query<Toggle>("file-checkbox").ToList();
            foreach (var checkbox in checkboxes)
            {
                checkbox.SetValueWithoutNotify(evt.newValue);
            }

            // Update selected paths
            _selectedPaths.Clear();
            if (evt.newValue)
            {
                var fileStatuses = DiversionVersionControlProvider.FileStatuses;
                if (fileStatuses != null)
                {
                    foreach (var path in fileStatuses.Keys)
                    {
                        _selectedPaths.Add(path);
                    }
                }
            }

            UpdateButtonStates();
        }

        private void OnFileCheckboxChanged(WorkspaceRelativePath wsPath, bool selected)
        {
            if (selected)
            {
                _selectedPaths.Add(wsPath);
            }
            else
            {
                _selectedPaths.Remove(wsPath);
            }

            UpdateSelectAllToggleState();
            UpdateButtonStates();
        }

        private void UpdateSelectAllToggleState()
        {
            if (_selectAllToggle == null)
                return;

            var fileStatuses = DiversionVersionControlProvider.FileStatuses;
            var totalCount = fileStatuses?.Count ?? 0;

            if (totalCount == 0)
            {
                _selectAllToggle.SetValueWithoutNotify(false);
            }
            else if (_selectedPaths.Count == totalCount)
            {
                _selectAllToggle.SetValueWithoutNotify(true);
            }
            else
            {
                _selectAllToggle.SetValueWithoutNotify(false);
            }
        }

        private void UpdateButtonStates()
        {
            var hasSelection = _selectedPaths.Count > 0;
            var hasAnyChanges = (DiversionVersionControlProvider.FileStatuses?.Count ?? 0) > 0;
            var isBusy = _isCommitting || _isResetting;

            // Update commit button
            if (_commitBtn != null && _commitMessage != null)
            {
                var hasMessage = !string.IsNullOrWhiteSpace(_commitMessage.value);
                _commitBtn.SetEnabled(hasSelection && hasMessage && !isBusy);
                _commitBtn.text = hasSelection
                    ? $"Commit ({_selectedPaths.Count})"
                    : "Commit";
            }

            // Update reset selected button
            if (_resetSelectedBtn != null)
            {
                _resetSelectedBtn.SetEnabled(hasSelection && !isBusy);
            }

            // Update reset all button
            if (_resetAllBtn != null)
            {
                _resetAllBtn.SetEnabled(hasAnyChanges && !isBusy);
            }
        }

        private async void OnCommitClicked(ClickEvent evt)
        {
            if (_isCommitting || _isResetting || _selectedPaths.Count == 0 || _commitMessage == null)
                return;

            var message = _commitMessage.value?.Trim() ?? "";
            if (string.IsNullOrEmpty(message))
                return;

            var workspaceConfig = DiversionVersionControlProvider.WorkspaceConfig;
            if (workspaceConfig == null)
                return;

            _isCommitting = true;
            UpdateButtonStates();

            try
            {
                using var service = new CommitService();
                var selectedPaths = _selectedPaths.Select(p => p.Value).ToHashSet();
                var allChangedPaths = DiversionVersionControlProvider.FileStatuses?.Keys
                    .Select(p => p.Value).ToList() ?? new List<string>();
                var paths = CommitService.PathsForCommit(selectedPaths, allChangedPaths);
                await service.CommitAsync(
                    workspaceConfig.RepoID,
                    workspaceConfig.WorkspaceID,
                    message,
                    paths);

                // Clear state on success
                _commitMessage.value = "";
                _selectedPaths.Clear();
            }
            catch (DiversionApiException ex)
            {
                var (errorTitle, errorMessage) = CommitService.GetUserFriendlyError(ex);
                DiversionUI.DisplayErrorDialog(errorTitle, errorMessage, "OK");
            }
            catch (Exception ex)
            {
                DiversionUI.DisplayErrorDialog(
                    "Commit Failed",
                    $"An unexpected error occurred: {ex.Message}",
                    "OK");
            }
            finally
            {
                _isCommitting = false;
                UpdateButtonStates();
            }
        }

        private async void OnResetSelectedClicked(ClickEvent evt)
        {
            if (_isResetting || _isCommitting || _selectedPaths.Count == 0)
                return;

            var workspaceConfig = DiversionVersionControlProvider.WorkspaceConfig;
            if (workspaceConfig == null)
                return;

            var fileCount = _selectedPaths.Count;
            var confirm = DiversionUI.DisplayDialog(
                "Reset Files",
                $"Are you sure you want to reset {fileCount} selected file(s)? This will discard your changes.",
                "Reset",
                "Cancel",
                batchModeResult: false); // never discard changes without a user

            if (!confirm)
                return;

            _isResetting = true;
            UpdateButtonStates();

            try
            {
                using var service = new ResetService();
                var paths = _selectedPaths.Select(p => p.Value).ToList();
                await service.ResetAsync(
                    workspaceConfig.RepoID,
                    workspaceConfig.WorkspaceID,
                    paths);

                // Clear selection on success
                _selectedPaths.Clear();

                // Refresh Unity assets
                AssetDatabase.Refresh();
            }
            catch (DiversionApiException ex)
            {
                var (errorTitle, errorMessage) = ResetService.GetUserFriendlyError(ex);
                DiversionUI.DisplayErrorDialog(errorTitle, errorMessage, "OK");
            }
            catch (Exception ex)
            {
                DiversionUI.DisplayErrorDialog(
                    "Reset Failed",
                    $"An unexpected error occurred: {ex.Message}",
                    "OK");
            }
            finally
            {
                _isResetting = false;
                UpdateButtonStates();
            }
        }

        private async void OnResetAllClicked(ClickEvent evt)
        {
            if (_isResetting || _isCommitting)
                return;

            var fileStatuses = DiversionVersionControlProvider.FileStatuses;
            if (fileStatuses == null || fileStatuses.Count == 0)
                return;

            var workspaceConfig = DiversionVersionControlProvider.WorkspaceConfig;
            if (workspaceConfig == null)
                return;

            var confirm = DiversionUI.DisplayDialog(
                "Reset All Changes",
                "Are you sure you want to reset ALL changes? This will discard all your uncommitted work.",
                "Reset All",
                "Cancel",
                batchModeResult: false); // never discard changes without a user

            if (!confirm)
                return;

            _isResetting = true;
            UpdateButtonStates();

            try
            {
                using var service = new ResetService();
                await service.ResetAsync(
                    workspaceConfig.RepoID,
                    workspaceConfig.WorkspaceID);

                // Clear selection on success
                _selectedPaths.Clear();

                // Refresh Unity assets
                AssetDatabase.Refresh();
            }
            catch (DiversionApiException ex)
            {
                var (errorTitle, errorMessage) = ResetService.GetUserFriendlyError(ex);
                DiversionUI.DisplayErrorDialog(errorTitle, errorMessage, "OK");
            }
            catch (Exception ex)
            {
                DiversionUI.DisplayErrorDialog(
                    "Reset Failed",
                    $"An unexpected error occurred: {ex.Message}",
                    "OK");
            }
            finally
            {
                _isResetting = false;
                UpdateButtonStates();
            }
        }

        private void OnFileItemClicked(WorkspaceRelativePath wsPath)
        {
            // Try to select the asset in Project window
            // Convert workspace-relative path to Unity asset path
            var ctx = DiversionVersionControlProvider.PathContext;
            if (ctx == null)
                return;

            var unityAssetPath = ctx.ToUnityAssetPath(wsPath);
            if (unityAssetPath == null)
                return;

            var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(unityAssetPath.Value.Value);
            if (obj != null)
            {
                Selection.activeObject = obj;
                EditorGUIUtility.PingObject(obj);
            }
        }

        #endregion
    }
}
