using System.Collections.Generic;
using UnityEngine;

public class PatternCompletionManager : MonoBehaviour
{
    public PatternManager patternManager;

    [Tooltip("Optional stable ID such as Crocodile_FrontVamp. Uses the GameObject name when left blank.")]
    [SerializeField] private string patternId;
    [SerializeField] private TraceLineManager traceLineManager;

    private int totalPoints;
    private int completedPoints;
    private TracePoint[] orderedTracePoints;
    private int startPointIndex = -1;
    private int currentPointIndex = -1;
    private int traceDirection;

    public void Configure(
        PatternManager owner,
        string stablePatternId
    )
    {
        patternManager = owner;

        if (!string.IsNullOrWhiteSpace(stablePatternId))
            patternId = stablePatternId;
    }

    public void PreparePattern()
    {
        // Arrange the TracePoint children in the Hierarchy in the exact order
        // to be traced. We traverse manually so the order is deterministic.
        List<TracePoint> pointsInHierarchyOrder = new();
        CollectTracePoints(transform, pointsInHierarchyOrder);
        orderedTracePoints = pointsInHierarchyOrder.ToArray();
        totalPoints = orderedTracePoints.Length;
        completedPoints = 0;
        startPointIndex = -1;
        currentPointIndex = -1;
        traceDirection = 0;

        for (int i = 0; i < orderedTracePoints.Length; i++)
        {
            // Any dot may be the starting point.
            orderedTracePoints[i].ResetPoint(true);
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

    public bool TryCompletePoint(TracePoint tracePoint)
    {
        if (completedPoints >= totalPoints)
        {
            return false;
        }

        int pointIndex = FindPointIndex(tracePoint);
        if (pointIndex < 0 || !IsValidNextPoint(pointIndex))
        {
            return false;
        }

        traceLineManager?.AddPoint(tracePoint);
        completedPoints++;
        patternManager?.ReportPointCompleted();

        if (completedPoints == 1)
        {
            startPointIndex = pointIndex;
            currentPointIndex = pointIndex;
            UnlockStartingNeighbours();
        }
        else
        {
            if (traceDirection == 0)
            {
                traceDirection = pointIndex == NextIndex(currentPointIndex, 1)
                    ? 1
                    : -1;
            }

            currentPointIndex = pointIndex;
        }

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
        else if (traceDirection != 0)
        {
            LockAllPoints();
            orderedTracePoints[NextIndex(currentPointIndex, traceDirection)]
                .UnlockForTracing();
        }

        return true;
    }

    private void PatternCompleted()
    {
        Debug.Log("PATTERN COMPLETE!");

        // A pattern is a closed outline, so connect the last hit back to the
        // user's chosen starting point regardless of where tracing began.
        traceLineManager?.CompletePattern(true);

        if (patternManager != null)
        {
            patternManager.PatternCompleted();
        }
        else
        {
            Debug.LogError("Pattern Manager is NULL!");
        }
    }

    private static void CollectTracePoints(
        Transform parent,
        List<TracePoint> orderedPoints
    )
    {
        if (parent.TryGetComponent(out TracePoint tracePoint))
        {
            orderedPoints.Add(tracePoint);
        }

        for (int i = 0; i < parent.childCount; i++)
        {
            CollectTracePoints(parent.GetChild(i), orderedPoints);
        }
    }

    private int FindPointIndex(TracePoint tracePoint)
    {
        for (int i = 0; i < orderedTracePoints.Length; i++)
        {
            if (orderedTracePoints[i] == tracePoint)
            {
                return i;
            }
        }

        return -1;
    }

    private bool IsValidNextPoint(int pointIndex)
    {
        if (completedPoints == 0)
        {
            return true;
        }

        if (completedPoints == 1)
        {
            return pointIndex == NextIndex(currentPointIndex, 1) ||
                   pointIndex == NextIndex(currentPointIndex, -1);
        }

        return pointIndex == NextIndex(currentPointIndex, traceDirection);
    }

    private void UnlockStartingNeighbours()
    {
        LockAllPoints();

        if (totalPoints > 1)
        {
            orderedTracePoints[NextIndex(startPointIndex, 1)].UnlockForTracing();
            orderedTracePoints[NextIndex(startPointIndex, -1)].UnlockForTracing();
        }
    }

    private void LockAllPoints()
    {
        foreach (TracePoint point in orderedTracePoints)
        {
            point.LockForTracing();
        }
    }

    private int NextIndex(int index, int direction)
    {
        return (index + direction + totalPoints) % totalPoints;
    }
}
