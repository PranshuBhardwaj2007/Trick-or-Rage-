#nullable enable

using System;

namespace Diversion.Editor.Core.Paths
{
    /// <summary>
    /// Provides context for path conversions between workspace-relative, Unity asset, and absolute paths.
    /// Handles the case where the Unity project may be nested within the workspace.
    /// </summary>
    /// <example>
    /// Workspace root: C:/repos/my-game
    /// Unity project:  C:/repos/my-game/unity-project
    /// Offset:         "unity-project"
    ///
    /// Unity asset path:           "Assets/Scenes/Main.unity"
    /// Workspace-relative path:    "unity-project/Assets/Scenes/Main.unity"
    /// Absolute path:              "C:/repos/my-game/unity-project/Assets/Scenes/Main.unity"
    /// </example>
    public class PathContext
    {
        /// <summary>
        /// The absolute path to the Diversion workspace root.
        /// </summary>
        public AbsolutePath WorkspaceRoot { get; }

        /// <summary>
        /// The absolute path to the Unity project root (contains Assets folder).
        /// </summary>
        public AbsolutePath UnityProjectRoot { get; }

        /// <summary>
        /// The path offset from workspace root to Unity project root.
        /// Empty string if Unity project is at workspace root.
        /// Example: "unity-project" or "game/client"
        /// </summary>
        public string UnityProjectOffset { get; }

        /// <summary>
        /// Creates a new PathContext.
        /// </summary>
        /// <param name="workspaceRoot">Absolute path to the workspace root.</param>
        /// <param name="unityProjectRoot">Absolute path to the Unity project root.</param>
        /// <exception cref="ArgumentException">
        /// Thrown if Unity project is not within the workspace.
        /// </exception>
        public PathContext(AbsolutePath workspaceRoot, AbsolutePath unityProjectRoot)
        {
            WorkspaceRoot = workspaceRoot;
            UnityProjectRoot = unityProjectRoot;

            // Calculate the offset from workspace root to Unity project
            var offset = PathNormalizer.GetRelativePath(workspaceRoot.Value, unityProjectRoot.Value);

            if (offset == null)
            {
                throw new ArgumentException(
                    $"Unity project root '{unityProjectRoot}' must be within workspace root '{workspaceRoot}'",
                    nameof(unityProjectRoot));
            }

            UnityProjectOffset = offset;
        }

        /// <summary>
        /// Gets whether the Unity project is at the workspace root (no offset).
        /// </summary>
        public bool IsUnityProjectAtWorkspaceRoot => UnityProjectOffset.Length == 0;

        /// <summary>
        /// Converts a Unity asset path to a workspace-relative path.
        /// </summary>
        /// <param name="assetPath">The Unity asset path (e.g., "Assets/Scenes/Main.unity").</param>
        /// <returns>The workspace-relative path (e.g., "unity-project/Assets/Scenes/Main.unity").</returns>
        public WorkspaceRelativePath ToWorkspaceRelative(UnityAssetPath assetPath)
        {
            if (IsUnityProjectAtWorkspaceRoot)
            {
                return new WorkspaceRelativePath(assetPath.Value);
            }

            var combined = PathNormalizer.Combine(UnityProjectOffset, assetPath.Value);
            return new WorkspaceRelativePath(combined);
        }

        /// <summary>
        /// Converts a workspace-relative path to a Unity asset path.
        /// </summary>
        /// <param name="wsPath">The workspace-relative path.</param>
        /// <returns>The Unity asset path, or null if the path is not within the Unity project.</returns>
        public UnityAssetPath? ToUnityAssetPath(WorkspaceRelativePath wsPath)
        {
            string pathWithinUnity;

            if (IsUnityProjectAtWorkspaceRoot)
            {
                pathWithinUnity = wsPath.Value;
            }
            else
            {
                // Remove the Unity project offset
                var remainder = wsPath.RemovePrefix(UnityProjectOffset);
                if (remainder == null)
                    return null; // Path is not within the Unity project

                var pathWithinUnityProject = remainder.Value;
                pathWithinUnity = pathWithinUnityProject.Value;
            }

            // Try to create a Unity asset path
            if (UnityAssetPath.TryCreate(pathWithinUnity, out var assetPath))
                return assetPath;

            return null;
        }

        /// <summary>
        /// Converts a Unity asset path to an absolute path.
        /// </summary>
        /// <param name="assetPath">The Unity asset path.</param>
        /// <returns>The absolute path.</returns>
        public AbsolutePath ToAbsolute(UnityAssetPath assetPath)
        {
            return UnityProjectRoot.Combine(assetPath.Value);
        }

        /// <summary>
        /// Converts a workspace-relative path to an absolute path.
        /// </summary>
        /// <param name="wsPath">The workspace-relative path.</param>
        /// <returns>The absolute path.</returns>
        public AbsolutePath ToAbsolute(WorkspaceRelativePath wsPath)
        {
            return WorkspaceRoot.Combine(wsPath);
        }

        /// <summary>
        /// Converts an absolute path to a workspace-relative path.
        /// </summary>
        /// <param name="absPath">The absolute path.</param>
        /// <returns>The workspace-relative path, or null if path is not within workspace.</returns>
        public WorkspaceRelativePath? ToWorkspaceRelative(AbsolutePath absPath)
        {
            var relativePath = PathNormalizer.GetRelativePath(WorkspaceRoot.Value, absPath.Value);
            if (relativePath == null)
                return null;

            return new WorkspaceRelativePath(relativePath);
        }

        /// <summary>
        /// Converts an absolute path to a Unity asset path.
        /// </summary>
        /// <param name="absPath">The absolute path.</param>
        /// <returns>The Unity asset path, or null if path is not within Unity project.</returns>
        public UnityAssetPath? ToUnityAssetPath(AbsolutePath absPath)
        {
            var relativePath = PathNormalizer.GetRelativePath(UnityProjectRoot.Value, absPath.Value);
            if (relativePath == null)
                return null;

            if (UnityAssetPath.TryCreate(relativePath, out var assetPath))
                return assetPath;

            return null;
        }

        /// <summary>
        /// Checks if a workspace-relative path is within the Unity project.
        /// </summary>
        /// <param name="wsPath">The workspace-relative path.</param>
        /// <returns>True if the path is within the Unity project.</returns>
        public bool IsWithinUnityProject(WorkspaceRelativePath wsPath)
        {
            if (IsUnityProjectAtWorkspaceRoot)
            {
                // Any path that starts with Assets/ or Packages/ is within Unity
                return UnityAssetPath.TryCreate(wsPath.Value, out _);
            }

            // Path must start with the Unity project offset
            if (!wsPath.StartsWith(UnityProjectOffset))
                return false;

            // And the remainder must be a valid Unity asset path
            var remainder = wsPath.RemovePrefix(UnityProjectOffset);
            if (remainder == null)
                return false;

            var pathWithinUnityProject = remainder.Value;
            return UnityAssetPath.TryCreate(pathWithinUnityProject.Value, out _);
        }
    }
}
