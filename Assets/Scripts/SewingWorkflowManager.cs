using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

[DisallowMultipleComponent]
public sealed partial class SewingWorkflowManager : MonoBehaviour
{
    private enum Stage { WaitingForPlayer, WaitingForPlacement, WaitingForSpool, SewingLeft, SewingRight, SewingVertical, Assessment, WaitingForTray, Complete }

    private const int PointsPerSeam = 12;
    private const float RequiredCoverage = 1.00f;
    private const float PointRadius = 0.040f;
    private const float NeedleVerticalTolerance = 0.080f;
    private const float NeedleHandSafetyRadius = 0.025f;

    private readonly List<Behaviour> disabledProviders = new();
    private readonly List<bool> providerStates = new();
    private readonly List<Renderer> gluedUpperRenderers = new();
    private readonly List<Renderer> stitchedModelRenderers = new();
    private readonly List<Renderer> snapGuideRenderers = new();
    private WorkshopSessionManager session;
    private CuttingAssessmentPanel panel;
    private Transform machine;
    private Transform playerMark;
    private Transform needle;
    private Transform snapAnchor;
    private BoxCollider stitchingZone;
    private GameObject snapGuideRoot;
    private Renderer leftHandGuide;
    private Renderer rightHandGuide;
    private GameObject upper;
    private XRGrabInteractable upperGrab;
    private SewingUpperGripTransformer upperGripTransformer;
    private InteractionLayerMask upperGrabInteractionLayers;
    private bool upperGrabInteractionLayersCached;
    private Rigidbody upperBody;
    private StitchPathZone leftPath;
    private StitchPathZone rightPath;
    private StitchPathZone verticalPath;
    private StitchPathZone activePath;
    private SewingMachineController machineController;
    private SewingStationPreparation stationPreparation;
    private XROrigin lockedOrigin;
    private Stage stage;
    private float seamStartedAt;
    private float firstSeamTime;
    private float secondSeamTime;
    private float verticalSeamTime;
    private int seamOffPath;
    private int totalOffPath;
    private float nextOffPathTime;
    private float restorePointTime;
    private float sewingPlaneY;
    private Quaternion sewingPlaneRotation;
    private Vector3 sewingHomePosition;
    private Quaternion sewingHomeRotation;
    private bool pointIsRed;
    private bool started;
    private bool usingImportedStitchingPrefab;
    private bool hasOxfordFaceRotation;
    private Quaternion oxfordFaceRotation;
    private bool constrainWorkpieceToMatte;
    private bool handSafetyWarningShown;
    private bool hasSewingHomePose;
    private bool hasNeedleSample;
    private Vector3 previousNeedleLocal;
    private bool standaloneMode;
    private GameObject standaloneUpper;
    private readonly List<GameObject> pairUppers = new();
    private PatternTray handoffTray;
    private int activePairUpperIndex;
    private bool spoolInstalledForPair;
    private float accumulatedStitchingScore;
    private int completedStitchedUpperCount;
    private bool IsDerby => string.Equals(session?.SelectedShoe?.ShoeId, "derby", StringComparison.OrdinalIgnoreCase);
    private string ShoeLabel => IsDerby ? "Derby" : "Oxford";

    private bool IsStitchingProcessActive =>
        standaloneMode ||
        (session != null && session.CurrentProcess == WorkshopProcess.Stitching);

    public void Configure(WorkshopSessionManager owner)
    {
        if (session != null) session.ProcessChanged -= OnProcessChanged;
        session = owner;
        if (session != null) session.ProcessChanged += OnProcessChanged;
    }

    private void Start()
    {
        if (IsStitchingProcessActive) BeginWorkflow();
    }

    /// <summary>
    /// Starts only the sewing-machine workflow without requiring the earlier
    /// Workshop processes. Intended for the dedicated stitching test scene.
    /// </summary>
    public void BeginStandaloneTest(GameObject testUpper)
    {
        standaloneMode = true;
        standaloneUpper = testUpper;
        if (standaloneUpper != null)
            standaloneUpper.SetActive(true);
        BeginWorkflow();
    }

    private void OnDestroy()
    {
        if (session != null) session.ProcessChanged -= OnProcessChanged;
        RemoveUpperListener();
        if (handoffTray != null)
            handoffTray.ProductionItemAccepted -= OnProductionItemAccepted;
        if (stationPreparation != null) stationPreparation.SpoolInstalled -= OnSpoolInstalled;
        machineController?.Shutdown();
        DisposeTimedStitching();
        UnlockPlayer();
    }

    private void OnProcessChanged(WorkshopProcess process)
    {
        if (process == WorkshopProcess.Stitching) BeginWorkflow();
        else if (started)
        {
            machineController?.SetOperating(false);
            constrainWorkpieceToMatte = false;
            ResetNeedleContactProgress();
            CancelTimedStitching();
            UnlockPlayer();
        }
    }

    private void Update()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
        if (!IsStitchingProcessActive)
        {
            machineController?.SetOperating(false);
            return;
        }
        if (timedBestResult?.Skipped == true || UpdateTimedStitchingCheckpoint()) return;
        if (stage != Stage.SewingLeft && stage != Stage.SewingRight && stage != Stage.SewingVertical) return;
        if (pointIsRed && Time.time >= restorePointTime)
        {
            pointIsRed = false;
            activePath?.RestoreActivePointColor();
        }

        bool grip = upperGrab != null && upperGrab.isSelected;
        bool trigger = machineController != null && machineController.TriggerHeld;
        bool inside = IsUpperInsideZone();
        bool handsClear = AreSelectingHandsClearOfNeedle();
        bool canOperate = grip && trigger && inside && handsClear;
        machineController?.SetOperating(canOperate);
        leftPath?.SetPathVisible(true);
        rightPath?.SetPathVisible(true);
        verticalPath?.SetPathVisible(true);
        if (timedStitching)
            UpdateUnguidedNeedleFeedback(trigger, handsClear);
        else
        {
            activePath?.UpdateActivePointPulse();
            UpdateNeedleSafetyFeedback(grip, trigger, handsClear);
        }
        if (activePath?.ActivePoint == null)
        {
            ResetNeedleContactProgress();
            return;
        }

        if (!canOperate)
        {
            ResetNeedleContactProgress();
            if (timedStitching) InterruptTimedFeed();
            return;
        }

