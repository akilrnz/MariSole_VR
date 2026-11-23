using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Creates an ordered tracing outline for a scene pattern that has a
/// PatternCompletionManager but no authored TracePoint children.
/// Authored points always take priority; this is a reusable fallback for new
/// shoe pattern meshes added to ShoePatterns_DB.
/// </summary>
public static class RuntimePatternTracePointGenerator
{
    private const float TargetWorldSpacing = 0.035f;
    private const float TracePointWorldSize = 0.018f;
    private const int MinimumPointCount = 12;
    private const int MaximumPointCount = 32;
    private const int ProvisionalGluePointCount = 10;
    private const float ProvisionalGluePointWorldSize = 0.018f;
    public const string ProvisionalGlueZoneId = "AutoPerimeterGlue";

    public static bool TryGenerate(
        PatternCompletionManager manager,
        TracePoint template
    )
    {
        if (manager == null ||
            manager.GetComponentInChildren<TracePoint>(true) != null)
        {
            return false;
        }

        MeshFilter[] meshFilters = manager.GetComponentsInChildren<MeshFilter>(true);
        List<Vector3> bestLoop = null;
        float bestPerimeter = 0f;

        foreach (MeshFilter meshFilter in meshFilters)
        {
            if (!TryBuildOutline(meshFilter, manager.transform, out List<Vector3> loop))
                continue;

            float perimeter = CalculateWorldPerimeter(loop, manager.transform);
            if (perimeter <= bestPerimeter)
                continue;

            bestLoop = loop;
            bestPerimeter = perimeter;
        }

        if (bestLoop == null || bestLoop.Count < 3)
        {
            Debug.LogError(
                $"Could not generate a tracing outline for {manager.name}. " +
                "Check that its model has a readable MeshFilter.",
                manager
            );
            return false;
        }

        GameObject parentObject = new("TracePointsParent_Auto");
        Transform pointParent = parentObject.transform;
        pointParent.SetParent(manager.transform, false);

        int pointCount = Mathf.Clamp(
            Mathf.RoundToInt(bestPerimeter / TargetWorldSpacing),
            MinimumPointCount,
            MaximumPointCount
        );
        List<Vector3> samples = SampleClosedLoop(
            bestLoop,
            manager.transform,
            pointCount,
            bestPerimeter
        );

        for (int i = 0; i < samples.Count; i++)
        {
            GameObject pointObject = template != null
                ? UnityEngine.Object.Instantiate(template.gameObject, pointParent)
                : GameObject.CreatePrimitive(PrimitiveType.Sphere);

            if (template == null)
            {
                pointObject.transform.SetParent(pointParent, false);
                Collider primitiveCollider = pointObject.GetComponent<Collider>();
                if (primitiveCollider != null)
                    UnityEngine.Object.Destroy(primitiveCollider);

                SphereCollider trigger = pointObject.AddComponent<SphereCollider>();
                trigger.isTrigger = true;
                pointObject.AddComponent<TracePoint>();
            }

            pointObject.name = $"TracePoint_{i + 1:00}";
            pointObject.transform.localPosition = samples[i];
            pointObject.transform.localRotation = Quaternion.identity;
            SetWorldScale(pointObject.transform, TracePointWorldSize);
            pointObject.SetActive(true);
        }

        Debug.Log(
            $"Generated {samples.Count} ordered trace points for {manager.name}.",
            manager
        );
        return true;
    }

