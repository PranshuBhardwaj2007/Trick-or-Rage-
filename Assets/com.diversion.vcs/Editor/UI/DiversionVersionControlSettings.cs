#nullable enable

using System;
using Diversion.Editor.Core;
using Diversion.Editor.Services.Logging;
using UnityEditor;
using UnityEngine;

namespace Diversion.Editor.UI
{
    /// <summary>
    /// Settings provider for Version Control settings panel in Project Settings.
    /// Creates the UI for Edit > Project Settings > Version Control > Diversion.
    /// </summary>
    public static class DiversionVersionControlSettings
    {
        /// <summary>
        /// Creates the settings provider for the Version Control settings panel.
        /// </summary>
        [SettingsProvider]
        public static SettingsProvider CreateVersionControlSettingsProvider()
        {
            var provider = new SettingsProvider("Project/Version Control/Diversion", SettingsScope.Project)
            {
                label = "Diversion",
                guiHandler = (searchContext) =>
                {
                    DrawDiversionSettings();
                },
                keywords = new[] { "diversion", "vcs", "version", "control" }
            };
            return provider;
        }

        /// <summary>
        /// Draws the Diversion settings panel UI.
        /// </summary>
        private static void DrawDiversionSettings()
        {
            EditorGUILayout.Space(10);

            // If Diversion is not installed on this machine, show a single CTA to
            // connect to a Diversion account instead of the full settings UI.
            if (!DiversionPaths.IsDiversionInstalled())
            {
                DrawConnectAccountCta();
                return;
            }

            // Check if Diversion is selected as the VCS provider
            var isDiversionSelected = VersionControlSettings.mode == "Diversion";

            var state = DiversionVersionControlProvider.ConnectionState;
            var config = DiversionVersionControlProvider.WorkspaceConfig;

            // Logo and Connection Status side by side
            EditorGUILayout.BeginHorizontal();

            // Logo on the left (optional - graceful fallback)
            var logo = Resources.Load<Texture2D>("diversion_logo");
            if (logo != null)
            {
                var logoHeight = Mathf.Min(100, logo.height);
                var logoWidth = logoHeight * ((float)logo.width / logo.height);
                var logoRect = GUILayoutUtility.GetRect(logoWidth, logoHeight,
                    GUILayout.Width(logoWidth), GUILayout.Height(logoHeight));
                GUI.DrawTexture(logoRect, logo, ScaleMode.ScaleToFit, true);
                GUILayout.Space(20);
            }

            // Connection Status on the right
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.ExpandWidth(true));

            // Status indicator
            string statusText;
            string statusColor;

            if (!isDiversionSelected)
            {
                // Diversion is not selected as the VCS provider
                statusText = "Provider Not Selected";
                statusColor = "orange";
            }
            else if (!DiversionVersionControlProvider.IsInitialized)
            {
                // Provider not initialized (Unity failed to recognize VCS on startup)
                statusText = "Initializing...";
                statusColor = "gray";
                // Trigger initialization
                RefreshConnectionWithErrorHandling();
            }
            else
            {
                statusText = state switch
                {
                    ConnectionState.Connected => "Connected",
                    ConnectionState.NotAWorkspace => "Not a Workspace",
                    ConnectionState.AgentNotRunning => "Agent Not Running",
                    ConnectionState.Checking => "Checking...",
                    _ => "Unknown"
                };

                statusColor = state switch
                {
                    ConnectionState.Connected => "green",
                    ConnectionState.NotAWorkspace => "yellow",
                    ConnectionState.AgentNotRunning => "red",
                    _ => "gray"
                };
            }

            EditorGUILayout.LabelField($"Status: <color={statusColor}>{statusText}</color>",
                new GUIStyle(EditorStyles.label) { richText = true });

            if (state == ConnectionState.Connected && config != null)
            {
                EditorGUILayout.LabelField($"Repository: {config.RepoName ?? config.RepoID}");
                EditorGUILayout.LabelField($"Branch: {config.BranchName}");
                EditorGUILayout.LabelField($"Workspace: {config.WorkspaceID}");
            }