        if (timedStitching)
            SampleTimedSewingPass();
        else if (!RegisterSeamPass())
            RecordOffPathStitch();
    }

    private bool RegisterSeamPass()
    {
        StitchPathZone path = activePath;
        Transform workpiece = upper.transform;
        Vector3 needle = machineController.NeedleContactPosition;
        Vector3 previous = hasNeedleSample
            ? workpiece.TransformPoint(previousNeedleLocal) : needle;
        previousNeedleLocal = workpiece.InverseTransformPoint(needle);
        hasNeedleSample = true;

        // Measure the needle's sweep relative to the moving leather. Adjacent
        // points use separate contact areas and are accepted in order.
        Vector3 sweep = needle - previous;
        Vector2 sweepXZ = new(sweep.x, sweep.z);
        float firstAvailable = 0f;
        bool accepted = false;
        while (activePath == path && !path.IsComplete && path.ActivePoint != null)
        {
            Vector3 offset = path.ActivePoint.position - previous;
            Vector2 offsetXZ = new(offset.x, offset.z);
            Vector2 along = path.GetActivePassAxis();
            Vector2 across = new(-along.y, along.x);
            float alongTolerance = path.GetActiveContactRadius(PointRadius);
            // Separate adjacent targets along the feed direction, but retain
            // a forgiving sideways margin when guiding the leather in VR.
            Vector2 scaledSweep = new(Vector2.Dot(sweepXZ, along) / alongTolerance,
                Vector2.Dot(sweepXZ, across) / PointRadius);
            Vector2 scaledOffset = new(Vector2.Dot(offsetXZ, along) / alongTolerance,
                Vector2.Dot(offsetXZ, across) / PointRadius);
            float t = scaledSweep.sqrMagnitude > 0.00000001f
                ? Mathf.Clamp(Vector2.Dot(scaledOffset, scaledSweep) / scaledSweep.sqrMagnitude, firstAvailable, 1f)
                : firstAvailable;
            if ((scaledOffset - scaledSweep * t).sqrMagnitude > 1f ||
                Mathf.Abs(offset.y - sweep.y * t) > NeedleVerticalTolerance)
                break;

            firstAvailable = t;
            accepted = true;
            RegisterPoint();
        }
        return accepted;
    }

    private void RecordOffPathStitch()
    {
        if (Time.time < nextOffPathTime)
            return;
        nextOffPathTime = Time.time + 0.32f;
        seamOffPath++;
        totalOffPath++;
        activePath.ShowActivePointError();
        pointIsRed = true;
        restorePointTime = Time.time + 0.18f;
        session?.RecordEvent("OffPathStitch", $"{activePath.SeamDisplayName}: {seamOffPath}.");
    }

    private void LateUpdate()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
        if (constrainWorkpieceToMatte && upper != null && upperGrab != null &&
            upperGrab.isSelected && (stage == Stage.SewingLeft || stage == Stage.SewingRight || stage == Stage.SewingVertical))
        {
            Vector3 position = upper.transform.position;
            position.y = sewingPlaneY;
            upper.transform.SetPositionAndRotation(position, sewingPlaneRotation);
            if (upperBody != null && !upperBody.isKinematic)
            {
                upperBody.linearVelocity = Vector3.zero;
                upperBody.angularVelocity = Vector3.zero;
            }
            KeepWorkpieceInsideMatte();
        }
    }

    private void ResetNeedleContactProgress()
    {
        hasNeedleSample = false;
    }

    private bool IsNeedleAlignedWithPoint(Transform point)
    {
        if (point == null || machineController == null) return false;
        Vector3 delta = point.position - machineController.NeedleContactPosition;
        float horizontalDistance = new Vector2(delta.x, delta.z).magnitude;
        return horizontalDistance <= PointRadius && Mathf.Abs(delta.y) <= NeedleVerticalTolerance;
    }

    private bool AreSelectingHandsClearOfNeedle()
    {
        if (upperGrab == null || machineController == null) return true;
        foreach (var selectingInteractor in upperGrab.interactorsSelecting)
        {
            Component component = selectingInteractor as Component;
            if (component != null && Vector3.Distance(
                    component.transform.position,
                    machineController.NeedleContactPosition) < NeedleHandSafetyRadius)
                return false;
        }
        return true;
    }

    private void UpdateNeedleSafetyFeedback(bool gripping, bool triggerHeld, bool handsClear)
    {
        if (machineController == null) return;
        if (!handsClear)
        {
            machineController.SetIndicatorColor(new Color(1f, 0.1f, 0.06f, 0.85f));
            if (!handSafetyWarningShown)
            {
                handSafetyWarningShown = true;
                panel?.ShowHandoff("NEEDLE SAFETY STOP", "A guiding hand is too close to the needle.", "Move both hands away from the red needle indicator before pressing the Right Index Trigger.");
            }
            return;
        }

        handSafetyWarningShown = false;
        Transform point = activePath?.ActivePoint;
        bool pointNearNeedle = IsNeedleAlignedWithPoint(point);
        machineController.SetIndicatorColor(pointNearNeedle && gripping
            ? new Color(1f, 0.72f, 0.10f, 0.88f)
            : gripping && triggerHeld
                ? new Color(1f, 0.12f, 0.08f, 0.82f)
                : new Color(0.1f, 0.75f, 1f, 0.65f));
    }

    private void KeepWorkpieceInsideMatte()
    {
        if (stitchingZone == null || upper == null ||
            !TryGetRendererBounds(upper.transform, out Bounds workpieceBounds)) return;

        Bounds matteBounds = stitchingZone.bounds;
        Vector3 correctedCenter = workpieceBounds.center;
        const float requiredMatteOverlap = 0.055f;
        float xOverlap = Mathf.Min(requiredMatteOverlap, Mathf.Min(workpieceBounds.size.x, matteBounds.size.x) * 0.45f);
        float zOverlap = Mathf.Min(requiredMatteOverlap, Mathf.Min(workpieceBounds.size.z, matteBounds.size.z) * 0.45f);
        correctedCenter.x = Mathf.Clamp(
            correctedCenter.x,
            matteBounds.min.x - workpieceBounds.extents.x + xOverlap,
            matteBounds.max.x + workpieceBounds.extents.x - xOverlap);
        correctedCenter.z = Mathf.Clamp(
            correctedCenter.z,
            matteBounds.min.z - workpieceBounds.extents.z + zOverlap,
            matteBounds.max.z + workpieceBounds.extents.z - zOverlap);
        upper.transform.position += new Vector3(
            correctedCenter.x - workpieceBounds.center.x,
            0f,
            correctedCenter.z - workpieceBounds.center.z);
    }

    private void BeginWorkflow()
    {
        if (started) return;
        timedStitching = !standaloneMode && session != null && !WorkshopGuidanceMode.IsGuided;
        panel = CuttingAssessmentPanel.Create();
#if UNITY_EDITOR
        if (session != null && session.StitchingHandoffTestTray != null)
        {
            started = true;
            stage = Stage.Complete;
            handoffTray = session.StitchingHandoffTestTray;
            ShowLastingTrayHandoff(2);
            return;
        }
#endif
        machine = FindByName("StitchingTable") ?? FindByName("sewingmachineModule");
        playerMark = FindByName("SewingMarkPlane") ?? FindByName("SewingMarkplane");
        pairUppers.Clear();
        if (standaloneUpper != null)
            pairUppers.Add(standaloneUpper);
        else
            pairUppers.AddRange(FindStitchingUppers());
        if (standaloneUpper == null && session?.UsesPairedShoeHandoff == true &&
            (!pairUppers.Exists(item => item.GetComponent<WorkshopTrayItemIdentity>().ShoeSide == WorkshopShoeSide.Left) ||
             !pairUppers.Exists(item => item.GetComponent<WorkshopTrayItemIdentity>().ShoeSide == WorkshopShoeSide.Right)))
        {
            panel.ShowHandoff("BOTH UPPERS NEEDED", "Stitching needs the left and right bonded uppers.",
                "Deliver both glued uppers in the Pattern Tray before starting stitching.");
            Debug.LogError("Sewing handoff is missing a left or right glued upper.", this);
            return;
        }
        activePairUpperIndex = 0;
        upper = pairUppers.Count > 0 ? pairUppers[0] : null;
        if (machine == null || playerMark == null || upper == null)
        {
            string missing = machine == null ? "StitchingTable" : playerMark == null ? "SewingMarkPlane" : "glued upper";
            Debug.LogError($"Stitching workflow is missing '{missing}'.", this);
            panel.ShowHandoff("STITCHING SETUP INCOMPLETE", $"Missing object: <b>{missing}</b>", "Check the sewing station hierarchy.");
            return;
        }

        needle = FindChildContaining(machine, "needle");
        ConfigureUpper(GetWorkingUpperName(upper));
        HideAuthoredStitchVisuals();
        CreatePlayerZone();
        CreateSnapZone();
        machineController = GetComponent<SewingMachineController>() ?? gameObject.AddComponent<SewingMachineController>();
        machineController.Configure(machine, needle, snapAnchor, upper);
        SetPlayerMarkVisible(true);
        stationPreparation = machine.GetComponent<SewingStationPreparation>();
        if (stationPreparation == null)
            stationPreparation = FindFirstObjectByType<SewingStationPreparation>(FindObjectsInactive.Include);
        if (stationPreparation == null)
        {
            Transform spool = FindExactChild(machine, "Spool");
            Transform spoolPin = FindExactChild(machine, "SpoolPin");
            Transform thread = FindExactChild(machine, "Thread");
            Transform spoolContainer = FindExactChild(machine, "SpoolThreadContainer");
            Transform spoolDesign = FindExactChild(spoolContainer, "SpoolDesign");
            if (spool != null && spoolPin != null && thread != null)
            {
                stationPreparation = machine.gameObject.AddComponent<SewingStationPreparation>();
                stationPreparation.Configure(
                    spoolContainer != null ? spoolContainer : machine,
                    spool,
                    spoolPin,
                    thread.gameObject,
                    needle,
                    spoolDesign);
            }
        }
        if (stationPreparation != null)
        {
            stationPreparation.SpoolInstalled -= OnSpoolInstalled;
            stationPreparation.SpoolInstalled += OnSpoolInstalled;
            stationPreparation.ResetStation();
        }
        handoffTray = FindFirstObjectByType<PatternTray>(FindObjectsInactive.Include);
        if (handoffTray != null)
        {
            handoffTray.ProductionItemAccepted -= OnProductionItemAccepted;
            handoffTray.ProductionItemAccepted += OnProductionItemAccepted;
        }
        if (timedStitching)
            SnapshotTimedStitchingUppers();
        spoolInstalledForPair = false;
        accumulatedStitchingScore = 0f;
        completedStitchedUpperCount = 0;
        started = true;
        stage = timedStitching ? Stage.WaitingForPlacement : Stage.WaitingForPlayer;
        if (timedStitching) SetPlayerMarkVisible(false);
        SetSnapGuide(timedStitching, false);
        panel.ShowHandoff("RECEIVE GLUED UPPER", $"Bring the <b>{ShoeLabel} Glued Upper</b> to the sewing machine.", "Stand on SewingMarkplane while holding the upper.");
        session?.RecordEvent("StitchingWorkflowStarted", "Prepared snap zone, needle contact, and ordered StitchPoints.");
    }

    public void EnterPlayerStation(XROrigin origin)
    {
        if (!started || stage != Stage.WaitingForPlayer || origin == null) return;
        LockPlayer(origin);
        SetPlayerMarkVisible(false);
        stage = Stage.WaitingForPlacement;
        SetSnapGuide(true, false);
        panel?.ShowHandoff("PLACE UPPER ON SEWING MATTE", "Place the upper on the blue StitchingSnapZone attached to the Matte.", "Align it and release Grip. Walk and teleport are paused, but you may lean and look around naturally.");
        session?.RecordEvent("StitchingStationEntered", "Player positioned at SewingMarkplane; locomotion paused while natural head movement remains available.");
    }

    private void ConfigureUpper(string objectName)
    {
        hasOxfordFaceRotation = false;
        upper.name = objectName;
        foreach (Collider c in upper.GetComponentsInChildren<Collider>(true)) c.enabled = true;
        if (upper.GetComponent<Collider>() == null) AddBoundsCollider(upper);
        upperBody = upper.GetComponent<Rigidbody>();
        if (upperBody == null)
            upperBody = upper.AddComponent<Rigidbody>();
        upperBody.useGravity = false;
        upperBody.isKinematic = true;
        upperBody.detectCollisions = true;
        upperGrab = upper.GetComponent<XRGrabInteractable>();
        if (upperGrab == null)
            upperGrab = upper.AddComponent<XRGrabInteractable>();
        upperGrab.movementType = XRBaseInteractable.MovementType.Kinematic;
        upperGrab.selectMode = InteractableSelectMode.Multiple;
        upperGrab.throwOnDetach = false;
        upperGrab.retainTransformParent = false;
        upperGrab.trackPosition = true;
        upperGrab.trackRotation = true;
        upperGrab.trackScale = false;
        upperGrab.smoothPosition = false;
        upperGrab.smoothRotation = false;
        upperGrab.predictedVisualsTransform = null;
        upperGrab.useDynamicAttach = true;
        upperGrab.matchAttachPosition = true;
        upperGrab.matchAttachRotation = false;
        upperGrab.snapToColliderVolume = true;
        upperGrab.attachEaseInTime = 0f;
        // Use the same continuous baseline when hands join or leave for every shoe.
        upperGrab.reinitializeDynamicAttachEverySingleGrab = false;
        upperGrab.addDefaultGrabTransformers = false;
        upperGrab.ClearSingleGrabTransformers();
        upperGrab.ClearMultipleGrabTransformers();
        upperGripTransformer = new SewingUpperGripTransformer();
        upperGrab.AddSingleGrabTransformer(upperGripTransformer);
        upperGrab.AddMultipleGrabTransformer(upperGripTransformer);
        upperGrabInteractionLayers = upperGrab.interactionLayers;
        upperGrabInteractionLayersCached = true;
        RefreshGrabColliders(upperGrab, upper);
        upperGrab.selectExited.RemoveListener(OnUpperReleased);
        upperGrab.selectExited.AddListener(OnUpperReleased);
        upperGrab.selectEntered.RemoveListener(OnUpperGrabbed);
        upperGrab.selectEntered.AddListener(OnUpperGrabbed);
        upperGrab.enabled = true;
    }

    private void CreatePlayerZone()
    {
        GameObject go = new("Stitching Station Player Lock Zone");
        go.transform.SetPositionAndRotation(playerMark.position + Vector3.up, Quaternion.Euler(0f, playerMark.eulerAngles.y, 0f));
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(1.05f, 2.2f, 1.05f);
        go.AddComponent<SewingPlayerLockZone>().Configure(this);
    }

    private void CreateSnapZone()
    {
        Transform matte = FindExactChild(machine, "SewingMat") ??
                          FindChildContaining(machine, "matte") ??
                          FindByName("SewingMat") ??
                          FindByName("Matte");
        snapAnchor = new GameObject("StitchingSnapZone").transform;
        Bounds mb = TryGetRendererBounds(machine, out Bounds b) ? b : new Bounds(machine.position + Vector3.up * 0.8f, Vector3.one);
        Vector3 toward = Vector3.ProjectOnPlane(mb.center - playerMark.position, Vector3.up).normalized;
        if (toward.sqrMagnitude < 0.001f) toward = machine.forward;

        Vector3 pos;
        Vector3 zoneSize;
        Renderer matteRenderer = matte != null
            ? matte.GetComponent<Renderer>() ?? matte.GetComponentInChildren<Renderer>(true)
            : null;
        if (matteRenderer != null)
        {
            Bounds matteBounds = matteRenderer.bounds;
            pos = new Vector3(matteBounds.center.x, matteBounds.max.y + 0.0005f, matteBounds.center.z);
            zoneSize = new Vector3(
                Mathf.Clamp(matteBounds.size.x * 0.92f, 0.24f, 1.1f),
                0.34f,
                Mathf.Clamp(matteBounds.size.z * 0.92f, 0.24f, 0.9f));
            snapAnchor.SetPositionAndRotation(pos, Quaternion.Euler(0f, matte.eulerAngles.y, 0f));
            snapAnchor.SetParent(matte, true);
        }
        else
        {
            pos = needle != null ? needle.position - Vector3.up * 0.08f : Vector3.Lerp(playerMark.position, mb.center, 0.72f);
            if (needle == null) pos.y = mb.center.y + mb.extents.y * 0.18f;
            zoneSize = new Vector3(0.90f, 0.48f, 0.82f);
            snapAnchor.SetPositionAndRotation(pos, Quaternion.LookRotation(toward, Vector3.up));
            Debug.LogWarning("Stitching Matte was not found. The fallback sewing-machine snap position is being used.", this);
        }
        stitchingZone = snapAnchor.gameObject.AddComponent<BoxCollider>();
        stitchingZone.isTrigger = true;
        stitchingZone.center = new Vector3(0f, zoneSize.y * 0.5f, 0f);
        stitchingZone.size = zoneSize;

        CreateUpperMeshPlacementGuide();
    }

    private void CreateUpperMeshPlacementGuide()
    {
        if (upper == null || snapAnchor == null) return;
        snapGuideRenderers.Clear();
        snapGuideRoot = new GameObject($"{ShoeLabel} Upper Mesh Placement Guide");
        snapGuideRoot.transform.SetPositionAndRotation(upper.transform.position, upper.transform.rotation);

        foreach (MeshFilter sourceFilter in upper.GetComponentsInChildren<MeshFilter>(true))
        {
            if (sourceFilter == null || sourceFilter.sharedMesh == null ||
                sourceFilter.sharedMesh.vertexCount == 0) continue;
            if (TryGetImportedPointIndex(sourceFilter.transform.name, out _) ||
                IsInvisibleThreadLine(sourceFilter.transform.name)) continue;
            Renderer sourceRenderer = sourceFilter.GetComponent<Renderer>();
            if (sourceRenderer == null) continue;
            GameObject visual = new($"{sourceFilter.name} Guide Mesh");
            visual.transform.SetPositionAndRotation(sourceFilter.transform.position, sourceFilter.transform.rotation);
            visual.transform.localScale = sourceFilter.transform.lossyScale;
            visual.transform.SetParent(snapGuideRoot.transform, true);
            MeshFilter filter = visual.AddComponent<MeshFilter>();
            filter.sharedMesh = sourceFilter.sharedMesh;
            MeshRenderer renderer = visual.AddComponent<MeshRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            renderer.sharedMaterial = new Material(shader);
            snapGuideRenderers.Add(renderer);
        }

        if (snapGuideRenderers.Count == 0)
        {
            Destroy(snapGuideRoot);
            snapGuideRoot = null;
            return;
        }

        Quaternion targetSurfaceRotation = GetSewingSurfaceRotation();
        Quaternion rotationDelta = targetSurfaceRotation * Quaternion.Inverse(upper.transform.rotation);
        snapGuideRoot.transform.rotation = rotationDelta * snapGuideRoot.transform.rotation;
        if (TryGetRendererBounds(snapGuideRoot.transform, out Bounds guideBounds))
        {
            snapGuideRoot.transform.position += Vector3.ProjectOnPlane(snapAnchor.position - guideBounds.center, Vector3.up);
            TryGetRendererBounds(snapGuideRoot.transform, out guideBounds);
            snapGuideRoot.transform.position += Vector3.up * (snapAnchor.position.y - guideBounds.min.y + 0.004f);
        }
        SetSnapGuide(false, false);
    }

    private void HideAuthoredStitchVisuals()
    {
        if (upper == null) return;
        foreach (Transform point in GetImportedStitchPoints(upper.transform))
        {
            Renderer renderer = point.GetComponent<Renderer>() ?? point.GetComponentInChildren<Renderer>(true);
            if (renderer != null) renderer.enabled = false;
        }
        foreach (Renderer renderer in upper.GetComponentsInChildren<Renderer>(true))
            if (renderer != null && IsInvisibleThreadLine(renderer.transform.name)) renderer.enabled = false;
    }

    private void OnUpperReleased(SelectExitEventArgs args)
    {
        if (timedStitching && (timedStitchingPaused || timedBestResult?.Skipped == true || args.isCanceled)) return;
        if (timedStitching) InterruptTimedFeed();
        if (upperGrab != null && upperGrab.isSelected)
        {
            upperGripTransformer?.HoldVisiblePose(upperGrab);
            ResetNeedleContactProgress();
            return;
        }
        if (stage == Stage.Assessment)
        {
            CompleteStitching();
            return;
        }
        if (stage == Stage.SewingLeft || stage == Stage.SewingRight || stage == Stage.SewingVertical)
        {
            KeepWorkpieceInsideMatte();
            sewingHomePosition = upper.transform.position;
            sewingHomeRotation = upper.transform.rotation;
            panel?.ShowHandoff(
                "OXFORD SECURED ON THE MAT",
                "The upper remains at its last valid sewing position. All completed stitches were preserved.",
                "Grip the upper, then slide it left/right or forward/back until the yellow StitchPoint is under the highlighted NeedlePoint.");
            return;
        }
        if (stage != Stage.WaitingForPlacement) return;
        if (!IsUpperInsideZone())
        {
            if (!timedStitching)
                WorkshopUnguidedAssist.RejectedRelease(upper.transform, upper.transform.position);
            SetSnapGuide(true, true);
            panel?.ShowHandoff("UPPER NOT YET ON THE SEWING MAT", "The upper is still outside the SewingMat placement area.", "Move it over the red upper-shaped guide and release Grip again. Rotation will align automatically.");
            return;
        }
        SnapUpper();
        upperGripTransformer?.SetRotationLocked(true);
        PrepareImportedStitchingUpper();
        if (!IsDerby)
        {
            // Oxford may acquire its actual surface and markers only when
            // the stitch model is loaded. Align using those, not its proxy.
            hasOxfordFaceRotation = false;
            SnapUpper();
        }
        SetSnapGuide(false, false);
        if (!BuildPaths())
            return;
        if (timedStitching && !timedStitchingRunning && activePairUpperIndex == 0)
            StartTimedStitchingClock();
        sewingPlaneY = upper.transform.position.y;
        sewingPlaneRotation = upper.transform.rotation;
        sewingHomePosition = upper.transform.position;
        sewingHomeRotation = upper.transform.rotation;
        hasSewingHomePose = true;
        constrainWorkpieceToMatte = true;
        // The spool step gates machine operation, not the visual seam guidance.
        leftPath.SetPathVisible(true);
        rightPath?.SetPathVisible(true);
        verticalPath?.SetPathVisible(true);
        leftPath.SetActiveGuidance(true);
        rightPath?.SetActiveGuidance(false);
        verticalPath?.SetActiveGuidance(false);
        if (stationPreparation == null || spoolInstalledForPair)
        {
            if (stationPreparation == null)
                Debug.LogWarning("Sewing Station Preparation was not found; skipping the spool step.", this);
            BeginSeam(leftPath, Stage.SewingLeft);
            return;
        }
        stage = Stage.WaitingForSpool;
        SetUpperInteractionEnabled(false);
        stationPreparation.EnableSpoolStep();
        panel?.ShowHandoff(
            "INSTALL THE THREAD SPOOL",
            "The bonded upper is locked on the SewingMat until the machine is threaded.",
            "Pick up the Spool from the SpoolContainer and release it over the SpoolPin. The ThreadString will appear when it snaps into place.");
        session?.RecordEvent("SewingUpperPlaced", "Upper secured; spool placement is now enabled.");
    }

    private void OnSpoolInstalled()
    {
        if (stage != Stage.WaitingForSpool) return;
        spoolInstalledForPair = true;
        SetUpperInteractionEnabled(true);
        panel?.ShowHandoff(
            "MACHINE THREADED",
            "The Spool is locked on the SpoolPin and the ThreadString is ready.",
            "Hold the upper with either or both hands. Keep the active point beneath the needle, then press the Right Index Trigger.");
        session?.RecordEvent("SewingSpoolInstalled", "Spool snapped to pin and ThreadString became visible.");
        BeginSeam(leftPath, Stage.SewingLeft);
    }

    private void SetUpperInteractionEnabled(bool enabled)
    {
        if (upperBody != null)
        {
            if (!upperBody.isKinematic)
            {
                upperBody.linearVelocity = Vector3.zero;
                upperBody.angularVelocity = Vector3.zero;
            }
            upperBody.isKinematic = true;
            upperBody.useGravity = false;
        }
        if (upperGrab == null) return;
        if (!upperGrabInteractionLayersCached)
        {
            upperGrabInteractionLayers = upperGrab.interactionLayers;
            upperGrabInteractionLayersCached = true;
        }
        upperGrab.interactionLayers = enabled ? upperGrabInteractionLayers : default;
    }

    private void OnUpperGrabbed(SelectEnterEventArgs args)
    {
        if (upperGrab != null) upperGripTransformer?.HoldVisiblePose(upperGrab);
        ResetNeedleContactProgress();
        if (timedStitching) InterruptTimedFeed();
        if (stage != Stage.SewingLeft && stage != Stage.SewingRight && stage != Stage.SewingVertical) return;
        if (upperGrab.interactorsSelecting.Count > 1) return;
        machineController?.PulseHaptics();
        panel?.ShowHandoff(
            $"{ShoeLabel.ToUpperInvariant()} UPPER SECURED",
            "The upper stays flat on the Matte while you guide it horizontally.",
            "Slide it left/right or forward/back. When the yellow StitchPoint is beneath the highlighted NeedlePoint, press the Right Index Trigger.");
    }

    private void CreateHandPlacementGuides()
    {
        if (!TryGetRendererBounds(upper.transform, out Bounds bounds)) return;
        Transform root = new GameObject("Safe Hand Placement Guides").transform;
        root.SetParent(upper.transform, false);
        Vector3 right = Vector3.ProjectOnPlane(upper.transform.right, Vector3.up).normalized;
        if (right.sqrMagnitude < 0.001f) right = Vector3.right;
        float sideExtent = Mathf.Abs(right.x) * bounds.extents.x +
                           Mathf.Abs(right.y) * bounds.extents.y +
                           Mathf.Abs(right.z) * bounds.extents.z;
        Vector3 side = right * (sideExtent + 0.035f);
        Vector3 center = new(bounds.center.x, bounds.max.y + 0.008f, bounds.center.z);
        leftHandGuide = CreateHandGuide(root, "Left Hand Grip Guide", center - side, new Color(0.1f, 0.65f, 1f, 0.28f));
        rightHandGuide = CreateHandGuide(root, "Right Hand Grip Guide", center + side, new Color(1f, 0.58f, 0.12f, 0.28f));
    }

    private static Renderer CreateHandGuide(Transform parent, string guideName, Vector3 worldPosition, Color color)
    {
        GameObject guide = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        guide.name = guideName;
        guide.transform.position = worldPosition;
        guide.transform.localScale = new Vector3(0.045f, 0.009f, 0.065f);
        guide.transform.SetParent(parent, true);
        Destroy(guide.GetComponent<Collider>());
        Renderer guideRenderer = guide.GetComponent<Renderer>();
        GluingPatternSlot.SetGuideColor(guideRenderer, color);
        return guideRenderer;
    }

    private void RestoreUpperToSewingPosition()
    {
        if (!hasSewingHomePose || upper == null) return;
        if (upperBody != null && !upperBody.isKinematic)
        {
            upperBody.linearVelocity = Vector3.zero;
            upperBody.angularVelocity = Vector3.zero;
        }
        upper.transform.SetPositionAndRotation(sewingHomePosition, sewingHomeRotation);
        upperGripTransformer?.RebaseOnNextUpdate();
        sewingPlaneY = sewingHomePosition.y;
        sewingPlaneRotation = sewingHomeRotation;
        ResetNeedleContactProgress();
        leftPath?.RefreshProgressVisuals(activePath == leftPath);
        rightPath?.RefreshProgressVisuals(activePath == rightPath);
        verticalPath?.RefreshProgressVisuals(activePath == verticalPath);
    }

    private void SetHandGuideVisible(InteractorHandedness handedness, bool visible)
    {
        Renderer guide = handedness == InteractorHandedness.Left ? leftHandGuide :
            handedness == InteractorHandedness.Right ? rightHandGuide : null;
        if (guide != null) guide.enabled = visible;
    }

    private bool HasAcceptableOrientation()
    {
        Vector3 a = Vector3.ProjectOnPlane(upper.transform.forward, Vector3.up).normalized;
        Vector3 b = Vector3.ProjectOnPlane(snapAnchor.forward, Vector3.up).normalized;
        if (a.sqrMagnitude < 0.001f || b.sqrMagnitude < 0.001f) return true;
        return Mathf.Min(Vector3.Angle(a, b), Vector3.Angle(-a, b)) <= 80f;
    }

    private void SnapUpper(Quaternion? rotation = null, bool keepPlanarPosition = false)
    {
        if (upperBody != null && !upperBody.isKinematic)
        {
            upperBody.linearVelocity = Vector3.zero;
            upperBody.angularVelocity = Vector3.zero;
        }
        Vector3 center = keepPlanarPosition && TryGetRendererBounds(upper.transform, out Bounds before)
            ? before.center : snapAnchor.position;
        upper.transform.rotation = rotation ?? GetSewingSurfaceRotation();
        if (!TryGetRendererBounds(upper.transform, out Bounds bounds)) { upper.transform.position = snapAnchor.position; return; }
        upper.transform.position += Vector3.ProjectOnPlane(center - bounds.center, Vector3.up);
        TryGetRendererBounds(upper.transform, out bounds);
        upper.transform.position += Vector3.up * (snapAnchor.position.y - bounds.min.y + 0.004f);
    }

    private Quaternion GetSewingSurfaceRotation()
    {
        if (snapAnchor == null)
            return upper != null ? upper.transform.rotation : Quaternion.identity;

        if (IsDerby)
        {
            List<Transform> outerPoints = GetImportedStitchPoints(upper.transform)
                .FindAll(point => !IsDerbyCenterPoint(point));
            if (outerPoints.Count > 1)
                return GetSeamFeedRotation(outerPoints[0].position, outerPoints[^1].position);
            return snapAnchor.rotation;
        }

        if (hasOxfordFaceRotation) return oxfordFaceRotation;

        Quaternion faceUp = snapAnchor.rotation;
        List<Transform> markers = GetImportedStitchPoints(upper.transform);
        if (markers.Count >= 28 && TryGetRendererBounds(upper.transform, out Bounds body))
        {
            Vector3 localCenter = upper.transform.InverseTransformPoint(body.center);
            float height = 0f;
            for (int i = 0; i < 28; i++)
            {
                Vector3 delta = upper.transform.InverseTransformPoint(markers[i].position) - localCenter;
                height += (faceUp * Vector3.Scale(delta, upper.transform.lossyScale)).y;
            }
            if (height < -0.0001f) faceUp *= Quaternion.Euler(0f, 0f, 180f);
            oxfordFaceRotation = faceUp;
            hasOxfordFaceRotation = true;
        }
        return faceUp;
    }

    private Quaternion GetSeamFeedRotation(Vector3 firstPoint, Vector3 lastPoint)
    {
        Quaternion baseRotation = IsDerby ? snapAnchor.rotation : GetSewingSurfaceRotation();
        Vector3 localPass = upper.transform.InverseTransformDirection(lastPoint - firstPoint);
        Vector3 passAtMat = Vector3.ProjectOnPlane(baseRotation * localPass, Vector3.up);
        Vector3 feed = Vector3.ProjectOnPlane(snapAnchor.right, Vector3.up);
        if (passAtMat.sqrMagnitude < 0.000001f || feed.sqrMagnitude < 0.000001f)
            return baseRotation;
        // Both directions along the feed axis are valid; for non-Derby use
        // the shorter turn and retain Oxford's authored face-up correction.
        if (!IsDerby && Vector3.Dot(passAtMat, feed) < 0f) feed = -feed;
        float yaw = Vector3.SignedAngle(passAtMat, feed, Vector3.up);
        return Quaternion.AngleAxis(yaw, Vector3.up) * baseRotation;
    }

    private void PrepareImportedStitchingUpper()
    {
        if (IsDerby)
        {
            // The bonded workpiece already carries DERBYSTITCH's authored markers.
            usingImportedStitchingPrefab = true;
            machineController?.SetWorkpiece(upper);
            return;
        }

        if (GetImportedStitchPoints(upper.transform).Count >= 28)
        {
            usingImportedStitchingPrefab = true;
            upper.name = "Oxford_StitchUpper";
            machineController?.SetWorkpiece(upper);
            return;
        }
        GameObject prefab = session != null && session.SelectedShoe != null
            ? session.SelectedShoe.StitchedUpperPrefab
            : null;
        if (prefab == null) return;

        GameObject source = upper;
        gluedUpperRenderers.Clear();
        gluedUpperRenderers.AddRange(source.GetComponentsInChildren<Renderer>(true));
        Material sourceLeatherMaterial = FindFirstVisibleMaterial(gluedUpperRenderers);
        bool hasSourceBounds = TryGetRendererBounds(source.transform, out Bounds sourceBounds);
        GameObject imported = Instantiate(prefab, source.transform.position, source.transform.rotation, source.transform.parent);
        imported.name = "Oxford(1-3)Stitch Visual and Points";

        if (hasSourceBounds && TryGetRendererBounds(imported.transform, out Bounds importedBounds))
        {
            float sourceSize = Mathf.Max(sourceBounds.size.x, sourceBounds.size.y, sourceBounds.size.z);
            float importedSize = Mathf.Max(importedBounds.size.x, importedBounds.size.y, importedBounds.size.z);
            if (sourceSize > 0.001f && importedSize > 0.001f)
            {
                float fit = sourceSize / importedSize;
                imported.transform.localScale *= fit;
                TryGetRendererBounds(imported.transform, out importedBounds);
            }
            imported.transform.position += sourceBounds.center - importedBounds.center;
        }

        imported.transform.SetParent(source.transform, true);
        stitchedModelRenderers.Clear();
        foreach (Renderer importedRenderer in imported.GetComponentsInChildren<Renderer>(true))
        {
            if (importedRenderer == null) continue;
            if (IsInvisibleThreadLine(importedRenderer.transform.name))
            {
                importedRenderer.enabled = false;
                continue;
            }
            if (TryGetImportedPointIndex(importedRenderer.transform.name, out _)) continue;
            ApplyMaterial(importedRenderer, sourceLeatherMaterial);
            stitchedModelRenderers.Add(importedRenderer);
        }

        // Keep the original grab root, but display the mesh the markers were
        // authored for. The bonded proxy can otherwise cover the markers.
        if (stitchedModelRenderers.Count > 0)
            foreach (Renderer renderer in gluedUpperRenderers)
                if (renderer != null) renderer.enabled = false;
        source.name = "Oxford_GluedUpper";
        upper = source;
        usingImportedStitchingPrefab = true;
        if (upperGrab != null)
        {
            RefreshGrabColliders(upperGrab, upper);
            upperGrab.enabled = true;
        }
        machineController?.SetWorkpiece(upper);
    }

    private static Material FindFirstVisibleMaterial(List<Renderer> renderers)
    {
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.enabled) continue;
            Material[] materials = renderer.sharedMaterials;
            foreach (Material material in materials)
                if (material != null) return material;
        }
        return null;
    }

    private static void ApplyMaterial(Renderer renderer, Material material)
    {
        if (renderer == null || material == null) return;
        Material[] materials = renderer.sharedMaterials;
        if (materials == null || materials.Length == 0)
        {
            renderer.sharedMaterial = material;
            return;
        }
        for (int i = 0; i < materials.Length; i++) materials[i] = material;
        renderer.sharedMaterials = materials;
    }

    private static List<Transform> GetImportedStitchPoints(Transform root)
    {
        List<(int index, Transform point)> indexed = new();
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            if (TryGetImportedPointIndex(child.name, out int index)) indexed.Add((index, child));
        indexed.Sort((a, b) => a.index.CompareTo(b.index));
        List<Transform> result = new(indexed.Count);
        foreach ((int index, Transform point) item in indexed) result.Add(item.point);
        return result;
    }

    private static bool TryGetImportedPointIndex(string objectName, out int index)
    {
        index = -1;
        if (string.Equals(objectName, "Cube", StringComparison.OrdinalIgnoreCase)) { index = 0; return true; }
        if (objectName.StartsWith("Cube.", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(objectName.Substring(5), out index);

        string normalized = objectName.Replace("_", string.Empty).Replace(" ", string.Empty);
        const string prefix = "StitchPoint";
        if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        if (!int.TryParse(normalized.Substring(prefix.Length), out int oneBased)) return false;
        index = oneBased - 1;
        return index >= 0;
    }

    private static bool IsInvisibleThreadLine(string objectName)
    {
        string normalized = objectName.Replace("_", string.Empty).Replace(" ", string.Empty);
        return normalized.StartsWith("InvisibleThreadLine", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDerbyCenterPoint(Transform point) =>
        TryGetImportedPointIndex(point.name, out int index) && index >= 23 && index <= 27;

    private bool BuildPaths()
    {
        List<Transform> importedPoints = GetImportedStitchPoints(upper.transform);
        if (IsDerby)
        {
            var outer = new List<Transform>();
            var center = new List<Transform>();
            foreach (Transform point in importedPoints)
            {
                if (!TryGetImportedPointIndex(point.name, out int index))
                    continue;
                if (IsDerbyCenterPoint(point))
                    center.Add(point);
                else
                    outer.Add(point);
            }
            if (outer.Count != 17 || center.Count != 5)
            {
                panel?.ShowHandoff("DERBY STITCH POINTS INCOMPLETE",
                    $"Found {outer.Count}/17 outer and {center.Count}/5 center points.",
                    "Check that the glued upper is using the DERBYSTITCH model.");
                Debug.LogError("Derby requires the authored 17 outer and 5 center markers.", this);
                return false;
            }

            Transform derbyPaths = new GameObject("Stitching Paths").transform;
            derbyPaths.SetParent(upper.transform, false);
            leftPath = CreateImportedPath(derbyPaths, "Derby Outer Seam", "Derby Outer Seam", outer);
            rightPath = CreateImportedPath(derbyPaths, "Derby Center Seam", "Derby Center Seam", center);
            verticalPath = null;
            session?.RecordEvent("ImportedStitchPointsReady", "DERBYSTITCH: 17 outer and 5 center points.");
            return true;
        }

        Transform root = new GameObject("Stitching Paths").transform;
        root.SetParent(upper.transform, false);
        if (importedPoints.Count >= 28)
        {
            for (int i = 0; i < 28; i++)
                importedPoints[i].name = $"StitchPoint{i + 1:00}";
            for (int i = 28; i < importedPoints.Count; i++)
            {
                importedPoints[i].name = $"InvisibleThreadLine{i - 27:00}";
                Renderer helperRenderer = importedPoints[i].GetComponent<Renderer>() ?? importedPoints[i].GetComponentInChildren<Renderer>(true);
                if (helperRenderer != null) helperRenderer.enabled = false;
            }
            leftPath = CreateImportedPath(root, "StitchZone_Left", "Left Seam - StitchPoints 01 to 14", importedPoints.GetRange(0, 14));
            rightPath = CreateImportedPath(root, "StitchZone_Right", "Right Seam - StitchPoints 15 to 23", importedPoints.GetRange(14, 9));
            verticalPath = CreateImportedPath(root, "StitchZone_Vertical", "Vertical Seam - StitchPoints 24 to 28", importedPoints.GetRange(23, 5));
            session?.RecordEvent("ImportedStitchPointsReady", "Using three separate paths: 01-14 left, 15-23 right, and 24-28 vertical.");
        }
        else
        {
            leftPath = CreatePath(root, "StitchZone_Left", "First Seam - Part 2 to Toe Cap", -1f);
            rightPath = CreatePath(root, "StitchZone_Right", "Second Seam - Part 3 to Toe Cap", 1f);
            verticalPath = CreatePath(root, "StitchZone_Vertical", "Vertical Seam", 0f);
            Debug.LogWarning("The required 28 Oxford StitchPoints were unavailable. Three runtime fallback paths were created.", this);
        }
        leftPath.SetPathVisible(true);
        rightPath.SetPathVisible(true);
        verticalPath.SetPathVisible(true);
        return true;
    }

    private StitchPathZone CreateImportedPath(Transform parent, string name, string display, List<Transform> points)
    {
        GameObject go = new(name);
        go.transform.SetParent(parent, false);
        for (int i = 0; i < points.Count; i++)
            points[i].SetParent(go.transform, true);
        StitchPathZone path = go.AddComponent<StitchPathZone>();
        path.ConfigureExisting(display, points, RequiredCoverage,
            drawThreadLine: false, raisedGuides: true);
        if (timedStitching) path.UseNeutralMarks();
        return path;
    }

    private StitchPathZone CreatePath(Transform parent, string name, string display, float side)
    {
        GameObject go = new(name);
        go.transform.SetParent(parent, false);
        StitchPathZone path = go.AddComponent<StitchPathZone>();
        Bounds bounds = TryGetRendererBounds(upper.transform, out Bounds b) ? b : new Bounds(upper.transform.position, new Vector3(0.4f, 0.12f, 0.4f));
        List<Vector3> positions = new();
        float length = Mathf.Max(0.18f, bounds.size.x * 0.62f);
        float z = bounds.center.z + side * bounds.size.z * 0.16f;
        for (int i = 0; i < PointsPerSeam; i++)
        {
            float t = i / (PointsPerSeam - 1f);
            positions.Add(new Vector3(bounds.center.x - length * 0.5f + length * t, bounds.max.y + 0.008f, z + Mathf.Sin(t * Mathf.PI) * bounds.size.z * 0.06f * side));
        }
        path.Configure(display, positions, RequiredCoverage);
        if (timedStitching) path.UseNeutralMarks();
        return path;
    }

    private void BeginSeam(StitchPathZone path, Stage nextStage)
    {
        if (path == null || path.PointCount == 0)
        {
            machineController?.SetOperating(false);
            Debug.LogError($"Cannot start {nextStage}: its StitchPoint path is empty.", this);
            panel?.ShowHandoff("STITCHING PATH ERROR", $"The {nextStage} path has no usable StitchPoints.",
                IsDerby ? "Check the numbered markers in DERBYSTITCH." : "Confirm that Oxford(1-3)Stitch contains StitchPoint01 through StitchPoint28.");
            return;
        }
        if (snapAnchor != null && activePath != path && path.TryGetPassEndpoints(out Vector3 first, out Vector3 last))
        {
            SnapUpper(GetSeamFeedRotation(first, last), keepPlanarPosition: !IsDerby && activePath != null);
            if (upperGrab != null) upperGripTransformer?.HoldVisiblePose(upperGrab);
            sewingHomePosition = upper.transform.position;
            sewingPlaneY = sewingHomePosition.y;
            sewingHomeRotation = upper.transform.rotation;
            sewingPlaneRotation = sewingHomeRotation;
        }
        activePath = path;
        stage = nextStage;
        leftPath?.SetPathVisible(true);
        rightPath?.SetPathVisible(true);
        verticalPath?.SetPathVisible(true);
        leftPath?.SetActiveGuidance(path == leftPath);
        rightPath?.SetActiveGuidance(path == rightPath);
        verticalPath?.SetActiveGuidance(path == verticalPath);
        path.BeginOrResume();
        seamOffPath = 0;
        seamStartedAt = Time.time;
        nextOffPathTime = Time.time + 0.35f;
        ResetNeedleContactProgress();
        if (timedStitching)
        {
            InterruptTimedFeed();
            timedOffPath.ResetPass();
            timedRedUntil = 0f;
        }
        pointIsRed = false;
        string seamTitle = IsDerby ? $"SEW {path.SeamDisplayName.ToUpperInvariant()} - {path.PointCount} POINTS" :
            nextStage == Stage.SewingLeft
            ? "SEW LEFT PATH - POINTS 01 TO 14"
            : nextStage == Stage.SewingRight
                ? "SEW RIGHT PATH - POINTS 15 TO 23"
                : "SEW VERTICAL PATH - POINTS 24 TO 28";
        panel?.ShowHandoff(seamTitle, "White points are pending, yellow is the next stitch, green is completed, and red means off-path.", "Grip the upper and slide it left/right or forward/back. Press the Right Index Trigger when the yellow point is beneath the highlighted NeedlePoint.");
        session?.RecordEvent("StitchingSeamStarted", path.SeamDisplayName);
    }

    private void RegisterPoint()
    {
        if (activePath == null || !activePath.RegisterActivePoint()) return;
        if (timedStitching) timedValidStitches++;
        machineController?.PulseHaptics();
        machineController?.PlayAcceptedStitchSound();
        session?.RecordEvent("StitchPointCompleted", $"{activePath.SeamDisplayName}: {activePath.CompletedCount}/{activePath.PointCount}.");
        panel?.ShowHandoff(activePath.SeamDisplayName.ToUpperInvariant(), $"Coverage: <b>{activePath.CoveragePercent:0}%</b>\nPoints: {activePath.CompletedCount}/{activePath.PointCount}\nOff-path: {seamOffPath}", activePath.IsComplete ? "Assessing this seam." : "Continue with the next yellow StitchPoint.");
        if (activePath.IsComplete) AssessSeam();
    }

    private void AssessSeam()
    {
        machineController?.SetOperating(false);
        float elapsed = Time.time - seamStartedAt;
        // A complete pass advances the seam. Time/off-path are still scored.
        bool passed = activePath.Coverage >= RequiredCoverage;
        session?.RecordEvent("StitchingSeamAssessed", $"{activePath.SeamDisplayName}: {activePath.CoveragePercent:0}%, off-path {seamOffPath}, {elapsed:0.0}s, passed {passed}.");
        if (!passed) { StartCoroutine(RetrySeam(elapsed)); return; }

        activePath.MarkWholeSeamComplete();
        if (activePath == leftPath)
        {
            session?.RecordEvent("StitchingFirstSeamCompleted", activePath.SeamDisplayName);
            firstSeamTime = elapsed;
            panel?.ShowHandoff(IsDerby ? "OUTER SEAM PASSED" : "LEFT SEAM PASSED",
                $"Coverage: {leftPath.CoveragePercent:0}% | Off-path: {seamOffPath} | Time: {elapsed:0.0}s",
                IsDerby ? "The center seam guide is now active." : "The right seam guide is now active.");
            BeginSeam(rightPath, Stage.SewingRight);
        }
        else if (activePath == rightPath && verticalPath != null)
        {
            session?.RecordEvent("StitchingSecondSeamCompleted", activePath.SeamDisplayName);
            secondSeamTime = elapsed;
            panel?.ShowHandoff("RIGHT SEAM PASSED", $"Coverage: {rightPath.CoveragePercent:0}% | Off-path: {seamOffPath} | Time: {elapsed:0.0}s", "The vertical seam guide is now active.");
            BeginSeam(verticalPath, Stage.SewingVertical);
        }
        else
        {
            if (activePath == rightPath)
            {
                session?.RecordEvent("StitchingSecondSeamCompleted", activePath.SeamDisplayName);
                secondSeamTime = elapsed;
            }
            else
            {
                session?.RecordEvent("StitchingVerticalSeamCompleted", activePath.SeamDisplayName);
                verticalSeamTime = elapsed;
            }
            stage = Stage.Assessment;
            if (timedStitching && activePairUpperIndex + 1 == pairUppers.Count)
                FreezeTimedStitchingClock();
            upperGripTransformer?.SetRotationLocked(false);
            machineController?.SetOperating(false);
            FinalizeStitchVisuals();
            panel?.ShowHandoff("STITCHING ASSESSMENT PASSED", $"Coverage: {AverageSeamCoverage * 100f:0}%\nCorrect order: Yes\nOff-path: {totalOffPath}\nTime: {firstSeamTime + secondSeamTime + verticalSeamTime:0.0}s", upperGrab.isSelected ? "Release Grip to finish the stitched upper." : "Finishing the stitched upper.");
            if (!upperGrab.isSelected) CompleteStitching();
        }
    }

    private float AverageSeamCoverage => verticalPath != null
        ? (leftPath.Coverage + rightPath.Coverage + verticalPath.Coverage) / 3f
        : (leftPath.Coverage + rightPath.Coverage) / 2f;

    private void FinalizeStitchVisuals()
    {
        leftPath?.FinalizeStitches();
        rightPath?.FinalizeStitches();
        verticalPath?.FinalizeStitches();
    }

    private IEnumerator RetrySeam(float elapsed)
    {
        Stage failedStage = stage;
        session?.RegisterStageRetry(
            WorkshopProcess.Stitching,
            $"Retried {activePath.SeamDisplayName} after a failed seam assessment.");
        panel?.ShowHandoff("SEAM ASSESSMENT - RETRY", $"Coverage: {activePath.CoveragePercent:0}% | Off-path: {seamOffPath} | Time: {elapsed:0.0}s", "Only this seam will reset.");
        yield return new WaitForSeconds(1.1f);
        activePath.ResetPath();
        BeginSeam(activePath, failedStage);
    }

    private void CompleteStitching()
    {
        if (stage != Stage.Assessment) return;
        RemoveUpperListener();
        WorkshopTrayItemIdentity sourceIdentity =
            upper.GetComponent<WorkshopTrayItemIdentity>();
        WorkshopShoeSide completedSide = sourceIdentity != null
            ? sourceIdentity.ShoeSide
            : activePairUpperIndex == 0
                ? WorkshopShoeSide.Left
                : WorkshopShoeSide.Right;
        GameObject stitched = usingImportedStitchingPrefab
            ? upper
            : Instantiate(upper, upper.transform.position, upper.transform.rotation, upper.transform.parent);
        if (usingImportedStitchingPrefab && stitchedModelRenderers.Count > 0)
        {
            foreach (Renderer gluedRenderer in gluedUpperRenderers)
                if (gluedRenderer != null) gluedRenderer.enabled = false;
            foreach (Renderer stitchedRenderer in stitchedModelRenderers)
                if (stitchedRenderer != null) stitchedRenderer.enabled = true;
        }
        stitched.name = $"{ShoeLabel}_StitchUpper_{completedSide}";
        Transform copiedPaths = stitched.transform.Find("Stitching Paths");
        if (copiedPaths != null && !usingImportedStitchingPrefab) copiedPaths.gameObject.SetActive(false);
        if (stitched != upper) upper.SetActive(false);
        upper = stitched;
        upperGrab = stitched.GetComponent<XRGrabInteractable>();
        upperBody = stitched.GetComponent<Rigidbody>();
        if (upperBody != null) { upperBody.isKinematic = true; upperBody.useGravity = false; upperBody.detectCollisions = true; }
        if (upperGrab != null) { RefreshGrabColliders(upperGrab, stitched); upperGrab.enabled = true; }
        WorkshopTrayItemIdentity stitchedIdentity =
            stitched.GetComponent<WorkshopTrayItemIdentity>() ??
            stitched.AddComponent<WorkshopTrayItemIdentity>();
        stitchedIdentity.Configure(
            session?.SelectedShoe?.ShoeId,
            completedSide,
            WorkshopTrayItemStage.StitchedUpper);
        WorkshopTrayAccessory trayAccessory =
            stitched.GetComponent<WorkshopTrayAccessory>() ??
            stitched.AddComponent<WorkshopTrayAccessory>();
        trayAccessory.Configure(upperGrab);
        stage = Stage.WaitingForTray;
        constrainWorkpieceToMatte = false;
        FinalizeStitchVisuals();
        stationPreparation?.HideGuides();
        machineController?.SetIndicatorVisible(false);
        if (leftHandGuide != null) leftHandGuide.enabled = false;
        if (rightHandGuide != null) rightHandGuide.enabled = false;
        SetSnapGuide(false, false);
        panel?.ShowHandoff(
            $"{completedSide.ToString().ToUpperInvariant()} UPPER STITCHING COMPLETE",
            "The stitched upper is ready for handoff.",
            "Place it inside the PatternTray. The next upper will unlock after it is collected.");
        session?.RecordEvent(
            activePairUpperIndex == 0
                ? "FirstStitchedUpperReady"
                : "SecondStitchedUpperReady",
            $"Completed stitching for the {completedSide} upper.");
        float averageCoverage = AverageSeamCoverage * 100f;
        float offPathScore = Mathf.Clamp(100f - totalOffPath * 2.5f, 0f, 100f);
        float stitchingScore = averageCoverage * 0.80f + offPathScore * 0.20f;
        accumulatedStitchingScore += stitchingScore;
        completedStitchedUpperCount++;
        UnlockPlayer();
        if (timedStitching)
        {
            timedFinishedUppers.Add(stitched);
            if (completedStitchedUpperCount == pairUppers.Count && !timedSupplyingUppers)
                ReviewTimedStitchingAttempt(skipped: false);
        }
    }

    private void OnProductionItemAccepted(WorkshopTrayItemIdentity item)
    {
        if (stage != Stage.WaitingForTray || item == null ||
            item.Stage != WorkshopTrayItemStage.StitchedUpper ||
            item.gameObject != upper)
        {
            return;
        }

        session?.RecordEvent(
            activePairUpperIndex == 0
                ? "FirstStitchedUpperPlacedInTray"
                : "SecondStitchedUpperPlacedInTray",
            $"The {item.ShoeSide} stitched upper was placed in the PatternTray.");

        if (activePairUpperIndex + 1 < pairUppers.Count)
        {
            activePairUpperIndex++;
            PrepareNextPairUpper();
            return;
        }

        if (timedStitching)
        {
            timedLastUpperCollected = true;
            if (!timedHandoffAuthorized) return;
        }
        FinishPairStitchingHandoff();
    }

    private void PrepareNextPairUpper()
    {
        if (activePairUpperIndex < 0 || activePairUpperIndex >= pairUppers.Count)
            return;

        upper = pairUppers[activePairUpperIndex];
        if (upper == null)
            return;

        usingImportedStitchingPrefab = false;
        gluedUpperRenderers.Clear();
        stitchedModelRenderers.Clear();
        leftPath = null;
        rightPath = null;
        verticalPath = null;
        activePath = null;
        firstSeamTime = 0f;
        secondSeamTime = 0f;
        verticalSeamTime = 0f;
        seamOffPath = 0;
        totalOffPath = 0;
        pointIsRed = false;
        ResetNeedleContactProgress();
        constrainWorkpieceToMatte = false;
        hasSewingHomePose = false;

        if (snapGuideRoot != null)
            Destroy(snapGuideRoot);
        snapGuideRoot = null;
        snapGuideRenderers.Clear();

        ConfigureUpper(GetWorkingUpperName(upper));
        HideAuthoredStitchVisuals();
        CreateUpperMeshPlacementGuide();
        machineController?.Configure(machine, needle, snapAnchor, upper);
        if (timedStitching) machineController?.SetIndicatorVisible(false);
        // The user is already at the sewing station after upper one. Do not
        // require leaving and re-entering SewingMarkplane for the second upper.
        stage = Stage.WaitingForPlacement;
        SetPlayerMarkVisible(false);
        SetSnapGuide(true, false);
        panel?.ShowHandoff(
            "STITCH THE SECOND UPPER",
            "The first stitched upper is secured in the PatternTray.",
            "Take the remaining glued upper from the tray and place it on the sewing Matte.");
        session?.RecordEvent(
            "SecondUpperStitchingReady",
            "Unlocked the second glued upper for stitching.");
    }

    private void FinishPairStitchingHandoff()
    {
        stage = Stage.Complete;
        float finalScore = completedStitchedUpperCount > 0
            ? accumulatedStitchingScore / completedStitchedUpperCount
            : 100f;
        if (!timedStitching)
            session?.ReportStageScore(WorkshopProcess.Stitching, finalScore,
                $"Completed {completedStitchedUpperCount} stitched upper(s); combined score {finalScore:0.0}%.");
        session?.RecordEvent(
            "StitchingWorkflowCompleted",
            $"Both {ShoeLabel} stitched uppers were returned to the PatternTray.");
        ShowLastingTrayHandoff(completedStitchedUpperCount);
    }

    private void ShowLastingTrayHandoff(int requiredUpperCount)
    {
        LastingTrayPlacement lastingZone =
            LastingTrayPlacement.FindLastingStation();
        if (handoffTray == null || lastingZone == null)
        {
            Debug.LogError(
                "Stitching handoff requires PatternTray and LastingTrayPlacement.",
                this);
            panel?.ShowHandoff(
                "LASTING HANDOFF SETUP INCOMPLETE",
                "PatternTray or its Lasting Table placement is missing.",
                "Check LastingTableTrayZone in the Workshop Module scene.");
            return;
        }

        handoffTray.PrepareForNextDelivery();
        lastingZone.ArmForDelivery(handoffTray, requiredUpperCount);
        panel?.ShowHandoff(
            "MOVE BOTH UPPERS TO LASTING",
            $"Both stitched {ShoeLabel} uppers are inside the PatternTray.",
            "Carry the tray to the Lasting Table and release it over the highlighted tray zone.");
    }

    private string GetWorkingUpperName(GameObject candidate)
    {
        WorkshopTrayItemIdentity identity =
            candidate != null
                ? candidate.GetComponent<WorkshopTrayItemIdentity>()
                : null;
        WorkshopShoeSide side = identity != null
            ? identity.ShoeSide
            : WorkshopShoeSide.Unspecified;
        bool stitched = candidate != null &&
            candidate.name.Contains("StitchUpper", StringComparison.OrdinalIgnoreCase);
        return $"{ShoeLabel}_{(stitched ? "StitchUpper" : "GluedUpper")}_{side}";
    }

    private bool IsUpperInsideZone()
    {
        if (upper == null || stitchingZone == null) return false;
        Bounds forgivingZone = stitchingZone.bounds;
        forgivingZone.Expand(new Vector3(0.16f, 0.18f, 0.16f));
        foreach (Renderer r in upper.GetComponentsInChildren<Renderer>(true))
            if (r.enabled && forgivingZone.Intersects(r.bounds)) return true;
        return false;
    }

    private void SetSnapGuide(bool visible, bool rejected, bool accepted = false)
    {
        if (snapGuideRoot == null) return;
        snapGuideRoot.SetActive(visible);
        WorkshopUnguidedAssist.SetGuide(snapGuideRoot, visible);
        if (!visible) return;
        Color color = accepted
            ? new Color(0.1f, 1f, 0.28f, 0.48f)
            : rejected
                ? new Color(1f, 0.15f, 0.1f, 0.52f)
                : new Color(0.1f, 1f, 0.28f, 0.36f);
        foreach (Renderer renderer in snapGuideRenderers)
            if (renderer != null) GluingPatternSlot.SetGuideColor(renderer, color);
    }

    private void LockPlayer(XROrigin origin)
    {
        lockedOrigin = origin;
        Camera cam = origin.Camera != null ? origin.Camera : origin.GetComponentInChildren<Camera>(true);
        if (cam != null) origin.MoveCameraToWorldLocation(new Vector3(playerMark.position.x, cam.transform.position.y, playerMark.position.z));
        disabledProviders.Clear(); providerStates.Clear();
        foreach (Behaviour behaviour in origin.GetComponentsInChildren<Behaviour>(true))
        {
            if (behaviour == null || !IsMoveProvider(behaviour)) continue;
            disabledProviders.Add(behaviour); providerStates.Add(behaviour.enabled); behaviour.enabled = false;
        }
    }

    private void UnlockPlayer()
    {
        machineController?.SetOperating(false);
        for (int i = 0; i < disabledProviders.Count; i++) if (disabledProviders[i] != null) disabledProviders[i].enabled = providerStates[i];
        disabledProviders.Clear(); providerStates.Clear(); lockedOrigin = null;
    }

    private void SetPlayerMarkVisible(bool visible)
    {
        if (playerMark == null) return;
        foreach (Renderer renderer in playerMark.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null) continue;
            renderer.enabled = visible;
            WorkshopUnguidedAssist.SetGuide(renderer, visible);
            if (visible)
                GluingPatternSlot.SetGuideColor(renderer, new Color(0.12f, 1f, 0.28f, 0.42f));
        }
    }

    private static bool IsMoveProvider(Behaviour b)
    {
        for (Type t = b.GetType(); t != null; t = t.BaseType)
            if (t.Name.Contains("MoveProvider", StringComparison.OrdinalIgnoreCase) || t.Name.Contains("TeleportationProvider", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static Collider AddBoundsCollider(GameObject target)
    {
        BoxCollider box = target.AddComponent<BoxCollider>();
        if (!TryGetRendererBounds(target.transform, out Bounds b))
        {
            box.center = Vector3.zero;
            box.size = new Vector3(0.45f, 0.20f, 0.45f);
            return box;
        }
        box.center = target.transform.InverseTransformPoint(b.center);
        Vector3 s = target.transform.lossyScale;
        box.size = new Vector3(
            b.size.x / Mathf.Max(0.0001f, Mathf.Abs(s.x)),
            b.size.y / Mathf.Max(0.0001f, Mathf.Abs(s.y)),
            b.size.z / Mathf.Max(0.0001f, Mathf.Abs(s.z))) + new Vector3(0.035f, 0.025f, 0.035f);
        return box;
    }

    private static void RefreshGrabColliders(XRGrabInteractable grab, GameObject root)
    {
        grab.colliders.Clear();
        Collider rootCollider = root.GetComponent<Collider>();
        if (rootCollider != null && rootCollider.enabled && !rootCollider.isTrigger)
        {
            grab.colliders.Add(rootCollider);
            return;
        }
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            if (c.enabled && !c.isTrigger) grab.colliders.Add(c);
    }

    private void RemoveUpperListener()
    {
        if (upperGrab == null) return;
        upperGrab.selectExited.RemoveListener(OnUpperReleased);
        upperGrab.selectEntered.RemoveListener(OnUpperGrabbed);
    }

    private List<GameObject> FindStitchingUppers()
    {
        List<GameObject> results = new();
        foreach (WorkshopTrayItemIdentity identity in
                 FindObjectsByType<WorkshopTrayItemIdentity>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (identity == null ||
                identity.Stage != WorkshopTrayItemStage.GluedUpper ||
                !identity.gameObject.activeInHierarchy ||
                !string.Equals(identity.ShoeId, session?.SelectedShoe?.ShoeId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            results.Add(identity.gameObject);
        }

        results.Sort((a, b) =>
        {
            WorkshopTrayItemIdentity first =
                a.GetComponent<WorkshopTrayItemIdentity>();
            WorkshopTrayItemIdentity second =
                b.GetComponent<WorkshopTrayItemIdentity>();
            return first.ShoeSide.CompareTo(second.ShoeSide);
        });
        return results;
    }

    private static Transform FindByName(string name)
    {
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (t != null && t.name.Equals(name, StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    private static Transform FindChildContaining(Transform root, string token)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t != root && t.name.Contains(token, StringComparison.OrdinalIgnoreCase)) return t;
        return null;
    }

    private static Transform FindExactChild(Transform root, string childName)
    {
        if (root == null) return null;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            if (child != null && child.name.Equals(childName, StringComparison.OrdinalIgnoreCase))
                return child;
        return null;
    }

    internal static bool TryGetRendererBounds(Transform root, out Bounds bounds)
    {
        bounds = default; bool found = false;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.enabled || r.transform.name.Contains("StitchPoint") || TryGetImportedPointIndex(r.transform.name, out _)) continue;
            if (!found) { bounds = r.bounds; found = true; } else bounds.Encapsulate(r.bounds);
        }
        if (found) return true;

        // Some imported Oxford files contain only meshes named as StitchPoints.
        // Fall back to all visible renderers so the XR grab collider still covers
        // the complete visible object instead of remaining at a tiny root origin.
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.enabled) continue;
            if (!found) { bounds = r.bounds; found = true; } else bounds.Encapsulate(r.bounds);
        }
        return found;
    }
}

internal sealed class SewingUpperGripTransformer : IXRGrabTransformer
{
    private bool needsAnchor = true;
    private bool rotationLocked;
    private Vector3 handsAtAnchor;
    private Quaternion handRotationAtAnchor;
    private Pose upperAtAnchor;
    private readonly List<IXRSelectInteractor> anchoredHands = new(2);

    public bool canProcess => true;
    public void OnLink(XRGrabInteractable grab) { }
    public void OnUnlink(XRGrabInteractable grab) => anchoredHands.Clear();
    public void OnGrab(XRGrabInteractable grab) => RebaseOnNextUpdate();
    public void OnGrabCountChanged(XRGrabInteractable grab, Pose pose, Vector3 scale) =>
        HoldVisiblePose(grab);

    public void RebaseOnNextUpdate() => needsAnchor = true;

    public void HoldVisiblePose(XRGrabInteractable grab)
    {
        // Discard the queued target from the previous hand set. Continue
        // from what the user can actually see, not an old attach transform.
        grab.SetTargetPose(new Pose(grab.transform.position, grab.transform.rotation));
        RebaseOnNextUpdate();
    }

    public void SetRotationLocked(bool locked)
    {
        rotationLocked = locked;
        RebaseOnNextUpdate();
    }

    public void Process(XRGrabInteractable grab, XRInteractionUpdateOrder.UpdatePhase updatePhase,
        ref Pose targetPose, ref Vector3 localScale)
    {
        var hands = grab.interactorsSelecting;
        if (hands.Count == 0)
            return;

        Vector3 center = Vector3.zero;
        bool changed = needsAnchor || hands.Count != anchoredHands.Count;
        for (int i = 0; i < hands.Count; i++)
        {
            center += hands[i].GetAttachTransform(grab).position;
            if (!changed && !ReferenceEquals(hands[i], anchoredHands[i]))
                changed = true;
        }
        center /= hands.Count;

        if (changed)
        {
            // Use the visible pose, including any sewing-mat clamp. Adding
            // or removing a hand only changes the baseline, never the pose.
            upperAtAnchor = new Pose(grab.transform.position, grab.transform.rotation);
            handsAtAnchor = center;
            handRotationAtAnchor = hands[0].GetAttachTransform(grab).rotation;
            anchoredHands.Clear();
            anchoredHands.AddRange(hands);
            needsAnchor = false;
        }

        Quaternion rotation = rotationLocked ? upperAtAnchor.rotation
            : hands[0].GetAttachTransform(grab).rotation *
              Quaternion.Inverse(handRotationAtAnchor) * upperAtAnchor.rotation;
        targetPose = new Pose(upperAtAnchor.position + (center - handsAtAnchor), rotation);
        localScale = grab.transform.localScale;
    }
}

[DisallowMultipleComponent]
public sealed class StitchPathZone : MonoBehaviour
{
    private static readonly Color FinishedStitchColor = new(0.18f, 0.07f, 0.025f, 1f);
    private readonly List<Transform> points = new();
    private readonly List<Renderer> renderers = new();
    private readonly List<Renderer> sourceRenderers = new();
    private readonly List<Material[]> originalMaterials = new();
    private readonly List<Vector3> originalScales = new();
    private LineRenderer threadLine;
    private int activeIndex;
    private int requiredCount;
    private bool pathVisible = true;
    private bool activeGuidance;
    private bool useRaisedGuides;
    private bool neutralMarks;
    public string SeamDisplayName { get; private set; }
    public int PointCount => points.Count;
    public int CompletedCount => Mathf.Min(activeIndex, points.Count);
    public float Coverage => points.Count == 0 ? 0f : CompletedCount / (float)points.Count;
    public float CoveragePercent => Coverage * 100f;
    public bool IsComplete => points.Count > 0 && CompletedCount >= requiredCount;
    public Transform ActivePoint => activeIndex >= 0 && activeIndex < points.Count ? points[activeIndex] : null;

    public float GetActiveContactRadius(float maximum)
    {
        if (ActivePoint == null)
            return maximum;

        float radius = maximum;
        Vector3 current = ActivePoint.position;
        for (int i = Mathf.Max(0, activeIndex - 1); i <= Mathf.Min(points.Count - 1, activeIndex + 1); i++)
        {
            if (i == activeIndex)
                continue;
            Vector3 delta = points[i].position - current;
            float spacing = new Vector2(delta.x, delta.z).magnitude;
            if (spacing > 0.0001f)
                radius = Mathf.Min(radius, spacing * 0.49f);
        }
        return radius;
    }

    public Vector2 GetActivePassAxis()
    {
        if (ActivePoint == null)
            return Vector2.right;
        Vector3 delta = points[Mathf.Min(points.Count - 1, activeIndex + 1)].position -
            points[Mathf.Max(0, activeIndex - 1)].position;
        Vector2 axis = new(delta.x, delta.z);
        return axis.sqrMagnitude > 0.00000001f ? axis.normalized : Vector2.right;
    }

    internal bool IsInsideCurrentFeedSpan(Vector3 needle, float horizontalRadius, float verticalRadius)
    {
        if (activeIndex <= 0 || ActivePoint == null)
            return false;
        Vector3 start = points[activeIndex - 1].position;
        Vector3 end = ActivePoint.position;
        Vector2 edge = new(end.x - start.x, end.z - start.z);
        Vector2 offset = new(needle.x - start.x, needle.z - start.z);
        float projection = edge.sqrMagnitude > 0.00000001f
            ? Mathf.Clamp01(Vector2.Dot(offset, edge) / edge.sqrMagnitude) : 0f;
        return (offset - projection * edge).sqrMagnitude <= horizontalRadius * horizontalRadius &&
               Mathf.Abs(needle.y - Mathf.Lerp(start.y, end.y, projection)) <= verticalRadius;
    }

    public void Configure(string display, IReadOnlyList<Vector3> worldPositions, float requiredCoverage)
    {
        SeamDisplayName = display; requiredCount = Mathf.CeilToInt(worldPositions.Count * requiredCoverage);
        for (int i = 0; i < worldPositions.Count; i++)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"StitchPoint_{i + 1:00}"; go.transform.SetParent(transform, true); go.transform.position = worldPositions[i]; go.transform.localScale = Vector3.one * 0.010f;
            Destroy(go.GetComponent<Collider>());
            Renderer pointRenderer = go.GetComponent<Renderer>();
            points.Add(go.transform);
            renderers.Add(pointRenderer);
            sourceRenderers.Add(null);
            originalMaterials.Add(pointRenderer.sharedMaterials);
            originalScales.Add(go.transform.localScale);
        }
        CreateThreadLine();
        ResetPath();
    }

    public void ConfigureExisting(string display, IReadOnlyList<Transform> existingPoints,
        float requiredCoverage, bool drawThreadLine = true, bool raisedGuides = false)
    {
        SeamDisplayName = display;
        useRaisedGuides = raisedGuides;
        requiredCount = Mathf.CeilToInt(existingPoints.Count * requiredCoverage);
        for (int i = 0; i < existingPoints.Count; i++)
        {
            Transform point = existingPoints[i];
            if (point == null) continue;
            Renderer sourceRenderer = point.GetComponent<Renderer>() ?? point.GetComponentInChildren<Renderer>(true);
            Material[] sourceMaterials = sourceRenderer != null ? sourceRenderer.sharedMaterials : Array.Empty<Material>();
            if (sourceRenderer != null) sourceRenderer.enabled = false;
            MeshFilter sourceFilter = sourceRenderer != null
                ? sourceRenderer.GetComponent<MeshFilter>()
                : point.GetComponent<MeshFilter>();
            GameObject visual;
            Renderer guideRenderer;
            if (sourceFilter != null && sourceFilter.sharedMesh != null)
            {
                visual = new GameObject($"{point.name}_MeshGuide");
                MeshFilter guideFilter = visual.AddComponent<MeshFilter>();
                guideFilter.sharedMesh = sourceFilter.sharedMesh;
                guideRenderer = visual.AddComponent<MeshRenderer>();
                Transform sourceTransform = sourceFilter.transform;
                visual.transform.SetParent(sourceTransform.parent, false);
                visual.transform.localPosition = sourceTransform.localPosition;
                visual.transform.localRotation = sourceTransform.localRotation;
                visual.transform.localScale = sourceTransform.localScale;
            }
            else
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                visual.name = $"{point.name}_FallbackGuide";
                visual.transform.SetParent(point.parent, true);
                visual.transform.SetPositionAndRotation(point.position, point.rotation);
                visual.transform.localScale = Vector3.one * 0.008f;
                Destroy(visual.GetComponent<Collider>());
                guideRenderer = visual.GetComponent<Renderer>();
            }
            Shader guideShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            guideRenderer.sharedMaterial = new Material(guideShader);
            if (guideRenderer.sharedMaterial.HasProperty("_Cull"))
                guideRenderer.sharedMaterial.SetFloat("_Cull", 0f);

            if (raisedGuides)
            {
                if (sourceFilter != null && sourceFilter.sharedMesh != null)
                    SizeRaisedGuide(visual.transform, sourceFilter.sharedMesh.bounds.size);
                visual.transform.position += Vector3.up * 0.005f;
            }

            // Raised overlays are visual only: the needle still targets the
            // original authored point, not the elevated guide.
            points.Add(raisedGuides ? point : visual.transform);
            renderers.Add(guideRenderer);
            sourceRenderers.Add(sourceRenderer);
            originalMaterials.Add(sourceRenderer != null ? sourceMaterials : guideRenderer.sharedMaterials);
            originalScales.Add(visual.transform.localScale);
        }
        requiredCount = Mathf.CeilToInt(points.Count * requiredCoverage);
        if (drawThreadLine)
            CreateThreadLine();
        ResetPath();
    }

    private static void SizeRaisedGuide(Transform guide, Vector3 meshSize)
    {
        const float growth = 1.20f;
        const float minimumThickness = 0.0032f;
        Vector3 scale = guide.localScale;
        Vector3 worldSize = Vector3.Scale(meshSize, guide.lossyScale);
        for (int axis = 0; axis < 3; axis++)
        {
            float size = Mathf.Abs(worldSize[axis]);
            scale[axis] *= size > 0.000001f
                ? Mathf.Max(growth, minimumThickness / size)
                : growth;
        }
        guide.localScale = scale;
    }

    public bool TryGetPassEndpoints(out Vector3 first, out Vector3 last)
    {
        first = points.Count > 0 ? points[0].position : Vector3.zero;
        last = points.Count > 1 ? points[^1].position : first;
        return points.Count > 1;
    }

    private void CreateThreadLine()
    {
        GameObject line = new($"{SeamDisplayName} - Tracing Thread Line"); line.transform.SetParent(transform, false);
        threadLine = line.AddComponent<LineRenderer>();
        threadLine.useWorldSpace = false;
        threadLine.startWidth = 0.0045f;
        threadLine.endWidth = 0.0045f;
        threadLine.numCornerVertices = 5;
        threadLine.numCapVertices = 5;
        threadLine.textureMode = LineTextureMode.Stretch;
        threadLine.alignment = LineAlignment.View;
        threadLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        threadLine.receiveShadows = false;
        threadLine.positionCount = 0;
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        threadLine.material = new Material(shader); threadLine.startColor = new Color(0.12f, 1f, 0.24f, 1f); threadLine.endColor = threadLine.startColor;
    }

    public void BeginOrResume() { pathVisible = true; activeGuidance = true; RefreshPointVisibility(); RefreshGuideColors(); }
    public void SetActiveGuidance(bool active) { activeGuidance = active; RefreshPointVisibility(); RefreshGuideColors(); }
    public void RefreshProgressVisuals(bool isActivePath)
    {
        pathVisible = true;
        activeGuidance = isActivePath && !IsComplete;
        UpdateLine();
        RefreshPointVisibility();
        RefreshGuideColors();
    }
    public bool RegisterActivePoint()
    {
        if (ActivePoint == null || IsComplete) return false;
        RestorePointScale(activeIndex);
        SetColor(activeIndex, CompletedColor);
        activeIndex++;
        UpdateLine();
        RefreshPointVisibility();
        RefreshGuideColors();
        return true;
    }
    public void UpdateActivePointPulse()
    {
        if (ActivePoint == null || activeIndex < 0 || activeIndex >= originalScales.Count) return;
        float pulse = 1f + (Mathf.Sin(Time.time * 6f) * 0.5f + 0.5f) * 0.16f;
        if (renderers[activeIndex] != null)
            renderers[activeIndex].transform.localScale = originalScales[activeIndex] * pulse;
    }
    internal void UseNeutralMarks()
    {
        neutralMarks = true;
        RefreshGuideColors();
    }
    public void ShowActivePointError() { if (ActivePoint != null) SetColor(activeIndex, new Color(1f, 0.12f, 0.08f, 0.72f)); }
    public void RestoreActivePointColor() { RefreshGuideColors(); }
    public void MarkWholeSeamComplete() { activeGuidance = false; RefreshPointVisibility(); RefreshGuideColors(); }
    public void HideAllGuides()
    {
        pathVisible = false;
        activeGuidance = false;
        for (int i = 0; i < renderers.Count; i++)
            if (renderers[i] != null) renderers[i].enabled = false;
        for (int i = 0; i < sourceRenderers.Count; i++)
            if (sourceRenderers[i] != null) sourceRenderers[i].enabled = false;
        if (threadLine != null) threadLine.enabled = false;
    }
    public void FinalizeStitches()
    {
        pathVisible = false;
        activeGuidance = false;
        for (int i = 0; i < renderers.Count; i++)
            if (renderers[i] != null) renderers[i].enabled = false;
        for (int i = 0; i < sourceRenderers.Count; i++)
        {
            Renderer source = sourceRenderers[i];
            if (source == null) continue;
            if (i < originalMaterials.Count && originalMaterials[i] != null)
                source.sharedMaterials = originalMaterials[i];
            ApplyFinishedStitchColor(source);
            // Bonding keeps Derby's authored marker objects inactive. At
            // completion they become visual stitches, not physics targets.
            if (!source.gameObject.activeInHierarchy)
            {
                for (Transform marker = source.transform; marker != null && marker != transform;
                     marker = marker.parent)
                {
                    foreach (Collider collider in marker.GetComponentsInChildren<Collider>(true))
                        collider.enabled = false;
                    marker.gameObject.SetActive(true);
                }
            }
            source.enabled = true;
        }
        if (threadLine != null)
        {
            threadLine.positionCount = 0;
            threadLine.enabled = false;
        }
    }
    public void ResetPath() { activeIndex = 0; activeGuidance = false; for (int i = 0; i < renderers.Count; i++) RestorePointScale(i); if (threadLine != null) threadLine.positionCount = 0; RefreshPointVisibility(); RefreshGuideColors(); }
    public void RestoreOriginalAppearance()
    {
        for (int i = 0; i < renderers.Count; i++)
        {
            if (renderers[i] == null) continue;
            Renderer source = i < sourceRenderers.Count ? sourceRenderers[i] : null;
            if (source != null)
            {
                if (i < originalMaterials.Count && originalMaterials[i] != null)
                    source.sharedMaterials = originalMaterials[i];
                source.enabled = true;
                renderers[i].enabled = false;
            }
            else if (i < originalMaterials.Count && originalMaterials[i] != null)
            {
                renderers[i].sharedMaterials = originalMaterials[i];
                renderers[i].enabled = true;
            }
            RestorePointScale(i);
        }
    }
    public void SetPathVisible(bool visible) { pathVisible = visible; RefreshPointVisibility(); if (threadLine != null) threadLine.enabled = visible; }
    private void RefreshPointVisibility()
    {
        for (int i = 0; i < renderers.Count; i++)
            if (renderers[i] != null)
                renderers[i].enabled = pathVisible;
    }
    private static readonly Color PendingColor = new(1f, 1f, 1f, 0.30f);
    private static readonly Color NextColor = new(1f, 0.72f, 0.10f, 0.92f);
    private static readonly Color CompletedColor = new(0.1f, 1f, 0.28f, 0.62f);
    private void RefreshGuideColors()
    {
        Color pending = useRaisedGuides ? new Color(1f, 1f, 1f, 0.78f) : PendingColor;
        Color next = useRaisedGuides ? new Color(1f, 0.82f, 0.14f, 1f) : NextColor;
        for (int i = 0; i < renderers.Count; i++)
        {
            if (i < activeIndex) SetColor(i, neutralMarks ? FinishedStitchColor : CompletedColor);
            else if (!neutralMarks && activeGuidance && i == activeIndex && !IsComplete) SetColor(i, next);
            else SetColor(i, neutralMarks ? new Color(0.88f, 0.87f, 0.84f, 0.85f) : pending);
        }
    }
    private static void ApplyFinishedStitchColor(Renderer source)
    {
        Material[] materials = source.materials;
        foreach (Material material in materials)
        {
            if (material == null) continue;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", FinishedStitchColor);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", FinishedStitchColor);
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 0f);
            if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 1f);
            material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
        }
    }
    private void UpdateLine()
    {
        if (threadLine == null || CompletedCount <= 0)
        {
            if (threadLine != null) threadLine.positionCount = 0;
            return;
        }
        if (CompletedCount == 1)
        {
            Vector3 first = transform.InverseTransformPoint(points[0].position);
            Vector3 direction = points.Count > 1
                ? (transform.InverseTransformPoint(points[1].position) - first).normalized
                : Vector3.right;
            if (direction.sqrMagnitude < 0.001f) direction = Vector3.right;
            threadLine.positionCount = 2;
            threadLine.SetPosition(0, first - direction * 0.004f);
            threadLine.SetPosition(1, first + direction * 0.004f);
            return;
        }
        List<Vector3> completed = new(CompletedCount);
        for (int i = 0; i < CompletedCount; i++)
            completed.Add(transform.InverseTransformPoint(points[i].position));

        if (completed.Count == 2)
        {
            threadLine.positionCount = 2;
            threadLine.SetPositions(completed.ToArray());
            return;
        }

        const int samplesPerSegment = 6;
        List<Vector3> smooth = new((completed.Count - 1) * samplesPerSegment + 1);
        for (int segment = 0; segment < completed.Count - 1; segment++)
        {
            Vector3 p0 = completed[Mathf.Max(0, segment - 1)];
            Vector3 p1 = completed[segment];
            Vector3 p2 = completed[segment + 1];
            Vector3 p3 = completed[Mathf.Min(completed.Count - 1, segment + 2)];
            for (int sample = 0; sample < samplesPerSegment; sample++)
            {
                float t = sample / (float)samplesPerSegment;
                smooth.Add(CatmullRom(p0, p1, p2, p3, t));
            }
        }
        smooth.Add(completed[^1]);
        threadLine.positionCount = smooth.Count;
        threadLine.SetPositions(smooth.ToArray());
    }

    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * ((2f * p1) +
                       (-p0 + p2) * t +
                       (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                       (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }
    private void RestorePointScale(int index)
    {
        if (index >= 0 && index < renderers.Count && index < originalScales.Count && renderers[index] != null)
            renderers[index].transform.localScale = originalScales[index];
    }
    private void SetColor(int i, Color c) { if (i >= 0 && i < renderers.Count && renderers[i] != null) GluingPatternSlot.SetGuideColor(renderers[i], c); }
}

[DisallowMultipleComponent]
public sealed class SewingMachineController : MonoBehaviour
{
    private const float NeedleStrokeMeters = 0.004f;
    private Transform needle; private Vector3 needleRestWorldPosition; private Quaternion needleRestWorldRotation; private Transform contactPoint; private Renderer needleIndicator; private Vector3 needleIndicatorBaseScale; private SewingNeedleContactSensor sensor; private InputAction triggerAction; private AudioSource audioSource; private AudioSource stitchFeedbackSource; private AudioClip acceptedStitchClip; private bool operating;
    public bool TriggerHeld
    {
        get
        {
            if (triggerAction != null && triggerAction.IsPressed()) return true;
            UnityEngine.XR.InputDevice rightHand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightHand.isValid && rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool pressed) && pressed)
                return true;
            return rightHand.isValid &&
                   rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float amount) &&
                   amount >= 0.55f;
        }
    }
    public bool NeedleTouchingUpper => sensor != null && sensor.IsTouchingWorkpiece;
    public Vector3 NeedleContactPosition => contactPoint != null ? contactPoint.position : transform.position;

    public void Configure(Transform machine, Transform needleTransform, Transform anchor, GameObject upper)
    {
        needle = needleTransform;
        if (needle != null)
        {
            needleRestWorldPosition = needle.position;
            needleRestWorldRotation = needle.rotation;
        }
        Transform parent = needle != null ? needle : machine;
        GameObject go = new("NeedleContactPoint"); contactPoint = go.transform; contactPoint.SetParent(parent, true);
        if (needle != null && SewingWorkflowManager.TryGetRendererBounds(needle, out Bounds needleBounds))
            contactPoint.position = new Vector3(needleBounds.center.x, needleBounds.min.y, needleBounds.center.z);
        else
            contactPoint.position = needle != null ? needle.position : anchor.position + Vector3.up * 0.035f;
        contactPoint.rotation = Quaternion.identity;
        Vector3 s = parent.lossyScale; contactPoint.localScale = new Vector3(1f / Mathf.Max(0.0001f, Mathf.Abs(s.x)), 1f / Mathf.Max(0.0001f, Mathf.Abs(s.y)), 1f / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
        SphereCollider trigger = go.AddComponent<SphereCollider>(); trigger.isTrigger = true; trigger.radius = 0.045f; sensor = go.AddComponent<SewingNeedleContactSensor>(); sensor.Configure(upper, trigger);
        GameObject indicator = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        indicator.name = "NeedlePoint Focus Indicator";
        indicator.transform.SetParent(contactPoint, false);
        indicator.transform.localPosition = Vector3.zero;
        indicator.transform.localScale = Vector3.one * 0.012f;
        needleIndicatorBaseScale = indicator.transform.localScale;
        Destroy(indicator.GetComponent<Collider>());
        needleIndicator = indicator.GetComponent<Renderer>();
        SetIndicatorColor(new Color(1f, 0.72f, 0.10f, 0.82f));

        triggerAction = new InputAction("Operate Sewing Machine", InputActionType.Button);
        triggerAction.AddBinding("<XRController>{RightHand}/triggerPressed");
        triggerAction.AddBinding("<XRController>{RightHand}/trigger");
        triggerAction.Enable();
        Transform audioRoot = machine.Find("Sewing Runtime Audio");
        if (audioRoot == null)
        {
            audioRoot = new GameObject("Sewing Runtime Audio").transform;
            audioRoot.SetParent(machine, false);
            audioRoot.position = contactPoint.position;
        }
        audioSource = audioRoot.GetComponent<AudioSource>();
        if (audioSource == null) audioSource = audioRoot.gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = true;
        audioSource.spatialBlend = 0.55f;
        WorkshopSettingsMenu.SetLoopVolume(audioSource, 0.38f);
        audioSource.minDistance = 0.4f;
        audioSource.maxDistance = 8f;
        audioSource.dopplerLevel = 0f;
        audioSource.clip = CreateMachineClip();

        AudioSource[] runtimeSources = audioRoot.GetComponents<AudioSource>();
        stitchFeedbackSource = runtimeSources.Length > 1
            ? runtimeSources[1]
            : audioRoot.gameObject.AddComponent<AudioSource>();
        stitchFeedbackSource.playOnAwake = false;
        stitchFeedbackSource.loop = false;
        stitchFeedbackSource.spatialBlend = 0.55f;
        stitchFeedbackSource.volume = 0.60f;
        stitchFeedbackSource.minDistance = 0.4f;
        stitchFeedbackSource.maxDistance = 8f;
        stitchFeedbackSource.dopplerLevel = 0f;
        acceptedStitchClip = CreateAcceptedStitchClip();
    }

    public void SetOperating(bool value)
    {
        UpdateIndicatorPulse();
        if (operating == value) { if (operating) AnimateNeedle(); return; }
        operating = value;
        if (operating) { if (!audioSource.isPlaying) audioSource.Play(); }
        else { if (audioSource != null && audioSource.isPlaying) audioSource.Stop(); RestoreNeedle(); }
    }
    public void SetWorkpiece(GameObject workpiece) { sensor?.SetWorkpiece(workpiece); }
    public void SetIndicatorColor(Color color) { if (needleIndicator != null) GluingPatternSlot.SetGuideColor(needleIndicator, color); }
    public void SetIndicatorVisible(bool visible) { if (needleIndicator != null) needleIndicator.enabled = visible; }
    public void PulseHaptics() { Pulse(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand)); Pulse(InputDevices.GetDeviceAtXRNode(XRNode.RightHand)); }
    public void PlayAcceptedStitchSound()
    {
        if (stitchFeedbackSource != null && acceptedStitchClip != null)
            stitchFeedbackSource.PlayOneShot(acceptedStitchClip, WorkshopSettingsMenu.EffectGain);
    }
    public void Shutdown() { SetOperating(false); if (stitchFeedbackSource != null) stitchFeedbackSource.Stop(); triggerAction?.Disable(); triggerAction?.Dispose(); triggerAction = null; }
    private void OnDestroy() => Shutdown();
    private void AnimateNeedle()
    {
        if (needle == null) return;
        float downStroke = (Mathf.Sin(Time.time * Mathf.PI * 12f) * 0.5f + 0.5f) * NeedleStrokeMeters;
        needle.SetPositionAndRotation(
            needleRestWorldPosition + Vector3.down * downStroke,
            needleRestWorldRotation);
    }
    private void RestoreNeedle()
    {
        if (needle != null)
            needle.SetPositionAndRotation(needleRestWorldPosition, needleRestWorldRotation);
    }
    private void UpdateIndicatorPulse()
    {
        if (needleIndicator == null) return;
        float pulse = 1f + (Mathf.Sin(Time.time * 5.5f) * 0.5f + 0.5f) * 0.24f;
        needleIndicator.transform.localScale = needleIndicatorBaseScale * pulse;
    }
    private static void Pulse(UnityEngine.XR.InputDevice d) { if (d.isValid && d.TryGetHapticCapabilities(out HapticCapabilities c) && c.supportsImpulse) d.SendHapticImpulse(0u, 0.18f, 0.035f); }
    private static AudioClip CreateMachineClip()
    {
        const int rate = 22050, count = rate / 4; float[] samples = new float[count];
        for (int i = 0; i < count; i++) samples[i] = Mathf.Sin(i * Mathf.PI * 2f * 90f / rate) * 0.055f + (i % 1102 < 70 ? 0.24f : 0f);
        AudioClip clip = AudioClip.Create("Runtime Sewing Machine", count, 1, rate, false); clip.SetData(samples, 0); return clip;
    }
    private static AudioClip CreateAcceptedStitchClip()
    {
        const int rate = 22050;
        int count = rate / 12;
        float[] samples = new float[count];
        for (int i = 0; i < count; i++)
        {
            float envelope = 1f - i / (float)count;
            float highClick = Mathf.Sin(i * Mathf.PI * 2f * 700f / rate) * 0.22f;
            float lowClick = Mathf.Sin(i * Mathf.PI * 2f * 180f / rate) * 0.10f;
            samples[i] = (highClick + lowClick) * envelope;
        }
        AudioClip clip = AudioClip.Create("Accepted Stitch", count, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}

[DisallowMultipleComponent]
public sealed class SewingNeedleContactSensor : MonoBehaviour
{
    private GameObject target; private Collider trigger;
    public bool IsTouchingWorkpiece
    {
        get
        {
            if (target == null || trigger == null || !trigger.enabled) return false;
            foreach (Collider c in target.GetComponentsInChildren<Collider>(true)) if (c != null && c.enabled && !c.isTrigger && trigger.bounds.Intersects(c.bounds)) return true;
            return false;
        }
    }
    public void Configure(GameObject workpiece, Collider contactTrigger) { target = workpiece; trigger = contactTrigger; }
    public void SetWorkpiece(GameObject workpiece) { target = workpiece; }
}

[DisallowMultipleComponent]
public sealed class SewingPlayerLockZone : MonoBehaviour
{
    private SewingWorkflowManager owner;
    public void Configure(SewingWorkflowManager value) => owner = value;
    private void OnTriggerEnter(Collider other) => TryEnter(other);
    private void OnTriggerStay(Collider other) => TryEnter(other);
    private void TryEnter(Collider other) { XROrigin origin = other.GetComponentInParent<XROrigin>(); if (origin != null) owner?.EnterPlayerStation(origin); }
}
