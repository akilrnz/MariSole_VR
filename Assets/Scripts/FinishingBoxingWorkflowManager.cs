using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Receives lasted shoes, guides cleaning and polishing, then dispenses the
/// insole and guides lacing before handing completed work to boxing.
/// </summary>
public sealed partial class FinishingBoxingWorkflowManager : MonoBehaviour
{
#if UNITY_EDITOR
    internal const string DerbyFinishingTestKey = "MariSole.Test.DerbyFinishingOnce";
    internal const string DerbyBoxingTestKey = "MariSole.Test.DerbyBoxingOnce";
    internal const string OxfordFinishingTestKey = "MariSole.Test.OxfordFinishingOnce";
    internal const string OxfordLeftLaceTestKey = "MariSole.Test.OxfordLeftLaceOnce";
    private const string DerbyFinishingMenu = "MariSole/Workshop/Test Derby Finishing";
    private const string DerbyBoxingMenu = "MariSole/Workshop/Test Derby Boxing";
    private const string OxfordFinishingMenu = "MariSole/Workshop/Test Oxford Finishing";
    private const string UnguidedOxfordFinishingMenu = "MariSole/Workshop/Test Unguided Oxford Finishing";
    private const string OxfordLeftLaceMenu = "MariSole/Workshop/Test Oxford Left LACE1";
    private const string DerbyFinishingDefaultMenu = "MariSole/Workshop/Start Play at Derby Finishing";
    private const string DerbyBoxingDefaultMenu = "MariSole/Workshop/Start Play at Derby Boxing";
    private const string OxfordFinishingDefaultMenu = "MariSole/Workshop/Start Play at Oxford Finishing";
    private const string ShoeSelectionDefaultMenu = "MariSole/Workshop/Start Play at Shoe Selection";
    private static string DerbyFinishingPreference => "MariSole.Editor.StartDerbyFinishing:" + Application.dataPath;
    private static string DerbyBoxingPreference => "MariSole.Editor.StartDerbyBoxing:" + Application.dataPath;
    private static string OxfordFinishingPreference => "MariSole.Editor.StartOxfordFinishing:" + Application.dataPath;
    private static string ShoeSelectionPreference => "MariSole.Editor.StartShoeSelection:" + Application.dataPath;
    private const string CaptureTrayMenu = "MariSole/Workshop/Capture Finishing Tray Pose";
    private bool startWithTrayDelivered;
    private bool startAtBoxingForTest;
    private bool startAtLeftLaceForTest;
    private Material finishingTestLeather;

    internal static bool UseDerbyFinishingForRegularPlay => WorkshopStitchingTestMode.OpenedDirectlyInWorkshop &&
        UnityEditor.EditorPrefs.GetBool(DerbyFinishingPreference, false);
    internal static bool UseDerbyBoxingForRegularPlay => WorkshopStitchingTestMode.OpenedDirectlyInWorkshop &&
        UnityEditor.EditorPrefs.GetBool(DerbyBoxingPreference, false);
    internal static bool UseOxfordFinishingForRegularPlay => WorkshopStitchingTestMode.OpenedDirectlyInWorkshop &&
        UnityEditor.EditorPrefs.GetBool(OxfordFinishingPreference, false);
    internal static bool UseShoeSelectionForRegularPlay => WorkshopStitchingTestMode.OpenedDirectlyInWorkshop &&
        UnityEditor.EditorPrefs.GetBool(ShoeSelectionPreference, false);

    [UnityEditor.MenuItem(DerbyFinishingDefaultMenu)]
    private static void ToggleDerbyFinishingDefault() =>
        TogglePlayDefault(DerbyFinishingPreference, DerbyBoxingPreference, OxfordFinishingPreference, ShoeSelectionPreference);

    [UnityEditor.MenuItem(DerbyBoxingDefaultMenu)]
    private static void ToggleDerbyBoxingDefault() =>
        TogglePlayDefault(DerbyBoxingPreference, DerbyFinishingPreference, OxfordFinishingPreference, ShoeSelectionPreference);

    [UnityEditor.MenuItem(OxfordFinishingDefaultMenu)]
    private static void ToggleOxfordFinishingDefault() =>
        TogglePlayDefault(OxfordFinishingPreference, DerbyFinishingPreference, DerbyBoxingPreference, ShoeSelectionPreference);

    [UnityEditor.MenuItem(OxfordFinishingDefaultMenu, true)]
    private static bool ValidateOxfordFinishingDefault()
    {
        UnityEditor.Menu.SetChecked(OxfordFinishingDefaultMenu,
            UnityEditor.EditorPrefs.GetBool(OxfordFinishingPreference, false));
        return !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode;
    }

    [UnityEditor.MenuItem(ShoeSelectionDefaultMenu)]
    private static void ToggleShoeSelectionDefault() =>
        TogglePlayDefault(ShoeSelectionPreference, DerbyFinishingPreference, DerbyBoxingPreference, OxfordFinishingPreference);

    [UnityEditor.MenuItem(ShoeSelectionDefaultMenu, true)]
    private static bool ValidateShoeSelectionDefault()
    {
        UnityEditor.Menu.SetChecked(ShoeSelectionDefaultMenu,
            UnityEditor.EditorPrefs.GetBool(ShoeSelectionPreference, false));
        return !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode;
    }

    private static void TogglePlayDefault(string preference, params string[] otherPreferences)
    {
        bool enabled = !UnityEditor.EditorPrefs.GetBool(preference, false);
        UnityEditor.EditorPrefs.SetBool(preference, enabled);
        if (enabled)
            foreach (string other in otherPreferences)
                UnityEditor.EditorPrefs.SetBool(other, false);
    }

    [UnityEditor.MenuItem(DerbyFinishingDefaultMenu, true)]
    private static bool ValidateDerbyFinishingDefault()
    {
        UnityEditor.Menu.SetChecked(DerbyFinishingDefaultMenu,
            UnityEditor.EditorPrefs.GetBool(DerbyFinishingPreference, false));
        return !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode;
    }

    [UnityEditor.MenuItem(DerbyBoxingDefaultMenu, true)]
    private static bool ValidateDerbyBoxingDefault()
    {
        UnityEditor.Menu.SetChecked(DerbyBoxingDefaultMenu,
            UnityEditor.EditorPrefs.GetBool(DerbyBoxingPreference, false));
        return !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode;
    }

