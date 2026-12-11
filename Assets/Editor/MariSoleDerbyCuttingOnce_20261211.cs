using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
internal static class MariSoleDerbyCuttingOnce_20261211
{
    private const string Menu = "MariSole/Test Derby Cutting Once";
    private const string ExistingModeMenu = "MariSole/Workshop/Test Unguided from Shoe Selection";
    private const string Pending = "MariSole.DerbyCuttingOnce.20261211.Pending";
    private const string Used = "MariSole.DerbyCuttingOnce.20261211.Used";
    private const string Asset = "Assets/Editor/MariSoleDerbyCuttingOnce_20261211.cs";
    private const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Instance;

    static MariSoleDerbyCuttingOnce_20261211()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    [MenuItem(Menu, true)]
    private static bool CanBegin() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        SceneManager.GetActiveScene().path == "Assets/Scenes/Workshop Module.unity";

    [MenuItem(Menu)]
    private static void Begin()
    {
        SessionState.SetBool(Pending, true);
        if (!EditorApplication.ExecuteMenuItem(ExistingModeMenu))
        {
            SessionState.EraseBool(Pending);
            Debug.LogError("[Derby Cutting Once] Unable to start Unguided Play Mode.");
        }
    }

    private static void OnPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Pending, false))
        {
            SessionState.EraseBool(Pending);
            SessionState.SetBool(Used, true);
            EditorApplication.update += Prepare;
        }
        else if (change == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Used, false))
        {
            EditorApplication.update -= Prepare;
            SessionState.EraseBool(Used);
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    AssetDatabase.DeleteAsset(Asset);
            };
        }
    }

    private static void Prepare()
    {
        if (Time.frameCount < 3 || WorkshopSessionManager.Instance == null) return;
        EditorApplication.update -= Prepare;
        try
        {
            var session = WorkshopSessionManager.Instance;
            Require(!WorkshopGuidanceMode.IsGuided && session.CurrentProcess == WorkshopProcess.ShoeSelection,
                "Unguided Shoe Selection did not activate.");
            var derby = session.AvailableShoes.First(s => string.Equals(s.ShoeId, "derby", StringComparison.OrdinalIgnoreCase));
            Require(session.SelectShoe(derby), session.LastValidationMessage);
            var leather = (LeatherRespawn)typeof(WorkshopSessionManager).GetField("leather", Fields).GetValue(session);
            var snap = UnityEngine.Object.FindFirstObjectByType<LeatherSnapZone>();
            typeof(LeatherRespawn).GetField("hasBeenGrabbed", Fields).SetValue(leather, true);
            Require(leather.TrySnapTo(snap.snapPoint) && leather.GetComponent<LeatherWorkflow>().ConfirmLeather(),
                "Could not prepare the leather and start tracing.");
            var patterns = UnityEngine.Object.FindFirstObjectByType<PatternManager>();
            Require(patterns.TotalPatterns == 8, $"Expected 8 Derby patterns, found {patterns.TotalPatterns}.");
            var active = typeof(PatternManager).GetField("activeTracingPattern", Fields);
            for (int i = 0; i < patterns.TotalPatterns; i++)
            {
                var group = (PatternCompletionManager)active.GetValue(patterns);
                foreach (TracePoint point in group.GetComponentsInChildren<TracePoint>(true))
                    group.TryCompletePoint(point);
            }
            Require(patterns.CompletedPatternCount == 8, "Not all Derby patterns were traced.");
            var panels = WorkshopEditablePanels.Instance;
            ((Button)typeof(WorkshopEditablePanels).GetField("stageContinueButton", Fields).GetValue(panels))
                .onClick.Invoke();
            var cutting = session.GetComponent<CuttingManager>();
            var cutPatterns = (IList)typeof(CuttingManager).GetField("patterns", Fields).GetValue(cutting);
            int dashCount = 0, cutCount = 0;
            foreach (object pattern in cutPatterns)
            {
                dashCount += ((IList)pattern.GetType().GetProperty("Dashes").GetValue(pattern)).Count;
                cutCount += (int)pattern.GetType().GetProperty("CompletedDashCount").GetValue(pattern);
            }
            Require(session.CurrentProcess == WorkshopProcess.Cutting && cutPatterns.Count == 8 &&
                (bool)typeof(CuttingManager).GetField("cuttingActive", Fields).GetValue(cutting),
                "Derby Cutting did not become active.");
            Require(dashCount == 121 && cutCount == 0, $"Expected 121 untouched dashes, found {dashCount} with {cutCount} cut.");
            Require(!(bool)typeof(CuttingManager).GetField("timedAttemptRunning", Fields).GetValue(cutting),
                "Cutting timer had already started.");
            Debug.Log("[Derby Cutting Once] READY: Unguided Derby Cutting; 8/8 traced; 0/121 cut; timer waiting for first scissors grab.");
        }
        catch (Exception error)
        {
            Debug.LogError("[Derby Cutting Once] Setup failed: " + error);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
