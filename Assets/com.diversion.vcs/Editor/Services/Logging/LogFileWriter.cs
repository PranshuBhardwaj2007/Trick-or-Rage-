#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using Diversion.Editor.Core;

namespace Diversion.Editor.Services.Logging
{
    /// <summary>
    /// File writer for logs using System.Diagnostics.Trace.
    /// Writes to ~/.diversion/unity_plugin.log with rotation.
    /// Thread-safe singleton - use Instance property to access.
    /// </summary>
    public class LogFileWriter : IDisposable
    {
        private const string LogFileName = "unity_plugin.log";
        private const string ListenerName = "DiversionLogFileWriter";
        private const long DefaultMaxFileSizeBytes = 10 * 1024 * 1024; // 10MB
        private const int MaxOldFiles = 3;

        private static readonly object s_instanceLock = new object();
        private static LogFileWriter? s_instance;

        private readonly object _lock = new object();
        private readonly string _logFilePath;
        private readonly long _maxFileSizeBytes;
        private TextWriterTraceListener? _listener;
        private bool _disposed;

        /// <summary>
        /// Gets the singleton instance, creating it if necessary.
        /// </summary>
        public static LogFileWriter Instance
        {
            get
            {
                if (s_instance == null)
                {
                    lock (s_instanceLock)
                    {
                        s_instance ??= new LogFileWriter(
                            Path.Combine(DiversionPaths.DiversionHome, LogFileName));
                    }
                }
                return s_instance;
            }
        }

        /// <summary>
        /// Creates a LogFileWriter with a custom log file path.
        /// Use Instance property for production; this constructor is for testing.
        /// </summary>
        /// <param name="logFilePath">The full path to the log file.</param>
        /// <param name="maxFileSizeBytes">Maximum file size before rotation. Defaults to 10MB.</param>
        internal LogFileWriter(string logFilePath, long maxFileSizeBytes = DefaultMaxFileSizeBytes)
        {
            _logFilePath = logFilePath;
            _maxFileSizeBytes = maxFileSizeBytes;

            try
            {
                var logDir = Path.GetDirectoryName(logFilePath);
                if (!string.IsNullOrEmpty(logDir))
                {
                    Directory.CreateDirectory(logDir);
                }
            }
            catch
            {
                // Directory creation failed (permissions, invalid path, etc.)
                // Continue anyway - listener creation will also fail but won't crash
            }

            RotateIfNeeded();
            InitializeListener();
        }

        private void InitializeListener()
        {
            // Remove any existing listener with the same name to prevent double logging
            // after Unity domain reloads (static fields reset but Trace.Listeners may persist)
            var existingListener = Trace.Listeners[ListenerName];
            if (existingListener != null)
            {
                Trace.Listeners.Remove(existingListener);
                existingListener.Dispose();
            }

            _listener = new TextWriterTraceListener(_logFilePath) { Name = ListenerName };
            Trace.Listeners.Add(_listener);
            Trace.AutoFlush = true;
        }

        public void Write(LogLevel level, string message)
        {
            lock (_lock)
            {
                if (_disposed) return;

                // Check rotation before writing to prevent log file from exceeding size limit
                RotateIfNeeded();

                var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                Trace.WriteLine($"[{timestamp}] [{level}] {message}");
            }
        }

        private void RotateIfNeeded()
        {
            try
            {
                if (!File.Exists(_logFilePath)) return;

                var fileInfo = new FileInfo(_logFilePath);
                if (fileInfo.Length < _maxFileSizeBytes) return;

                // Close listener before rotating
                if (_listener != null)
                {
                    Trace.Listeners.Remove(_listener);
                    _listener.Dispose();
                    _listener = null;
                }

                // Delete oldest, shift others
                var oldest = $"{_logFilePath}.{MaxOldFiles}";
                if (File.Exists(oldest)) File.Delete(oldest);

                for (int i = MaxOldFiles - 1; i >= 1; i--)
                {
                    var src = $"{_logFilePath}.{i}";
                    var dst = $"{_logFilePath}.{i + 1}";
                    if (File.Exists(src)) File.Move(src, dst);
                }

                File.Move(_logFilePath, $"{_logFilePath}.1");

                // Reinitialize listener
                InitializeListener();
            }
            catch
            {
                // Logging should not crash the app
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;

                if (_listener != null)
                {
                    Trace.Listeners.Remove(_listener);
                    _listener.Dispose();
                    _listener = null;
                }
            }
        }

        /// <summary>
        /// Shuts down the singleton instance.
        /// </summary>
        public static void Shutdown()
        {
            lock (s_instanceLock)
            {
                s_instance?.Dispose();
                s_instance = null;
            }
        }
    }
}