            EditorGUILayout.EndVertical();

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(10);

            // Actions
            EditorGUILayout.LabelField("Actions", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("Open Diversion Window", GUILayout.Width(180)))
            {
                DiversionWindow.ShowWindow();
            }

            if (GUILayout.Button("Open Diversion Desktop", GUILayout.Width(180)))
            {
                DiversionUtils.OpenDashboardInDesktop();
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("Refresh Connection", GUILayout.Width(180)))
            {
                if (isDiversionSelected)
                {
                    RefreshConnectionWithErrorHandling();
                }
                else
                {
                    DvLog.Info("Diversion is not selected as the version control provider. Select it from the Mode dropdown above.", showToUser: true);
                }
            }

            if (GUILayout.Button("Documentation", GUILayout.Width(180)))
            {
                DiversionUtils.OpenDocumentation();
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(10);

            // Settings
            EditorGUILayout.LabelField("Settings", EditorStyles.boldLabel);

            var settings = DiversionSettings.instance;

            EditorGUI.BeginChangeCheck();

            settings.AutoRefreshState = EditorGUILayout.Toggle(
                new GUIContent("Auto-Refresh State", "Automatically refresh connection and workspace state"),
                settings.AutoRefreshState);

            settings.AutoReloadScene = EditorGUILayout.Toggle(
                new GUIContent("Auto-Reload Scenes", "Automatically reload open scenes when external changes are synced"),
                settings.AutoReloadScene);

            settings.ShowPotentialConflictWarnings = EditorGUILayout.Toggle(
                new GUIContent("Show Soft Lock Warnings", "Show warnings when opening or saving files that are being edited by other users"),
                settings.ShowPotentialConflictWarnings);

            settings.AutoPauseSyncInPlaymode = EditorGUILayout.Toggle(
                new GUIContent("Auto-Pause Sync in Play Mode", "Automatically pause sync when entering play mode and resume when exiting"),
                settings.AutoPauseSyncInPlaymode);

            settings.AutoPauseSyncDuringBuildsAndTests = EditorGUILayout.Toggle(
                new GUIContent("Auto-Pause Sync During Builds and Tests", "Automatically pause sync while a player build or a Test Runner run is in progress, and resume when it ends"),
                settings.AutoPauseSyncDuringBuildsAndTests);

#if DIVERSION_DEV
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Developer Settings", EditorStyles.boldLabel);

            settings.UseTestEnvironment = EditorGUILayout.Toggle(
                new GUIContent("Use Test Environment", "Use test environment (dvt) instead of production (dv)"),
                settings.UseTestEnvironment);

            EditorGUILayout.HelpBox(
                "Changing the environment requires restarting Unity or recompiling scripts to take effect.",
                MessageType.Info);
#endif

            if (EditorGUI.EndChangeCheck())
            {
                settings.SaveSettings();
            }

            // Outside the change check above: a button sets GUI.changed when clicked, which would
            // rewrite the settings asset every time this one is pressed.
            using (new EditorGUI.DisabledScope(!settings.ShowPotentialConflictWarnings))
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PrefixLabel(
                    new GUIContent("Mergeable File Types",
                        "File types that merge cleanly. Editing one of these shows no soft lock dialog."));

                if (GUILayout.Button("Edit List...", GUILayout.Width(120)))
                {
                    MergeableExtensionsWindow.ShowWindow();
                }

                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.Space(20);

            // Help messages for error states
            if (!isDiversionSelected)
            {
                EditorGUILayout.HelpBox(
                    "Diversion is not selected as the version control provider. " +
                    "To use Diversion, select it from the Mode dropdown above.",
                    MessageType.Warning);
            }
            else if (state == ConnectionState.AgentNotRunning)
            {
                EditorGUILayout.HelpBox(
                    "Diversion agent is not running. Please start Diversion Desktop to connect.",
                    MessageType.Error);

                if (GUILayout.Button("Get Started with Diversion"))
                {
                    DiversionUtils.OpenQuickstartPage();
                }
            }
            else if (state == ConnectionState.NotAWorkspace)
            {
                EditorGUILayout.HelpBox(
                    "This project is not connected to a Diversion workspace. " +
                    "Use Diversion Desktop to initialize a repository.",
                    MessageType.Warning);

                if (GUILayout.Button("Open Diversion Desktop"))
                {
                    DiversionUtils.OpenDashboardInDesktop();
                }
            }
        }

