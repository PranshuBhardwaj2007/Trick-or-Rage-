using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Diversion.Editor.Core
{
    /// <summary>
    /// Persistent settings for the Diversion Unity plugin.
    /// Stored in ProjectSettings/DiversionSettings.asset
    /// </summary>
    [FilePath("ProjectSettings/DiversionSettings.asset", FilePathAttribute.Location.ProjectFolder)]
    public class DiversionSettings : ScriptableSingleton<DiversionSettings>
    {
        [SerializeField]
        private bool m_UseTestEnvironment = false;

        [SerializeField]
        private bool m_AutoRefreshState = true;

        [SerializeField]
        private bool m_AutoReloadScene = true;

        [SerializeField]
        private bool m_ShowPotentialConflictWarnings = true;

        [SerializeField]
        private bool m_AutoPauseSyncInPlaymode = true;

        [SerializeField]
        private bool m_AutoPauseSyncDuringBuildsAndTests = true;

        [SerializeField]
        private List<string> m_MergeableExtensions = new();

        /// <summary>
        /// Whether to use the test environment (dvt) instead of production (dv).
        /// </summary>
        public bool UseTestEnvironment
        {
            get => m_UseTestEnvironment;
            set
            {
                if (m_UseTestEnvironment != value)
                {
                    m_UseTestEnvironment = value;
                    Save(true);
                }
            }
        }

        /// <summary>
        /// Whether to automatically refresh connection and workspace state periodically.
        /// </summary>
        public bool AutoRefreshState
        {
            get => m_AutoRefreshState;
            set
            {
                if (m_AutoRefreshState != value)
                {
                    m_AutoRefreshState = value;
                    Save(true);
                }
            }
        }

        /// <summary>
        /// Whether to automatically reload open scenes when external changes are detected.
        /// When enabled, scenes will be reloaded without prompting after sync operations.
        /// </summary>
        public bool AutoReloadScene
        {
            get => m_AutoReloadScene;
            set
            {
                if (m_AutoReloadScene != value)
                {
                    m_AutoReloadScene = value;
                    Save(true);
                }
            }
        }

        /// <summary>
        /// Whether to show warnings when opening or saving files that are soft locked
        /// (being edited by other users). Batch mode (CI builds) skips the warnings at
        /// the call sites, not here, so the stored value always round-trips.
        /// </summary>
        public bool ShowPotentialConflictWarnings
        {
            get => m_ShowPotentialConflictWarnings;
            set
            {
                if (m_ShowPotentialConflictWarnings != value)
                {
                    m_ShowPotentialConflictWarnings = value;
                    Save(true);
                }
            }
        }

        /// <summary>
        /// Extensions that skip the soft lock dialog, without a leading dot rule of their own -- see
        /// MergeableFileTypes. Empty means the project uses the list that ships with the plugin.
        /// </summary>
        public IReadOnlyList<string> MergeableExtensions => m_MergeableExtensions;

        /// <summary>Replaces the project's mergeable extensions and saves.</summary>
        public void SetMergeableExtensions(IEnumerable<string> extensions)
        {
            m_MergeableExtensions = extensions.ToList();
            Save(true);
        }

        /// <summary>
        /// Whether to automatically pause sync when entering play mode and resume when exiting.
        /// </summary>
        public bool AutoPauseSyncInPlaymode
        {
            get => m_AutoPauseSyncInPlaymode;
            set
            {
                if (m_AutoPauseSyncInPlaymode != value)
                {
                    m_AutoPauseSyncInPlaymode = value;
                    Save(true);
                }
            }
        }

        /// <summary>
        /// Whether to automatically pause sync while a player build or a Test Runner run is in
        /// progress, and resume when it ends.
        /// </summary>
        public bool AutoPauseSyncDuringBuildsAndTests
        {
            get => m_AutoPauseSyncDuringBuildsAndTests;
            set
            {
                if (m_AutoPauseSyncDuringBuildsAndTests != value)
                {
                    m_AutoPauseSyncDuringBuildsAndTests = value;
                    Save(true);
                }
            }
        }

        /// <summary>
        /// Saves the settings to disk.
        /// </summary>
        public void SaveSettings()
        {
            Save(true);
        }
    }
}
