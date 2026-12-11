using System;
using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
public sealed class WorkshopStitchingTestMode : MonoBehaviour
{
    [Header("Play Mode Test Start")]
    [SerializeField] private bool startAtStitching = true;
    [SerializeField] private bool startDerbyAtLastingInEditor;
    [SerializeField] private string shoeId = "oxford";
    [SerializeField] private Transform sewingMarkplane;
    [SerializeField] private Transform bondedUpperSpawnPoint;

    public bool StartAtStitching => startAtStitching;

#if UNITY_EDITOR
    internal const string DerbyPairTestKey = "MariSole.Test.DerbyStitchingPairOnce";
    internal const string DerbyLastingHandoffTestKey = "MariSole.Test.DerbyLastingHandoffOnce";
    internal const string DerbyMidsoleTestKey = "MariSole.Test.DerbyMidsoleOnce";
    internal const string DerbyLastingTableTestKey = "MariSole.Test.DerbyLastingTableOnce";

    private const string DerbyLastingHandoffMenu = "MariSole/Workshop/Test Derby Lasting Handoff";
    private const string DerbyMidsoleMenu = "MariSole/Workshop/Test Derby Lasting Midsole";
    private const string DerbyLastingTableMenu = "MariSole/Workshop/Test Derby Lasting From Table";
    private const string OpenedDirectlyInWorkshopKey = "MariSole.Test.OpenedDirectlyInWorkshop";
    internal static bool OpenedDirectlyInWorkshop =>
        UnityEditor.SessionState.GetBool(OpenedDirectlyInWorkshopKey, false);

    [UnityEditor.InitializeOnLoadMethod]
    private static void BindEditorPlayStart()
    {
        UnityEditor.EditorApplication.playModeStateChanged -= RememberStartingScene;
        UnityEditor.EditorApplication.playModeStateChanged += RememberStartingScene;
    }

    private static void RememberStartingScene(UnityEditor.PlayModeStateChange change)
    {
        if (change != UnityEditor.PlayModeStateChange.ExitingEditMode) return;
        var startScene = UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene;
        string sceneName = startScene != null ? startScene.name :
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        UnityEditor.SessionState.SetBool(OpenedDirectlyInWorkshopKey, sceneName == "Workshop Module");
    }

    [UnityEditor.MenuItem(DerbyLastingHandoffMenu, true)]
    [UnityEditor.MenuItem(DerbyMidsoleMenu, true)]
    [UnityEditor.MenuItem(DerbyLastingTableMenu, true)]
    private static bool CanPlayDerbyLastingHandoff() =>
        !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode &&
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Workshop Module";

    [UnityEditor.MenuItem(DerbyLastingHandoffMenu)]
    private static void PlayDerbyLastingHandoff()
    {
        UnityEditor.SessionState.SetBool(DerbyLastingHandoffTestKey, true);
        UnityEditor.EditorApplication.EnterPlaymode();
    }

    [UnityEditor.MenuItem(DerbyMidsoleMenu)]
    private static void PlayDerbyMidsole()
    {
        UnityEditor.SessionState.SetBool(DerbyMidsoleTestKey, true);
        UnityEditor.EditorApplication.EnterPlaymode();
    }

    [UnityEditor.MenuItem(DerbyLastingTableMenu)]
    private static void PlayDerbyLastingFromTable()
    {
        UnityEditor.SessionState.SetBool(DerbyLastingTableTestKey, true);
        UnityEditor.EditorApplication.EnterPlaymode();
    }

