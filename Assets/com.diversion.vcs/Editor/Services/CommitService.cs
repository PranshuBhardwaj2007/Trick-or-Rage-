#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Diversion.Editor.Api;
using Diversion.Editor.Api.CoreApi.Model;
using Diversion.Editor.Config;
using Diversion.Editor.Core;
using Diversion.Editor.Services.Logging;

namespace Diversion.Editor.Services
{
    /// <summary>
    /// Stateless service for creating commits.
    /// Follows the Stateless Command Pattern - created per-use, fires static events.
    /// </summary>
    /// <remarks>
    /// Usage:
    /// <code>
    /// using var service = new CommitService();
    /// var commitId = await service.CommitAsync(repoId, workspaceId, message, paths);
    /// </code>
    ///
    /// Events:
    /// - OnCommitCreated: Fired after successful commit with the commit ID
    /// - OnCommitFailed: Fired after failed commit with the exception
    ///
    /// The Provider subscribes to these events to update state (refresh file status cache).
    /// </remarks>
    public class CommitService : IDisposable
    {
        /// <summary>
        /// Fired after a successful commit. Parameter is the commit ID.
        /// </summary>
        public static event Action<string>? OnCommitCreated;

        /// <summary>
        /// Fired after a failed commit. Parameter is the exception.
        /// </summary>
        public static event Action<Exception>? OnCommitFailed;

        private readonly ICoreApiClient _coreApiClient;
        private readonly bool _ownsClient;
        private bool _disposed;

        /// <summary>
        /// Creates a new CommitService with default CoreApiClient.
        /// Use this constructor for production code.
        /// </summary>
        public CommitService() : this(
            new CoreApiClient(DiversionConfig.Instance.CoreApiUrl),
            ownsClient: true)
        {
        }

        /// <summary>
        /// Creates a new CommitService with the specified CoreApiClient.
        /// Use this constructor for testing with a mock client.
        /// </summary>
        /// <param name="coreApiClient">The Core API client to use for commits.</param>
        /// <exception cref="ArgumentNullException">Thrown when coreApiClient is null.</exception>
        public CommitService(ICoreApiClient coreApiClient) : this(coreApiClient, ownsClient: false)
        {
        }

        private CommitService(ICoreApiClient coreApiClient, bool ownsClient)
        {
            _coreApiClient = coreApiClient ?? throw new ArgumentNullException(nameof(coreApiClient));
            _ownsClient = ownsClient;
        }

        /// <summary>
        /// Creates a commit with the specified message and optional file paths.
        /// </summary>
        /// <param name="repoId">The repository ID.</param>
        /// <param name="workspaceId">The workspace ID.</param>
        /// <param name="message">The commit message. Cannot be null or empty.</param>
        /// <param name="paths">Paths sent to the backend as-is: "/path" commits exactly that entry, "path" commits the entry and everything under it, null commits the whole draft. Build the list with <see cref="PathsForCommit"/>.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>The commit ID of the created commit.</returns>
        /// <exception cref="ArgumentException">Thrown when repoId, workspaceId, or message is null or empty.</exception>
        /// <exception cref="DiversionApiException">Thrown when the commit fails.</exception>
        public async Task<string> CommitAsync(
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

            try
            {
                DvLog.Info($"Creating commit: {message}");
                var newCommit = await _coreApiClient.CommitAsync(repoId, workspaceId, message, paths, ct);
                var commitIdString = newCommit.Id;
                DvLog.Info($"Commit created: {commitIdString}");

                OnCommitCreated?.Invoke(commitIdString);
                return commitIdString;
            }
            catch (Exception ex)
            {
                DvLog.Error($"Commit failed: {ex.Message}", showToUser: true, ex: ex);
                OnCommitFailed?.Invoke(ex);
                throw;
            }
        }

        /// <summary>
        /// Builds the path list for the commit request from the checked entries.
        /// Returns null when every changed entry is checked, which asks the backend to commit
        /// the whole draft in one step. Otherwise a folder whose changed contents are all checked
        /// is sent once as "folder" (the backend commits everything under it), and every other
        /// checked entry is sent as "/entry" (exactly that entry). Fewer paths keeps large
        /// commits under the backend's per-path processing limit; the "/" form keeps unchecked
        /// files out of the commit.
        /// </summary>
        internal static List<string>? PathsForCommit(
            IReadOnlyCollection<string> selectedPaths,
            IReadOnlyCollection<string> allChangedPaths)
        {
            var selected = selectedPaths as ISet<string> ?? new HashSet<string>(selectedPaths);
            var changed = new HashSet<string>(allChangedPaths);
            var tree = new ChangedTree(changed, selected);

            var result = new List<string>();
            if (changed.Count > 0)
            {
                if (tree.AllContentsSelected(""))
                {
                    return null;
                }
                tree.Collect("", result);
            }

            // A checked entry that is no longer in the change list is still sent as an exact path,
            // so the request always carries what the user checked and the backend decides.
            result.AddRange(selectedPaths.Where(path => !changed.Contains(path)).Select(ExactPath));
            return result;
        }

