#nullable enable

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Diversion.Editor.Core;
using Diversion.Editor.Services.Logging;

namespace Diversion.Editor.Api
{
    internal enum SyncCommandResult
    {
        /// <summary>The agent paused or resumed sync.</summary>
        Done,
        /// <summary>
        /// Sync was already in the requested state, or the project is not in a workspace.
        /// The CLI uses one exit code for both.
        /// </summary>
        AlreadyInState,
        /// <summary>The CLI could not run, timed out, or the agent failed.</summary>
        Failed,
    }

    /// <summary>
    /// Pauses and resumes sync by running "dv workspace pause|resume", and blocks until it exits.
    /// Blocking is what the callers need: a build holds the main thread, and batch mode can exit
    /// right after a callback returns.
    /// </summary>
    internal static class WorkspaceSyncCli
    {
        // Exit codes of the dv CLI.
        private const int SuccessExitCode = 0;
        private const int UserFailureExitCode = 3;

        // Most calls end in about 100 ms. Showing progress only for slower ones avoids a flash.
        private static readonly TimeSpan ProgressDelay = TimeSpan.FromMilliseconds(300);
        private static readonly TimeSpan ProgressUpdateInterval = TimeSpan.FromMilliseconds(100);

        public static SyncCommandResult Pause(string workspaceDir, TimeSpan timeout) =>
            Run("pause", "Pausing sync...", workspaceDir, timeout);

        public static SyncCommandResult Resume(string workspaceDir, TimeSpan timeout) =>
            Run("resume", "Resuming sync...", workspaceDir, timeout);

        internal static SyncCommandResult ResultFromExitCode(int exitCode)
        {
            switch (exitCode)
            {
                case SuccessExitCode:
                    return SyncCommandResult.Done;
                case UserFailureExitCode:
                    return SyncCommandResult.AlreadyInState;
                default:
                    return SyncCommandResult.Failed;
            }
        }

        /// <summary>
        /// Waits for the CLI to exit, and shows a progress bar while it runs longer than
        /// ProgressDelay, so the blocked editor does not look frozen. Returns false on timeout.
        /// </summary>
        private static bool WaitForExit(Process process, string progressInfo, TimeSpan timeout)
        {
            var elapsed = Stopwatch.StartNew();
            var progressShown = false;
            try
            {
                while (!process.WaitForExit((int)ProgressUpdateInterval.TotalMilliseconds))
                {
                    if (elapsed.Elapsed >= timeout)
                        return false;
                    if (elapsed.Elapsed < ProgressDelay)
                        continue;

                    progressShown = true;
                    var progress = (float)(elapsed.Elapsed.TotalMilliseconds / timeout.TotalMilliseconds);
                    DiversionUI.DisplayProgressBar("Diversion", progressInfo, progress);
                }
                return true;
            }
            finally
            {
                if (progressShown)
                    DiversionUI.ClearProgressBar();
            }
        }

        private static SyncCommandResult Run(string command, string progressInfo, string workspaceDir, TimeSpan timeout)
        {
            var dv = DiversionPaths.DvBinary;
            if (!File.Exists(dv))
            {
                DvLog.Warning($"Cannot {command} sync: {dv} not found");
                return SyncCommandResult.Failed;
            }

            var startInfo = new ProcessStartInfo(dv, $"workspace {command}")
            {
                // The CLI finds the workspace from its working directory.
                WorkingDirectory = workspaceDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            try
            {
                using var process = Process.Start(startInfo)!;
                // Read both streams before waiting: a full pipe would block the CLI.
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!WaitForExit(process, progressInfo, timeout))
                {
                    process.Kill();
                    // Stopping the CLI does not cancel the request it already sent to the agent.
                    DvLog.Warning($"dv workspace {command} timed out after {timeout.TotalSeconds}s; the agent may still finish it");
                    return SyncCommandResult.Failed;
                }

                var output = $"{stdout.Result}{stderr.Result}".Trim();
                var result = ResultFromExitCode(process.ExitCode);
                if (result == SyncCommandResult.Failed)
                    DvLog.Warning($"dv workspace {command} failed with exit code {process.ExitCode}: {output}");
                else
                    DvLog.Debug($"dv workspace {command}: {output}");
                return result;
            }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
            {
                DvLog.Warning($"Could not run dv workspace {command}: {ex.Message}");
                return SyncCommandResult.Failed;
            }
        }
    }
}
