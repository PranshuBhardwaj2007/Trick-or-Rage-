#nullable enable

using System;

namespace Diversion.Editor.Core.Paths
{
    /// <summary>
    /// Represents a path relative to the Unity project root.
    /// Must start with "Assets/" or "Packages/".
    /// Stored in Unix-style format (forward slashes).
    /// </summary>
    public readonly struct UnityAssetPath : IEquatable<UnityAssetPath>
    {
        /// <summary>
        /// The path in Unix-style format (forward slashes).
        /// Always starts with "Assets/" or "Packages/".
        /// </summary>
        public string Value { get; }

        /// <summary>
        /// Creates a new UnityAssetPath.
        /// </summary>
        /// <param name="path">The asset path. Must start with "Assets/" or "Packages/".</param>
        /// <exception cref="ArgumentException">Thrown if path is invalid.</exception>
        public UnityAssetPath(string path)
        {
            if (!IsValidUnityAssetPath(path, out var normalized))
            {
                throw new ArgumentException(
                    $"Unity asset path must start with 'Assets/' or 'Packages/'. Got: '{path}'",
                    nameof(path));
            }

            Value = normalized;
        }

        /// <summary>
        /// Private constructor for TryCreate pattern.
        /// </summary>
        private UnityAssetPath(string path, bool validated)
        {
            Value = path;
        }

        /// <summary>
        /// Tries to create a UnityAssetPath without throwing.
        /// </summary>
        /// <param name="path">The path to validate.</param>
        /// <param name="result">The created path if valid.</param>
        /// <returns>True if the path is valid, false otherwise.</returns>
        public static bool TryCreate(string? path, out UnityAssetPath result)
        {
            if (IsValidUnityAssetPath(path, out var normalized))
            {
                result = new UnityAssetPath(normalized, validated: true);
                return true;
            }

            result = default;
            return false;
        }

        /// <summary>
        /// Validates that a path is a valid Unity asset path.
        /// </summary>
        private static bool IsValidUnityAssetPath(string? path, out string normalized)
        {
            normalized = string.Empty;

            if (string.IsNullOrEmpty(path))
                return false;

            normalized = PathNormalizer.Normalize(path!);

            // Must start with "Assets" or "Packages"
            if (normalized.StartsWith("Assets/", PathNormalizer.PathComparison) ||
                normalized.Equals("Assets", PathNormalizer.PathComparison))
            {
                return true;
            }

            if (normalized.StartsWith("Packages/", PathNormalizer.PathComparison) ||
                normalized.Equals("Packages", PathNormalizer.PathComparison))
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Gets whether this path is in the Assets folder.
        /// </summary>
        public bool IsInAssets =>
            Value.Equals("Assets", PathNormalizer.PathComparison) ||
            Value.StartsWith("Assets/", PathNormalizer.PathComparison);

        /// <summary>
        /// Gets whether this path is in the Packages folder.
        /// </summary>
        public bool IsInPackages =>
            Value.Equals("Packages", PathNormalizer.PathComparison) ||
            Value.StartsWith("Packages/", PathNormalizer.PathComparison);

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
        public string? Directory
        {
            get
            {
                var lastSlash = Value.LastIndexOf('/');
                return lastSlash >= 0 ? Value.Substring(0, lastSlash) : null;
            }
        }

        public bool Equals(UnityAssetPath other)
        {
            return PathNormalizer.PathEquals(Value, other.Value);
        }

        public override bool Equals(object? obj)
        {
            return obj is UnityAssetPath other && Equals(other);
        }

        public override int GetHashCode()
        {
            return PathNormalizer.PathComparer.GetHashCode(Value ?? string.Empty);
        }

        public override string ToString() => Value;

        public static bool operator ==(UnityAssetPath left, UnityAssetPath right) => left.Equals(right);
        public static bool operator !=(UnityAssetPath left, UnityAssetPath right) => !left.Equals(right);

        /// <summary>
        /// Implicit conversion to string for compatibility.
        /// </summary>
        public static implicit operator string(UnityAssetPath path) => path.Value;
    }
}