    [UnityEditor.MenuItem(CaptureTrayMenu)]
    private static void CaptureFinishingTrayPose()
    {
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) return;
        PatternTray tray = FindFirstObjectByType<PatternTray>(FindObjectsInactive.Include);
        Transform zone = FindTransform("FinishingTableTrayZone");
        if (tray == null || zone == null || Vector3.Distance(tray.transform.position, zone.position) > 2f)
        {
            Debug.LogError("Place PatternTray at the intended FinishingTableTrayZone pose in Edit Mode before capturing it.");
            return;
        }
        Transform pose = FindDirectOrNested(zone, "Finishing Tray Snap Pose");
        if (pose == null)
        {
            GameObject marker = new("Finishing Tray Snap Pose");
            UnityEditor.Undo.RegisterCreatedObjectUndo(marker, "Capture finishing tray pose");
            UnityEditor.Undo.SetTransformParent(marker.transform, zone, "Parent finishing tray pose");
            pose = marker.transform;
        }
        UnityEditor.Undo.RecordObject(pose, "Capture finishing tray pose");
        pose.SetPositionAndRotation(tray.transform.position, tray.transform.rotation);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(zone.gameObject.scene);
        UnityEditor.Selection.activeTransform = pose;
        Debug.Log($"Captured Finishing Tray Snap Pose at {pose.position.ToString("F5")}, rotation {pose.eulerAngles.ToString("F3")}. Save the scene to keep it.", pose);
    }

    [UnityEditor.MenuItem(DerbyFinishingMenu, true)]
    [UnityEditor.MenuItem(DerbyBoxingMenu, true)]
    [UnityEditor.MenuItem(OxfordFinishingMenu, true)]
    [UnityEditor.MenuItem(UnguidedOxfordFinishingMenu, true)]
    [UnityEditor.MenuItem(OxfordLeftLaceMenu, true)]
    private static bool CanPlayDerbyFinishing() =>
        !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode &&
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Workshop Module";

    [UnityEditor.MenuItem(DerbyFinishingMenu)]
    private static void PlayDerbyFinishing()
    {
        UnityEditor.SessionState.SetBool(DerbyFinishingTestKey, true);
        UnityEditor.EditorApplication.EnterPlaymode();
    }

    [UnityEditor.MenuItem(DerbyBoxingMenu)]
    private static void PlayDerbyBoxing()
    {
        UnityEditor.SessionState.SetBool(DerbyBoxingTestKey, true);
        UnityEditor.EditorApplication.EnterPlaymode();
    }

    [UnityEditor.MenuItem(OxfordFinishingMenu)]
    private static void PlayOxfordFinishing()
    {
        UnityEditor.SessionState.SetBool(OxfordFinishingTestKey, true);
        UnityEditor.EditorApplication.EnterPlaymode();
    }

    [UnityEditor.MenuItem(UnguidedOxfordFinishingMenu)]
    private static void PlayUnguidedOxfordFinishing()
    {
        WorkshopGuidanceMode.QueueUnguidedEditorTest();
        PlayOxfordFinishing();
    }

    [UnityEditor.MenuItem(OxfordLeftLaceMenu)]
    private static void PlayOxfordLeftLace()
    {
        UnityEditor.SessionState.SetBool(OxfordLeftLaceTestKey, true);
        UnityEditor.EditorApplication.EnterPlaymode();
    }

    internal bool TrySeedFinishingTray(ShoeDefinition shoe, bool skipToBoxing, Material testLeather = null,
        bool skipToLeftLace = false)
    {
        Transform left = FindTransform("OxfordFinalLeft");
        Transform right = FindTransform("OxfordFinalRight");
        InitializeSceneReferences();
        if (shoe == null || !initialized || finishingShoeLeft == null || finishingShoeRight == null ||
            finishingTray == null || finishingTraySnap == null ||
            (!skipToBoxing && !skipToLeftLace && (left == null || right == null)))
        {
            Debug.LogError("Finishing test needs both final shoe meshes, the Pattern Tray, and the FinishingTableTrayZone.", this);
            return false;
        }
        if (skipToLeftLace && (FindDirectOrNested(finishingShoeLeft, "Insole") == null ||
            !TryResolveLaceCheckpoint(FindDirectOrNested(finishingShoeLeft, "Laces"))))
        {
            Debug.LogError("Left LACE1 test needs the left insole, ShoelaceContainer and both eyelet targets.", this);
            return false;
        }

        finishingTray.gameObject.SetActive(true);
        finishingTray.SnapTo(finishingTraySnap, finishingTraySnap.position, keepExactPose: true);
        if (skipToBoxing)
        {
            startAtBoxingForTest = true;
            return true;
        }
        finishingTestLeather = testLeather;
        if (skipToLeftLace)
        {
            startAtLeftLaceForTest = true;
            return true;
        }
        SeedLastedShoe(left, finishingTray, shoe.ShoeId, WorkshopShoeSide.Left, testLeather);
        SeedLastedShoe(right, finishingTray, shoe.ShoeId, WorkshopShoeSide.Right, testLeather);
        startWithTrayDelivered = true;
        return true;
    }

    private void BeginLeftLaceTest()
    {
        startAtLeftLaceForTest = false;
        SetFinishingTrayGuide(false);
        finishingTray.ProductionItemAccepted -= OnFinishedShoeReturned;
        finishingTray.ProductionItemAccepted += OnFinishedShoeReturned;

        if (finishingTestLeather != null)
            LeatherMaterialSelection.Select(finishingTestLeather, finishingTestLeather.name);
        StageFinishingShoe(finishingShoeLeft, leftWorkTarget);
        StageFinishingShoe(finishingShoeRight, rightWorkTarget);
        PrepareStagedFinishingShoe(WorkshopShoeSide.Left);
        foreach (SurfaceSection section in sections)
        {
            section.CleanProgress = section.PolishProgress = 1f;
            ApplySectionAppearance(section, 1f, true);
        }
        installedInsole.gameObject.SetActive(true);
        SetInsolePlacementHighlight(false);
        if (!BeginShoeLacing())
        {
            Debug.LogError("Unable to start the left LACE1 test after placing the shoe.", this);
            BeginStagedFinishingShoe(WorkshopShoeSide.Left);
        }
        else
            Debug.Log("Oxford left LACE1 test: left shoe cleaned, polished and fitted with its insole. Take a lace from the ShoelaceContainer.", this);
        StartCoroutine(PositionPlayerAtFinishingForTest());
    }

    private void BeginBoxingTest()
    {
        startAtBoxingForTest = false;
        SetFinishingTrayGuide(false);
        foreach (WorkshopShoeSide side in new[] { WorkshopShoeSide.Left, WorkshopShoeSide.Right })
        {
            Transform shoe = side == WorkshopShoeSide.Left ? finishingShoeLeft : finishingShoeRight;
            BindFinishingShoe(shoe);
            shoe.gameObject.SetActive(true);
            if (installedInsole != null) installedInsole.gameObject.SetActive(true);
            if (laces != null) laces.gameObject.SetActive(false);
            MakeFinishedShoeCollectable(shoe.gameObject, side);
            finishingTray.AcceptAccessory(shoe.GetComponent<WorkshopTrayAccessory>());
        }
        session.RecordEvent("FinishingInsoleAttached", "Boxing test: both shoes are pre-finished.");
        BeginBoxingFromLoadedTray();
        StartCoroutine(PositionPlayerAtFinishingForTest());
        Debug.Log($"Derby boxing test: {finishingTray.CountItems(WorkshopTrayItemStage.FinishedShoe)} finished shoes in the Pattern Tray, snapped at the Finishing Table.", this);
    }

    private IEnumerator PositionPlayerAtFinishingForTest()
    {
        yield return null;
        // LeatherRespawn.Start may clear the previous choice during scene
        // initialization. Apply the test selection once startup has finished.
        if (finishingTestLeather != null)
            LeatherMaterialSelection.Select(finishingTestLeather, finishingTestLeather.name);
        var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        if (origin == null || origin.Camera == null) yield break;
        Vector3 centre = Vector3.Lerp((leftWorkTarget.position + rightWorkTarget.position) * 0.5f,
            finishingTraySnap.position, 0.25f);
        Vector3 position = centre + Vector3.left * 0.90f;
        AlignFinishingTestCamera(origin, position);
        // OpenXR can apply its initial tracking pose after the scene starts.
        yield return new WaitForSecondsRealtime(0.4f);
        if (origin != null && origin.Camera != null &&
            Vector3.ProjectOnPlane(position - origin.Camera.transform.position, Vector3.up).sqrMagnitude > 0.25f)
            AlignFinishingTestCamera(origin, position);
    }

    private static void AlignFinishingTestCamera(Unity.XR.CoreUtils.XROrigin origin, Vector3 position)
    {
        origin.MatchOriginUpCameraForward(Vector3.up, Vector3.right);
        Transform rig = origin.Origin != null ? origin.Origin.transform : origin.transform;
        rig.position += Vector3.ProjectOnPlane(position - origin.Camera.transform.position, Vector3.up);
    }

    private static void SeedLastedShoe(Transform shoe, PatternTray tray, string shoeId, WorkshopShoeSide side, Material testLeather)
    {
        shoe.gameObject.SetActive(true);
        if (testLeather != null)
            foreach (Renderer renderer in shoe.GetComponentsInChildren<Renderer>(true))
                if (renderer.name == "Plane.009" || renderer.name.IndexOf("Upper", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Material[] materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        if (materials[i] != null && materials[i].name.IndexOf("Leather", StringComparison.OrdinalIgnoreCase) >= 0)
                            materials[i] = testLeather;
                    renderer.sharedMaterials = materials;
                }
        XRGrabInteractable grab = ConfigureGrab(shoe.gameObject, false);
        if (!shoe.TryGetComponent(out WorkshopTrayItemIdentity identity))
            identity = shoe.gameObject.AddComponent<WorkshopTrayItemIdentity>();
        identity.Configure(shoeId, side, WorkshopTrayItemStage.LastedShoe);
        if (!shoe.TryGetComponent(out WorkshopTrayAccessory accessory))
            accessory = shoe.gameObject.AddComponent<WorkshopTrayAccessory>();
        accessory.Configure(grab);
        tray.AcceptAccessory(accessory);
    }
#endif

    private const string LeftIndexCreamAnchorName = "hands:b_l_index_ignore";
    private const string RightIndexCreamAnchorName = "hands:b_r_index_ignore";

    private enum Stage
    {
        Dormant,
        ReceiveTray,
        AwaitStart,
        StagePair,
        ReceiveShoe,
        Cleaning,
        RemovePolishLid,
        ApplyCream,
        BuffPolish,
        DispenseInsole,
        AttachInsole,
        Lacing,
        ReturnFinishedShoe,
        InsoleComplete
    }

    private sealed class SurfaceSection
    {
        public string Name;
        public Transform Root;
        public Renderer[] Renderers;
        public float CleanProgress;
        public float PolishProgress;
        public GameObject CreamPatch;
    }

    private sealed class FinishingLeatherSlot
    {
        public Material BaseMaterial;
        public Material Appearance;
        public Color CleanColor;
        public float CleanSmoothness;
    }

    private const float UnbrushedBrightness = 0.62f;
    private readonly Dictionary<Renderer, FinishingLeatherSlot[]> finishingLeather = new();

    [Header("Interaction tuning")]
    [SerializeField] private float cleaningDistanceRequired = 0.28f;
    [SerializeField] private float polishingDistanceRequired = 0.24f;
    [SerializeField] private float minimumRubMovement = 0.0015f;
    [SerializeField] private float maximumRubMovement = 0.045f;
    [SerializeField] private float shoePlacementTolerance = 0.30f;
    [SerializeField] private float insolePlacementTolerance = 0.16f;

    [Header("Shoe Brush Sound")]
    [Tooltip("Dry bristles brushing leather. Defaults to Resources/Audio/ShoeBrushBristles.")]
    [SerializeField] private AudioClip shoeBrushSound;
    [SerializeField, Range(0f, 1f)] private float shoeBrushSoundVolume = 0.6f;

    private AudioSource shoeBrushAudio;
    private bool brushSoundRequested;

    private WorkshopSessionManager session;
    private CuttingAssessmentPanel panel;

    private Transform finishingShoeLeft;
    private Transform finishingShoeRight;
    private Transform shoePlacementTarget;
    private Collider shoePlacementCollider;
    private Transform finishingTable;
    private GameObject shoePlacementGuide;
    private PatternTray finishingTray;
    private Transform finishingTrayZone;
    private Transform finishingTraySnap;
    private Renderer[] trayGuideRenderers = Array.Empty<Renderer>();
    private Transform rightWorkTarget;
    private Transform leftWorkTarget;
    private GameObject leftWorkGuide;
    private GameObject rightWorkGuide;
    private bool[] stagedPair = new bool[2];
    private bool finishingPair;
    private float nextHandoffCheck;

    private Transform shoeBrush;
    private XRGrabInteractable shoeBrushGrab;
    private Transform wipingCloth;
    private Transform wipingArrow;
    private XRGrabInteractable wipingClothGrab;
    private Transform polishRoot;
    private Transform polishSurface;
    private Transform polishLid;
    private XRGrabInteractable polishLidGrab;
    private Vector3 lidClosedPosition;
    private Transform insoleContainer;
    private XRSimpleInteractable insoleDispenser;

    private readonly List<Transform> pokePoints = new();
    private readonly Dictionary<Transform, GameObject> fingerCreamIndicators = new();
    private readonly HashSet<Transform> loadedFingers = new();
    private bool initialized;
    private bool handoffInProgress;
    [Header("Unguided Timing (Testing)")]
    [SerializeField] private bool showUnguidedFinishingTestTimer = true;
    [SerializeField] private Transform unguidedFinishingTimerAnchor;
    private TextMeshPro finishingTimerLabel;
    private double finishingStartedAt;
    private bool finishingClockRunning;
    private int lastFinishingClockSecond = -1;

    public void Configure(WorkshopSessionManager owner)
    {
        session = owner;
        if (!isActiveAndEnabled)
            return;

        session.ProcessChanged -= OnProcessChanged;
        session.ProcessChanged += OnProcessChanged;
        InitializeSceneReferences();

#if UNITY_EDITOR
        Transform testMarker = FindTransform("FinishingStartForTesting");
        if (testMarker != null && testMarker.gameObject.activeInHierarchy &&
            !WorkshopGuidanceMode.IsUnguidedEditorTest &&
            !UseDerbyFinishingForRegularPlay &&
            !UseDerbyBoxingForRegularPlay &&
            !UseOxfordFinishingForRegularPlay &&
            !UseShoeSelectionForRegularPlay &&
            !UnityEditor.SessionState.GetBool(DerbyBoxingTestKey, false) &&
            !UnityEditor.SessionState.GetBool(DerbyFinishingTestKey, false) &&
            !UnityEditor.SessionState.GetBool(OxfordFinishingTestKey, false) &&
            !UnityEditor.SessionState.GetBool(OxfordLeftLaceTestKey, false))
            StartCoroutine(AutoStartAtLastingCompleteForTesting());
#endif

        if (session.CurrentProcess == WorkshopProcess.FinishingAndBoxing)
            BeginFinishing();
    }

    private void OnEnable()
    {
        if (session == null)
            session = WorkshopSessionManager.Instance;
        if (session != null)
        {
            session.ProcessChanged -= OnProcessChanged;
            session.ProcessChanged += OnProcessChanged;
        }
    }

    private void OnDisable()
    {
        CleanUpParallelFinishing();
        StopShoeLacing();
        StopUnguidedFinishingTiming(record: false);
        StopShoeBrushSound();
        if (session != null)
            session.ProcessChanged -= OnProcessChanged;
        if (insoleDispenser != null)
            insoleDispenser.selectEntered.RemoveListener(OnInsoleContainerSelected);
        if (wipingClothGrab != null)
            wipingClothGrab.selectEntered.RemoveListener(OnWipingClothGrabbed);
        if (shoeBrushGrab != null)
            shoeBrushGrab.selectEntered.RemoveListener(OnShoeBrushGrabbed);
        if (finishingTray != null)
        {
            finishingTray.Released -= OnFinishingTrayReleased;
            finishingTray.ProductionItemAccepted -= OnFinishedShoeReturned;
        }
    }

    private void OnDestroy()
    {
        DisposeFinishingRetryPreview();
        foreach (FinishingLeatherSlot[] slots in finishingLeather.Values)
            foreach (FinishingLeatherSlot slot in slots)
                if (slot?.Appearance != null) Destroy(slot.Appearance);
        finishingLeather.Clear();
    }

    private void Update()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
        if (CheckFinishingTimeLimit())
        {
            UpdateUnguidedFinishingTimer();
            StopShoeBrushSound();
            return;
        }
        UpdateUnguidedFinishingTimer();
        brushSoundRequested = false;
        if (HasParallelFinishing) TickParallelFinishing();
        else TickActiveFinishingStage();

        if (!brushSoundRequested || (!HasParallelFinishing && stage != Stage.Cleaning))
            StopShoeBrushSound();
    }

    private void TickActiveFinishingStage()
    {
        switch (stage)
        {
            case Stage.ReceiveShoe:
                UpdateShoeHandoff();
                break;
            case Stage.Cleaning:
                UpdateCleaning();
                break;
            case Stage.RemovePolishLid:
                UpdatePolishLid();
                break;
            case Stage.ApplyCream:
                UpdateFingerCream();
                break;
            case Stage.BuffPolish:
                UpdatePolishing();
                break;
            case Stage.AttachInsole:
                UpdateInsoleAttachment();
                break;
            case Stage.Lacing:
                UpdateShoeLacing();
                break;
            case Stage.StagePair:
                UpdatePairPlacement();
                break;
        }

    }

    [ContextMenu("Start Finishing From Cleaning (Testing)")]
    public void StartFinishingForTesting()
    {
        BeginFinishing(true);
    }

