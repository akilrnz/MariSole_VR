using UnityEngine;

public class PatternCompletionManager : MonoBehaviour
{
    public PatternManager patternManager;

    [Tooltip("Optional stable ID such as Crocodile_FrontVamp. Uses the GameObject name when left blank.")]
    [SerializeField] private string patternId;
    [SerializeField] private TraceLineManager traceLineManager;

    private int totalPoints;
    private int completedPoints;

    public void PreparePattern()
    {
        TracePoint[] tracePoints = GetComponentsInChildren<TracePoint>(true);
        totalPoints = tracePoints.Length;
        completedPoints = 0;

        foreach (TracePoint tracePoint in tracePoints)
        {
            tracePoint.ResetPoint();
        }

        if (traceLineManager == null)
        {
            traceLineManager = FindFirstObjectByType<TraceLineManager>();
        }

        if (traceLineManager == null)
        {
            GameObject tracingContainer = GameObject.Find("TracingContainer");
            if (tracingContainer == null)
            {
                tracingContainer = new GameObject("TracingContainer");
            }

            traceLineManager = tracingContainer.GetComponent<TraceLineManager>();
            if (traceLineManager == null)
            {
                traceLineManager = tracingContainer.AddComponent<TraceLineManager>();
            }

            Debug.Log("Created the missing TracingContainer and TraceLineManager.");
        }

        string resolvedPatternId = string.IsNullOrWhiteSpace(patternId)
            ? gameObject.name
            : patternId;
        traceLineManager?.BeginPattern(resolvedPatternId);

        Debug.Log($"{gameObject.name} Total Points: {totalPoints}");

        if (totalPoints == 0)
        {
            Debug.LogWarning($"{gameObject.name} has no TracePoint children.");
        }
    }

    public void PointCompleted(TracePoint tracePoint)
    {
        traceLineManager?.AddPoint(tracePoint);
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

        traceLineManager?.CompletePattern();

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
