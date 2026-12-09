#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Diversion.Editor.Core.Paths;

namespace Diversion.Editor.Core
{
    /// <summary>
    /// File extensions whose contents merge cleanly, so two people editing one of them do not need
    /// a blocking dialog. Call from the main thread only.
    /// </summary>
    /// <remarks>
    /// The list names what is safe, not what is risky, so a format nobody wrote down keeps its
    /// warning instead of silently losing it.
    /// </remarks>
    public static class MergeableFileTypes
    {
        /// <summary>
        /// What ships with the plugin. A project with no list of its own uses these.
        /// </summary>
        private static readonly string[] ShippedExtensions =
        {
            ".asmdef", ".asmref", ".c", ".cginc", ".compute", ".cpp", ".cs", ".csv", ".glslinc",
            ".h", ".hlsl", ".hpp", ".java", ".json", ".m", ".md", ".mm", ".raytrace", ".shader",
            ".txt", ".uss", ".uxml", ".xml",
        };

        private static HashSet<string>? s_Extensions;

        public static IReadOnlyList<string> DefaultExtensions => Sorted(ShippedExtensions);

        public static IReadOnlyList<string> Extensions => Sorted(Load());

        public static bool HasProjectOverride => DiversionSettings.instance.MergeableExtensions.Count > 0;

        /// <summary>
        /// Whether edits to <paramref name="path"/> merge cleanly and so need no soft lock dialog.
        /// False for an unknown extension and for a file without one.
        /// </summary>
        public static bool IsMergeable(string? path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            var extension = PathNormalizer.NormalizeExtension(Path.GetExtension(path));
            return extension.Length > 0 && Load().Contains(extension);
        }

        /// <summary>
        /// Replaces the project's list, dropping blanks and duplicates. Saving an empty list puts
        /// the project back on the shipped extensions.
        /// </summary>
        public static void Save(IEnumerable<string> extensions)
        {
            var normalized = Normalize(extensions).OrderBy(e => e, StringComparer.Ordinal).ToList();

            // Storing the shipped list as a project list would freeze it, so the project would stop
            // picking up extensions added in later plugin versions.
            var isShippedList = normalized.SequenceEqual(DefaultExtensions, StringComparer.Ordinal);

            DiversionSettings.instance.SetMergeableExtensions(
                isShippedList ? Array.Empty<string>() : normalized);
            Reload();
        }

        public static void Reload()
        {
            s_Extensions = null;
        }

        private static IEnumerable<string> Normalize(IEnumerable<string> extensions) =>
            extensions.Select(PathNormalizer.NormalizeExtension).Where(e => e.Length > 0).Distinct();

        private static IReadOnlyList<string> Sorted(IEnumerable<string> extensions) =>
            extensions.OrderBy(e => e, StringComparer.Ordinal).ToList();

        private static HashSet<string> Load()
        {
            if (s_Extensions != null)
            {
                return s_Extensions;
            }

            var project = DiversionSettings.instance.MergeableExtensions;
            s_Extensions = new HashSet<string>(
                project.Count > 0 ? Normalize(project) : ShippedExtensions, StringComparer.Ordinal);
            return s_Extensions;
        }
    }
}
