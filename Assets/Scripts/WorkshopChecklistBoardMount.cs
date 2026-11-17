using UnityEngine;

/// <summary>Fits a station checklist onto its explicitly assigned board surface.</summary>
[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Canvas))]
public sealed class WorkshopChecklistBoardMount : MonoBehaviour
{
    [SerializeField] private Transform board;
    [SerializeField] private string targetBoardName = "";
    [SerializeField, Range(0.4f, 0.98f)] private float usableArea = 0.86f;
    [SerializeField, Min(0.001f)] private float surfaceOffset = 0.012f;
    [SerializeField] private bool flipFace;

    private float nextRefresh;
    private bool facingResolved;
    private float facingSign = 1f;

    private void OnEnable()
    {
        facingResolved = false;
        RefreshPlacement();
    }

    private void OnValidate()
    {
        facingResolved = false;
        nextRefresh = 0f;
    }

    private void LateUpdate()
    {
        if (Time.realtimeSinceStartup < nextRefresh)
            return;
        nextRefresh = Time.realtimeSinceStartup + 0.15f;
        RefreshPlacement();
    }

    public void Configure(string stationBoardName)
    {
        if (!string.Equals(targetBoardName, stationBoardName, System.StringComparison.OrdinalIgnoreCase) ||
            (board != null && !string.Equals(board.name, stationBoardName, System.StringComparison.OrdinalIgnoreCase)))
        {
            board = null;
            facingResolved = false;
        }
        targetBoardName = stationBoardName;
        enabled = true;
        RefreshPlacement();
    }

    [ContextMenu("Fit Checklist To Station Board")]
    public void RefreshPlacement()
    {
        if (string.IsNullOrWhiteSpace(targetBoardName)) return;
        if (board == null)
        {
            foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (candidate.gameObject.scene == gameObject.scene &&
                    string.Equals(candidate.name, targetBoardName, System.StringComparison.OrdinalIgnoreCase))
                {
                    board = candidate;
                    facingResolved = false;
                    break;
                }
            }
        }
        if (board == null || !TryGetBoardBounds(out Bounds bounds))
            return;

        // Determine the board's thin axis instead of assuming that an imported
        // FBX was authored facing Unity's forward axis.
        Vector3 size = bounds.size;
        Vector3 axis = size.x <= size.y && size.x <= size.z ? Vector3.right
            : size.y <= size.z ? Vector3.up : Vector3.forward;
        Vector3 normal = board.TransformDirection(axis).normalized;
        Vector3 center = board.TransformPoint(bounds.center);
        if (!facingResolved)
        {
            Vector3 viewer = Camera.main != null ? Camera.main.transform.position
                : center + Vector3.forward;
            facingSign = Vector3.Dot(normal, viewer - center) < 0f ? -1f : 1f;
            facingResolved = true;
        }
        Vector3 outward = normal * facingSign * (flipFace ? -1f : 1f);
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, outward).normalized;
        if (up.sqrMagnitude < 0.01f)
            up = Vector3.ProjectOnPlane(board.forward, outward).normalized;
        // A world-space Canvas is viewed from its negative-Z side.
        Quaternion rotation = Quaternion.LookRotation(-outward, up);
        Vector3 right = rotation * Vector3.right;
        float halfWidth = 0f, halfHeight = 0f, halfDepth = 0f;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 local = Corner(bounds, corner);
            Vector3 offset = board.TransformPoint(local) - center;
            halfWidth = Mathf.Max(halfWidth, Mathf.Abs(Vector3.Dot(offset, right)));
            halfHeight = Mathf.Max(halfHeight, Mathf.Abs(Vector3.Dot(offset, up)));
            halfDepth = Mathf.Max(halfDepth, Mathf.Abs(Vector3.Dot(offset, outward)));
        }
        RectTransform panel = (RectTransform)transform;
        float scale = Mathf.Min(halfWidth * 2f * usableArea / Mathf.Max(1f, panel.rect.width),
            halfHeight * 2f * usableArea / Mathf.Max(1f, panel.rect.height));
        if (scale <= 0f) return;
        transform.rotation = rotation;
        transform.localScale = Vector3.one;
        Vector3 inherited = transform.lossyScale;
        transform.localScale = new Vector3(scale / Mathf.Max(0.00001f, Mathf.Abs(inherited.x)),
            scale / Mathf.Max(0.00001f, Mathf.Abs(inherited.y)),
            scale / Mathf.Max(0.00001f, Mathf.Abs(inherited.z)));
        transform.position = center + outward * (halfDepth + surfaceOffset)
            + right * ((panel.pivot.x - 0.5f) * panel.rect.width * scale)
            + up * ((panel.pivot.y - 0.5f) * panel.rect.height * scale);
        Canvas canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
    }

    private bool TryGetBoardBounds(out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (MeshRenderer renderer in board.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (renderer.transform.IsChildOf(transform)) continue;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = board.InverseTransformPoint(renderer.transform.TransformPoint(Corner(renderer.localBounds, corner)));
                if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                else bounds.Encapsulate(point);
            }
        }
        return found;
    }

    private static Vector3 Corner(Bounds bounds, int index) => bounds.center + Vector3.Scale(bounds.extents,
        new Vector3((index & 1) == 0 ? -1f : 1f, (index & 2) == 0 ? -1f : 1f, (index & 4) == 0 ? -1f : 1f));
}
