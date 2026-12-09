#nullable enable

namespace Diversion.Editor.Services.Logging
{
    /// <summary>
    /// Log levels for the Diversion logging system.
    /// </summary>
    public enum LogLevel
    {
        /// <summary>Detailed internal information for debugging.</summary>
        Debug = 0,

        /// <summary>Normal operational information.</summary>
        Info = 1,

        /// <summary>Recoverable issues or unexpected situations.</summary>
        Warning = 2,

        /// <summary>Failures requiring attention.</summary>
        Error = 3
    }
}
