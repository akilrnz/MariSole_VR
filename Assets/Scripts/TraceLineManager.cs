using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds permanent line segments from trace-point hits. The generated lines
/// live under an independent container, so moving or disabling the chalk and
/// pattern objects does not remove a completed outline.
/// </summary>
public class TraceLineManager : MonoBehaviour
{
    [Header("Storage")]
    [SerializeField] private Transform tracingContainer;

    [Header("Line Appearance")]
    [SerializeField] private Material lineMaterial;
    [Tooltip("Completed tracing stays white. CuttingManager changes only the cutting guidance state.")]
    [SerializeField] private Color lineColor = Color.white;
    [SerializeField, Min(0.0001f)] private float lineWidth = 0.004f;
    [Tooltip("Small offset along each trace point's Up direction. Use a negative value if the line appears on the wrong side of the leather.")]
    [SerializeField] private float surfaceOffset = 0.001f;
    [SerializeField] private int sortingOrder = 1;
    [SerializeField] private bool closeLoopOnPatternComplete;

    private readonly List<TraceLineSegment> completedSegments = new();

    private Transform currentPatternContainer;
    private Material runtimeMaterial;
    private Vector3 firstPoint;
    private Vector3 previousPoint;
    private bool hasFirstPoint;
    private bool hasPreviousPoint;
    private int segmentNumber;
    private string currentPatternId;

    public IReadOnlyList<TraceLineSegment> CompletedSegments => completedSegments;

    private void Awake()
    {
        lineColor = Color.white;
        if (tracingContainer == null)
        {
            tracingContainer = transform;
        }
    }

    private void OnValidate()
    {
        lineColor = Color.white;
    }

    public void BeginPattern(string patternId)
    {
        ResetSequence();

        currentPatternId = string.IsNullOrWhiteSpace(patternId)
            ? "Pattern"
            : patternId;

        GameObject patternLines = new($"{currentPatternId}_TraceLines");
        currentPatternContainer = patternLines.transform;
        currentPatternContainer.SetParent(tracingContainer, false);
    }

    public void AddPoint(TracePoint tracePoint)
    {
        if (tracePoint == null)
        {
            return;
        }

        AddPoint(tracePoint.transform.position, tracePoint.transform.up);
    }

    public void AddPoint(Vector3 worldPosition, Vector3 surfaceNormal)
    {
        EnsurePatternStarted();

        Vector3 normal = surfaceNormal.sqrMagnitude > 0f
            ? surfaceNormal.normalized
            : Vector3.up;
        Vector3 adjustedPoint = worldPosition + normal * surfaceOffset;

        if (!hasFirstPoint)
        {
            firstPoint = adjustedPoint;
            hasFirstPoint = true;
        }

        if (hasPreviousPoint)
        {
            CreateSegment(previousPoint, adjustedPoint);
        }

        previousPoint = adjustedPoint;
        hasPreviousPoint = true;
    }

    public void CompletePattern()
    {
        CompletePattern(closeLoopOnPatternComplete);
    }

    public void CompletePattern(bool closeLoop)
    {
        if (closeLoop &&
            hasFirstPoint &&
            hasPreviousPoint &&
            segmentNumber > 0 &&
            !Mathf.Approximately(Vector3.Distance(previousPoint, firstPoint), 0f))
        {
            CreateSegment(previousPoint, firstPoint);
        }

        ResetSequence();
    }

    /// <summary>
    /// For retries or shoe changes. Existing completed segments stay visible.
    /// </summary>
    public void ResetSequence()
    {
        firstPoint = default;
        previousPoint = default;
        hasFirstPoint = false;
        hasPreviousPoint = false;
        segmentNumber = 0;
        currentPatternId = string.Empty;
        currentPatternContainer = null;
    }

    private void EnsurePatternStarted()
    {
        if (currentPatternContainer == null)
        {
            BeginPattern("UnassignedPattern");
        }
    }

    private void CreateSegment(Vector3 startPoint, Vector3 endPoint)
    {
        segmentNumber++;

        GameObject segmentObject = new($"Segment_{segmentNumber:00}");
        segmentObject.transform.SetParent(currentPatternContainer, false);

        LineRenderer line = segmentObject.AddComponent<LineRenderer>();
        ConfigureLine(line);

        TraceLineSegment segment = segmentObject.AddComponent<TraceLineSegment>();
        segment.Initialize(currentPatternId, startPoint, endPoint);
        completedSegments.Add(segment);
    }

    private void ConfigureLine(LineRenderer line)
    {
        line.useWorldSpace = true;
        line.loop = false;
        line.startWidth = lineWidth;
        line.endWidth = lineWidth;
        line.startColor = lineColor;
        line.endColor = lineColor;
        line.numCapVertices = 4;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sortingOrder = sortingOrder;
        line.material = GetLineMaterial();
    }

    private Material GetLineMaterial()
    {
        if (runtimeMaterial != null)
            return runtimeMaterial;

        // Ordinary URP/Unlit ignores LineRenderer vertex colours, turning the
        // green tracing and accepted cuts white. Particle Unlit supports them.
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null || !shader.isSupported)
            shader = Shader.Find("Sprites/Default");
        if (shader == null || !shader.isSupported)
        {
            Debug.LogError("No supported vertex-colour shader is available for tracing.", this);
            return lineMaterial;
        }
        runtimeMaterial = lineMaterial != null ? new Material(lineMaterial) : new Material(shader);
        runtimeMaterial.name = "Runtime Trace Line Material";
        runtimeMaterial.shader = shader;
        // Keep the material neutral: per-segment colours come from the line.
        if (runtimeMaterial.HasProperty("_BaseColor"))
            runtimeMaterial.SetColor("_BaseColor", Color.white);
        if (runtimeMaterial.HasProperty("_Color"))
            runtimeMaterial.SetColor("_Color", Color.white);
        if (runtimeMaterial.HasProperty("_Cull"))
            runtimeMaterial.SetFloat("_Cull", 0f);
        return runtimeMaterial;
    }

    private void OnDestroy()
    {
        if (runtimeMaterial != null)
        {
            Destroy(runtimeMaterial);
        }
    }
}
