#nullable enable

using Diversion.Editor.Core;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Diversion.Editor.Services
{
    /// <summary>
    /// Pauses sync when a player build starts: from the Build window, a build script, or
    /// batch mode. Unity does not call the postprocess step when a build fails; then the
    /// refresh loop resumes once the build is over, or the quit handler does in batch mode.
    /// </summary>
    internal sealed class BuildSyncPause : BuildPlayerProcessor, IPreprocessBuildWithReport
    {
        // PrepareForBuild runs before the preprocess steps. Addressables builds its content
        // here (callbackOrder 1), so we pause before it.
        public override int callbackOrder => int.MinValue;

        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            DiversionVersionControlProvider.IsPreparingBuild = true;
            DiversionVersionControlProvider.PauseSyncForBuildOrTests(SyncPauseOwner.Build);
        }

        // From here BuildPipeline.isBuildingPlayer is true until the build ends.
        public void OnPreprocessBuild(BuildReport report)
        {
            DiversionVersionControlProvider.IsPreparingBuild = false;
        }
    }

    /// <summary>
    /// Resumes sync when a player build ends.
    /// </summary>
    internal sealed class BuildSyncResume : IPostprocessBuildWithReport
    {
        // Resume after every other postprocess step: some of them write files.
        public int callbackOrder => int.MaxValue;

        public void OnPostprocessBuild(BuildReport report)
        {
            DiversionVersionControlProvider.ResumeSyncAfter(SyncPauseOwner.Build);
        }
    }
}
