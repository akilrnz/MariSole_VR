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

    private readonly List<TraceLineSegment> completedSegments = new();

    private sealed class TraceState
    {
        public Transform container;
        public TraceLineSegment[] edges;
        public bool published;
    }

    private readonly Dictionary<string, TraceState> traces = new();
    private Material runtimeMaterial;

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

    public void BeginPattern(string patternId, int edgeCount)
    {
        ClearPattern(patternId);
        GameObject patternLines = new($"{patternId}_TraceLines");
        patternLines.transform.SetParent(tracingContainer, false);
        traces[patternId] = new TraceState
        {
            container = patternLines.transform,
            edges = new TraceLineSegment[edgeCount]
        };
    }

    public void ClearPattern(string patternId)
    {
        if (!traces.Remove(patternId, out TraceState old)) return;
        completedSegments.RemoveAll(segment => segment == null || segment.transform.parent == old.container);
        if (old.container == null) return;
        old.container.gameObject.SetActive(false);
        Destroy(old.container.gameObject);
    }

    public void AddOutlineEdge(string patternId, int edgeIndex, TracePoint start, TracePoint end)
    {
        if (start == null || end == null || !traces.TryGetValue(patternId, out TraceState trace) ||
            trace.published || edgeIndex < 0 || edgeIndex >= trace.edges.Length || trace.edges[edgeIndex] != null) return;
        Vector3 startPoint = start.transform.position + start.transform.up * surfaceOffset;
        Vector3 endPoint = end.transform.position + end.transform.up * surfaceOffset;
        trace.edges[edgeIndex] = CreateSegment(patternId, trace.container, edgeIndex, startPoint, endPoint);
    }

    public void CompletePattern(string patternId)
    {
        if (!traces.TryGetValue(patternId, out TraceState trace) || trace.published) return;
        trace.published = true;
        // Cutting follows adjacent outline segments, regardless of touch order.
        foreach (TraceLineSegment edge in trace.edges)
            if (edge != null) completedSegments.Add(edge);
    }

    private TraceLineSegment CreateSegment(string patternId, Transform container, int edgeIndex,
        Vector3 startPoint, Vector3 endPoint)
    {
        GameObject segmentObject = new($"Segment_{edgeIndex + 1:00}");
        segmentObject.transform.SetParent(container, false);

        LineRenderer line = segmentObject.AddComponent<LineRenderer>();
        ConfigureLine(line);

        TraceLineSegment segment = segmentObject.AddComponent<TraceLineSegment>();
        segment.Initialize(patternId, startPoint, endPoint);
        return segment;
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