    /// <summary>
    /// Gives a newly imported shoe pattern a usable bonding prototype before
    /// its real glue margin is authored. The points are sampled from the
    /// tracing outline and placed under GlueZone/AutoPerimeterGlue, so they can
    /// be replaced later without changing the reusable bonding code.
    /// </summary>
    public static bool EnsureProvisionalGluePoints(
        PatternCompletionManager manager
    )
    {
        if (manager == null)
            return false;

        Transform existingZone = manager.transform.Find(
            $"GlueZone/{ProvisionalGlueZoneId}"
        );
        if (existingZone != null)
            return true;

        TracePoint[] tracePoints = manager.GetComponentsInChildren<TracePoint>(true);
        if (tracePoints.Length == 0)
            return false;

        Transform glueContainer = manager.transform.Find("GlueZone");
        if (glueContainer == null)
        {
            GameObject containerObject = new("GlueZone");
            glueContainer = containerObject.transform;
            glueContainer.SetParent(manager.transform, false);
        }

        GameObject zoneObject = new(ProvisionalGlueZoneId);
        Transform zone = zoneObject.transform;
        zone.SetParent(glueContainer, false);

        int pointCount = Mathf.Min(ProvisionalGluePointCount, tracePoints.Length);
        for (int i = 0; i < pointCount; i++)
        {
            int sourceIndex = Mathf.FloorToInt(
                i * tracePoints.Length / (float)pointCount
            );
            Transform source = tracePoints[sourceIndex].transform;
            GameObject pointObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pointObject.name = $"GluePoint{i + 1:00}";
            pointObject.transform.SetParent(zone, false);
            pointObject.transform.position = source.position;
            pointObject.transform.rotation = source.rotation;
            SetWorldScale(pointObject.transform, ProvisionalGluePointWorldSize);

            Collider pointCollider = pointObject.GetComponent<Collider>();
            if (pointCollider != null)
                UnityEngine.Object.Destroy(pointCollider);
        }

        zoneObject.AddComponent<PatternGlueZone>();
        Debug.LogWarning(
            $"Generated provisional glue points for {manager.name}. " +
            "Replace AutoPerimeterGlue with authored Derby glue margins " +
            "before final assessment.",
            manager
        );
        return true;
    }

    private static bool TryBuildOutline(
        MeshFilter meshFilter,
        Transform patternRoot,
        out List<Vector3> bestLoop
    )
    {
        bestLoop = null;
        Mesh mesh = meshFilter != null ? meshFilter.sharedMesh : null;
        if (mesh == null || !mesh.isReadable)
            return false;

        Vector3[] vertices = mesh.vertices;
        int[] triangles = mesh.triangles;
        if (vertices.Length < 3 || triangles.Length < 3)
            return false;

        var edgeCounts = new Dictionary<EdgeKey, int>();
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            AddEdge(edgeCounts, triangles[i], triangles[i + 1]);
            AddEdge(edgeCounts, triangles[i + 1], triangles[i + 2]);
            AddEdge(edgeCounts, triangles[i + 2], triangles[i]);
        }

        var adjacency = new Dictionary<int, List<int>>();
        foreach (KeyValuePair<EdgeKey, int> entry in edgeCounts)
        {
            if (entry.Value != 1)
                continue;

            AddNeighbour(adjacency, entry.Key.A, entry.Key.B);
            AddNeighbour(adjacency, entry.Key.B, entry.Key.A);
        }

        var visited = new HashSet<EdgeKey>();
        float largestPerimeter = 0f;
        foreach (KeyValuePair<int, List<int>> entry in adjacency)
        {
            foreach (int neighbour in entry.Value)
            {
                EdgeKey startingEdge = new(entry.Key, neighbour);
                if (visited.Contains(startingEdge))
                    continue;

                List<int> indices = WalkBoundary(
                    entry.Key,
                    neighbour,
                    adjacency,
                    visited,
                    vertices.Length
                );
                if (indices.Count < 3)
                    continue;

                List<Vector3> loop = ConvertToPatternLocal(
                    indices,
                    vertices,
                    meshFilter.transform,
                    patternRoot
                );
                float perimeter = CalculateWorldPerimeter(loop, patternRoot);
                if (perimeter > largestPerimeter)
                {
                    largestPerimeter = perimeter;
                    bestLoop = loop;
                }
            }
        }