        private static string ExactPath(string path) => "/" + path;

        private static string ParentOf(string path)
        {
            var lastSlash = path.LastIndexOf('/');
            return lastSlash < 0 ? "" : path.Substring(0, lastSlash);
        }

        /// <summary>
        /// Folder view of the change list: which changed entries and sub-folders sit directly
        /// under each folder, and how many changed entries under each folder are checked.
        /// The workspace root is "".
        /// </summary>
        private sealed class ChangedTree
        {
            private readonly ISet<string> _changed;
            private readonly ISet<string> _selected;
            private readonly Dictionary<string, int> _changedUnder = new();
            private readonly Dictionary<string, int> _selectedUnder = new();
            private readonly Dictionary<string, List<string>> _entriesIn = new();
            private readonly Dictionary<string, HashSet<string>> _foldersIn = new();

            public ChangedTree(ISet<string> changed, ISet<string> selected)
            {
                _changed = changed;
                _selected = selected;
                foreach (var path in changed)
                {
                    var isSelected = selected.Contains(path);
                    var parent = ParentOf(path);
                    GetOrAdd(_entriesIn, parent).Add(path);
                    for (var folder = parent; ; folder = ParentOf(folder))
                    {
                        _changedUnder[folder] = _changedUnder.GetValueOrDefault(folder) + 1;
                        if (isSelected)
                        {
                            _selectedUnder[folder] = _selectedUnder.GetValueOrDefault(folder) + 1;
                        }
                        if (folder.Length == 0)
                        {
                            break;
                        }
                        GetOrAdd(_foldersIn, ParentOf(folder)).Add(folder);
                    }
                }
            }

            /// <summary>True when the folder has changed contents and every one of them is checked.</summary>
            public bool AllContentsSelected(string folder)
            {
                return _changedUnder.TryGetValue(folder, out var count)
                    && _selectedUnder.GetValueOrDefault(folder) == count;
            }

            /// <summary>
            /// A folder can go out as one recursive path when all of its changed contents are
            /// checked, and its own entry too when it has one.
            /// </summary>
            private bool CanCollapse(string folder)
            {
                return AllContentsSelected(folder) && (!_changed.Contains(folder) || _selected.Contains(folder));
            }

            /// <summary>
            /// Adds the request paths for everything checked under the folder: a collapsible
            /// sub-folder once without the "/" prefix, every other checked entry with it.
            /// </summary>
            public void Collect(string folder, List<string> result)
            {
                foreach (var entry in _entriesIn.GetValueOrDefault(folder) ?? new List<string>())
                {
                    if (_selected.Contains(entry) && !CanCollapse(entry))
                    {
                        result.Add(ExactPath(entry));
                    }
                }

                foreach (var subFolder in _foldersIn.GetValueOrDefault(folder) ?? new HashSet<string>())
                {
                    if (CanCollapse(subFolder))
                    {
                        result.Add(subFolder);
                    }
                    else
                    {
                        Collect(subFolder, result);
                    }
                }
            }

            private static TCollection GetOrAdd<TCollection>(Dictionary<string, TCollection> map, string key)
                where TCollection : new()
            {
                if (!map.TryGetValue(key, out var value))
                {
                    value = new TCollection();
                    map[key] = value;
                }
                return value;
            }
        }

        /// <summary>
        /// Disposes the service and releases resources.
        /// Only disposes the CoreApiClient if it was created by this instance.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            if (_ownsClient)
            {
                _coreApiClient.Dispose();
            }

            _disposed = true;
        }

        /// <summary>
        /// Gets a user-friendly error message for a commit failure.
        /// </summary>
        /// <param name="ex">The exception from the failed commit.</param>
        /// <returns>A tuple of (title, message) suitable for display in a dialog.</returns>
        public static (string title, string message) GetUserFriendlyError(DiversionApiException ex)
        {
            return ex.StatusCode switch
            {
                0 => ("Connection Failed",
                    "Unable to connect to Diversion. Please check your internet connection and try again."),
                401 => ("Authentication Required",
                    "Your session has expired. Please log in again through Diversion Desktop."),
                409 => ("Conflicts Detected",
                    "There are conflicts that need to be resolved before you can commit. Please resolve them in Diversion Desktop."),
                >= 500 and < 600 => ("Server Error",
                    "Diversion is experiencing issues. Please try again later."),
                _ => ("Commit Failed", ex.Message)
            };
        }
    }
}
