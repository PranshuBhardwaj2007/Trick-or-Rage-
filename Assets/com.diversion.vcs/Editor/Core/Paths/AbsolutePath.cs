#nullable enable

using System;

namespace Diversion.Editor.Core.Paths
{
    /// <summary>
    /// Represents an absolute filesystem path.
    /// Stored in Unix-style format (forward slashes).
    /// Windows: "C:/Users/dev/project"
    /// macOS: "/Users/dev/project"
    /// </summary>
    public readonly struct AbsolutePath : IEquatable<AbsolutePath>
    {
        /// <summary>
        /// The path in Unix-style format (forward slashes).
        /// Windows: "C:/Users/dev/project"
        /// macOS: "/Users/dev/project"
        /// </summary>
        public string Value { get; }

        /// <summary>
        /// Creates a new AbsolutePath.
        /// </summary>
        /// <param name="path">The absolute path. Must be rooted (start with drive letter or /).</param>
        /// <exception cref="ArgumentException">Thrown if path is not absolute.</exception>
        public AbsolutePath(string path)
        {
            if (!IsValidAbsolutePath(path, out var normalized))
            {
                throw new ArgumentException(
                    $"Path must be absolute (start with drive letter or /). Got: '{path}'",
                    nameof(path));
            }

            Value = normalized;
        }

        /// <summary>
        /// Private constructor for TryCreate pattern.
        /// </summary>
        private AbsolutePath(string path, bool validated)
        {
            Value = path;
        }

        /// <summary>
        /// Tries to create an AbsolutePath without throwing.
        /// </summary>
        /// <param name="path">The path to validate.</param>
        /// <param name="result">The created path if valid.</param>
        /// <returns>True if the path is valid, false otherwise.</returns>
        public static bool TryCreate(string? path, out AbsolutePath result)
        {
            if (IsValidAbsolutePath(path, out var normalized))
            {
                result = new AbsolutePath(normalized, validated: true);
                return true;
            }

            result = default;
            return false;
        }

        /// <summary>
        /// Creates from a native OS path (auto-normalizes).
        /// </summary>
        /// <param name="nativePath">The native OS path.</param>
        /// <returns>The AbsolutePath.</returns>
        /// <exception cref="ArgumentException">Thrown if path is not absolute.</exception>
        public static AbsolutePath FromNative(string nativePath)
        {
            return new AbsolutePath(nativePath);
        }

        /// <summary>
        /// Tries to create from a native OS path without throwing.
        /// </summary>
        /// <param name="nativePath">The native OS path.</param>
        /// <param name="result">The created path if valid.</param>
        /// <returns>True if the path is valid, false otherwise.</returns>
        public static bool TryFromNative(string? nativePath, out AbsolutePath result)
        {
            return TryCreate(nativePath, out result);
        }

        /// <summary>
        /// Returns the path in native OS format for filesystem operations.
        /// </summary>
        /// <returns>The path with OS-appropriate separators.</returns>
        public string ToNative()
        {
            return PathNormalizer.ToNativePath(Value);
        }

        /// <summary>
        /// Validates that a path is absolute.
        /// </summary>
        private static bool IsValidAbsolutePath(string? path, out string normalized)
        {
            normalized = string.Empty;

            if (string.IsNullOrEmpty(path))
                return false;

            normalized = PathNormalizer.Normalize(path!);

            return PathNormalizer.IsAbsolutePath(normalized);
        }

        /// <summary>
        /// Gets the file name from the path.
        /// </summary>
        public string FileName
        {
            get
            {
                var lastSlash = Value.LastIndexOf('/');
                return lastSlash >= 0 ? Value.Substring(lastSlash + 1) : Value;
            }
        }

        /// <summary>
        /// Gets the directory path (everything before the last '/').
        /// </summary>
        public AbsolutePath? Parent
        {
            get
            {
                var lastSlash = Value.LastIndexOf('/');

                // Unix root "/" - lastSlash is 0
                if (lastSlash <= 0)
                    return null;

                // Windows drive root (C:/) - lastSlash is 2
                if (PathNormalizer.IsWindows &&
                    lastSlash == 2 && Value.Length >= 2 && Value[1] == ':')
                {
                    return null;
                }

                var parentPath = Value.Substring(0, lastSlash);
                return TryCreate(parentPath, out var parent) ? parent : null;
            }
        }

        /// <summary>
        /// Checks if this path contains the specified child path.
        /// </summary>
        /// <param name="childPath">The potential child path.</param>
        /// <returns>True if childPath is under this path.</returns>
        public bool Contains(AbsolutePath childPath)
        {
            return PathNormalizer.StartsWithPath(childPath.Value, Value);
        }

        /// <summary>
        /// Combines this path with a relative path.
        /// </summary>
        /// <param name="relativePath">The relative path to append.</param>
        /// <returns>The combined absolute path.</returns>
        public AbsolutePath Combine(string relativePath)
        {
            return new AbsolutePath(PathNormalizer.Combine(Value, relativePath));
        }

        /// <summary>
        /// Combines this path with a WorkspaceRelativePath.
        /// </summary>
        /// <param name="relativePath">The workspace-relative path to append.</param>
        /// <returns>The combined absolute path.</returns>
        public AbsolutePath Combine(WorkspaceRelativePath relativePath)
        {
            return new AbsolutePath(PathNormalizer.Combine(Value, relativePath.Value));
        }

        public bool Equals(AbsolutePath other)
        {
            return PathNormalizer.PathEquals(Value, other.Value);
        }

        public override bool Equals(object? obj)
        {
            return obj is AbsolutePath other && Equals(other);
        }

        public override int GetHashCode()
        {
            return PathNormalizer.PathComparer.GetHashCode(Value ?? string.Empty);
        }

        public override string ToString() => Value;

        public static bool operator ==(AbsolutePath left, AbsolutePath right) => left.Equals(right);
        public static bool operator !=(AbsolutePath left, AbsolutePath right) => !left.Equals(right);

        /// <summary>
        /// Implicit conversion to string for compatibility.
        /// </summary>
        public static implicit operator string(AbsolutePath path) => path.Value;
    }
}