#if UNITY_EDITOR
    private IEnumerator AutoStartAtLastingCompleteForTesting()
    {
        yield return null;

        session?.ForceFinishingProcessForTesting();
        if (stage == Stage.Dormant)
            BeginFinishing();

        Transform testShoe = FindTransform("OxfordFinalLeft") ?? FindTransform("OxfordFinalELeft") ?? FindTransform("OxfordFinal");
        if (testShoe == null)
        {
            Debug.LogError("FINISHING TEST: No OxfordFinal shoe was found in the scene.", this);
            yield break;
        }

        testShoe.gameObject.SetActive(true);
        Transform testSpawn = FindTransform("FinishingTestShoeSpawn");
        if (testSpawn != null)
        {
            testShoe.position = testSpawn.position;
            testShoe.rotation = testSpawn.rotation;
        }
        ConfigureGrab(testShoe.gameObject, false);

        Transform player = FindTransform("VR PLAYER");
        if (player != null)
        {
            Vector3 playerPosition = testShoe.position + new Vector3(0f, -0.87f, 1.20f);
            player.position = playerPosition;
            Vector3 lookDirection = testShoe.position - player.position;
            lookDirection.y = 0f;
            if (lookDirection.sqrMagnitude > 0.001f)
                player.rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
        }

        Show(
            "FINISHING TEST START",
            "OxfordFinal is ready at the end of the lasting station.",
            "Grab it, bring it to OxfordFinishingShoeLeft Placement, and release Grip to begin cleaning.");
    }
