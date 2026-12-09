#nullable enable

using System;

namespace Diversion.Editor.Core.Paths
{
    /// <summary>
    /// Represents a path relative to the Diversion workspace root.
    /// Example: "unity-project/Assets/Scenes/Main.unity"
    /// Stored in Unix-style format (forward slashes).
    /// </summary>
    public readonly struct WorkspaceRelativePath : IEquatable<WorkspaceRelativePath>
    {
        /// <summary>
        /// The path in Unix-style format (forward slashes).
        /// Always relative (never starts with drive letter or /).
        /// </summary>
        public string Value { get; }

        /// <summary>
        /// Creates a new WorkspaceRelativePath.
        /// </summary>
        /// <param name="path">The relative path. Must not be absolute.</param>
        /// <exception cref="ArgumentException">Thrown if path is absolute.</exception>
        public WorkspaceRelativePath(string path)
        {
            if (!IsValidRelativePath(path, out var normalized))
            {
                throw new ArgumentException(
                    $"Workspace-relative path must not be absolute. Got: '{path}'",
                    nameof(path));
            }

            Value = normalized;
        }

        /// <summary>
        /// Private constructor for TryCreate pattern and internal use.
        /// </summary>
        private WorkspaceRelativePath(string path, bool validated)
        {
            Value = path;
        }

        /// <summary>
        /// Tries to create a WorkspaceRelativePath without throwing.
        /// </summary>
        /// <param name="path">The path to validate.</param>
        /// <param name="result">The created path if valid.</param>
        /// <returns>True if the path is valid, false otherwise.</returns>
        public static bool TryCreate(string? path, out WorkspaceRelativePath result)
        {
            if (IsValidRelativePath(path, out var normalized))
            {
                result = new WorkspaceRelativePath(normalized, validated: true);
                return true;
            }

            result = default;
            return false;
        }

        /// <summary>
        /// Validates that a path is relative (not absolute).
        /// </summary>
        private static bool IsValidRelativePath(string? path, out string normalized)
        {
            normalized = string.Empty;

            if (path == null)
                return false;

            // Allow empty string as valid relative path (represents workspace root)
            if (path.Length == 0)
            {
                normalized = string.Empty;
                return true;
            }

            normalized = PathNormalizer.Normalize(path);

            // Must not be absolute
            if (PathNormalizer.IsAbsolutePath(normalized))
                return false;

            // Remove leading "./" if present
            if (normalized.StartsWith("./"))
                normalized = normalized.Substring(2);

            return true;
        }

        /// <summary>
        /// Gets whether this path is empty (represents the workspace root).
        /// </summary>
        public bool IsEmpty => string.IsNullOrEmpty(Value);

        /// <summary>
        /// Gets the file name from the path.
        /// </summary>
        public string FileName
        {
            get
            {
                if (string.IsNullOrEmpty(Value))
                    return string.Empty;

                var lastSlash = Value.LastIndexOf('/');
                return lastSlash >= 0 ? Value.Substring(lastSlash + 1) : Value;
            }
        }

        /// <summary>
        /// Gets the directory path (everything before the last '/').
        /// </summary>
        public string? Directory
        {
            get
            {
                if (string.IsNullOrEmpty(Value))
                    return null;

                var lastSlash = Value.LastIndexOf('/');
                return lastSlash >= 0 ? Value.Substring(0, lastSlash) : null;
            }
        }

        /// <summary>
        /// Checks if this path starts with the given prefix.
        /// </summary>
        /// <param name="prefix">The prefix to check.</param>
        /// <returns>True if this path starts with the prefix as a proper directory boundary.</returns>
        public bool StartsWith(string prefix)
        {
            return PathNormalizer.StartsWithPath(Value, prefix);
        }

        /// <summary>
        /// Removes a prefix from this path if present.
        /// </summary>
        /// <param name="prefix">The prefix to remove.</param>
        /// <returns>The path without the prefix, or null if prefix is not present.</returns>
        public WorkspaceRelativePath? RemovePrefix(string prefix)
        {
            var remainder = PathNormalizer.GetRelativePath(prefix, Value);
            if (remainder == null)
                return null;

            return new WorkspaceRelativePath(remainder, validated: true);
        }

        /// <summary>
        /// Combines this path with another relative path.
        /// </summary>
        /// <param name="relativePath">The path to append.</param>
        /// <returns>The combined path.</returns>
        public WorkspaceRelativePath Combine(string relativePath)
        {
            var combined = PathNormalizer.Combine(Value, relativePath);
            return new WorkspaceRelativePath(combined, validated: true);
        }

        public bool Equals(WorkspaceRelativePath other)
        {
            return PathNormalizer.PathEquals(Value, other.Value);
        }

        public override bool Equals(object? obj)
        {
            return obj is WorkspaceRelativePath other && Equals(other);
        }

        public override int GetHashCode()
        {
            return PathNormalizer.PathComparer.GetHashCode(Value ?? string.Empty);
        }

        public override string ToString() => Value;

        public static bool operator ==(WorkspaceRelativePath left, WorkspaceRelativePath right) => left.Equals(right);
        public static bool operator !=(WorkspaceRelativePath left, WorkspaceRelativePath right) => !left.Equals(right);

        /// <summary>
        /// Implicit conversion to string for compatibility.
        /// </summary>
        public static implicit operator string(WorkspaceRelativePath path) => path.Value;
    }
}
