using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

// Scene authoring for the loose lace only. The installed lace meshes are not changed.
public sealed class FinishingLooseLaceStyle : MonoBehaviour
{
    private static readonly Vector3[] DefaultCord =
    {
        new(-0.024f, -0.043f, -0.058f), new(-0.022f, -0.035f, -0.059f),
        new(-0.018f, -0.023f, -0.053f), new(-0.013f, -0.012f, -0.041f),
        new(-0.006f, -0.004f, -0.026f), new(0f, 0f, -0.01f),
        new(0.002f, 0f, 0.009f), new(0.001f, 0f, 0.029f), new(0f, 0f, 0.050f)
    };
    internal static readonly Color DefaultCordColor = new(0.19f, 0.12f, 0.082f);
    private static readonly Color DefaultOrange = new(0.86f, 0.54f, 0.30f);
    private static readonly Color DefaultBlue = new(0.40f, 0.65f, 0.84f);
    internal const float DefaultAgletLength = 0.013f;

    [SerializeField] private Color cordColor = DefaultCordColor;
    [SerializeField] private Color tip1Orange = DefaultOrange;
    [SerializeField] private Color tip2Blue = DefaultBlue;
    [SerializeField, Min(0.0005f)] private float cordRadius = 0.0021f;
    [SerializeField, Min(0.005f)] private float agletLength = DefaultAgletLength;
    [SerializeField] internal Vector3[] cordPoints = (Vector3[])DefaultCord.Clone();

    internal Color CordColor => cordColor;
    internal float AgletLength => Mathf.Max(0.005f, agletLength);
    internal Vector3 TailPosition => cordPoints != null && cordPoints.Length >= 2 ? cordPoints[0] : DefaultCord[0];
    internal static Vector3 DefaultTailPosition => DefaultCord[0];
    internal static Color DefaultTipColor(int tip) => tip == 0 ? DefaultOrange : DefaultBlue;
    internal Color TipColor(int tip) => tip == 0 ? tip1Orange : tip2Blue;

    internal static void Build(FinishingLooseLaceStyle style, out Mesh full, out Mesh agletOnly, out Vector3 tip)
    {
        Vector3[] points = style != null && style.cordPoints != null && style.cordPoints.Length >= 2
            ? style.cordPoints : DefaultCord;
        float radius = style != null ? Mathf.Max(0.0005f, style.cordRadius) : 0.0021f;
        float length = style != null ? style.AgletLength : DefaultAgletLength;
        int agletStart = points.Length - 1;
        var path = new Vector3[points.Length + 3];
        System.Array.Copy(points, path, points.Length);
        Vector3 start = points[agletStart];
        path[agletStart + 1] = start + Vector3.forward * (length * 0.08f);
        path[agletStart + 2] = start + Vector3.forward * (length * 0.92f);
        path[agletStart + 3] = tip = start + Vector3.forward * length;

        const int sides = 8;
        Vector3[] vertices = new Vector3[path.Length * sides];
        List<int> cord = new(), aglet = new();
        for (int ring = 0; ring < path.Length; ring++)
        {
            Vector3 tangent = path[Mathf.Min(ring + 1, path.Length - 1)] - path[Mathf.Max(ring - 1, 0)];
            tangent = tangent.sqrMagnitude > 0.000000001f ? tangent.normalized : Vector3.forward;
            Vector3 reference = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up;
            Vector3 across = Vector3.Cross(reference, tangent).normalized;
            Vector3 thickness = Vector3.Cross(tangent, across);
            float width = radius * (ring == path.Length - 1 ? 0.62f : ring > agletStart ? 0.86f : 1f);
            for (int side = 0; side < sides; side++)
            {
                float angle = side * 2f * Mathf.PI / sides;
                int vertex = ring * sides + side;
                vertices[vertex] = path[ring] + across * (Mathf.Cos(angle) * width) +
                    thickness * (Mathf.Sin(angle) * width * 0.72f);
                if (ring == path.Length - 1) continue;
                int next = ring * sides + (side + 1) % sides;
                var triangles = ring < agletStart ? cord : aglet;
                triangles.Add(vertex); triangles.Add(next); triangles.Add(vertex + sides);
                triangles.Add(next); triangles.Add(next + sides); triangles.Add(vertex + sides);
            }
        }
        int last = vertices.Length - sides;
        for (int side = 1; side < sides - 1; side++)
        {
            cord.Add(0); cord.Add(side + 1); cord.Add(side);
            aglet.Add(last); aglet.Add(last + side); aglet.Add(last + side + 1);
        }
        full = new Mesh { name = "Loose Lace Cord and Aglet", vertices = vertices, subMeshCount = 2 };
        full.SetTriangles(cord, 0);
        full.SetTriangles(aglet, 1);
        full.RecalculateNormals();
        agletOnly = new Mesh { name = "Exposed Lace Aglet", vertices = vertices, subMeshCount = 2 };
        agletOnly.SetTriangles(aglet, 1);
        agletOnly.normals = full.normals;
    }

#if UNITY_EDITOR
    private Mesh preview;
    private bool previewDirty = true;

