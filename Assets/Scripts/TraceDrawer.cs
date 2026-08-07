using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(LineRenderer))]
public class TraceDrawer : MonoBehaviour
{
    private LineRenderer line;
    private List<Vector3> points = new();

    public float minDistance = 0.005f;

    [Tooltip("Legacy freehand experiment. Leave disabled when using point-to-point tracing.")]
    [SerializeField] private bool useLegacyFreehandDrawing;

    private bool canDraw = false;

    private void Awake()
    {
        line = GetComponent<LineRenderer>();
        line.positionCount = 0;

        if (!useLegacyFreehandDrawing)
        {
            line.enabled = false;
            enabled = false;
        }
    }

    private void Update()
    {
        if (!canDraw)
            return;

        Vector3 currentPos = transform.position;

        if (points.Count == 0)
        {
            points.Add(currentPos);

            line.positionCount = 1;
            line.SetPosition(0, currentPos);

            return;
        }

        if (Vector3.Distance(points[^1], currentPos) > minDistance)
        {
            points.Add(currentPos);

            line.positionCount = points.Count;
            line.SetPosition(points.Count - 1, currentPos);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Leather"))
        {
            canDraw = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Leather"))
        {
            canDraw = false;
        }
    }
}
