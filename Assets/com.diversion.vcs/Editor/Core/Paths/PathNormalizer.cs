#nullable enable

using System;
using System.Runtime.InteropServices;

namespace Diversion.Editor.Core.Paths
{
    /// <summary>
    /// Static utility for path normalization. All paths are stored in Unix-style format.
    /// </summary>
    public static class PathNormalizer
    {
        // A value holding one of these is not a bare extension, so Path.GetExtension could never
        // produce it and it could never match a file.
        private static readonly char[] InvalidExtensionChars = { '/', '\\', '.', ' ', '\t' };

        /// <summary>
        /// Normalizes a file extension to lower case with a single leading dot, so "CS", ".cs" and
        /// " .Cs " all give ".cs".
        /// </summary>
        /// <returns>The normalized extension, or "" when the value is not a bare extension.</returns>
        public static string NormalizeExtension(string? extension)
        {
            var trimmed = extension?.Trim().TrimStart('.');
            if (string.IsNullOrEmpty(trimmed) || trimmed!.IndexOfAny(InvalidExtensionChars) >= 0)
            {
                return string.Empty;
            }

            return "." + trimmed.ToLowerInvariant();
        }

        /// <summary>
        /// Whether the current platform is Windows. Can be overridden for testing.
        /// </summary>
        internal static bool? IsWindowsOverride { get; set; }

        /// <summary>
        /// Whether the current platform is Windows.
        /// </summary>
        public static bool IsWindows => IsWindowsOverride ?? RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

        /// <summary>
        /// String comparison for path equality.
        /// Case-insensitive on Windows, case-sensitive on macOS/Linux.
        /// </summary>
        public static StringComparison PathComparison =>
            IsWindows
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

        /// <summary>
        /// StringComparer for path dictionary keys.
        /// Case-insensitive on Windows, case-sensitive on macOS/Linux.
        /// </summary>
        public static StringComparer PathComparer =>
            IsWindows
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal;

        /// <summary>
        /// Normalizes a path to Unix-style format:
        /// - Converts backslashes to forward slashes
        /// - Resolves "." and ".." segments
        /// - Trims trailing slashes (except root "/" or "C:/")
        /// - Trims trailing whitespace on Windows (not valid in Windows paths)
        /// </summary>
        /// <param name="path">The path to normalize.</param>
        /// <returns>The normalized path in Unix-style format.</returns>
        public static string Normalize(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            // Trim trailing whitespace on Windows (trailing spaces not valid in Windows paths)
            // On Unix, trailing spaces are valid path characters
            if (IsWindows)
                path = path.TrimEnd();

            // Convert backslashes to forward slashes
            path = path.Replace('\\', '/');

            // Resolve . and .. segments
            path = ResolveDotSegments(path);

            // Trim trailing slashes, but preserve root paths
            while (path.Length > 1 && path.EndsWith("/"))
            {
                // Preserve "C:/" style Windows roots (only relevant when running on Windows)
                if (IsWindows && path.Length == 3 && char.IsLetter(path[0]) && path[1] == ':')
                    break;

                path = path.Substring(0, path.Length - 1);
            }

            return path;
        }

        /// <summary>
        /// Resolves "." (current directory) and ".." (parent directory) segments in a path.
        /// </summary>
        private static string ResolveDotSegments(string path)
        {
            if (!path.Contains("."))
                return path;

            // Extract prefix (root indicator) from the path
            var prefix = "";
            var workPath = path;
            if (IsWindows && path.Length >= 2 && char.IsLetter(path[0]) && path[1] == ':')
            {
                // Windows drive letter prefix (e.g., "C:" or "C:/")
                if (path.Length >= 3 && path[2] == '/')
                {
                    prefix = path.Substring(0, 3); // "C:/"
                    workPath = path.Substring(3);
                }
                else
                {
                    prefix = path.Substring(0, 2); // "C:"
                    workPath = path.Substring(2);
                }
            }
            else if (path.StartsWith("/"))
            {
                // Unix absolute path
                prefix = "/";
                workPath = path.Substring(1);
            }

            var segments = workPath.Split(new[] { '/' }, StringSplitOptions.None);
            var result = new System.Collections.Generic.List<string>();

            foreach (var segment in segments)
            {
                if (segment == "." || segment == "")
                {
                    // Skip current directory marker and empty segments
                    continue;
                }
                else if (segment == "..")
                {
                    // Go up one directory if possible
                    if (result.Count > 0 && result[result.Count - 1] != "..")
                    {
                        result.RemoveAt(result.Count - 1);
                    }
                    else if (prefix == "")
                    {
                        // Relative path - keep the ".." for paths like "../foo"
                        result.Add("..");
                    }
                    // For absolute paths, ignore ".." that would go above root
                }
                else
                {
                    result.Add(segment);
                }
            }

            if (result.Count == 0)
            {
                // Return just the prefix (root) or empty for relative paths
                if (prefix == "/" || prefix.EndsWith("/"))
                    return prefix.TrimEnd('/') + "/";
                return prefix != "" ? prefix + "/" : ".";
            }

            return prefix + string.Join("/", result);
        }

