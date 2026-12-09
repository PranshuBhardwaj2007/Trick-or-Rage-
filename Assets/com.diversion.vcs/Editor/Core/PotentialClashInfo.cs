#nullable enable

using System;
using System.Collections.Generic;

namespace Diversion.Editor.Core
{
    /// <summary>
    /// Information about a soft lock from another user editing the same file.
    /// This indicates that another user is editing the same file in a different workspace or branch.
    /// </summary>
    public class PotentialClashInfo
    {
        /// <summary>
        /// ID of the commit the ref is based on.
        /// </summary>
        public string CommitId { get; }

        /// <summary>
        /// ID of the workspace being edited in, if applicable.
        /// Empty string if the conflicting change was already committed.
        /// </summary>
        public string WorkspaceId { get; }

        /// <summary>
        /// Name of the branch, if applicable.
        /// </summary>
        public string BranchName { get; }

        /// <summary>
        /// Email of the other user editing the file.
        /// </summary>
        public string Email { get; }

        /// <summary>
        /// Full name of the other user editing the file.
        /// </summary>
        public string FullName { get; }

        /// <summary>
        /// Modification time in seconds since epoch UTC.
        /// A non-positive value (for example, 0 or -1) indicates that the timestamp is not available.
        /// </summary>
        public long Mtime { get; }

        /// <summary>
        /// Creates a new PotentialClashInfo instance.
        /// </summary>
        public PotentialClashInfo(
            string commitId,
            string workspaceId,
            string branchName,
            string email,
            string fullName,
            long mtime)
        {
            CommitId = commitId ?? string.Empty;
            WorkspaceId = workspaceId ?? string.Empty;
            BranchName = branchName ?? string.Empty;
            Email = email ?? string.Empty;
            FullName = fullName ?? string.Empty;
            Mtime = mtime;
        }

        /// <summary>
        /// Gets the display name for the user (full name or email if name not available).
        /// </summary>
        public string DisplayName => !string.IsNullOrEmpty(FullName) ? FullName : Email;
    }
}
