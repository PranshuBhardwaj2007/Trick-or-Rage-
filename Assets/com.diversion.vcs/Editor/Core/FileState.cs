#nullable enable

using System.Collections.Generic;
using Diversion.Editor.Core.Paths;

namespace Diversion.Editor.Core
{
    /// <summary>
    /// Represents the change type of a file in the workspace.
    /// </summary>
    public enum FileChangeType
    {
        /// <summary>File has no changes.</summary>
        Unchanged,
        /// <summary>File is newly added.</summary>
        Added,
        /// <summary>File has been modified.</summary>
        Modified,
        /// <summary>File has been deleted.</summary>
        Deleted,
        /// <summary>File has been moved or renamed.</summary>
        Moved
    }

    /// <summary>
    /// Represents the cached state of a file in the workspace.
    /// Includes both local change type and potential clashes from other users.
    /// </summary>
    public class FileState
    {
        /// <summary>
        /// The workspace-relative path of the file.
        /// </summary>
        public WorkspaceRelativePath Path { get; }

        /// <summary>
        /// The change type of the file.
        /// </summary>
        public FileChangeType ChangeType { get; }

        /// <summary>
        /// Potential clashes from other users editing this file.
        /// Null if no clash data is available, empty list if explicitly no clashes.
        /// </summary>
        public IReadOnlyList<PotentialClashInfo>? PotentialClashes { get; }

        /// <summary>
        /// Gets whether this file has any potential clashes with other users.
        /// </summary>
        public bool HasPotentialClashes => PotentialClashes?.Count > 0;

        /// <summary>
        /// Creates a new FileState instance without potential clash information.
        /// </summary>
        /// <param name="path">The workspace-relative path of the file.</param>
        /// <param name="changeType">The change type of the file.</param>
        public FileState(WorkspaceRelativePath path, FileChangeType changeType)
            : this(path, changeType, null)
        {
        }

        /// <summary>
        /// Creates a new FileState instance with potential clash information.
        /// </summary>
        /// <param name="path">The workspace-relative path of the file.</param>
        /// <param name="changeType">The change type of the file.</param>
        /// <param name="potentialClashes">Potential clashes from other users, or null if unknown.</param>
        public FileState(WorkspaceRelativePath path, FileChangeType changeType, IReadOnlyList<PotentialClashInfo>? potentialClashes)
        {
            Path = path;
            ChangeType = changeType;
            PotentialClashes = potentialClashes;
        }
    }
}