        private static GUIStyle? s_connectButtonStyle;
        private static GUIStyle? s_quickstartLinkStyle;

        /// <summary>
        /// Draws a single blue CTA button that sends the user to the Diversion login page.
        /// Shown in place of the full settings UI when Diversion is not installed locally.
        /// </summary>
        private static void DrawConnectAccountCta()
        {
            // Optional logo for brand recognition
            var logo = Resources.Load<Texture2D>("diversion_logo");
            if (logo != null)
            {
                var logoHeight = Mathf.Min(80, logo.height);
                var logoWidth = logoHeight * ((float)logo.width / logo.height);
                EditorGUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                var logoRect = GUILayoutUtility.GetRect(logoWidth, logoHeight,
                    GUILayout.Width(logoWidth), GUILayout.Height(logoHeight));
                GUI.DrawTexture(logoRect, logo, ScaleMode.ScaleToFit, true);
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.Space(16);
            }

            EnsureConnectButtonStyle();

            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            var connectContent = new GUIContent("Connect to Diversion");
            var connectRect = GUILayoutUtility.GetRect(connectContent, s_connectButtonStyle,
                GUILayout.Width(280), GUILayout.Height(36));
            EditorGUIUtility.AddCursorRect(connectRect, MouseCursor.Link);
            if (GUI.Button(connectRect, connectContent, s_connectButtonStyle))
            {
                DiversionUtils.OpenLoginPage();
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);

            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            var linkContent = new GUIContent("First time? Get started here");
            var linkRect = GUILayoutUtility.GetRect(linkContent, s_quickstartLinkStyle);
            EditorGUIUtility.AddCursorRect(linkRect, MouseCursor.Link);
            if (GUI.Button(linkRect, linkContent, s_quickstartLinkStyle))
            {
                DiversionUtils.OpenQuickstartPage();
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private static void EnsureConnectButtonStyle()
        {
            if (s_connectButtonStyle != null)
                return;

            // rgb(33, 150, 243) and rgb(25, 118, 210) match .connection-button in DiversionStyles.uss
            var bg = MakeSolidTexture(new Color(0.129f, 0.588f, 0.953f));
            var bgHover = MakeSolidTexture(new Color(0.098f, 0.463f, 0.824f));

            // Build fresh - don't inherit from GUI.skin.button; its default state backgrounds
            // layer on top of ours and produce unwanted edge artifacts.
            s_connectButtonStyle = new GUIStyle
            {
                name = "DiversionConnectButton",
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(16, 16, 8, 8),
                clipping = TextClipping.Overflow,
                normal = { background = bg, textColor = Color.white },
                hover = { background = bgHover, textColor = Color.white },
                active = { background = bgHover, textColor = Color.white },
                focused = { background = bg, textColor = Color.white }
            };

            var subduedText = new Color(0.55f, 0.55f, 0.55f);
            s_quickstartLinkStyle = new GUIStyle(EditorStyles.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(4, 4, 2, 2),
                normal = { textColor = subduedText },
                hover = { textColor = subduedText },
                active = { textColor = subduedText },
                focused = { textColor = subduedText }
            };
        }

        private static Texture2D MakeSolidTexture(Color color)
        {
            var tex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// Refreshes the connection with error handling to ensure failures are logged.
        /// </summary>
        private static async void RefreshConnectionWithErrorHandling()
        {
            try
            {
                await DiversionVersionControlProvider.RefreshConnectionAsync();
                DvLog.Info($"Refresh connection: {DiversionVersionControlProvider.ConnectionState}", showToUser: true);
            }
            catch (Exception ex)
            {
                DvLog.Error($"Refresh connection failed: {ex.Message}", showToUser: true, ex: ex);
            }
        }
    }
}
