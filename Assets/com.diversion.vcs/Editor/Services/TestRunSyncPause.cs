#nullable enable

using Diversion.Editor.Core;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Diversion.Editor.Services
{
    /// <summary>
    /// Pauses sync for the length of a Test Runner run, in the editor or with -runTests.
    /// Unity drops registered callbacks on every domain reload, so the provider registers
    /// again from OnActivate, which runs after each reload.
    /// </summary>
    internal sealed class TestRunSyncPause : IErrorCallbacks
    {
        private static TestRunSyncPause? s_Registered;

        public static void Register()
        {
            if (s_Registered != null)
                return;

            s_Registered = new TestRunSyncPause();
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(s_Registered);
            Object.DestroyImmediate(api);
        }

        public static void Unregister()
        {
            if (s_Registered == null)
                return;

            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.UnregisterCallbacks(s_Registered);
            Object.DestroyImmediate(api);
            s_Registered = null;
        }

        public void RunStarted(ITestAdaptor testsToRun)
        {
            SessionState.SetBool(DiversionVersionControlProvider.SessionTestRunActiveKey, true);
            DiversionVersionControlProvider.PauseSyncForBuildOrTests(SyncPauseOwner.Tests);
        }

        public void RunFinished(ITestResultAdaptor result)
        {
            EndRun();
        }

        // Unity calls this instead of RunFinished when a run aborts, for example on a compile error.
        public void OnError(string message)
        {
            EndRun();
        }

        public void TestStarted(ITestAdaptor test)
        {
        }

        public void TestFinished(ITestResultAdaptor result)
        {
        }

        private static void EndRun()
        {
            SessionState.SetBool(DiversionVersionControlProvider.SessionTestRunActiveKey, false);
            // Blocking: with -runTests, Unity exits right after this callback returns.
            DiversionVersionControlProvider.ResumeSyncAfter(SyncPauseOwner.Tests);
        }
    }
}
