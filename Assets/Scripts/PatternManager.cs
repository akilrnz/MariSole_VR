using System;
using UnityEngine;

public class PatternManager : MonoBehaviour
{
    public event Action<float> OverallProgressChanged;
    public event Action<int> PatternChecklistUpdated;
    public event Action TracingFinished;

    public GameObject[] patternGroups;

    private int currentPattern = 0;
    private int totalTracePoints;
    private int completedTracePoints;
    private int completedPatternCount;

    public float OverallProgress => totalTracePoints > 0
        ? (float)completedTracePoints / totalTracePoints
        : 0f;
    public int CompletedPatternCount => completedPatternCount;
    public int TotalPatterns => patternGroups?.Length ?? 0;

    private void Start()
    {
        if (!HasValidPatternGroups())
        {
            enabled = false;
            return;
        }

        currentPattern = 0;
        completedTracePoints = 0;
        completedPatternCount = 0;
        totalTracePoints = 0;

        foreach (GameObject patternGroup in patternGroups)
        {
            totalTracePoints +=
                patternGroup.GetComponentsInChildren<TracePoint>(true).Length;
        }

        for (int i = 0; i < patternGroups.Length; i++)
        {
            patternGroups[i].SetActive(false);
        }

        if (patternGroups.Length > 0)
        {
            ActivateCurrentPattern();
        }

        OverallProgressChanged?.Invoke(OverallProgress);
    }

    public void ReportPointCompleted()
    {
        completedTracePoints = Mathf.Min(
            completedTracePoints + 1,
            totalTracePoints
        );
        OverallProgressChanged?.Invoke(OverallProgress);
    }

    public void PatternCompleted()
    {
        Debug.Log("PATTERN MANAGER RECEIVED COMPLETION");

        if (!HasValidPatternGroups())
        {
            return;
        }

        int completedPatternIndex = currentPattern;
        completedPatternCount++;
        PatternChecklistUpdated?.Invoke(completedPatternIndex);

        if (currentPattern < patternGroups.Length)
        {
            patternGroups[currentPattern].SetActive(false);
        }

        currentPattern++;

        if (currentPattern < patternGroups.Length)
        {
            ActivateCurrentPattern();

            Debug.Log("Next Pattern Unlocked!");
        }
        else
        {
            Debug.Log("TRACING COMPLETE!");
            TracingFinished?.Invoke();
        }
    }

    private void ActivateCurrentPattern()
    {
        GameObject pattern = patternGroups[currentPattern];
        pattern.SetActive(true);

        // The patternGroups array contains the TracePointsParent objects in the
        // current scene, while PatternCompletionManager lives on their parent
        // pattern mesh (FrontVamp, SideQuart, Sockliner, etc.).
        PatternCompletionManager completionManager =
            pattern.GetComponentInParent<PatternCompletionManager>(true);

        if (completionManager != null)
        {
            completionManager.PreparePattern();
        }
        else
        {
            Debug.LogError(
                $"{pattern.name} has no PatternCompletionManager on itself or its parents."
            );
        }
    }

    private bool HasValidPatternGroups()
    {
        if (patternGroups == null || patternGroups.Length == 0)
        {
            Debug.LogError(
                "PatternManager has no Pattern Groups. Assign the tracing " +
                "parent objects in sequence in the Inspector.",
                this
            );
            return false;
        }

        for (int i = 0; i < patternGroups.Length; i++)
        {
            if (patternGroups[i] == null)
            {
                Debug.LogError(
                    $"PatternManager Pattern Groups element {i} is missing. " +
                    "Reassign that tracing parent in the Inspector.",
                    this
                );
                return false;
            }
        }

        return true;
    }
}
