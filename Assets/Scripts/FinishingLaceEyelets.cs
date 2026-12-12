using UnityEngine;
using Unity.Collections;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

// Author the two targets under the hidden installed lace. Their Transforms
// remain valid while its mesh is hidden and can be adjusted in the scene.
[ExecuteAlways]
public sealed class FinishingLaceEyelets : MonoBehaviour
{
    [SerializeField] private Transform first;
    [SerializeField] private Transform second;

    internal bool TryGetTargets(out Transform a, out Transform b)
    {
        a = first != null ? first : transform.Find("Eyelet A");
        b = second != null ? second : transform.Find("Eyelet B");
        if (a == null || b == null) return false;
        if ((a.position - b.position).sqrMagnitude < 0.000001f)
            FitToMesh(transform, a, b);
        return (a.position - b.position).sqrMagnitude >= 0.000001f;
    }

    internal static int GetRowNumber(Transform segment)
    {
        string name = segment.name;
        return name.StartsWith("LACE", System.StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(name.Substring(4), out int number) && number > 0 ? number : 0;
    }

    internal static bool TryResolveSegment(Transform segment, out Transform a, out Transform b)
    {
        var authored = segment.GetComponent<FinishingLaceEyelets>();
        if (authored != null && authored.TryGetTargets(out a, out b)) return true;
        a = segment.Find("Eyelet A");
        b = segment.Find("Eyelet B");
        if (a != null && b != null && (a.position - b.position).sqrMagnitude >= 0.000001f) return true;
        if (segment.GetComponentInChildren<MeshFilter>(true)?.sharedMesh == null) return false;
        bool fitA = a == null || b != null;
        bool fitB = b == null || a != null;
        a ??= CreateTarget(segment, "Eyelet A");
        b ??= CreateTarget(segment, "Eyelet B");
        return FitToMesh(segment, a, b, fitA, fitB) && (a.position - b.position).sqrMagnitude >= 0.000001f;
    }

    private static Transform CreateTarget(Transform segment, string name, bool useUndo = false)
    {
        var target = new GameObject(name);
#if UNITY_EDITOR
        if (useUndo)
        {
            target.transform.SetParent(segment, false);
            Undo.RegisterCreatedObjectUndo(target, "Create Lace Eyelets");
            return target.transform;
        }
#endif
        target.transform.SetParent(segment, false);
        return target.transform;
    }

#if UNITY_EDITOR
    private const string WorkshopScenePath = "Assets/Scenes/Workshop Module.unity";

    [InitializeOnLoadMethod]
    private static void RegisterEditModeFitting()
    {
        EditorApplication.delayCall += CreateWorkshopTargets;
        EditorSceneManager.sceneOpened += (_, _) => CreateWorkshopTargets();
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) CreateWorkshopTargets();
        };
    }

    [MenuItem("MariSole/Workshop/Create Missing Lace Eyelet Targets")]
    private static void CreateWorkshopTargets()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetSceneByPath(WorkshopScenePath);
        if (!scene.IsValid() || !scene.isLoaded) return;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform shoe in root.GetComponentsInChildren<Transform>(true))
            {
                if (shoe.name != "OxfordFinishingShoeLeft" && shoe.name != "OxfordFinishingShoeRight") continue;
                Transform segments = shoe.Find("Laces");
                if (segments == null) continue;
                foreach (Transform segment in segments)
                {
                    if (GetRowNumber(segment) == 0 || segment.GetComponentInChildren<MeshFilter>(true)?.sharedMesh == null)
                        continue;
                    var targets = segment.GetComponent<FinishingLaceEyelets>();
                    if (targets == null) targets = Undo.AddComponent<FinishingLaceEyelets>(segment.gameObject);
                    if (targets.first != null && targets.second != null)
                    {
                        targets.FitNewEditTargets();
                        continue;
                    }
                    Undo.RecordObject(targets, "Assign Lace Eyelets");
                    targets.first ??= segment.Find("Eyelet A");
                    targets.second ??= segment.Find("Eyelet B");
                    bool fitA = targets.first == null;
                    bool fitB = targets.second == null;
                    targets.first ??= CreateTarget(segment, "Eyelet A", true);
                    targets.second ??= CreateTarget(segment, "Eyelet B", true);
                    if (fitA || fitB)
                        FitToMesh(segment, targets.first, targets.second, fitA, fitB);
                    else targets.FitNewEditTargets();
                    EditorSceneManager.MarkSceneDirty(scene);
                }
            }
    }

    private void OnEnable()
    {
        if (!Application.IsPlaying(gameObject))
            EditorApplication.delayCall += FitNewEditTargets;
    }

    private void FitNewEditTargets()
    {
        if (this == null || EditorApplication.isPlayingOrWillChangePlaymode ||
            gameObject.scene.path != WorkshopScenePath ||
            !gameObject.scene.isLoaded || first == null || second == null ||
            (first.position - second.position).sqrMagnitude >= 0.000001f)
            return;
        if (FitToMesh(transform, first, second))
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    [ContextMenu("Fit Eyelet Targets To Installed Lace")]
    private void RefitEditTargets()
    {
        if (Application.IsPlaying(gameObject) || first == null || second == null) return;
        Undo.RecordObjects(new Object[] { first, second }, "Fit Lace Eyelets");
        if (FitToMesh(transform, first, second))
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }
#endif

    private static bool FitToMesh(Transform segment, Transform a, Transform b, bool fitA = true, bool fitB = true)
    {
        MeshFilter filter = segment.GetComponentInChildren<MeshFilter>(true);
        if (filter == null || filter.sharedMesh == null) return false;
        Mesh mesh = filter.sharedMesh;
        Bounds bounds = mesh.bounds;
        int axis = LongestScaledAxis(filter.transform, bounds.size);
        Vector3 p = bounds.center;
        Vector3 q = bounds.center;
        p[axis] = Mathf.Lerp(bounds.min[axis], bounds.max[axis], 0.04f);
        q[axis] = Mathf.Lerp(bounds.min[axis], bounds.max[axis], 0.96f);
#if UNITY_EDITOR
        using (Mesh.MeshDataArray data = MeshUtility.AcquireReadOnlyMeshData(mesh))
#else
        if (mesh.isReadable)
        using (Mesh.MeshDataArray data = Mesh.AcquireReadOnlyMeshData(mesh))
#endif
        using (var vertices = new NativeArray<Vector3>(data[0].vertexCount, Allocator.Temp))
        {
            data[0].GetVertices(vertices);
            Vector3 minSum = Vector3.zero;
            Vector3 maxSum = Vector3.zero;
            int minCount = 0, maxCount = 0;
            float edge = bounds.size[axis] * 0.10f;
            foreach (Vector3 vertex in vertices)
            {
                if (vertex[axis] <= bounds.min[axis] + edge) { minSum += vertex; minCount++; }
                if (vertex[axis] >= bounds.max[axis] - edge) { maxSum += vertex; maxCount++; }
            }
            if (minCount != 0) p = minSum / minCount;
            if (maxCount != 0) q = maxSum / maxCount;
        }
        if (fitA) a.position = filter.transform.TransformPoint(p);
        if (fitB) b.position = filter.transform.TransformPoint(q);
        return true;
    }

    internal static int LongestScaledAxis(Transform space, Vector3 size)
    {
        float x = space.TransformVector(Vector3.right * size.x).sqrMagnitude;
        float y = space.TransformVector(Vector3.up * size.y).sqrMagnitude;
        float z = space.TransformVector(Vector3.forward * size.z).sqrMagnitude;
        return x >= y && x >= z ? 0 : y >= z ? 1 : 2;
    }

    private void OnDrawGizmosSelected()
    {
        if (first == null || second == null) return;
        Gizmos.color = new Color(0.24f, 0.88f, 1f, 1f);
        Gizmos.DrawWireSphere(first.position, 0.008f);
        Gizmos.color = new Color(1f, 0.75f, 0.26f, 1f);
        Gizmos.DrawWireSphere(second.position, 0.008f);
    }
}
