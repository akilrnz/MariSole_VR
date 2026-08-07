using UnityEngine;

public class PatternCompletionManager : MonoBehaviour
{
    public PatternManager patternManager;

    private int totalPoints;
    private int completedPoints;

    private void Start()
    {
        totalPoints = GetComponentsInChildren<TracePoint>(true).Length;

        Debug.Log("Total Points: " + totalPoints);
    }

    public void PointCompleted()
    {
        completedPoints++;

        Debug.Log(
            "Progress: " +
            completedPoints +
            "/" +
            totalPoints
        );

        if (completedPoints >= totalPoints)
        {
            PatternCompleted();
        }
    }

    private void PatternCompleted()
    {
        Debug.Log("PATTERN COMPLETE!");

        if (patternManager != null)
        {
            patternManager.PatternCompleted();
        }
        else
        {
            Debug.LogError("Pattern Manager is NULL!");
        }
    }
}