        /// <summary>
        /// Checks if pathA starts with pathB as a directory prefix.
        /// Handles directory boundaries (prevents "Assets/foo" matching "Assets/foobar").
        /// Normalizes inputs internally.
        /// </summary>
        /// <param name="pathA">The path to check.</param>
        /// <param name="pathB">The prefix path.</param>
        /// <returns>True if pathA starts with pathB as a proper directory prefix.</returns>
        public static bool StartsWithPath(string pathA, string pathB)
        {
            if (string.IsNullOrEmpty(pathB))
                return true;

            if (string.IsNullOrEmpty(pathA))
                return false;

            // Normalize inputs
            pathA = Normalize(pathA);
            pathB = Normalize(pathB);

            // Check if pathA starts with pathB using platform-appropriate comparison
            if (!pathA.StartsWith(pathB, PathComparison))
                return false;

            // Exact match
            if (pathA.Length == pathB.Length)
                return true;

            // pathA is longer - ensure it's a proper directory boundary
            // After normalization, only root paths ("/" or "C:/") end with "/"
            if (pathB.EndsWith("/"))
                return true;

            // For non-root paths, the next char in pathA must be '/'
            return pathA[pathB.Length] == '/';
        }

        /// <summary>
        /// Converts a native OS path to Unix-style.
        /// Input: "C:\Users\dev\project" (Windows) or "/Users/dev/project" (macOS)
        /// Output: "C:/Users/dev/project" or "/Users/dev/project"
        /// </summary>
        /// <param name="nativePath">The native OS path.</param>
        /// <returns>The path in Unix-style format.</returns>
        public static string FromNativePath(string nativePath)
        {
            return Normalize(nativePath);
        }

        /// <summary>
        /// Converts Unix-style path to native OS format for filesystem operations.
        /// Use when calling File.Exists(), Directory.GetFiles(), etc.
        /// </summary>
        /// <param name="unixPath">The Unix-style path.</param>
        /// <returns>The path in native OS format.</returns>
        public static string ToNativePath(string unixPath)
        {
            if (string.IsNullOrEmpty(unixPath))
                return unixPath;

            if (IsWindows)
            {
                return unixPath.Replace('/', '\\');
            }

            return unixPath;
        }

        /// <summary>
        /// Checks if a path is absolute for the current OS.
        /// Windows: starts with drive letter (C:/) or UNC path (//)
        /// macOS/Linux: starts with /
        /// </summary>
        /// <param name="path">The normalized path to check.</param>
        /// <returns>True if the path is absolute for the current OS.</returns>
        public static bool IsAbsolutePath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;

            if (IsWindows)
            {
                // Windows: drive letter (C:/) or UNC path (//)
                if (path.Length >= 2 && char.IsLetter(path[0]) && path[1] == ':')
                    return true;

                if (path.StartsWith("//"))
                    return true;

                return false;
            }
            else
            {
                // macOS/Linux: starts with /
                return path.StartsWith("/");
            }
        }

        /// <summary>
        /// Compares two paths for equality using platform-appropriate comparison.
        /// Normalizes inputs internally.
        /// </summary>
        /// <param name="pathA">First path.</param>
        /// <param name="pathB">Second path.</param>
        /// <returns>True if the paths are equal.</returns>
        public static bool PathEquals(string? pathA, string? pathB)
        {
            if (pathA == null && pathB == null)
                return true;
            if (pathA == null || pathB == null)
                return false;

            // Normalize inputs
            pathA = Normalize(pathA);
            pathB = Normalize(pathB);

            return string.Equals(pathA, pathB, PathComparison);
        }

        /// <summary>
        /// Gets the relative path from a base path to a target path.
        /// Normalizes inputs internally.
        /// </summary>
        /// <param name="basePath">The base path.</param>
        /// <param name="targetPath">The target path.</param>
        /// <returns>The relative path from base to target, or null if target is not under base.</returns>
        public static string? GetRelativePath(string basePath, string targetPath)
        {
            // Normalize inputs
            basePath = Normalize(basePath);
            targetPath = Normalize(targetPath);

            if (!StartsWithPath(targetPath, basePath))
                return null;

            if (targetPath.Length == basePath.Length)
                return "";

            // Empty base path means target is the relative path
            if (string.IsNullOrEmpty(basePath))
                return targetPath;

            // Skip the base path and the separator
            var startIndex = basePath.Length;
            if (!basePath.EndsWith("/") && targetPath.Length > basePath.Length)
                startIndex++; // Skip the '/'

            return targetPath.Substring(startIndex);
        }

        /// <summary>
        /// Combines two path segments, ensuring a single separator between them.
        /// Normalizes inputs internally and always returns Unix-style paths.
        /// </summary>
        /// <remarks>
        /// We don't use System.IO.Path.Combine because it uses platform-specific separators
        /// (backslashes on Windows), but we need consistent Unix-style paths for storage.
        /// </remarks>
        /// <param name="basePath">The base path.</param>
        /// <param name="relativePath">The relative path to append.</param>
        /// <returns>The combined path in normalized Unix-style form.</returns>
        public static string Combine(string basePath, string relativePath)
        {
            // Normalize inputs (handles null gracefully)
            basePath = Normalize(basePath);
            relativePath = Normalize(relativePath);

            if (string.IsNullOrEmpty(basePath))
                return relativePath ?? string.Empty;
            if (string.IsNullOrEmpty(relativePath))
                return basePath;

            // Remove leading slash from relative path
            if (relativePath.StartsWith("/"))
                relativePath = relativePath.Substring(1);

            if (basePath.EndsWith("/"))
                return basePath + relativePath;

            return basePath + "/" + relativePath;
        }
    }
}
