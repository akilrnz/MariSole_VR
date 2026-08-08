using UnityEngine;

/// <summary>
/// Stores the endpoints of one completed tracing segment so later systems
/// (cutting, assessment, saving) do not need to read data from the chalk.
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class TraceLineSegment : MonoBehaviour
{
    public string PatternId { get; private set; }
    public Vector3 StartPoint { get; private set; }
    public Vector3 EndPoint { get; private set; }

    public void Initialize(string patternId, Vector3 startPoint, Vector3 endPoint)
    {
        PatternId = patternId;
        StartPoint = startPoint;
        EndPoint = endPoint;

        LineRenderer line = GetComponent<LineRenderer>();
        line.positionCount = 2;
        line.SetPosition(0, startPoint);
        line.SetPosition(1, endPoint);
    }
}
