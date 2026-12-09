#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Diversion.Editor.Api;
using Diversion.Editor.Config;
using Diversion.Editor.Core;
using Diversion.Editor.Services.Logging;

namespace Diversion.Editor.Services
{
    /// <summary>
    /// Stateless service for resetting file changes.
    /// Follows the Stateless Command Pattern - created per-use, fires static events.
    /// </summary>
    /// <remarks>
    /// Usage:
    /// <code>
    /// using var service = new ResetService();
    /// await service.ResetAsync(repoId, workspaceId, paths);
    /// </code>
    ///
    /// Events:
    /// - OnResetCompleted: Fired after successful reset with the number of files reset
    /// - OnResetFailed: Fired after failed reset with the exception
    ///
    /// Consumers can subscribe to these events to update state (for example, to refresh the file status cache).
    /// </remarks>
    public class ResetService : IDisposable
    {
        /// <summary>
        /// Fired after a successful reset. Parameter is the number of files that were reset.
        /// If null was passed for paths (reset all), this will be 0.
        /// </summary>
        public static event Action<int>? OnResetCompleted;

        /// <summary>
        /// Fired after a failed reset. Parameter is the exception.
        /// </summary>
        public static event Action<Exception>? OnResetFailed;

        private readonly ICoreApiClient _coreApiClient;
        private readonly bool _ownsClient;
        private bool _disposed;

        /// <summary>
        /// Creates a new ResetService with default CoreApiClient.
        /// Use this constructor for production code.
        /// </summary>
        public ResetService() : this(
            new CoreApiClient(DiversionConfig.Instance.CoreApiUrl),
            ownsClient: true)
        {
        }

        /// <summary>
        /// Creates a new ResetService with the specified CoreApiClient.
        /// Use this constructor for testing with a mock client.
        /// </summary>
        /// <param name="coreApiClient">The Core API client to use for reset operations.</param>
        /// <exception cref="ArgumentNullException">Thrown when coreApiClient is null.</exception>
        public ResetService(ICoreApiClient coreApiClient) : this(coreApiClient, ownsClient: false)
        {
        }

        private ResetService(ICoreApiClient coreApiClient, bool ownsClient)
        {
            _coreApiClient = coreApiClient ?? throw new ArgumentNullException(nameof(coreApiClient));
            _ownsClient = ownsClient;
        }

        /// <summary>
        /// Resets changes in the workspace for the specified paths.
        /// </summary>
        /// <param name="repoId">The repository ID.</param>
        /// <param name="workspaceId">The workspace ID.</param>
        /// <param name="paths">Optional list of relative paths to reset. If null, resets all changes.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <exception cref="ArgumentException">Thrown when repoId or workspaceId is null or empty.</exception>
        /// <exception cref="DiversionApiException">Thrown when the reset fails.</exception>
        public async Task ResetAsync(
            string repoId,
            string workspaceId,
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

            var fileCount = paths?.Count ?? 0;
            var resetDescription = paths == null ? "all files" : $"{fileCount} file(s)";

            try
            {
                DvLog.Info($"Resetting {resetDescription}");
                await _coreApiClient.ResetAsync(repoId, workspaceId, paths, deleteAdded: true, ct);
                DvLog.Info($"Reset completed: {resetDescription}");

                OnResetCompleted?.Invoke(fileCount);
            }
            catch (Exception ex)
            {
                DvLog.Error($"Reset failed: {ex.Message}", showToUser: true, ex: ex);
                OnResetFailed?.Invoke(ex);
                throw;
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
        /// Gets a user-friendly error message for a reset failure.
        /// </summary>
        /// <param name="ex">The exception from the failed reset.</param>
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
                    "There are conflicts that need to be resolved before you can reset. Please resolve them in Diversion Desktop."),
                >= 500 and < 600 => ("Server Error",
                    "Diversion is experiencing issues. Please try again later."),
                _ => ("Reset Failed", ex.Message)
            };
        }
    }
}
