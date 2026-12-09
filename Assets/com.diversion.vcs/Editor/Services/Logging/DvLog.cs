#nullable enable

using System;
using UnityEditor;
using UnityEngine;

namespace Diversion.Editor.Services.Logging
{
    /// <summary>
    /// Centralized logging for the Diversion Unity plugin.
    /// - Debug/Warning: File only (no console spam)
    /// - Info/Error: File only by default. Console if showToUser=true.
    /// - Error: Also reports via ErrorReportingService by default.
    /// </summary>
    public static class DvLog
    {
        private static bool s_ShutdownRegistered;
        private static readonly object s_ShutdownLock = new object();

        private static void EnsureShutdownRegistered()
        {
            if (s_ShutdownRegistered) return;

            lock (s_ShutdownLock)
            {
                if (s_ShutdownRegistered) return;
                EditorApplication.quitting += Shutdown;
                s_ShutdownRegistered = true;
            }
        }

        public static void Shutdown()
        {
            LogFileWriter.Shutdown();
            s_ShutdownRegistered = false;
        }

        /// <summary>File only. For internal details.</summary>
        public static void Debug(string message)
        {
            EnsureShutdownRegistered();
            LogFileWriter.Instance.Write(LogLevel.Debug, message);
        }

        /// <summary>File only by default. For normal operations.</summary>
        /// <param name="message">Info message.</param>
        /// <param name="showToUser">Show in Unity console. Default: false.</param>
        public static void Info(string message, bool showToUser = false)
        {
            EnsureShutdownRegistered();
            LogFileWriter.Instance.Write(LogLevel.Info, message);

            if (showToUser)
            {
                UnityEngine.Debug.Log($"[Diversion] {message}");
            }
        }

        /// <summary>File only by default. For recoverable issues.</summary>
        /// <param name="message">Warning message.</param>
        /// <param name="showToUser">Show in Unity console. Default: false.</param>
        public static void Warning(string message, bool showToUser = false)
        {
            EnsureShutdownRegistered();
            LogFileWriter.Instance.Write(LogLevel.Warning, message);

            if (showToUser)
            {
                UnityEngine.Debug.LogWarning($"[Diversion] {message}");
            }
        }

        /// <summary>
        /// File + error reporting. Console only if showToUser=true.
        /// </summary>
        /// <param name="message">Error message.</param>
        /// <param name="showToUser">Show in Unity console. Default: false.</param>
        /// <param name="reportError">Report via ErrorReportingService. Default: true.</param>
        /// <param name="ex">Optional exception for stack trace.</param>
        public static void Error(string message, bool showToUser = false, bool reportError = true, Exception? ex = null)
        {
            EnsureShutdownRegistered();
            LogFileWriter.Instance.Write(LogLevel.Error, message);

            if (ex != null)
            {
                LogFileWriter.Instance.Write(LogLevel.Error, $"Exception: {ex}");
            }

            if (showToUser)
            {
                UnityEngine.Debug.LogError($"[Diversion] {message}");
            }

            if (reportError)
            {
                ErrorReportingService.ReportError(message, ex?.StackTrace);
            }
        }
    }
}
