#nullable enable

using System;
using System.Reflection;
using Diversion.Editor.Services.Logging;
using UnityEditor.PackageManager;
using UnityEngine;

namespace Diversion.Editor.Core
{
    /// <summary>
    /// Utility methods for the Diversion Unity plugin.
    /// </summary>
    public static class DiversionUtils
    {
        private const string FallbackVersion = "0.0.0";
        private static string? _cachedVersion;

        /// <summary>
        /// Gets the package version from package.json.
        /// </summary>
        public static string PackageVersion => _cachedVersion ??= GetPackageVersion();

        private static string GetPackageVersion()
        {
            try
            {
                // Try Unity Package Manager first (works when installed as a package)
                var packageInfo = PackageInfo.FindForAssembly(typeof(DiversionUtils).Assembly);
                if (packageInfo != null && !string.IsNullOrEmpty(packageInfo.version))
                {
                    return packageInfo.version;
                }

                // Fallback to assembly attribute (works for exported .unitypackage with compiled DLL)
                var attr = typeof(DiversionUtils).Assembly
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                if (attr != null && !string.IsNullOrEmpty(attr.InformationalVersion))
                {
                    return attr.InformationalVersion;
                }
            }
            catch (Exception ex)
            {
                DvLog.Warning($" Failed to get package version: {ex.Message}");
            }

            return FallbackVersion;
        }

        /// <summary>
        /// Opens Diversion Desktop to a specific workspace using a deep link.
        /// </summary>
        /// <param name="repoId">The repository ID.</param>
        /// <param name="workspaceId">The workspace ID.</param>
        public static void OpenWorkspaceInDesktop(string repoId, string workspaceId)
        {
            if (string.IsNullOrEmpty(repoId) || string.IsNullOrEmpty(workspaceId))
            {
                DvLog.Warning("Cannot open workspace: missing repo or workspace ID");
                OpenDashboardInDesktop();
                return;
            }

            var deepLink = $"diversion://repo/{repoId}/workspace/{workspaceId}";
            DiversionUI.OpenURL(deepLink);
        }

        /// <summary>
        /// Opens Diversion Desktop to the dashboard using a deep link.
        /// </summary>
        public static void OpenDashboardInDesktop()
        {
            DiversionUI.OpenURL("diversion://");
        }

        /// <summary>
        /// Opens the Diversion quickstart documentation page.
        /// </summary>
        public static void OpenQuickstartPage()
        {
            DiversionUI.OpenURL("https://docs.diversion.dev/quickstart");
        }

        /// <summary>
        /// Opens the Diversion web app sign-in page, redirecting to the Unity plugin docs on success.
        /// </summary>
        public static void OpenLoginPage()
        {
            DiversionUI.OpenURL("https://app.diversion.dev/signin?redirect_uri=https://docs.diversion.dev/unity/unity-plugin");
        }

        /// <summary>
        /// Opens the Diversion documentation.
        /// </summary>
        public static void OpenDocumentation()
        {
            DiversionUI.OpenURL("https://docs.diversion.dev");
        }

    }
}