    private void OnValidate() => previewDirty = true;
    private void OnDisable()
    {
        if (preview != null) DestroyImmediate(preview);
        preview = null;
    }

    private void OnDrawGizmos()
    {
        if (Application.isPlaying) return;
        if (previewDirty || preview == null)
        {
            if (preview != null) DestroyImmediate(preview);
            Build(this, out preview, out Mesh tipOnly, out _);
            preview.hideFlags = HideFlags.HideAndDontSave;
            DestroyImmediate(tipOnly);
            previewDirty = false;
        }

        Matrix4x4 oldMatrix = Gizmos.matrix;
        Color oldColor = Gizmos.color;
        Gizmos.matrix = transform.localToWorldMatrix;
        for (int tip = 0; tip < 2; tip++)
        {
            Vector3 offset = Vector3.right * (tip * 0.06f);
            Gizmos.color = cordColor;
            Gizmos.DrawMesh(preview, 0, offset, Quaternion.identity, Vector3.one);
            Gizmos.color = TipColor(tip);
            Gizmos.DrawMesh(preview, 1, offset, Quaternion.identity, Vector3.one);
        }
        Gizmos.matrix = oldMatrix;
        Gizmos.color = oldColor;
    }

    [MenuItem("MariSole/Workshop/Edit Loose Shoelace")]
    private static void EditLooseShoelace()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.name != "Workshop Module") return;
        FinishingLooseLaceStyle style = FindFirstObjectByType<FinishingLooseLaceStyle>();
        if (style == null)
        {
            var root = new GameObject("Loose Shoelace Authoring");
            foreach (Transform item in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (item.gameObject.scene == scene && item.name == "ShoelaceContainer")
                {
                    root.transform.SetPositionAndRotation(item.position + Vector3.up * 0.20f, item.rotation);
                    break;
                }
            style = root.AddComponent<FinishingLooseLaceStyle>();
            Undo.RegisterCreatedObjectUndo(root, "Create Loose Shoelace Authoring");
            EditorSceneManager.MarkSceneDirty(scene);
        }
        Selection.activeGameObject = style.gameObject;
        if (SceneView.lastActiveSceneView is SceneView view)
            view.Frame(new Bounds(style.transform.position, Vector3.one * 0.24f), false);
    }

    [CustomEditor(typeof(FinishingLooseLaceStyle))]
    private sealed class StyleEditor : Editor
    {
        private void OnSceneGUI()
        {
            var style = (FinishingLooseLaceStyle)target;
            if (Application.isPlaying || style.cordPoints == null) return;
            for (int i = 0; i < style.cordPoints.Length; i++)
            {
                Vector3 point = style.transform.TransformPoint(style.cordPoints[i]);
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.FreeMoveHandle(point, HandleUtility.GetHandleSize(point) * 0.045f,
                    Vector3.zero, Handles.DotHandleCap);
                if (!EditorGUI.EndChangeCheck()) continue;
                Undo.RecordObject(style, "Shape Loose Shoelace");
                style.cordPoints[i] = style.transform.InverseTransformPoint(moved);
                style.previewDirty = true;
                EditorUtility.SetDirty(style);
            }
            if (style.cordPoints.Length < 2) return;
            Vector3 tip = style.cordPoints[style.cordPoints.Length - 1] + Vector3.forward * style.AgletLength;
            Handles.Label(style.transform.TransformPoint(tip + Vector3.up * 0.008f), "Tip 1");
            Handles.Label(style.transform.TransformPoint(tip + new Vector3(0.06f, 0.008f, 0f)), "Tip 2");
        }
    }
#endif
}