#endif

    private void OnProcessChanged(WorkshopProcess process)
    {
        if (process == WorkshopProcess.FinishingAndBoxing)
            BeginFinishing();
        else
        {
            CleanUpParallelFinishing();
            StopShoeLacing();
            StopUnguidedFinishingTiming(record: false);
        }
    }

    private void InitializeSceneReferences()
    {
        if (initialized)
            return;

        finishingShoeLeft = FindTransform("OxfordFinishingShoeLeft");
        finishingShoeRight = FindTransform("OxfordFinishingShoeRight");
        finishingShoe = finishingShoeLeft ?? finishingShoeRight;
        finishingTray = FindFirstObjectByType<PatternTray>(FindObjectsInactive.Include);
        finishingTrayZone = FindTransform("FinishingTableTrayZone");
        if (finishingTrayZone != null)
        {
            finishingTraySnap = FindDirectOrNested(finishingTrayZone, "Finishing Tray Snap Pose") ??
                               FindDirectOrNested(finishingTrayZone, "Lasting Tray Snap Point") ?? finishingTrayZone;
            trayGuideRenderers = finishingTrayZone.GetComponentsInChildren<Renderer>(true);
            SetFinishingTrayGuide(false);
        }
        // The authored visible shoe brush model was originally named
        // BISECTEDBRUSH; the old ShoeBrush object is only an empty placeholder.
        shoeBrush = FindTransform("BISECTEDBRUSH") ?? FindTransform("ShoeBrush");
        wipingCloth = FindTransform("WipingCloth");
        wipingArrow = FindTransform("wiping arrow");
        if (wipingArrow != null)
        {
            WorkshopArrowUtility.Configure(wipingArrow.gameObject);
            WorkshopArrowUtility.SetVisible(wipingArrow.gameObject, false);
        }
        polishRoot = FindTransform("ShoePolish");
        insoleContainer = FindTransform("InsoleContainer");
        finishingTable = FindTransform("FinishingTable");
        panel = FindFirstObjectByType<CuttingAssessmentPanel>(FindObjectsInactive.Include)
            ?? CuttingAssessmentPanel.Create();

        if (finishingShoe == null)
        {
            Debug.LogError("Finishing workflow: OxfordFinishingShoeLeft was not found.", this);
            return;
        }

        SetupShoePlacementTarget();
        leftWorkTarget = CreateWorkTarget(finishingShoeLeft, "Left Finishing Work Pose");
        rightWorkTarget = CreateWorkTarget(finishingShoeRight, "Right Finishing Work Pose");
        finishingPosition = shoePlacementTarget != null ? shoePlacementTarget.position : finishingShoe.position;
        finishingRotation = shoePlacementTarget != null ? shoePlacementTarget.rotation : finishingShoe.rotation;
        BindFinishingShoe(finishingShoe);

        if (shoeBrush != null)
        {
            shoeBrushGrab = ConfigureGrab(shoeBrush.gameObject, false);
            shoeBrushGrab.selectEntered.RemoveListener(OnShoeBrushGrabbed);
            shoeBrushGrab.selectEntered.AddListener(OnShoeBrushGrabbed);
        }
        if (wipingCloth != null)
        {
            MakeRenderersDoubleSided(wipingCloth);
            wipingClothGrab = ConfigureGrab(wipingCloth.gameObject, false);
            wipingClothGrab.selectEntered.RemoveListener(OnWipingClothGrabbed);
            wipingClothGrab.selectEntered.AddListener(OnWipingClothGrabbed);
        }

        if (polishRoot != null)
        {
            polishSurface = FindDirectOrNested(polishRoot, "Polish");
            polishLid = FindDirectOrNested(polishRoot, "Lid");
            if (polishLid != null)
            {
                lidClosedPosition = polishLid.position;
                polishLidGrab = ConfigureGrab(polishLid.gameObject, true);
                polishLidGrab.enabled = false;
            }
        }

        foreach (XRPokeInteractor poke in FindObjectsByType<XRPokeInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            string indexAnchorName = poke.handedness == InteractorHandedness.Left
                ? LeftIndexCreamAnchorName
                : RightIndexCreamAnchorName;
            Transform point = FindDirectOrNested(poke.transform.root, indexAnchorName) ??
                              FindTransform(indexAnchorName) ??
                              poke.attachTransform ??
                              poke.transform;
            if (!pokePoints.Contains(point))
                pokePoints.Add(point);
        }

        SetupInsoleDispenser();
        ResetVisualState();
        initialized = true;
    }

    private void BindFinishingShoe(Transform shoe)
    {
        foreach (SurfaceSection section in sections)
            if (section.CreamPatch != null) Destroy(section.CreamPatch);
        sections.Clear();
        if (insolePlacementHighlight != null)
        {
            insolePlacementHighlight.SetActive(false);
            Destroy(insolePlacementHighlight);
            insolePlacementHighlight = null;
        }
        finishingShoe = shoe;
        finishingScale = shoe.localScale;
        installedInsole = FindDirectOrNested(shoe, "Insole");
        laces = FindDirectOrNested(shoe, "Laces");
        CreateInsolePlacementHighlight();
        ApplySelectedLeatherToFinishingSections();

        foreach (string name in new[] { "Top", "Highmid", "LowMid", "Heel" })
        {
            Transform root = FindDirectOrNested(shoe, name);
            if (root == null)
            {
                Debug.LogWarning($"Finishing workflow: section '{name}' was not found.", shoe);
                continue;
            }
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) continue;
            sections.Add(new SurfaceSection { Name = name, Root = root, Renderers = renderers });
        }
    }

    private Material handedOffLeather;

    private Material ResolveFinishingLeather()
    {
        return LeatherMaterialSelection.CurrentMaterial ?? handedOffLeather ?? session?.SelectedShoe?.LeatherMaterial;
    }

    private void CaptureHandoffLeather(Transform source)
    {
        if (source == null || LeatherMaterialSelection.CurrentMaterial != null) return;
        foreach (Renderer renderer in source.GetComponentsInChildren<Renderer>(false))
            foreach (Material material in renderer.sharedMaterials)
                if (material != null && material.name.IndexOf("leather", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    handedOffLeather = material;
                    return;
                }
    }

    private void ApplySelectedLeatherToFinishingSections(Transform targetShoe = null)
    {
        targetShoe ??= finishingShoe;
        Material leather = ResolveFinishingLeather();
        if (targetShoe == null)
            return;

        string[] sectionNames = { "Top", "Highmid", "LowMid", "Heel" };
        foreach (string sectionName in sectionNames)
        {
            Transform section = FindDirectOrNested(targetShoe, sectionName);
            if (section == null)
                continue;
            foreach (Renderer renderer in section.GetComponentsInChildren<Renderer>(true))
            {
                if (IsProtectedFinishingSurface(renderer.transform, targetShoe))
                    continue;
                Material[] materials = renderer.sharedMaterials;
                if (!finishingLeather.TryGetValue(renderer, out FinishingLeatherSlot[] slots))
                    finishingLeather[renderer] = slots = new FinishingLeatherSlot[materials.Length];
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    FinishingLeatherSlot slot = slots[i];
                    Material original = slot != null ? slot.BaseMaterial : materials[i];
                    string materialName = original != null
                        ? original.name.ToLowerInvariant()
                        : string.Empty;
                    if (materialName.Contains("outsole") || materialName.Contains("sole") ||
                        materialName.Contains("insole") || materialName.Contains("rubber") ||
                        materialName.Contains("lace") || materialName.Contains("metal"))
                        continue;
                    Material source = leather != null ? leather : original;
                    if (source == null) continue;
                    if (slot != null && slot.BaseMaterial == source && materials[i] == slot.Appearance) continue;
                    if (slot?.Appearance != null) Destroy(slot.Appearance);
                    slot = new FinishingLeatherSlot
                    {
                        BaseMaterial = source,
                        Appearance = new Material(source) { name = source.name + " (Finishing Section)" },
                        CleanColor = GetMaterialColor(source),
                        CleanSmoothness = source.HasProperty("_Smoothness") ? source.GetFloat("_Smoothness") :
                            source.HasProperty("_Glossiness") ? source.GetFloat("_Glossiness") : 0.35f
                    };
                    slots[i] = slot;
                    SetLeatherAppearance(slot, 0f, false);
                    materials[i] = slot.Appearance;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }
    }

    private static bool IsProtectedFinishingSurface(Transform target, Transform shoe)
    {
        for (Transform current = target;
             current != null && current != shoe;
             current = current.parent)
        {
            string objectName = current.name.ToLowerInvariant();
            if (objectName.Contains("outsole") || objectName.Contains("midsole") ||
                objectName.Contains("insole") || objectName.Contains("sole target") ||
                objectName.Contains("lace") || objectName.Contains("eyelet") ||
                objectName.Contains("metal"))
                return true;
        }
        return false;
    }

    private void ResetVisualState()
    {
        if (installedInsole != null)
            installedInsole.gameObject.SetActive(false);
        if (laces != null)
            laces.gameObject.SetActive(false);
        if (finishingShoeLeft != null)
            finishingShoeLeft.gameObject.SetActive(false);
        if (finishingShoeRight != null)
            finishingShoeRight.gameObject.SetActive(false);
        ClearFingerCream();
    }

    private void BeginFinishing(bool directTest = false)
    {
        InitializeSceneReferences();
        if (!initialized || sections.Count == 0)
            return;

        finishingPair = !directTest && session?.UsesPairedShoeHandoff == true;
        activeFinishingSide = WorkshopShoeSide.Left;
        if (finishingPair && (finishingShoeLeft == null || finishingShoeRight == null))
        {
            Show("FINISHING SETUP INCOMPLETE", "This pair needs both shared finishing models.",
                "Check OxfordFinishingShoeLeft and OxfordFinishingShoeRight in the Workshop Module.");
            return;
        }
        ResetFinishingShoeProgress();

#if UNITY_EDITOR
        if (finishingPair && startAtLeftLaceForTest)
        {
            BeginLeftLaceTest();
            return;
        }
        if (finishingPair && startAtBoxingForTest)
        {
            BeginBoxingTest();
            return;
        }
#endif
        if (directTest)
        {
            ActivateFinishingShoe();
            BeginCleaning();
            return;
        }
        if (finishingPair) BeginFinishingTrayHandoff();
        else WaitForLastedShoe();
    }

    private static Transform CreateWorkTarget(Transform shoe, string name)
    {
        if (shoe == null) return null;
        Transform marker = new GameObject(name).transform;
        marker.SetParent(shoe.parent, false);
        marker.SetPositionAndRotation(shoe.position, shoe.rotation);
        return marker;
    }

    private void BeginFinishingTrayHandoff()
    {
        if (finishingTray == null || finishingTrayZone == null || finishingTraySnap == null)
        {
            Show("FINISHING TRAY SETUP INCOMPLETE", "The FinishingTableTrayZone or Pattern Tray is missing.",
                "Check the Workshop Module hierarchy.");
            return;
        }
#if UNITY_EDITOR
        if (startWithTrayDelivered)
        {
            startWithTrayDelivered = false;
            AcceptFinishingTray(finishingTray);
            StartCoroutine(PositionPlayerAtFinishingForTest());
            Debug.Log($"{session.SelectedShoe.DisplayName} finishing test: {finishingTray.CountItems(WorkshopTrayItemStage.LastedShoe)} lasted shoes in the Pattern Tray, snapped at the Finishing Table.", this);
            return;
        }
#endif
        stage = Stage.ReceiveTray;
        finishingTray.HoldLastedShoesForDelivery(true);
        finishingTray.PrepareForNextDelivery();
        finishingTray.Released -= OnFinishingTrayReleased;
        finishingTray.Released += OnFinishingTrayReleased;
        SetFinishingTrayGuide(true);
        Show("BRING THE TRAY TO FINISHING", "Both lasted shoes travel together.",
            "Carry the loaded Pattern Tray to the highlighted Finishing Table zone and release Grip.");
    }

    private void OnFinishingTrayReleased(PatternTray tray)
    {
        if (stage == Stage.ReceiveTray && tray == finishingTray) StartCoroutine(CheckFinishingTrayRelease(tray));
    }

    private IEnumerator CheckFinishingTrayRelease(PatternTray tray)
    {
        yield return null;
        if (stage != Stage.ReceiveTray || tray.IsHeld || !tray.HasBeenPickedUpForDelivery) yield break;
        Vector3 delta = Quaternion.Inverse(finishingTraySnap.rotation) * (tray.transform.position - finishingTraySnap.position);
        if (Mathf.Abs(delta.x) > 0.27f || Mathf.Abs(delta.y) > 0.28f || Mathf.Abs(delta.z) > 0.34f) yield break;
        string shoeId = session.SelectedShoe.ShoeId;
        if (!tray.ContainsItem(WorkshopTrayItemStage.LastedShoe, WorkshopShoeSide.Left, shoeId) ||
            !tray.ContainsItem(WorkshopTrayItemStage.LastedShoe, WorkshopShoeSide.Right, shoeId))
        {
            WorkshopUnguidedAssist.RejectedRelease(tray.transform, finishingTraySnap.position);
            Show("LOAD BOTH SHOES", "The tray needs both the left and right lasted shoes.", "Load the missing shoe and deliver the tray again.");
            yield break;
        }
        AcceptFinishingTray(tray);
    }

    private void AcceptFinishingTray(PatternTray tray)
    {
        tray.Released -= OnFinishingTrayReleased;
        tray.SnapTo(finishingTraySnap, finishingTraySnap.position, keepExactPose: true);
        bool waitForStart = !WorkshopGuidanceMode.IsGuided;
        tray.HoldLastedShoesForDelivery(waitForStart);
        tray.ProductionItemAccepted -= OnFinishedShoeReturned;
        tray.ProductionItemAccepted += OnFinishedShoeReturned;
        SetFinishingTrayGuide(false);
        session?.RecordEvent("FinishingTrayDelivered", "Both lasted shoes delivered to the Finishing Table.");
        if (waitForStart)
        {
            stage = Stage.AwaitStart;
            GuidedToolCue.Hide();
            CuttingAssessmentPanel.ShowStageAction(
                "READY FOR FINISHING", "Both shoes are on the docked Pattern Tray.",
                "The timer starts when you choose Start Finishing.", "Start Finishing", StartUnguidedFinishing);
            return;
        }
        OpenFinishingPairPlacement();
    }

    private void StartUnguidedFinishing()
    {
        if (stage != Stage.AwaitStart || finishingTray == null ||
            session?.CurrentProcess != WorkshopProcess.FinishingAndBoxing)
            return;
        CaptureFinishingRetryPoses();
        ResetFinishingAssessment();
        finishingStartedAt = WorkshopSettingsMenu.ActiveClock;
        finishingClockRunning = true;
        finishingTray.HoldLastedShoesForDelivery(false);
        UpdateUnguidedFinishingTimer();
        session.RecordEvent("FinishingTimerStarted", "User chose Start Finishing after delivering the tray.");
        OpenFinishingPairPlacement();
    }

    private void OpenFinishingPairPlacement()
    {
        stage = Stage.StagePair;
        nextHandoffCheck = 0f;
        stagedPair[0] = stagedPair[1] = false;
        leftWorkGuide = CreatePairPlacementGuide(finishingShoeLeft, leftWorkTarget, "Left Finishing Placement Guide");
        rightWorkGuide = CreatePairPlacementGuide(finishingShoeRight, rightWorkTarget, "Right Finishing Placement Guide");
        Show("PLACE BOTH SHOES", "The tray is snapped. Set out both shoes before finishing.",
            "Release each shoe over its green guide. Cleaning starts with the left shoe once both are placed.");
    }

    private void UpdateUnguidedFinishingTimer()
    {
        if (!finishingClockRunning) return;
        if (!showUnguidedFinishingTestTimer)
        {
            if (finishingTimerLabel != null)
                finishingTimerLabel.gameObject.SetActive(false);
            return;
        }
        if (finishingTimerLabel == null)
        {
            var label = new GameObject("Finishing Test Timer");
            // Keep a consistent world size even when the authored tray parent is scaled.
            label.transform.position = unguidedFinishingTimerAnchor != null
                ? unguidedFinishingTimerAnchor.position : finishingTraySnap.position + Vector3.up * 0.42f;
            label.transform.localScale = Vector3.one * 0.095f;
            finishingTimerLabel = label.AddComponent<TextMeshPro>();
            finishingTimerLabel.fontSize = 4.6f;
            finishingTimerLabel.alignment = TextAlignmentOptions.Center;
            finishingTimerLabel.rectTransform.sizeDelta = new Vector2(3.8f, 0.55f);
            finishingTimerLabel.color = new Color(1f, 0.9f, 0.7f, 1f);
            foreach (TMP_Text existing in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (existing != finishingTimerLabel && existing.font != null &&
                    existing.font.name.IndexOf("Fredoka", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    finishingTimerLabel.font = existing.font;
                    break;
                }
            finishingTimerLabel.outlineColor = new Color32(30, 18, 8, 255);
            finishingTimerLabel.outlineWidth = 0.18f;
            lastFinishingClockSecond = -1;
        }
        if (!finishingTimerLabel.gameObject.activeSelf)
            finishingTimerLabel.gameObject.SetActive(true);
        double timerTime = finishingCheckpointOpen ? finishingCheckpointOpenedAt : WorkshopSettingsMenu.ActiveClock;
        int elapsed = (int)(timerTime - finishingStartedAt);
        if (elapsed != lastFinishingClockSecond)
        {
            lastFinishingClockSecond = elapsed;
            finishingTimerLabel.text = $"TIME  {elapsed / 60:00}:{elapsed % 60:00}";
        }
        Camera viewer = Camera.main;
        if (viewer == null) return;
        Vector3 face = Vector3.ProjectOnPlane(finishingTimerLabel.transform.position - viewer.transform.position, Vector3.up);
        if (face.sqrMagnitude > 0.001f)
            finishingTimerLabel.transform.rotation = Quaternion.LookRotation(face.normalized, Vector3.up);
    }

    internal void StopUnguidedFinishingTiming(bool record)
    {
        if (finishingClockRunning && record)
        {
            double elapsed = WorkshopSettingsMenu.ActiveClock - finishingStartedAt;
            session?.RecordEvent("FinishingTimerStopped", $"Manual start to lid close: {elapsed:0.0}s.");
        }
        finishingClockRunning = false;
        if (finishingTimerLabel != null)
        {
            finishingTimerLabel.gameObject.SetActive(false);
            Destroy(finishingTimerLabel.gameObject);
            finishingTimerLabel = null;
        }
    }

    private void SetFinishingTrayGuide(bool visible)
    {
        if (finishingTrayZone == null) return;
        foreach (Renderer guide in trayGuideRenderers)
            if (guide != null)
            {
                guide.enabled = visible;
                WorkshopUnguidedAssist.SetGuide(guide, visible);
            }
        WorkshopArrowUtility.SetChildrenVisible(finishingTrayZone, visible);
    }

    private static GameObject CreatePairPlacementGuide(Transform shoe, Transform pose, string label)
    {
        GameObject guide = BoxingWorkflowManager.CreateGhost(shoe.gameObject, label, pose.parent,
            child => !string.Equals(child.name, "Laces", StringComparison.OrdinalIgnoreCase) &&
                     !string.Equals(child.name, "Insole", StringComparison.OrdinalIgnoreCase));
        guide.transform.SetPositionAndRotation(pose.position, pose.rotation);
        guide.SetActive(true);
        WorkshopUnguidedAssist.SetGuide(guide, true);
        return guide;
    }

    private void UpdatePairPlacement()
    {
        if (Time.unscaledTime < nextHandoffCheck) return;
        nextHandoffCheck = Time.unscaledTime + 0.08f;
        foreach (WorkshopTrayItemIdentity item in FindObjectsByType<WorkshopTrayItemIdentity>(FindObjectsSortMode.None))
        {
            if (item.Stage != WorkshopTrayItemStage.LastedShoe || item.ShoeSide == WorkshopShoeSide.Unspecified ||
                !string.Equals(item.ShoeId, session.SelectedShoe.ShoeId, StringComparison.OrdinalIgnoreCase) ||
                item.GetComponentInParent<PatternTray>() != null || IsHeld(item.transform)) continue;
            bool right = item.ShoeSide == WorkshopShoeSide.Right;
            int index = right ? 1 : 0;
            if (stagedPair[index]) continue;
            Transform target = right ? rightWorkTarget : leftWorkTarget;
            Bounds bounds = GetRendererBounds(item.GetComponentsInChildren<Renderer>(true));
            GameObject guide = right ? rightWorkGuide : leftWorkGuide;
            GameObject otherGuide = right ? leftWorkGuide : rightWorkGuide;
            Bounds targetBounds = GetRendererBounds(guide.GetComponentsInChildren<Renderer>(true));
            Vector3 offset = Quaternion.Inverse(target.rotation) * (bounds.center - targetBounds.center);
            // Compare to the other spot as well, so a shoe left on the wrong
            // guide cannot snap to its own neighbouring guide.
            Bounds otherBounds = GetRendererBounds(otherGuide.GetComponentsInChildren<Renderer>(true));
            Vector3 horizontal = Vector3.ProjectOnPlane(bounds.center - targetBounds.center, Vector3.up);
            Vector3 wrong = Vector3.ProjectOnPlane(bounds.center - otherBounds.center, Vector3.up);
            if (horizontal.sqrMagnitude > wrong.sqrMagnitude && wrong.sqrMagnitude < 0.12f * 0.12f)
                WorkshopUnguidedAssist.RejectedRelease(item.transform, otherBounds.center, otherGuide.GetComponentInChildren<Renderer>());
            if (Mathf.Abs(offset.x) > 0.15f || Mathf.Abs(offset.y) > 0.20f || Mathf.Abs(offset.z) > 0.20f ||
                horizontal.sqrMagnitude > wrong.sqrMagnitude) continue;
            Transform work = right ? finishingShoeRight : finishingShoeLeft;
            CaptureHandoffLeather(item.transform);
            if (!WorkshopGuidanceMode.IsGuided) retryLastedInputs[index] = item.GetComponent<WorkshopTrayAccessory>();
            item.gameObject.SetActive(false);
            StageFinishingShoe(work, target);
            if (guide != null) guide.SetActive(false);
            stagedPair[index] = true;
        }
        if (!stagedPair[0] || !stagedPair[1]) return;
        if (WorkshopGuidanceMode.IsGuided) BeginStagedFinishingShoe(WorkshopShoeSide.Left);
        else BeginParallelFinishing();
    }

    private void StageFinishingShoe(Transform work, Transform target)
    {
        ApplySelectedLeatherToFinishingSections(work);
        work.SetPositionAndRotation(target.position, target.rotation);
        work.gameObject.SetActive(true);
        if (work.TryGetComponent(out XRGrabInteractable grab)) grab.enabled = false;
        Transform insole = FindDirectOrNested(work, "Insole");
        Transform shoeLaces = FindDirectOrNested(work, "Laces");
        if (insole != null) insole.gameObject.SetActive(false);
        if (shoeLaces != null) shoeLaces.gameObject.SetActive(false);
    }

    private void BeginStagedFinishingShoe(WorkshopShoeSide side)
    {
        PrepareStagedFinishingShoe(side);
        BeginCleaning();
    }

    private void PrepareStagedFinishingShoe(WorkshopShoeSide side)
    {
        ClearFingerCream();
        activeFinishingSide = side;
        bool right = side == WorkshopShoeSide.Right;
        Transform target = right ? rightWorkTarget : leftWorkTarget;
        finishingPosition = target.position;
        finishingRotation = target.rotation;
        BindFinishingShoe(right ? finishingShoeRight : finishingShoeLeft);
        ResetFinishingShoeProgress();
        ActivateFinishingShoe();
    }

    private void ResetFinishingShoeProgress()
    {
        activeSectionIndex = 0;
        hasLastToolPosition = false;
        lastShownPercent = -1;
        foreach (SurfaceSection section in sections)
        {
            section.CleanProgress = 0f;
            section.PolishProgress = 0f;
            ApplySectionAppearance(section, 0f, false);
            if (section.CreamPatch != null)
                Destroy(section.CreamPatch);
        }

        if (installedInsole != null)
            installedInsole.gameObject.SetActive(false);
        if (laces != null)
            laces.gameObject.SetActive(false);
    }

    private void WaitForLastedShoe()
    {
        stage = Stage.ReceiveShoe;
        handoffInProgress = false;
        nextHandoffCheck = 0f;
        finishingShoe.gameObject.SetActive(false);
        CreateShoePlacementGuide();
        string side = activeFinishingSide == WorkshopShoeSide.Right ? "right" : "left";
        string model = session?.SelectedShoe?.DisplayName ?? "Oxford";
        Show($"FINISHING - {side.ToUpperInvariant()} SHOE", $"Bring the finished {side} {model} from Lasting or take it out of the Pattern Tray.",
            "Release the shoe over the green finishing placement guide.");
    }

    private void UpdateShoeHandoff()
    {
        if (handoffInProgress || Time.unscaledTime < nextHandoffCheck)
            return;
        nextHandoffCheck = Time.unscaledTime + 0.08f;

        Transform source = FindFinishedLastedShoeInPlacement();
        if (source == null || IsHeld(source))
            return;

        handoffInProgress = true;
        StartCoroutine(CompleteShoeHandoff(source));
    }

    private IEnumerator CompleteShoeHandoff(Transform source)
    {
        if (source.TryGetComponent(out XRGrabInteractable sourceGrab)) sourceGrab.enabled = false;
        source.position = finishingPosition;
        source.rotation = finishingRotation;
        Rigidbody body = source.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
        }

        // Keep the snapped OxfordFinal visible briefly so the placement feels intentional.
        yield return new WaitForSeconds(0.18f);
        CaptureHandoffLeather(source);
        source.gameObject.SetActive(false);
        ActivateFinishingShoe();
        if (shoePlacementGuide != null)
            shoePlacementGuide.SetActive(false);
        BeginCleaning();
    }

    private void ActivateFinishingShoe()
    {
        finishingShoe.gameObject.SetActive(true);
        // Reapply at handoff time: initialization can occur before the player
        // has chosen Black, Brown, or Tan leather.
        ApplySelectedLeatherToFinishingSections();
        foreach (SurfaceSection section in sections)
            ApplySectionAppearance(section, section.CleanProgress, false);
        finishingShoe.position = finishingPosition;
        finishingShoe.rotation = finishingRotation;
        finishingShoe.localScale = finishingScale;
        if (installedInsole != null)
            installedInsole.gameObject.SetActive(false);
        if (laces != null)
            laces.gameObject.SetActive(false);
    }

    private void BeginCleaning()
    {
        session?.RecordEvent("FinishingShoeReceived", "The shoe is positioned at the finishing station.");
        stage = Stage.Cleaning;
        activeSectionIndex = 0;
        hasLastToolPosition = false;
        HighlightActiveSection();
        GuidedToolCue.Show(shoeBrush);
        ShowCleaningProgress();
    }

    private void UpdateCleaning()
    {
        if (!ValidActiveSection() || shoeBrush == null || shoeBrushGrab == null || !shoeBrushGrab.isSelected)
        {
            hasLastToolPosition = false;
            return;
        }

        SurfaceSection section = sections[activeSectionIndex];
        Bounds sectionBounds = GetRendererBounds(section.Renderers);
        Bounds toolBounds = GetRendererBounds(shoeBrush.GetComponentsInChildren<Renderer>(true));
        sectionBounds.Expand(0.035f);
        if (!sectionBounds.Intersects(toolBounds) || !OwnsFinishingContact(toolBounds.center, Stage.Cleaning))
        {
            hasLastToolPosition = false;
            return;
        }

        Vector3 toolPosition = toolBounds.center;
        float movement = hasLastToolPosition ? Vector3.Distance(toolPosition, lastToolPosition) : 0f;
        lastToolPosition = toolPosition;
        hasLastToolPosition = true;
        if (movement < minimumRubMovement || movement > maximumRubMovement)
            return;

        FocusFinishingLane();
        UpdateShoeBrushSound(toolPosition, movement);
        section.CleanProgress = Mathf.Clamp01(section.CleanProgress + movement / cleaningDistanceRequired);
        ApplySectionAppearance(section, section.CleanProgress, false);
        int percent = Mathf.RoundToInt(section.CleanProgress * 100f);
        if (percent / 10 != lastShownPercent / 10)
            ShowCleaningProgress();

        if (section.CleanProgress >= 1f)
            AdvanceCleaningSection();
    }

    private void UpdateShoeBrushSound(Vector3 position, float movement)
    {
        if (shoeBrushSoundVolume <= 0f)
            return;

        if (shoeBrushSound == null)
            shoeBrushSound = Resources.Load<AudioClip>("Audio/ShoeBrushBristles");
        if (shoeBrushSound == null)
            return;

        if (shoeBrushAudio == null)
        {
            GameObject emitter = new("Shoe Brush Sound");
            emitter.transform.SetParent(transform, false);
            shoeBrushAudio = emitter.AddComponent<AudioSource>();
            shoeBrushAudio.playOnAwake = false;
            shoeBrushAudio.loop = true;
            shoeBrushAudio.spatialBlend = 1f;
            shoeBrushAudio.rolloffMode = AudioRolloffMode.Logarithmic;
            shoeBrushAudio.minDistance = 0.4f;
            shoeBrushAudio.maxDistance = 8f;
            shoeBrushAudio.dopplerLevel = 0f;
        }

        brushSoundRequested = true;
        shoeBrushAudio.transform.position = position;
        shoeBrushAudio.clip = shoeBrushSound;
        float speed = movement / Mathf.Max(Time.deltaTime, 0.001f);
        float intensity = Mathf.InverseLerp(0.05f, 0.8f, speed);
        WorkshopSettingsMenu.SetLoopVolume(shoeBrushAudio, shoeBrushSoundVolume * Mathf.Lerp(0.3f, 1f, intensity));
        shoeBrushAudio.pitch = Mathf.Lerp(0.88f, 1.12f, intensity);
        if (!shoeBrushAudio.isPlaying)
            shoeBrushAudio.Play();
    }

    private void StopShoeBrushSound()
    {
        if (shoeBrushAudio != null && shoeBrushAudio.isPlaying)
            shoeBrushAudio.Stop();
    }

    private void AdvanceCleaningSection()
    {
        activeSectionIndex++;
        hasLastToolPosition = false;
        lastShownPercent = -1;
        if (activeSectionIndex < sections.Count)
        {
            HighlightActiveSection();
            ShowCleaningProgress();
            return;
        }

        MarkFinishingMilestone(FinishingMilestone.Brushing);
        session?.RecordEvent("FinishingCleaningComplete", "Every shoe section has reached its cleaning target.");
        activeSectionIndex = 0;
        if (polishLid == null || Vector3.Distance(polishLid.position, lidClosedPosition) >= 0.055f)
        {
            BeginCreamApplication();
            return;
        }
        stage = Stage.RemovePolishLid;
        if (polishLidGrab != null)
            polishLidGrab.enabled = true;
        ShowPolishCue(polishRoot, 0.16f);
        Show("CLEANING COMPLETE", "All four shoe sections are clean.", "Grip the ShoePolish lid and lift it away before taking cream.");
    }

    private void UpdatePolishLid()
    {
        if (polishLid == null)
        {
            BeginCreamApplication();
            return;
        }

        if (Vector3.Distance(polishLid.position, lidClosedPosition) < 0.055f)
            return;

        if (polishLidGrab != null)
            polishLidGrab.enabled = true;
        BeginCreamApplication();
    }

    private void BeginCreamApplication()
    {
        session?.RecordEvent("FinishingPolishOpened", "The polish container is ready for cream application.");
        stage = Stage.ApplyCream;
        activeSectionIndex = 0;
        HighlightActiveSection();
        ShowPolishCue(polishSurface, 0.10f);
        ShowCreamInstruction();
    }

    private static void ShowPolishCue(Transform target, float clearance)
    {
        if (target == null) { GuidedToolCue.Hide(); return; }
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            GuidedToolCue.ShowAt(target, target.position + Vector3.up * clearance);
            return;
        }
        Bounds bounds = GetRendererBounds(renderers);
        GuidedToolCue.ShowAt(target, new Vector3(bounds.center.x, bounds.max.y + clearance, bounds.center.z));
    }

    private void UpdateFingerCream()
    {
        if (!ValidActiveSection() || polishSurface == null)
            return;

        Bounds polishBounds = GetRendererBounds(polishSurface.GetComponentsInChildren<Renderer>(true));
        polishBounds.Expand(0.035f);
        Bounds targetBounds = GetRendererBounds(sections[activeSectionIndex].Renderers);
        targetBounds.Expand(0.025f);

        foreach (Transform point in pokePoints)
        {
            if (point == null || !point.gameObject.activeInHierarchy)
                continue;

            if (!loadedFingers.Contains(point) && polishBounds.Contains(point.position))
            {
                LoadFinger(point);
                Show("POLISH CREAM READY", $"Cream is on your finger for <b>{sections[activeSectionIndex].Name}</b>.", "Touch the highlighted shoe section with the cream-covered fingertip.");
                continue;
            }

            if (!loadedFingers.Contains(point) || !targetBounds.Contains(point.position) ||
                !OwnsFinishingContact(point.position, Stage.ApplyCream))
                continue;

            FocusFinishingLane();
            DepositCream(point, sections[activeSectionIndex]);
            stage = Stage.BuffPolish;
            if (wipingArrow != null)
                WorkshopArrowUtility.SetVisible(wipingArrow.gameObject, false);
            GuidedToolCue.Show(wipingCloth);
            hasLastToolPosition = false;
            lastShownPercent = -1;
            ShowPolishingProgress();
            break;
        }
    }

    private void UpdatePolishing()
    {
        if (!ValidActiveSection() || wipingCloth == null || wipingClothGrab == null || !wipingClothGrab.isSelected)
        {
            hasLastToolPosition = false;
            return;
        }

        SurfaceSection section = sections[activeSectionIndex];
        Bounds sectionBounds = GetRendererBounds(section.Renderers);
        Bounds clothBounds = GetRendererBounds(wipingCloth.GetComponentsInChildren<Renderer>(true));
        sectionBounds.Expand(0.035f);
        if (!sectionBounds.Intersects(clothBounds) || !OwnsFinishingContact(clothBounds.center, Stage.BuffPolish))
        {
            hasLastToolPosition = false;
            return;
        }

        Vector3 position = clothBounds.center;
        float movement = hasLastToolPosition ? Vector3.Distance(position, lastToolPosition) : 0f;
        lastToolPosition = position;
        hasLastToolPosition = true;
        if (movement < minimumRubMovement || movement > maximumRubMovement)
            return;

        FocusFinishingLane();
        section.PolishProgress = Mathf.Clamp01(section.PolishProgress + movement / polishingDistanceRequired);
        ApplySectionAppearance(section, section.PolishProgress, true);
        FadeCreamPatch(section, section.PolishProgress);
        int percent = Mathf.RoundToInt(section.PolishProgress * 100f);
        if (percent / 10 != lastShownPercent / 10)
            ShowPolishingProgress();

        if (section.PolishProgress >= 1f)
            AdvancePolishingSection();
    }

    private void AdvancePolishingSection()
    {
        if (wipingArrow != null)
            WorkshopArrowUtility.SetVisible(wipingArrow.gameObject, false);
        GuidedToolCue.Hide();
        SurfaceSection completed = sections[activeSectionIndex];
        if (completed.CreamPatch != null)
            completed.CreamPatch.SetActive(false);

        activeSectionIndex++;
        hasLastToolPosition = false;
        lastShownPercent = -1;
        if (activeSectionIndex < sections.Count)
        {
            stage = Stage.ApplyCream;
            HighlightActiveSection();
            ShowPolishCue(polishSurface, 0.10f);
            ShowCreamInstruction();
            return;
        }

        MarkFinishingMilestone(FinishingMilestone.Polishing);
        session?.RecordEvent("FinishingPolishingComplete", "Every shoe section is polished.");
        stage = Stage.DispenseInsole;
        SetInsolePlacementHighlight(true);
        GuidedToolCue.Show(insoleContainer);
        Show("POLISHING COMPLETE", "The shoe is clean and polished.", "Grip/select the InsoleContainer to receive one insole automatically.");
    }

    private void OnWipingClothGrabbed(SelectEnterEventArgs args)
    {
        if (wipingArrow != null)
            WorkshopArrowUtility.SetVisible(wipingArrow.gameObject, false);
        GuidedToolCue.Hide();
    }

    private void OnShoeBrushGrabbed(SelectEnterEventArgs args) =>
        GuidedToolCue.Hide();

    private void SetupInsoleDispenser()
    {
        if (insoleContainer == null)
            return;

        Collider collider = insoleContainer.GetComponent<Collider>();
        if (collider == null)
            collider = AddBoundsCollider(insoleContainer.gameObject);
        insoleDispenser = insoleContainer.GetComponent<XRSimpleInteractable>();
        if (insoleDispenser == null)
            insoleDispenser = insoleContainer.gameObject.AddComponent<XRSimpleInteractable>();
        insoleDispenser.colliders.Clear();
        if (collider != null)
            insoleDispenser.colliders.Add(collider);
        insoleDispenser.selectEntered.RemoveListener(OnInsoleContainerSelected);
        insoleDispenser.selectEntered.AddListener(OnInsoleContainerSelected);
    }

    private void OnInsoleContainerSelected(SelectEnterEventArgs args)
    {
        var target = FindSupplyLane(args.interactorObject, CanTakeInsole);
        if (target == null) return;
        WithFinishingLane(target, () =>
        {
            FocusFinishingLane();
            GuidedToolCue.Hide();
            lane.DispensingInsole = true;
            StartCoroutine(DispenseInsoleToHand(args.interactorObject, lane));
        });
    }

    private IEnumerator DispenseInsoleToHand(IXRSelectInteractor interactor, FinishingLane owner)
    {
        XRInteractionManager manager = insoleDispenser.interactionManager;
        if (interactor != null) manager?.SelectExit(interactor, insoleDispenser);
        yield return null;
        while (FinishingCheckpointOpen || WorkshopSettingsMenu.IsOpen) yield return null;
        owner.DispensingInsole = false;
        if (!isActiveAndEnabled || !IsCurrentFinishingLane(owner) ||
            owner.InstalledInsole == null || interactor == null ||
            (owner.Stage != Stage.DispenseInsole && owner.Stage != Stage.AttachInsole)) yield break;
        WithFinishingLane(owner, () => DispenseInsoleNow(interactor, manager));
    }

    private void DispenseInsoleNow(IXRSelectInteractor interactor, XRInteractionManager manager)
    {
        // Clone it under the same scaled shoe parent first, then detach while
        // preserving its world transform. Instantiating it directly at the
        // scene root incorrectly applies its very large authored local scale.
        GameObject clone = Instantiate(installedInsole.gameObject, installedInsole.parent);
        clone.name = "Oxford Insole (Dispensed)";
        clone.SetActive(true);
        looseInsole = clone.transform;
        looseInsole.SetParent(null, true);
        looseInsole.position = interactor.transform.position;
        looseInsole.rotation = interactor.transform.rotation;
        looseInsoleGrab = ConfigureGrab(clone, false);
        stage = Stage.AttachInsole;
        SetInsolePlacementHighlight(true);

        manager ??= FindFirstObjectByType<XRInteractionManager>();
        manager?.SelectEnter(interactor, looseInsoleGrab);
        Show("ATTACH INSOLE", "An insole has been dispensed into your hand.", "Place and release it inside the highlighted shoe opening.");
    }

    private void UpdateInsoleAttachment()
    {
        if (looseInsole == null || installedInsole == null) return;
        bool held = IsHeld(looseInsole);
        if (InParallelLane)
        {
            if (held && !lane.HintHeldInsole) FocusFinishingLane();
            lane.HintHeldInsole = held;
        }
        if (held) return;

        Bounds looseBounds = GetRendererBounds(looseInsole.GetComponentsInChildren<Renderer>(true));
        Renderer[] targetRenderers = insolePlacementHighlight != null
            ? insolePlacementHighlight.GetComponentsInChildren<Renderer>(true)
            : installedInsole.GetComponentsInChildren<Renderer>(true);
        Bounds targetBounds = GetRendererBounds(targetRenderers);
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.10f);
        if (InParallelLane && OtherFinishingLane().InstalledInsole != null)
        {
            Bounds otherBounds = GetRendererBounds(OtherFinishingLane().InstalledInsole.GetComponentsInChildren<Renderer>(true));
            if ((looseBounds.center - otherBounds.center).sqrMagnitude <
                (looseBounds.center - targetBounds.center).sqrMagnitude) return;
        }
        if (!forgivingTarget.Intersects(looseBounds) &&
            Vector3.Distance(looseBounds.center, targetBounds.center) > Mathf.Max(insolePlacementTolerance, 0.22f))
            return;

        FocusFinishingLane();
        Destroy(looseInsole.gameObject);
        looseInsole = null;
        looseInsoleGrab = null;
        installedInsole.gameObject.SetActive(true);
        SetInsolePlacementHighlight(false);
        stage = Stage.InsoleComplete;
        MarkFinishingMilestone(FinishingMilestone.Insole);
        session?.RecordEvent("FinishingInsoleAttached", "The insole snapped into its installed position.");
        if (BeginShoeLacing()) return;
        CompleteCurrentFinishingShoe();
    }

    private void CompleteCurrentFinishingShoe()
    {
        stage = Stage.InsoleComplete;
        if (InParallelLane) return; // The station unlocks Boxing only after both have finished.
        if (finishingPair)
        {
            if (activeFinishingSide == WorkshopShoeSide.Left)
                BeginStagedFinishingShoe(WorkshopShoeSide.Right);
            else
                QueuePairReturnToTray();
            return;
        }
        Show(
            "SHOE READY FOR BOXING",
            "Finishing is complete for this shoe.",
            "Move the finished shoe to the highlighted side zone. The shoebox will move to the centre after the shoe is placed there.");

        BoxingWorkflowManager boxing = GetComponent<BoxingWorkflowManager>();
        if (boxing == null)
            boxing = gameObject.AddComponent<BoxingWorkflowManager>();
        boxing.Begin(session, finishingShoe, panel);
    }

    private void QueuePairReturnToTray()
    {
        stage = Stage.ReturnFinishedShoe;
        MakeFinishedShoeCollectable(finishingShoeLeft.gameObject, WorkshopShoeSide.Left);
        MakeFinishedShoeCollectable(finishingShoeRight.gameObject, WorkshopShoeSide.Right);
        Show("RETURN BOTH SHOES TO THE TRAY", "Both shoes are cleaned, polished, and fitted with insoles.",
            "Put both finished shoes back in the Pattern Tray to clear the centre for the box.");
    }

    private void MakeFinishedShoeCollectable(GameObject shoe, WorkshopShoeSide side)
    {
        var identity = shoe.GetComponent<WorkshopTrayItemIdentity>() ?? shoe.AddComponent<WorkshopTrayItemIdentity>();
        identity.Configure(session.SelectedShoe.ShoeId, side, WorkshopTrayItemStage.FinishedShoe);
        var grab = ConfigureGrab(shoe, false);
        var accessory = shoe.GetComponent<WorkshopTrayAccessory>() ?? shoe.AddComponent<WorkshopTrayAccessory>();
        accessory.Configure(grab);
    }

    private void OnFinishedShoeReturned(WorkshopTrayItemIdentity item)
    {
        if (stage != Stage.ReturnFinishedShoe || item == null ||
            item.Stage != WorkshopTrayItemStage.FinishedShoe ||
            (item.transform != finishingShoeLeft && item.transform != finishingShoeRight)) return;

        session?.RecordEvent("FinishedShoeReturned", $"The finished {item.ShoeSide} shoe was returned to the tray.");
        string shoeId = session.SelectedShoe.ShoeId;
        if (!finishingTray.ContainsItem(WorkshopTrayItemStage.FinishedShoe, WorkshopShoeSide.Left, shoeId) ||
            !finishingTray.ContainsItem(WorkshopTrayItemStage.FinishedShoe, WorkshopShoeSide.Right, shoeId))
        {
            Show("RETURN BOTH FINISHED SHOES", "Both shoes are finished.", "Put both shoes in the Pattern Tray.");
            return;
        }

        BeginBoxingFromLoadedTray();
    }

    private void BeginBoxingFromLoadedTray()
    {
        stage = Stage.InsoleComplete;
        finishingTray.ProductionItemAccepted -= OnFinishedShoeReturned;
        var boxing = GetComponent<BoxingWorkflowManager>() ?? gameObject.AddComponent<BoxingWorkflowManager>();
        boxing.Begin(session, finishingShoeLeft, panel, finishedRightShoe: finishingShoeRight);
    }

    private void LoadFinger(Transform point)
    {
        loadedFingers.Add(point);
        if (!fingerCreamIndicators.TryGetValue(point, out GameObject indicator) || indicator == null)
        {
            indicator = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            indicator.name = "Polish Cream On " + point.name;
            Destroy(indicator.GetComponent<Collider>());
            indicator.transform.SetParent(point, false);
            indicator.transform.localPosition = Vector3.forward * 0.006f;
            SetWorldScale(indicator.transform, Vector3.one * 0.012f);
            Renderer renderer = indicator.GetComponent<Renderer>();
            renderer.material = CreateCreamMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            fingerCreamIndicators[point] = indicator;
        }
        indicator.SetActive(true);
    }

    private void DepositCream(Transform point, SurfaceSection section)
    {
        loadedFingers.Remove(point);
        if (fingerCreamIndicators.TryGetValue(point, out GameObject indicator) && indicator != null)
            indicator.SetActive(false);

        GameObject patch = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        patch.name = section.Name + " Polish Cream";
        Destroy(patch.GetComponent<Collider>());
        patch.transform.SetParent(section.Root, true);
        patch.transform.position = point.position;
        patch.transform.rotation = section.Root.rotation;
        Bounds bounds = GetRendererBounds(section.Renderers);
        Vector3 patchWorldSize = new(
            Mathf.Clamp(bounds.size.x * 0.16f, 0.014f, 0.030f),
            0.0025f,
            Mathf.Clamp(bounds.size.z * 0.22f, 0.018f, 0.040f));
        SetWorldScale(patch.transform, patchWorldSize);
        Renderer patchRenderer = patch.GetComponent<Renderer>();
        patchRenderer.material = CreateCreamMaterial();
        patchRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        patchRenderer.receiveShadows = false;
        section.CreamPatch = patch;
    }

    private void ClearFingerCream()
    {
        loadedFingers.Clear();
        foreach (GameObject indicator in fingerCreamIndicators.Values)
            if (indicator != null)
                indicator.SetActive(false);
    }

    private static Material CreateCreamMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                        Shader.Find("Unlit/Color") ??
                        Shader.Find("Universal Render Pipeline/Lit") ??
                        Shader.Find("Standard");
        Material material = new(shader);
        material.color = new Color(0.96f, 0.95f, 0.88f, 1f);
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", new Color(0.96f, 0.95f, 0.88f, 1f));
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 0.2f);
        return material;
    }

    private void CreateInsolePlacementHighlight()
    {
        if (installedInsole == null || insolePlacementHighlight != null)
            return;

        insolePlacementHighlight = Instantiate(installedInsole.gameObject, installedInsole.parent);
        insolePlacementHighlight.name = "Insole Placement Highlight";
        foreach (Collider collider in insolePlacementHighlight.GetComponentsInChildren<Collider>(true))
            Destroy(collider);
        foreach (Rigidbody body in insolePlacementHighlight.GetComponentsInChildren<Rigidbody>(true))
            Destroy(body);
        foreach (XRGrabInteractable grab in insolePlacementHighlight.GetComponentsInChildren<XRGrabInteractable>(true))
            Destroy(grab);

        Material highlightMaterial = CreateHighlightMaterial();
        foreach (Renderer renderer in insolePlacementHighlight.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            if (materials == null || materials.Length == 0)
                renderer.sharedMaterial = highlightMaterial;
            else
            {
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = highlightMaterial;
                renderer.sharedMaterials = materials;
            }
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        insolePlacementHighlight.SetActive(false);
    }

    private static Material CreateHighlightMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                        Shader.Find("Unlit/Color") ??
                        Shader.Find("Standard");
        Material material = new(shader);
        Color color = new(0.10f, 1f, 0.32f, 0.42f);
        material.color = color;
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;
        return material;
    }

    private static void MakeRenderersDoubleSided(Transform root)
    {
        if (root == null)
            return;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.materials;
            foreach (Material material in materials)
            {
                if (material == null)
                    continue;
                if (material.HasProperty("_Cull"))
                    material.SetFloat("_Cull", 0f);
                if (material.HasProperty("_CullMode"))
                    material.SetFloat("_CullMode", 0f);
                if (material.HasProperty("_RenderFace"))
                    material.SetFloat("_RenderFace", 0f);
                material.doubleSidedGI = true;
            }
        }
    }

    private void SetInsolePlacementHighlight(bool visible)
    {
        if (insolePlacementHighlight != null)
        {
            insolePlacementHighlight.SetActive(visible);
            WorkshopUnguidedAssist.SetGuide(insolePlacementHighlight, visible);
        }
    }

    private static void SetWorldScale(Transform target, Vector3 desiredWorldScale)
    {
        if (target.parent == null)
        {
            target.localScale = desiredWorldScale;
            return;
        }

        Vector3 parentScale = target.parent.lossyScale;
        target.localScale = new Vector3(
            desiredWorldScale.x / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
            desiredWorldScale.y / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
            desiredWorldScale.z / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));
    }

    private static void FadeCreamPatch(SurfaceSection section, float progress)
    {
        if (section.CreamPatch == null)
            return;
        section.CreamPatch.transform.localScale = Vector3.Lerp(section.CreamPatch.transform.localScale, Vector3.zero, progress * 0.12f);
    }

    private void ApplySectionAppearance(SurfaceSection section, float progress, bool polished)
    {
        foreach (Renderer renderer in section.Renderers)
        {
            if (renderer == null || !finishingLeather.TryGetValue(renderer, out FinishingLeatherSlot[] slots)) continue;
            foreach (FinishingLeatherSlot slot in slots)
                if (slot != null) SetLeatherAppearance(slot, progress, polished);
        }
    }

    private static void SetLeatherAppearance(FinishingLeatherSlot slot, float progress, bool polished)
    {
        float amount = Mathf.Clamp01(progress);
        float brightness = polished ? 1f : Mathf.Lerp(UnbrushedBrightness, 1f, amount);
        Color clean = slot.CleanColor;
        Color tint = new(clean.r * brightness, clean.g * brightness, clean.b * brightness, clean.a);
        Material surface = slot.Appearance;
        if (surface.HasProperty("_BaseColor")) surface.SetColor("_BaseColor", tint);
        if (surface.HasProperty("_Color")) surface.SetColor("_Color", tint);
        float smoothness = polished
            ? Mathf.Lerp(slot.CleanSmoothness, Mathf.Max(slot.CleanSmoothness, 0.82f), amount)
            : Mathf.Lerp(slot.CleanSmoothness * 0.45f, slot.CleanSmoothness, amount);
        if (surface.HasProperty("_Smoothness")) surface.SetFloat("_Smoothness", smoothness);
        if (surface.HasProperty("_Glossiness")) surface.SetFloat("_Glossiness", smoothness);
    }

    private void HighlightActiveSection()
    {
        // Existing materials are preserved; a temporary emissive guide would be shader-dependent.
        // The assistant panel names the exact active authored section instead.
    }

    private void ShowCleaningProgress()
    {
        if (!ValidActiveSection())
            return;
        SurfaceSection section = sections[activeSectionIndex];
        int percent = Mathf.RoundToInt(section.CleanProgress * 100f);
        lastShownPercent = percent;
        Show("CLEANING: " + section.Name.ToUpperInvariant(), $"Section {activeSectionIndex + 1}/{sections.Count} | <b>{percent}%</b>", "Hold the ShoeBrush and buff this section. Progress only increases while the brush is moving on the surface.");
    }

    private void ShowCreamInstruction()
    {
        SurfaceSection section = sections[activeSectionIndex];
        Show("APPLY POLISH: " + section.Name.ToUpperInvariant(), $"Section {activeSectionIndex + 1}/{sections.Count}", "Touch the open polish with an XR index fingertip, then touch this shoe section.");
    }

    private void ShowPolishingProgress()
    {
        SurfaceSection section = sections[activeSectionIndex];
        int percent = Mathf.RoundToInt(section.PolishProgress * 100f);
        lastShownPercent = percent;
        Show("BUFF POLISH: " + section.Name.ToUpperInvariant(), $"Section {activeSectionIndex + 1}/{sections.Count} | <b>{percent}%</b>", "Hold the WipingCloth and rub over the cream until the section becomes polished.");
    }

    private void Show(string title, string status, string instruction)
    {
        if (InParallelLane && lane != parallelFocus) return;
        panel ??= FindFirstObjectByType<CuttingAssessmentPanel>(FindObjectsInactive.Include)
            ?? CuttingAssessmentPanel.Create();
        panel?.ShowHandoff(title, status, instruction);
    }

    private bool ValidActiveSection() => activeSectionIndex >= 0 && activeSectionIndex < sections.Count;

    private void CreateShoePlacementGuide()
    {
        if (shoePlacementGuide == null)
        {
            shoePlacementGuide = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shoePlacementGuide.name = "Finishing Shoe Placement Guide";
            Destroy(shoePlacementGuide.GetComponent<Collider>());
            Renderer renderer = shoePlacementGuide.GetComponent<Renderer>();
            Material material = new(
                Shader.Find("Universal Render Pipeline/Unlit") ??
                Shader.Find("Universal Render Pipeline/Lit") ??
                Shader.Find("Standard"));
            material.color = new Color(0.08f, 1f, 0.35f, 0.35f);
            renderer.material = material;
        }
        shoePlacementGuide.transform.SetParent(shoePlacementTarget, false);
        shoePlacementGuide.transform.localPosition = Vector3.zero;
        shoePlacementGuide.transform.localRotation = Quaternion.identity;
        Bounds bounds = GetRendererBounds(finishingShoe.GetComponentsInChildren<Renderer>(true));
        shoePlacementGuide.transform.localScale = new Vector3(
            Mathf.Max(0.12f, bounds.size.x * 1.08f),
            0.008f,
            Mathf.Max(0.24f, bounds.size.z * 1.08f));
        shoePlacementGuide.SetActive(true);
        WorkshopUnguidedAssist.SetGuide(shoePlacementGuide, true);
    }

    private void SetupShoePlacementTarget()
    {
        shoePlacementTarget = FindTransform("OxfordFinishingShoeLeft Placement");
        if (shoePlacementTarget == null)
        {
            GameObject target = new("OxfordFinishingShoeLeft Placement");
            Transform finishingRoot = FindTransform("Finishing");
            if (finishingRoot != null)
                target.transform.SetParent(finishingRoot, true);
            target.transform.position = finishingShoe.position;
            target.transform.rotation = finishingShoe.rotation;
            shoePlacementTarget = target.transform;
        }

        shoePlacementCollider = shoePlacementTarget.GetComponent<Collider>();
        if (shoePlacementCollider == null)
        {
            BoxCollider box = shoePlacementTarget.gameObject.AddComponent<BoxCollider>();
            Bounds shoeBounds = GetRendererBounds(finishingShoe.GetComponentsInChildren<Renderer>(true));
            box.center = shoePlacementTarget.InverseTransformPoint(shoeBounds.center);
            Vector3 scale = shoePlacementTarget.lossyScale;
            box.size = new Vector3(
                Mathf.Max(0.18f, shoeBounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)) * 1.25f),
                Mathf.Max(0.12f, shoeBounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)) * 1.60f),
                Mathf.Max(0.30f, shoeBounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)) * 1.25f));
            shoePlacementCollider = box;
        }
        shoePlacementCollider.isTrigger = true;
        shoePlacementCollider.enabled = true;
    }

    private static XRGrabInteractable ConfigureGrab(GameObject target, bool keepParent)
    {
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body == null)
            body = target.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.isKinematic = true;
        body.detectCollisions = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        Collider collider = target.GetComponent<Collider>();
        if (collider == null)
            collider = AddBoundsCollider(target);
        if (collider != null)
        {
            collider.enabled = true;
            collider.isTrigger = false;
        }

        XRGrabInteractable grab = target.GetComponent<XRGrabInteractable>();
        if (grab == null)
            grab = target.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        if (collider != null)
            grab.colliders.Add(collider);
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = false;
        grab.snapToColliderVolume = true;
        grab.reinitializeDynamicAttachEverySingleGrab = true;
        grab.attachEaseInTime = 0f;
        return grab;
    }

    private static Collider AddBoundsCollider(GameObject target)
    {
        if (!TryGetRendererBounds(target.transform, out Bounds bounds))
            return target.AddComponent<BoxCollider>();
        BoxCollider box = target.AddComponent<BoxCollider>();
        box.center = target.transform.InverseTransformPoint(bounds.center);
        Vector3 scale = target.transform.lossyScale;
        box.size = new Vector3(
            bounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
            bounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
            bounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
        return box;
    }

    private static bool IsHeld(Transform target)
    {
        XRGrabInteractable grab = target.GetComponentInParent<XRGrabInteractable>();
        return grab != null && grab.isSelected;
    }

    private Transform FindFinishedLastedShoeInPlacement()
    {
        Bounds placementBounds = shoePlacementCollider != null
            ? shoePlacementCollider.bounds
            : new Bounds(finishingPosition, Vector3.one * shoePlacementTolerance * 2f);
        placementBounds.Expand(0.06f);

        string shoeId = session?.SelectedShoe?.ShoeId;
        if (finishingPair)
        {
            foreach (WorkshopTrayItemIdentity item in FindObjectsByType<WorkshopTrayItemIdentity>(
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (item.Stage != WorkshopTrayItemStage.LastedShoe || item.ShoeSide != activeFinishingSide ||
                    !string.Equals(item.ShoeId, shoeId, StringComparison.OrdinalIgnoreCase) ||
                    item.GetComponentInParent<PatternTray>() != null || IsHeld(item.transform))
                    continue;

                Bounds shoe = GetRendererBounds(item.GetComponentsInChildren<Renderer>(true));
                if (placementBounds.Intersects(shoe)) return item.transform;
            }
            return null;
        }

        Bounds tableBounds = finishingTable != null
            ? GetRendererBounds(finishingTable.GetComponentsInChildren<Renderer>(true))
            : placementBounds;
        Collider tableCollider = finishingTable != null ? finishingTable.GetComponent<Collider>() : null;
        if (tableCollider != null)
            tableBounds = tableCollider.bounds;
        tableBounds.Expand(new Vector3(0.20f, 0.35f, 0.20f));

        Transform closest = null;
        float closestDistance = float.PositiveInfinity;
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            string normalized = candidate.name.Replace("_", string.Empty).Replace(" ", string.Empty).ToLowerInvariant();
            bool isLeftFinal = normalized.Equals("oxfordfinalleft", StringComparison.Ordinal) ||
                               normalized.Equals("oxfordfinaleleft", StringComparison.Ordinal) ||
                               normalized.Equals("oxfordfinal", StringComparison.Ordinal) ||
                               normalized.Contains("oxfordfinishedshoe-left") ||
                               normalized.Contains("finishedoxfordleft");
            if (isLeftFinal)
            {
                XRGrabInteractable rootGrab = candidate.GetComponentInParent<XRGrabInteractable>();
                Transform root = rootGrab != null ? rootGrab.transform : candidate;
                if (root.GetComponentInParent<PatternTray>() != null) continue;
                Bounds shoeBounds = GetRendererBounds(root.GetComponentsInChildren<Renderer>(true));
                float distance = Vector3.Distance(shoeBounds.center, finishingPosition);
                bool inside = placementBounds.Intersects(shoeBounds) ||
                              tableBounds.Intersects(shoeBounds) ||
                              distance <= shoePlacementTolerance;
                if (inside && distance < closestDistance)
                {
                    closest = root;
                    closestDistance = distance;
                }
            }
        }
        return closest;
    }

    private static Transform FindTransform(string exactName)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static Transform FindDirectOrNested(Transform root, string exactName)
    {
        if (root == null)
            return null;
        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
            if (string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static Vector3 GetBoundsCenter(Transform root)
    {
        return TryGetRendererBounds(root, out Bounds bounds) ? bounds.center : root.position;
    }

    private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            bounds = new Bounds(root.position, Vector3.one * 0.05f);
            return false;
        }
        bounds = GetRendererBounds(renderers);
        return true;
    }

    private static Bounds GetRendererBounds(Renderer[] renderers)
    {
        if (renderers == null || renderers.Length == 0)
            return new Bounds(Vector3.zero, Vector3.one * 0.02f);
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            if (renderers[i] != null)
                bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static Color GetMaterialColor(Material material)
    {
        if (material.HasProperty("_BaseColor"))
            return material.GetColor("_BaseColor");
        if (material.HasProperty("_Color"))
            return material.GetColor("_Color");
        return Color.white;
    }
}