    internal bool TryBeginDerbyPair(WorkshopSessionManager session, bool startAtHandoff = false,
        bool startAtMidsole = false, bool startAtLastingTable = false)
    {
        ShoeDefinition derby = null;
        foreach (ShoeDefinition candidate in session.AvailableShoes)
            if (candidate != null && string.Equals(candidate.ShoeId, "derby", StringComparison.OrdinalIgnoreCase))
            {
                derby = candidate;
                break;
            }

        PatternTray tray = null;
        foreach (PatternTray candidate in FindObjectsByType<PatternTray>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene &&
                candidate.name.Equals("PatternTray", StringComparison.OrdinalIgnoreCase))
            {
                tray = candidate;
                break;
            }
        StitchingTableTrayZone zone = null;
        foreach (StitchingTableTrayZone candidate in FindObjectsByType<StitchingTableTrayZone>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene &&
                candidate.name.Equals("StitchingTableTrayZone", StringComparison.OrdinalIgnoreCase))
            {
                zone = candidate;
                break;
            }
        bool deliverToLasting = startAtMidsole || startAtLastingTable;
        LastingTrayPlacement lastingZone = deliverToLasting
            ? LastingTrayPlacement.FindLastingStation() : null;
        if (derby == null || derby.GluedUpperPrefab == null || tray == null ||
            (deliverToLasting ? lastingZone == null : zone == null))
        {
            Debug.LogError("Derby checkpoint needs DERBYSTITCH, the Pattern Tray, and the destination tray zone.", this);
            return false;
        }

        ShoeAssemblyStepDefinition output = null;
        foreach (ShoeAssemblyStepDefinition step in derby.AssemblySteps)
            if (step != null && step.ProducesGluedUpper)
                output = step;

        tray.gameObject.SetActive(true);
        if (!deliverToLasting)
        {
            zone.gameObject.SetActive(true);
            zone.SnapDeliveredTray(tray);
        }
        GameObject firstUpper = null;
        foreach (WorkshopShoeSide side in new[] { WorkshopShoeSide.Left, WorkshopShoeSide.Right })
        {
            GameObject upper = Instantiate(derby.GluedUpperPrefab, tray.transform.position,
                tray.transform.rotation * Quaternion.Euler(0f, output.BondingDisplayYaw, 0f));
            upper.name = $"Derby_{(startAtHandoff ? "StitchUpper" : "GluedUpper")}_{side}";
            foreach (MeshFilter filter in upper.GetComponentsInChildren<MeshFilter>(true))
            {
                if (IsStitchVisual(filter.name))
                    filter.gameObject.SetActive(startAtHandoff &&
                        !filter.name.StartsWith("InvisibleThreadLine", StringComparison.OrdinalIgnoreCase));
                else if (filter.sharedMesh != null && filter.sharedMesh.vertexCount == 0 &&
                         filter.TryGetComponent(out Renderer empty))
                    empty.enabled = false;
            }

            PrepareLikeBondingOutput(upper, derby, tray.transform.position, output.BondingDisplayScale);
            GluingSequenceManager.PrepareFinalUpperForStitching(upper);
            if (startAtHandoff)
                ApplyFinishedStitchVisuals(upper);
            var identity = upper.AddComponent<WorkshopTrayItemIdentity>();
            identity.Configure(derby.ShoeId, side, startAtHandoff
                ? WorkshopTrayItemStage.StitchedUpper : WorkshopTrayItemStage.GluedUpper);
            var accessory = upper.AddComponent<WorkshopTrayAccessory>();
            accessory.Configure(upper.GetComponent<XRGrabInteractable>());
            tray.AcceptAccessory(accessory);
            firstUpper ??= upper;
        }

        foreach (ShoeSelectionPanel panel in FindObjectsByType<ShoeSelectionPanel>(
                     FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (panel.gameObject.scene == gameObject.scene)
                panel.gameObject.SetActive(false);
        if (deliverToLasting)
        {
            lastingZone.gameObject.SetActive(true);
            lastingZone.StageDeliveredTrayForTest(tray);
            session.BeginDerbyLastingTestMode(derby, startAtMidsole ? firstUpper : null);
            Debug.Log(startAtMidsole ? "Derby test started at midsole pickup." :
                $"Derby lasting test: {tray.CountItems(WorkshopTrayItemStage.StitchedUpper)} stitched uppers delivered to the Lasting Table.");
            return true;
        }

        session.BeginStitchingTestMode(derby, firstUpper, startAtHandoff ? tray : null);
        // The scene may keep this test component on an inactive object.
        session.StartCoroutine(PositionPlayerAtStation());
        WorkshopTrayItemStage itemStage = startAtHandoff
            ? WorkshopTrayItemStage.StitchedUpper : WorkshopTrayItemStage.GluedUpper;
        Debug.Log($"Derby Play Mode test: {tray.CountItems(itemStage)} {itemStage} items in {zone.name}.", this);
        return true;
    }

    private static void ApplyFinishedStitchVisuals(GameObject upper)
    {
        var color = new Color(0.18f, 0.07f, 0.025f, 1f);
        foreach (Renderer renderer in upper.GetComponentsInChildren<Renderer>(true))
        {
            if (!IsStitchVisual(renderer.name) ||
                renderer.name.StartsWith("InvisibleThreadLine", StringComparison.OrdinalIgnoreCase))
                continue;
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            properties.SetColor("_BaseColor", color);
            properties.SetColor("_Color", color);
            renderer.SetPropertyBlock(properties);
        }
    }
#endif

    public bool TryBegin(WorkshopSessionManager session)
    {
#if UNITY_EDITOR
        if (session != null && startDerbyAtLastingInEditor &&
            gameObject.scene.name == "Workshop Module" &&
            UnityEditor.SessionState.GetBool(OpenedDirectlyInWorkshopKey, false))
        {
            UnityEditor.SessionState.EraseBool(OpenedDirectlyInWorkshopKey);
            return TryBeginDerbyPair(session, startAtHandoff: true, startAtLastingTable: true);
        }
#endif
        if (!startAtStitching || session == null) return false;

        if (string.Equals(shoeId, "derby", StringComparison.OrdinalIgnoreCase))
        {
#if UNITY_EDITOR
            return TryBeginDerbyPair(session);
#else
            return false;
#endif
        }

        ShoeDefinition shoe = null;
        foreach (ShoeDefinition candidate in session.AvailableShoes)
        {
            if (candidate != null && string.Equals(candidate.ShoeId, shoeId, StringComparison.OrdinalIgnoreCase))
            {
                shoe = candidate;
                break;
            }
        }
        if (shoe == null && session.AvailableShoes.Count > 0)
            shoe = session.AvailableShoes[0];
        GameObject stitchingUpperPrefab = shoe != null
            ? shoe.StitchedUpperPrefab != null ? shoe.StitchedUpperPrefab : shoe.GluedUpperPrefab
            : null;
        if (shoe == null || stitchingUpperPrefab == null)
        {
            Debug.LogError("Stitching Test Mode could not find an Oxford Stitch Upper prefab.", this);
            return false;
        }

        if (sewingMarkplane == null) sewingMarkplane = FindTransform("SewingMarkplane");
        Vector3 spawnPosition = bondedUpperSpawnPoint != null
            ? bondedUpperSpawnPoint.position
            : sewingMarkplane != null
                ? sewingMarkplane.position + sewingMarkplane.forward * 0.48f + sewingMarkplane.right * 0.28f + Vector3.up * 0.92f
                : Vector3.zero;
        Quaternion spawnRotation = bondedUpperSpawnPoint != null
            ? bondedUpperSpawnPoint.rotation
            : sewingMarkplane != null ? Quaternion.Euler(0f, sewingMarkplane.eulerAngles.y, 0f) : Quaternion.identity;

        GameObject bondedUpper = Instantiate(stitchingUpperPrefab, spawnPosition, spawnRotation);
        bondedUpper.name = shoe.StitchedUpperPrefab != null
            ? "Oxford_StitchUpper"
            : "Oxford_GluedUpper";
        PrepareLikeBondingOutput(bondedUpper, shoe, spawnPosition);
        bondedUpper.SetActive(true);
        session.BeginStitchingTestMode(shoe, bondedUpper);
        session.StartCoroutine(PositionPlayerAtStation());
        return true;
    }

    private static void PrepareLikeBondingOutput(
        GameObject bondedUpper,
        ShoeDefinition shoe,
        Vector3 desiredCenter,
        Vector3 displayScale = default)
    {
        if (bondedUpper == null) return;
        const float bondingOutputFootprint = 0.42f;
        bool useDisplayScale = displayScale.x > 0f && displayScale.y > 0f && displayScale.z > 0f;
        bondedUpper.transform.localScale = useDisplayScale ? displayScale : Vector3.one;
        if (TryGetRendererBounds(bondedUpper.transform, out Bounds bounds))
        {
            float largestHorizontalSide = Mathf.Max(bounds.size.x, bounds.size.z);
            if (!useDisplayScale && largestHorizontalSide > 0.0001f)
            {
                bondedUpper.transform.localScale *= bondingOutputFootprint / largestHorizontalSide;
                TryGetRendererBounds(bondedUpper.transform, out bounds);
            }
            bondedUpper.transform.position += desiredCenter - bounds.center;
        }

        Material leatherMaterial = shoe != null ? shoe.LeatherMaterial : null;
        if (leatherMaterial == null)
        {
            LeatherRespawn leather = FindFirstObjectByType<LeatherRespawn>(FindObjectsInactive.Include);
            Renderer leatherRenderer = leather != null
                ? leather.GetComponentInChildren<Renderer>(true)
                : null;
            leatherMaterial = leatherRenderer != null ? leatherRenderer.sharedMaterial : null;
        }
        if (leatherMaterial != null)
        {
            foreach (Renderer renderer in bondedUpper.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                if (IsStitchVisual(renderer.transform.name)) continue;
                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0)
                {
                    renderer.sharedMaterial = leatherMaterial;
                    continue;
                }
                for (int i = 0; i < materials.Length; i++) materials[i] = leatherMaterial;
                renderer.sharedMaterials = materials;
            }
        }
        foreach (Light light in bondedUpper.GetComponentsInChildren<Light>(true))
            if (light != null) light.enabled = false;
    }

    private static bool IsStitchVisual(string objectName)
    {
        if (string.IsNullOrWhiteSpace(objectName)) return false;
        string normalized = objectName.Replace("_", string.Empty).Replace(" ", string.Empty);
        return normalized.Equals("Cube", StringComparison.OrdinalIgnoreCase) ||
               normalized.StartsWith("Cube.", StringComparison.OrdinalIgnoreCase) ||
               normalized.StartsWith("StitchPoint", StringComparison.OrdinalIgnoreCase) ||
               normalized.StartsWith("InvisibleThreadLine", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else bounds.Encapsulate(renderer.bounds);
        }
        return found;
    }

    private IEnumerator PositionPlayerAtStation()
    {
        yield return null;
        if (sewingMarkplane == null) yield break;
        XROrigin origin = FindFirstObjectByType<XROrigin>();
        if (origin == null) yield break;
        Camera camera = origin.Camera != null ? origin.Camera : origin.GetComponentInChildren<Camera>(true);
        if (camera == null) yield break;
        Vector3 station = sewingMarkplane.position;
        origin.MoveCameraToWorldLocation(new Vector3(station.x, camera.transform.position.y, station.z));

        // Some XR setups apply an initial tracked-camera pose a few frames late.
        yield return new WaitForSecondsRealtime(0.35f);
        if (origin != null && camera != null &&
            Vector3.ProjectOnPlane(camera.transform.position - station, Vector3.up).sqrMagnitude > 4f)
            origin.MoveCameraToWorldLocation(new Vector3(station.x, camera.transform.position.y, station.z));
    }

    private static Transform FindTransform(string objectName)
    {
        foreach (Transform transform in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (string.Equals(transform.name, objectName, StringComparison.OrdinalIgnoreCase)) return transform;
        return null;
    }
}