        // Closed or non-manifold meshes may not expose topology boundary
        // edges. A projected convex hull still gives a usable outer outline.
        if (bestLoop == null)
            bestLoop = BuildProjectedConvexHull(vertices, meshFilter.transform, patternRoot);

        return bestLoop != null && bestLoop.Count >= 3;
    }

    private static List<int> WalkBoundary(
        int start,
        int firstNeighbour,
        Dictionary<int, List<int>> adjacency,
        HashSet<EdgeKey> visited,
        int safetyLimit
    )
    {
        var result = new List<int> { start };
        int previous = start;
        int current = firstNeighbour;

        for (int step = 0; step <= safetyLimit; step++)
        {
            visited.Add(new EdgeKey(previous, current));
            if (current == start)
                break;

            result.Add(current);
            if (!adjacency.TryGetValue(current, out List<int> neighbours))
                break;

            int next = -1;
            foreach (int candidate in neighbours)
            {
                if (candidate == previous)
                    continue;

                EdgeKey edge = new(current, candidate);
                if (!visited.Contains(edge) || candidate == start)
                {
                    next = candidate;
                    break;
                }
            }

            if (next < 0)
                break;

            previous = current;
            current = next;
        }

        return result;
    }

    private static List<Vector3> ConvertToPatternLocal(
        List<int> indices,
        Vector3[] vertices,
        Transform meshTransform,
        Transform patternRoot
    )
    {
        var result = new List<Vector3>(indices.Count);
        foreach (int index in indices)
        {
            Vector3 world = meshTransform.TransformPoint(vertices[index]);
            result.Add(patternRoot.InverseTransformPoint(world));
        }
        return result;
    }

    private static List<Vector3> BuildProjectedConvexHull(
        Vector3[] vertices,
        Transform meshTransform,
        Transform patternRoot
    )
    {
        var localPoints = new List<Vector3>(vertices.Length);
        Bounds bounds = new(
            patternRoot.InverseTransformPoint(meshTransform.TransformPoint(vertices[0])),
            Vector3.zero
        );
        foreach (Vector3 vertex in vertices)
        {
            Vector3 local = patternRoot.InverseTransformPoint(
                meshTransform.TransformPoint(vertex)
            );
            localPoints.Add(local);
            bounds.Encapsulate(local);
        }

        Vector3 size = bounds.size;
        int droppedAxis = size.x <= size.y && size.x <= size.z
            ? 0
            : size.y <= size.z ? 1 : 2;

        var projected = new List<ProjectedPoint>(localPoints.Count);
        foreach (Vector3 point in localPoints)
        {
            Vector2 planePoint = droppedAxis switch
            {
                0 => new Vector2(point.y, point.z),
                1 => new Vector2(point.x, point.z),
                _ => new Vector2(point.x, point.y)
            };
            projected.Add(new ProjectedPoint(planePoint, point));
        }

        projected.Sort((left, right) =>
        {
            int xComparison = left.Plane.x.CompareTo(right.Plane.x);
            return xComparison != 0
                ? xComparison
                : left.Plane.y.CompareTo(right.Plane.y);
        });

        var hull = new List<ProjectedPoint>();
        foreach (ProjectedPoint point in projected)
        {
            while (hull.Count >= 2 && Cross(
                hull[^2].Plane,
                hull[^1].Plane,
                point.Plane
            ) <= 0f)
            {
                hull.RemoveAt(hull.Count - 1);
            }
            hull.Add(point);
        }

        int lowerCount = hull.Count;
        for (int i = projected.Count - 2; i >= 0; i--)
        {
            ProjectedPoint point = projected[i];
            while (hull.Count > lowerCount && Cross(
                hull[^2].Plane,
                hull[^1].Plane,
                point.Plane
            ) <= 0f)
            {
                hull.RemoveAt(hull.Count - 1);
            }
            hull.Add(point);
        }

        if (hull.Count > 1)
            hull.RemoveAt(hull.Count - 1);

        var result = new List<Vector3>(hull.Count);
        foreach (ProjectedPoint point in hull)
            result.Add(point.Local);
        return result;
    }

    private static List<Vector3> SampleClosedLoop(
        List<Vector3> loop,
        Transform patternRoot,
        int sampleCount,
        float perimeter
    )
    {
        var segmentLengths = new float[loop.Count];
        for (int i = 0; i < loop.Count; i++)
        {
            Vector3 start = patternRoot.TransformPoint(loop[i]);
            Vector3 end = patternRoot.TransformPoint(loop[(i + 1) % loop.Count]);
            segmentLengths[i] = Vector3.Distance(start, end);
        }

        var samples = new List<Vector3>(sampleCount);
        int segmentIndex = 0;
        float segmentStartDistance = 0f;
        for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
        {
            float targetDistance = perimeter * sampleIndex / sampleCount;
            while (segmentIndex < segmentLengths.Length - 1 &&
                   segmentStartDistance + segmentLengths[segmentIndex] < targetDistance)
            {
                segmentStartDistance += segmentLengths[segmentIndex];
                segmentIndex++;
            }

            float segmentLength = Mathf.Max(segmentLengths[segmentIndex], 0.000001f);
            float t = Mathf.Clamp01(
                (targetDistance - segmentStartDistance) / segmentLength
            );
            samples.Add(Vector3.Lerp(
                loop[segmentIndex],
                loop[(segmentIndex + 1) % loop.Count],
                t
            ));
        }
        return samples;
    }

    private static float CalculateWorldPerimeter(
        List<Vector3> loop,
        Transform patternRoot
    )
    {
        float perimeter = 0f;
        for (int i = 0; i < loop.Count; i++)
        {
            perimeter += Vector3.Distance(
                patternRoot.TransformPoint(loop[i]),
                patternRoot.TransformPoint(loop[(i + 1) % loop.Count])
            );
        }
        return perimeter;
    }

    private static void SetWorldScale(Transform target, float worldSize)
    {
        Vector3 parentScale = target.parent != null
            ? target.parent.lossyScale
            : Vector3.one;
        target.localScale = new Vector3(
            worldSize / Mathf.Max(Mathf.Abs(parentScale.x), 0.000001f),
            worldSize / Mathf.Max(Mathf.Abs(parentScale.y), 0.000001f),
            worldSize / Mathf.Max(Mathf.Abs(parentScale.z), 0.000001f)
        );
    }

    private static void AddEdge(Dictionary<EdgeKey, int> counts, int a, int b)
    {
        EdgeKey edge = new(a, b);
        counts.TryGetValue(edge, out int count);
        counts[edge] = count + 1;
    }

    private static void AddNeighbour(
        Dictionary<int, List<int>> adjacency,
        int vertex,
        int neighbour
    )
    {
        if (!adjacency.TryGetValue(vertex, out List<int> neighbours))
        {
            neighbours = new List<int>();
            adjacency.Add(vertex, neighbours);
        }
        if (!neighbours.Contains(neighbour))
            neighbours.Add(neighbour);
    }

    private static float Cross(Vector2 origin, Vector2 a, Vector2 b)
    {
        return (a.x - origin.x) * (b.y - origin.y) -
               (a.y - origin.y) * (b.x - origin.x);
    }

    private readonly struct EdgeKey : IEquatable<EdgeKey>
    {
        public readonly int A;
        public readonly int B;

        public EdgeKey(int first, int second)
        {
            A = Mathf.Min(first, second);
            B = Mathf.Max(first, second);
        }

        public bool Equals(EdgeKey other) => A == other.A && B == other.B;
        public override bool Equals(object obj) => obj is EdgeKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(A, B);
    }

    private readonly struct ProjectedPoint
    {
        public readonly Vector2 Plane;
        public readonly Vector3 Local;

        public ProjectedPoint(Vector2 plane, Vector3 local)
        {
            Plane = plane;
            Local = local;
        }
    }
}
