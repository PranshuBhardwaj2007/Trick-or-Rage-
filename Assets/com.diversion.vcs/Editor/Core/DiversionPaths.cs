using System;
using System.IO;
using Diversion.Editor.Config;
using Diversion.Editor.Services.Logging;
using UnityEngine;
using Microsoft.Win32;

namespace Diversion.Editor.Core
{
    /// <summary>
    /// Provides platform-specific paths for Diversion configuration and data.
    /// </summary>
    public static class DiversionPaths
    {
        /// <summary>
        /// The root Diversion configuration directory (~/.diversion).
        /// </summary>
        public static string DiversionHome
        {
            get
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                return Path.Combine(home, ".diversion");
            }
        }

        /// <summary>
        /// The workspace configuration directory (~/.diversion/ws).
        /// </summary>
        public static string WorkspaceConfigDir => Path.Combine(DiversionHome, "ws");

        /// <summary>
        /// The agent port file path for the current environment.
        /// </summary>
        public static string PortFile => Path.Combine(DiversionHome, DiversionConfig.Instance.PortFileName);

        /// <summary>
        /// The credentials directory for the current environment.
        /// </summary>
        public static string CredentialsDir => Path.Combine(DiversionHome, DiversionConfig.Instance.CredentialsFolderName);

        /// <summary>
        /// The Diversion binary directory.
        /// </summary>
        public static string BinDir => Path.Combine(DiversionHome, "bin");

        /// <summary>
        /// Path to the Diversion binary for the current environment.
        /// </summary>
        public static string DvBinary
        {
            get
            {
                var binaryName = DiversionConfig.Instance.BinaryName;
                var binary = Application.platform == RuntimePlatform.WindowsEditor ? $"{binaryName}.exe" : binaryName;
                return Path.Combine(BinDir, binary);
            }
        }

        /// <summary>
        /// Gets the project root directory (parent of Assets folder).
        /// Returns "N/A" if unable to determine.
        /// </summary>
        public static string ProjectRoot
        {
            get
            {
                var root = Path.GetDirectoryName(Application.dataPath);
                if (string.IsNullOrEmpty(root))
                {
                    DvLog.Error($"Unable to determine project root from Application.dataPath: {Application.dataPath}");
                    return "N/A";
                }
                return root;
            }
        }

        /// <summary>
        /// Gets the local .diversion directory for the current Unity project.
        /// Returns "N/A" if unable to determine project root.
        /// </summary>
        public static string ProjectDiversionDir => Path.Combine(ProjectRoot, ".diversion");

        /// <summary>
        /// Checks if Diversion is installed.
        /// On Windows, checks the registry key set by the installer.
        /// On macOS, checks if the binary exists.
        /// </summary>
        public static bool IsDiversionInstalled()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor)
            {
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Diversion"))
                    {
                        return key != null;
                    }
                }
                catch (Exception)
                {
                    return false;
                }
            }

            return File.Exists(DvBinary);
        }
    }
}
