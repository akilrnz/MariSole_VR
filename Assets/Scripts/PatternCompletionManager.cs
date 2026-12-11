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
    private bool[] tracedPoints;
    private string ResolvedPatternId => string.IsNullOrWhiteSpace(patternId) ? gameObject.name : patternId;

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
        // Hierarchy order describes the outline geometry, not the order
        // in which the user must touch the points.
        List<TracePoint> pointsInHierarchyOrder = new();
        CollectTracePoints(transform, pointsInHierarchyOrder);
        orderedTracePoints = pointsInHierarchyOrder.ToArray();
        totalPoints = orderedTracePoints.Length;
        completedPoints = 0;
        tracedPoints = new bool[totalPoints];

        for (int i = 0; i < orderedTracePoints.Length; i++)
        {
            // Every untraced dot stays available until the pattern is done.
            orderedTracePoints[i].ResetPoint(true);
        }

        ResolveTraceLineManager();
        int edgeCount = totalPoints >= 3 ? totalPoints : Mathf.Max(0, totalPoints - 1);
        traceLineManager.BeginPattern(ResolvedPatternId, edgeCount);

        Debug.Log($"{gameObject.name} Total Points: {totalPoints}");
        if (totalPoints == 0)
            Debug.LogWarning($"{gameObject.name} has no TracePoint children.");
    }

    private void ResolveTraceLineManager()
    {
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

    }

    internal void ClearOutline()
    {
        if (traceLineManager != null) traceLineManager.ClearPattern(ResolvedPatternId);
    }

    internal List<TracePoint> GetAuthoredOutline()
    {
        List<TracePoint> points = new();
        CollectTracePoints(transform, points);
        return points;
    }

    internal void PublishAssistedOutline(List<TracePoint> points)
    {
        ResolveTraceLineManager();
        int edgeCount = points.Count == 2 ? 1 : points.Count;
        traceLineManager.BeginPattern(ResolvedPatternId, edgeCount);
        for (int i = 0; i < edgeCount; i++)
            traceLineManager.AddOutlineEdge(ResolvedPatternId, i, points[i], points[(i + 1) % points.Count]);
        traceLineManager.CompletePattern(ResolvedPatternId);
    }

    public bool TryCompletePoint(TracePoint tracePoint)
    {
        if (patternManager != null && !patternManager.CanAcceptTracePoint(this)) return false;
        if (completedPoints >= totalPoints)
        {
            return false;
        }

        int pointIndex = FindPointIndex(tracePoint);
        if (pointIndex < 0 || tracedPoints[pointIndex])
        {
            return false;
        }

        tracedPoints[pointIndex] = true;
        DrawCompletedOutlineEdges(pointIndex);
        completedPoints++;
        patternManager?.ReportPointCompleted(this);

        if (completedPoints >= totalPoints)
            PatternCompleted();

        return true;
    }

    private void DrawCompletedOutlineEdges(int index)
    {
        if (traceLineManager == null || totalPoints < 2) return;
        if (totalPoints == 2)
        {
            if (tracedPoints[0] && tracedPoints[1])
                traceLineManager.AddOutlineEdge(ResolvedPatternId, 0, orderedTracePoints[0], orderedTracePoints[1]);
            return;
        }

        int previous = (index + totalPoints - 1) % totalPoints;
        int next = (index + 1) % totalPoints;
        if (tracedPoints[previous])
            traceLineManager.AddOutlineEdge(ResolvedPatternId, previous, orderedTracePoints[previous], orderedTracePoints[index]);
        if (tracedPoints[next])
            traceLineManager.AddOutlineEdge(ResolvedPatternId, index, orderedTracePoints[index], orderedTracePoints[next]);
    }

    private void PatternCompleted()
    {
        Debug.Log("PATTERN COMPLETE!");

        traceLineManager?.CompletePattern(ResolvedPatternId);

        if (patternManager != null)
        {
            patternManager.PatternCompleted(this);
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

}
