using UnityEngine;

[ExecuteAlways]
public sealed class ScissorsCutPointGizmo : MonoBehaviour
{
    [SerializeField, Min(0.002f)] private float gizmoRadius = 0.012f;

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.1f, 1f, 1f, 0.45f);
        Gizmos.DrawSphere(transform.position, gizmoRadius * 0.55f);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, gizmoRadius);
        Gizmos.DrawLine(
            transform.position - transform.right * gizmoRadius * 1.5f,
            transform.position + transform.right * gizmoRadius * 1.5f);
    }
}
