using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class PatternTrayHandoffSceneBuilder
{
    static PatternTrayHandoffSceneBuilder()
    {
        EditorApplication.delayCall += EnsureWorkshopSetup;
        EditorSceneManager.sceneOpened -= OnSceneOpened;
        EditorSceneManager.sceneOpened += OnSceneOpened;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += EnsureWorkshopSetup;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
            EditorApplication.delayCall += EnsureWorkshopSetup;
    }

    private static void EnsureWorkshopSetup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded ||
            !scene.name.Contains("Workshop", System.StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        CreateSetup(false);
    }

    [MenuItem("Tools/MariSole/Create Pattern Tray Handoff Setup")]
    private static void CreateSetup()
    {
        CreateSetup(true);
    }

    private static void CreateSetup(bool selectSetup)
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("Stop Play Mode before creating the tray handoff setup.");
            return;
        }

        GameObject setupRoot = GameObject.Find("Pattern Handoff Setup");
        if (setupRoot == null)
        {
            setupRoot = new GameObject("Pattern Handoff Setup");
            Undo.RegisterCreatedObjectUndo(setupRoot, "Create Pattern Handoff Setup");
        }

        Vector3 sourcePosition = ResolveSourcePosition();
        PatternTray tray = Object.FindFirstObjectByType<PatternTray>(
            FindObjectsInactive.Include
        );
        if (tray == null)
        {
            GameObject existingTray = FindSceneObject("PatternTray");
            if (existingTray != null)
                tray = Undo.AddComponent<PatternTray>(existingTray);
            else
                tray = CreateTray(
                    setupRoot.transform,
                    sourcePosition + Vector3.right * 0.75f
                );
        }
        tray.transform.SetParent(setupRoot.transform, true);
        EnsureTrayCollectionZone(tray);

        GluingTableTrayZone gluingZone =
            Object.FindFirstObjectByType<GluingTableTrayZone>(
                FindObjectsInactive.Include
            );
        if (gluingZone == null)
        {
            gluingZone = CreateGluingZone(
                setupRoot.transform,
                ResolveGluingZonePosition(sourcePosition)
            );
        }
        EnsureGluingWorkSurface(setupRoot.transform, gluingZone.transform);
        EnsureWorkshopPlayerScale();

        if (selectSetup)
            Selection.activeGameObject = setupRoot;
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        if (selectSetup)
        {
            Debug.Log(
                "Pattern tray handoff setup created. Move PatternTray beside the " +
                "cutting area and GluingTableTrayZone onto your Gluing Table, then save the scene."
            );
        }
    }

    private static PatternTray CreateTray(Transform parent, Vector3 position)
    {
        GameObject root = new("PatternTray");
        Undo.RegisterCreatedObjectUndo(root, "Create PatternTray");
        root.transform.SetParent(parent, true);
        root.transform.position = position;

        CreateTrayPart(root.transform, "Tray Base", new Vector3(0f, 0.02f, 0f),
            new Vector3(0.65f, 0.04f, 0.50f));
        CreateTrayPart(root.transform, "Tray Left Wall", new Vector3(-0.325f, 0.09f, 0f),
            new Vector3(0.035f, 0.16f, 0.50f));
        CreateTrayPart(root.transform, "Tray Right Wall", new Vector3(0.325f, 0.09f, 0f),
            new Vector3(0.035f, 0.16f, 0.50f));
        CreateTrayPart(root.transform, "Tray Front Wall", new Vector3(0f, 0.09f, -0.25f),
            new Vector3(0.65f, 0.16f, 0.035f));
        CreateTrayPart(root.transform, "Tray Back Wall", new Vector3(0f, 0.09f, 0.25f),
            new Vector3(0.65f, 0.16f, 0.035f));

        GameObject triggerObject = new("Piece Collection Zone");
        triggerObject.transform.SetParent(root.transform, false);
        triggerObject.transform.localPosition = new Vector3(0f, 0.14f, 0f);
        BoxCollider trigger = triggerObject.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(0.62f, 0.25f, 0.47f);
        triggerObject.AddComponent<PatternTrayTrigger>();

        return Undo.AddComponent<PatternTray>(root);
    }

    private static void CreateTrayPart(
        Transform parent,
        string name,
        Vector3 localPosition,
        Vector3 localScale
    )
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
    }

    private static GluingTableTrayZone CreateGluingZone(
        Transform parent,
        Vector3 position
    )
    {
        GameObject zone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        zone.name = "GluingTableTrayZone";
        Undo.RegisterCreatedObjectUndo(zone, "Create Gluing Table Tray Zone");
        zone.transform.SetParent(parent, true);
        zone.transform.position = position;
        zone.transform.localScale = new Vector3(0.75f, 0.06f, 0.60f);
        zone.GetComponent<BoxCollider>().isTrigger = true;
        GameObject snapPoint = new("Tray Snap Point");
        snapPoint.transform.SetParent(zone.transform, false);
        snapPoint.transform.localPosition = new Vector3(0f, 0.52f, 0f);
        return Undo.AddComponent<GluingTableTrayZone>(zone);
    }

    private static Transform EnsureGluingWorkSurface(
        Transform parent,
        Transform gluingZone)
    {
        GameObject existing = FindSceneObject("Gluing Work Surface");
        if (existing != null)
            return existing.transform;

        GameObject surface = new("Gluing Work Surface");
        Undo.RegisterCreatedObjectUndo(surface, "Create Gluing Work Surface");
        surface.transform.SetParent(parent, true);
        surface.transform.SetPositionAndRotation(
            gluingZone.position + gluingZone.right * 0.85f +
                gluingZone.up * 0.03f,
            gluingZone.rotation);
        return surface.transform;
    }

    private static void EnsureWorkshopPlayerScale()
    {
        XROrigin origin = Object.FindFirstObjectByType<XROrigin>(
            FindObjectsInactive.Include);
        if (origin == null)
            return;

        if (origin.transform.localScale != Vector3.one)
        {
            Undo.RecordObject(origin.transform, "Normalize Workshop XR Origin");
            origin.transform.localScale = Vector3.one;
            EditorUtility.SetDirty(origin.transform);
        }

        if (origin.Camera != null &&
            origin.Camera.transform.localPosition != Vector3.zero)
        {
            Undo.RecordObject(origin.Camera.transform, "Reset XR Camera Local Offset");
            origin.Camera.transform.localPosition = Vector3.zero;
            EditorUtility.SetDirty(origin.Camera.transform);
        }
    }

    private static void EnsureTrayCollectionZone(PatternTray tray)
    {
        GameObject keptZone = null;
        foreach (Transform candidate in
                 tray.GetComponentsInChildren<Transform>(true))
        {
            if (candidate == tray.transform ||
                candidate.name != "Piece Collection Zone")
            {
                continue;
            }

            if (keptZone == null)
            {
                keptZone = candidate.gameObject;
                if (keptZone.GetComponent<PatternTrayTrigger>() == null)
                    Undo.AddComponent<PatternTrayTrigger>(keptZone);
                continue;
            }

            Undo.DestroyObjectImmediate(candidate.gameObject);
        }

        if (keptZone != null)
            return;

        Bounds area = new(Vector3.zero, new Vector3(0.62f, 0.25f, 0.47f));
        MeshFilter meshFilter = tray.GetComponentInChildren<MeshFilter>();
        if (meshFilter != null && meshFilter.sharedMesh != null)
        {
            Bounds meshBounds = meshFilter.sharedMesh.bounds;
            area = new Bounds(
                new Vector3(
                    meshBounds.center.x,
                    meshBounds.min.y + meshBounds.size.y * 0.35f,
                    meshBounds.center.z
                ),
                new Vector3(
                    meshBounds.size.x * 0.82f,
                    Mathf.Max(meshBounds.size.y * 0.45f, 0.05f),
                    meshBounds.size.z * 0.82f
                )
            );
        }

        GameObject triggerObject = new("Piece Collection Zone");
        Undo.RegisterCreatedObjectUndo(triggerObject, "Create Tray Collection Zone");
        triggerObject.transform.SetParent(tray.transform, false);
        BoxCollider trigger = triggerObject.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = area.center;
        trigger.size = area.size;
        triggerObject.AddComponent<PatternTrayTrigger>();
    }

    private static Vector3 ResolveSourcePosition()
    {
        LeatherRespawn leather = Object.FindFirstObjectByType<LeatherRespawn>(
            FindObjectsInactive.Include
        );
        return leather != null ? leather.transform.position : Vector3.zero;
    }

    private static Vector3 ResolveGluingZonePosition(Vector3 fallback)
    {
        GameObject table = GameObject.Find("GluingTable") ??
                           GameObject.Find("Gluing Table");
        if (table == null)
            return fallback + Vector3.right * 2f;

        Renderer renderer = table.GetComponentInChildren<Renderer>();
        return renderer != null
            ? new Vector3(renderer.bounds.center.x, renderer.bounds.max.y + 0.04f,
                renderer.bounds.center.z)
            : table.transform.position + Vector3.up * 0.8f;
    }

    private static GameObject FindSceneObject(string exactName)
    {
        foreach (GameObject candidate in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (candidate.scene.IsValid() && candidate.scene.isLoaded &&
                candidate.name == exactName)
            {
                return candidate;
            }
        }

        return null;
    }
}
