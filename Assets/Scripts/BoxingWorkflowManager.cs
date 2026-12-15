using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Guided packaging flow used after finishing.
/// Uses authored transform poses instead of cloth simulation.
/// </summary>
public sealed class BoxingWorkflowManager : MonoBehaviour
{
    private enum Stage
    {
        Dormant,
        ParkShoes,
        MoveBox,
        RemoveLid,
        PlaceTissue,
        PlaceShoe,
        FoldTissue,
        FoldingTissue,
        CloseLid,
        Complete
    }

    private static readonly Vector3 BoxingBoxPosition = new(-11.488f, 1.673f, -18.529f);
    private static readonly Quaternion BoxingBoxRotation = Quaternion.Euler(0f, 270f, 0f);

    // Temporary display/parking positions used after finishing and before the
    // shoebox moves into the centre of the station.
    private static readonly Vector3 LeftShoeParkingLocalPosition = new(-0.4650002f, 0.006399989f, -0.2529907f);
    private static readonly Quaternion LeftShoeParkingLocalRotation = Quaternion.Euler(0f, 180f, 0f);
    private static readonly Vector3 RightShoeParkingLocalPosition = new(-0.465f, 0.006399989f, -0.073f);
    private static readonly Quaternion RightShoeParkingLocalRotation = Quaternion.Euler(0f, 180f, 0f);

    private static readonly Vector3 TissueRootOpenLocalPosition = new(0.06117022f, -0.3425305f, -0.1346563f);
    private static readonly Quaternion TissueRootOpenLocalRotation = Quaternion.Euler(0f, 0.422f, 0f);
    private static readonly Vector3 TissueBottomOpenLocalPosition = new(-0.0898f, 0.466f, 0f);
    private static readonly Quaternion TissueBottomOpenLocalRotation = Quaternion.Euler(-89.98f, 0f, 0f);
    private static readonly Vector3 TissueSideOpenLocalPosition = new(-0.085f, 1.3521f, -1.459f);
    private static readonly Quaternion TissueSideOpenLocalRotation = Quaternion.identity;
    private static readonly Vector3 TissueTopOpenLocalPosition = new(-0.07f, 3.117f, -2.8f);
    private static readonly Quaternion TissueTopOpenLocalRotation = Quaternion.Euler(-235.072f, 1.220993f, 0.4219971f);
    private static readonly Vector3 TissueTopClosedLocalPosition = new(-0.09f, 2.12f, 0.108f);
    private static readonly Quaternion TissueTopClosedLocalRotation = Quaternion.Euler(-94.779f, 179.974f, 180.026f);

    // Authored inside-box poses. These values are local to Shoe Box, not the
    // Finishing parent used by the shoes while they are parked on the table.
    private static readonly Vector3 LeftShoeBoxLocalPosition = new(0.18f, 0.64f, -0.87f);
    private static readonly Quaternion LeftShoeBoxLocalRotation = Quaternion.Euler(-90f, 180f, 0f);
    private static readonly Vector3 RightShoeBoxLocalPosition = new(-0.23f, 0.87f, 1.03f);
    private static readonly Quaternion RightShoeBoxLocalRotation = Quaternion.Euler(-90f, 180f, 180f);

    private const float TissueNearGripPadding = 0.06f;
    private const float TissueCloseDuration = 0.9f;

    [SerializeField] private float tissuePlacementTolerance = 0.16f;
    [SerializeField] private float shoePlacementTolerance = 0.15f;
    [SerializeField] private float shoeParkingTolerance = 0.30f;
    [SerializeField] private float lidPlacementTolerance = 0.16f;

    private WorkshopSessionManager session;
    private CuttingAssessmentPanel panel;
    private Stage stage;

    private Transform shoeBox;
    private Transform boxLid;
    private Transform tissueRoot;
    private Transform tissueBottom;
    private Transform tissueSide;
    private Transform tissueTop;
    private Transform tissuePickup;
    private Transform leftShoe;
    private Transform rightShoe;

    private XRGrabInteractable boxGrab;
    private XRGrabInteractable tissuePickupGrab;
    private XRGrabInteractable shoeGrab;
    private XRGrabInteractable rightShoeGrab;
    private XRGrabInteractable tissueTopGrab;
    private XRGrabInteractable lidGrab;

    private GameObject tissuePlacementHighlight;
    private GameObject shoePlacementHighlight;
    private GameObject rightShoePlacementHighlight;
    private GameObject leftShoeParkingHighlight;
    private GameObject rightShoeParkingHighlight;
    private GameObject tissueTopHighlight;
    private GameObject lidPlacementHighlight;
    private GameObject boxPlacementHighlight;
    private GameObject tissueFoldTarget;
    private GameObject tissueGripCue;

    private Vector3 boxTargetPosition;
    private Quaternion boxTargetRotation;
    private Vector3 lidClosedLocalPosition;
    private Quaternion lidClosedLocalRotation;
    private Vector3 lidStartCenter;
    private bool useTrayHandoff;
    private Transform tissueDragHandle;
    private BoxCollider tissueGripCollider;
    private XRBaseInputInteractor[] tissueHandInteractors;
    private bool started;
    private bool leftShoeParked;
    private bool rightShoeParked;
    private bool requiresRightShoeParking;
    private bool leftShoeBoxed;
    private bool rightShoeBoxed;
    private bool placingRightShoe;
    private bool lidWasGrabbed;
    private bool overallAssessmentOpened;
    private FinishingBoxingWorkflowManager finishingController;
    private List<FinishingBoxingWorkflowManager.FinishingRetryPose> boxingRetryPoses;
    private bool AssessmentPaused => WorkshopSettingsMenu.IsOpen ||
        (finishingController != null && finishingController.FinishingCheckpointOpen);
    internal bool CanResetBoxingAttempt => boxingRetryPoses != null;

    public void Begin(
        WorkshopSessionManager owner,
        Transform finishedLeftShoe,
        CuttingAssessmentPanel assistantPanel,
        Transform finishedRightShoe = null)
    {
        if (started)
            return;

        session = owner;
        panel = assistantPanel ?? CuttingAssessmentPanel.Create();
        leftShoe = finishedLeftShoe;
        ResolveSceneReferences();
        if (finishedRightShoe != null)
            rightShoe = finishedRightShoe;
        if (!ValidateSetup())
            return;

        finishingController = GetComponent<FinishingBoxingWorkflowManager>();
        if (!WorkshopGuidanceMode.IsGuided && boxingRetryPoses == null)
        {
            boxingRetryPoses = new List<FinishingBoxingWorkflowManager.FinishingRetryPose>();
            foreach (Transform item in new[] { shoeBox, boxLid, tissueRoot, tissueBottom, tissueSide, tissueTop, tissuePickup })
                if (item != null) boxingRetryPoses.Add(new FinishingBoxingWorkflowManager.FinishingRetryPose(item));
        }
        started = true;
        tissueRoot.gameObject.SetActive(false);
        lidClosedLocalPosition = boxLid.localPosition;
        lidClosedLocalRotation = boxLid.localRotation;
        useTrayHandoff = finishedRightShoe != null;
        if (useTrayHandoff)
        {
            requiresRightShoeParking = true;
            if (leftShoe.TryGetComponent(out XRGrabInteractable leftGrab)) leftGrab.enabled = false;
            if (rightShoe.TryGetComponent(out XRGrabInteractable rightGrab)) rightGrab.enabled = false;
            session?.RecordEvent("BoxingShoesParked", "Both finished shoes are on the Pattern Tray.");
            BeginBoxPlacement();
        }
        else
            BeginShoeParking();
    }

    private void Update()
    {
        if (AssessmentPaused) return;
        switch (stage)
        {
            case Stage.ParkShoes:
                UpdateShoeParking();
                break;
            case Stage.FoldTissue:
                TryCloseRangeTissueGrip();
                break;
        }
    }

    private void BeginShoeParking()
    {
        leftShoeParked = false;
        requiresRightShoeParking = rightShoe != null && rightShoe.gameObject.activeInHierarchy;
        rightShoeParked = !requiresRightShoeParking;

        shoeGrab = ConfigureGrab(leftShoe.gameObject);
        CreateParkingHighlight(
            ref leftShoeParkingHighlight,
            leftShoe,
            "Oxford Finishing Shoe Left Parking Guide",
            LeftShoeParkingLocalPosition,
            LeftShoeParkingLocalRotation);
        SetHighlight(leftShoeParkingHighlight, true);

        if (requiresRightShoeParking)
        {
            rightShoeGrab = ConfigureGrab(rightShoe.gameObject);
            CreateParkingHighlight(
                ref rightShoeParkingHighlight,
                rightShoe,
                "Oxford Finishing Shoe Right Parking Guide",
                RightShoeParkingLocalPosition,
                RightShoeParkingLocalRotation);
            SetHighlight(rightShoeParkingHighlight, true);
        }

        stage = Stage.ParkShoes;
        Show(
            "FINISHING: MOVE THE SHOE ASIDE",
            requiresRightShoeParking
                ? "Place both finished shoes on their green side guides."
                : "Place OxfordFinishingShoeLeft on the green side guide.",
            "Grab and release the finished shoe over its guide. The shoebox will move to the centre only after placement is complete.");
    }

    private void UpdateShoeParking()
    {
        if (!leftShoeParked && leftShoe != null && !IsHeld(leftShoe))
        {
            leftShoeParked = TryParkShoe(
                leftShoe,
                shoeGrab,
                leftShoeParkingHighlight);
        }

        if (requiresRightShoeParking && !rightShoeParked && rightShoe != null && !IsHeld(rightShoe))
        {
            rightShoeParked = TryParkShoe(
                rightShoe,
                rightShoeGrab,
                rightShoeParkingHighlight);
        }

        if (!leftShoeParked || !rightShoeParked)
            return;

        session?.RecordEvent("BoxingShoesParked", "All required shoes are on their parking guides.");
        BeginBoxPlacement();
    }

    private bool TryParkShoe(
        Transform shoe,
        XRGrabInteractable grab,
        GameObject highlight)
    {
        if (shoe == null || highlight == null)
            return false;

        Bounds shoeBounds = GetRendererBounds(shoe.GetComponentsInChildren<Renderer>(true));
        Bounds guideBounds = GetRendererBounds(highlight.GetComponentsInChildren<Renderer>(true));
        guideBounds.Expand(0.12f);
        if (!guideBounds.Intersects(shoeBounds) &&
            Vector3.Distance(shoe.position, highlight.transform.position) > shoeParkingTolerance)
        {
            return false;
        }

        // The authored parking poses are local to the Finishing parent. Snap
        // using the guide's parent/local pose so the shoe and guide land in
        // exactly the same authored position even when the station is moved.
        Transform parkingParent = highlight.transform.parent;
        Vector3 shoeLocalScale = shoe.localScale;
        shoe.SetParent(parkingParent, false);
        shoe.localPosition = highlight.transform.localPosition;
        shoe.localRotation = highlight.transform.localRotation;
        shoe.localScale = shoeLocalScale;
        SetBodyStationary(shoe.gameObject);
        if (grab != null)
            grab.enabled = false;
        SetHighlight(highlight, false);
        return true;
    }

    private void ResolveSceneReferences()
    {
        shoeBox = FindTransform("Shoe Box");
        boxLid = FindDescendant(shoeBox, "Lid");
        tissueRoot = FindDescendant(shoeBox, "TissuePaperIN") ?? FindDescendant(shoeBox, "TissuePaper");
        tissueBottom = FindDescendant(tissueRoot, "TissueBottom");
        tissueSide = FindDescendant(tissueRoot, "TissueSide");
        tissueTop = FindDescendant(tissueRoot, "TissueTop");
        tissuePickup = FindRootTransform("TissuePaperMaterials");
        rightShoe = FindTransform("OxfordFinishingShoeRight");
    }

    private bool ValidateSetup()
    {
        Transform missing = shoeBox == null ? shoeBox :
            boxLid == null ? boxLid :
            tissueRoot == null ? tissueRoot :
            tissueBottom == null ? tissueBottom :
            tissueSide == null ? tissueSide :
            tissueTop == null ? tissueTop :
            tissuePickup == null ? tissuePickup :
            leftShoe;

        if (shoeBox != null && boxLid != null && tissueRoot != null &&
            tissueBottom != null && tissueSide != null && tissueTop != null &&
            tissuePickup != null && leftShoe != null)
            return true;

        string missingName = shoeBox == null ? "Shoe Box" :
            boxLid == null ? "Shoe Box/Lid" :
            tissueRoot == null ? "Shoe Box/TissuePaperIN" :
            tissueBottom == null ? "TissueBottom" :
            tissueSide == null ? "TissueSide" :
            tissueTop == null ? "TissueTop" :
            tissuePickup == null ? "TissuePaperMaterials" :
            "OxfordFinishingShoeLeft";
        Debug.LogError("Boxing workflow is missing " + missingName + ".", this);
        panel?.ShowHandoff("BOXING SETUP INCOMPLETE", "Missing object: " + missingName, "Check the saved Workshop Module hierarchy.");
        return false;
    }

    private void BeginBoxPlacement()
    {
        Transform target = FindTransform("BoxingTableBoxPlacement");
        boxTargetPosition = target != null ? target.position : BoxingBoxPosition;
        boxTargetRotation = target != null ? target.rotation : BoxingBoxRotation;
        boxPlacementHighlight = CreateGhost(shoeBox.gameObject, "Shoebox Centre Placement Guide", shoeBox.parent);
        boxPlacementHighlight.transform.SetPositionAndRotation(boxTargetPosition, boxTargetRotation);
        SetHighlight(boxPlacementHighlight, true);
        boxGrab = ConfigureGrab(shoeBox.gameObject);
        boxGrab.selectExited.AddListener(OnBoxReleased);
        stage = Stage.MoveBox;
        Show("BOXING: MOVE THE SHOEBOX", "Bring the closed shoebox to the centre of the table.",
            "Pick up the box from the side and release it over the green guide.");
    }

    private void OnBoxReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.MoveBox && !args.isCanceled)
            StartCoroutine(AcceptBoxAfterRelease());
    }

    private IEnumerator AcceptBoxAfterRelease()
    {
        yield return null;
        while (AssessmentPaused) yield return null;
        if (stage != Stage.MoveBox || boxGrab.isSelected)
            yield break;
        if (Vector3.Distance(shoeBox.position, boxTargetPosition) > 0.24f)
        {
            WorkshopUnguidedAssist.RejectedRelease(shoeBox, shoeBox.position);
            yield break;
        }
        boxGrab.selectExited.RemoveListener(OnBoxReleased);
        boxGrab.enabled = false;
        Collider boxGrabCollider = shoeBox.GetComponent<Collider>();
        if (boxGrabCollider != null) boxGrabCollider.enabled = false;
        shoeBox.SetPositionAndRotation(boxTargetPosition, boxTargetRotation);
        SetBodyStationary(shoeBox.gameObject);
        SetHighlight(boxPlacementHighlight, false);
        session?.RecordEvent("BoxingBoxPlaced", "The player moved the closed shoebox to the centre.");

        lidStartCenter = RenderedCenter(boxLid);
        boxLid.SetParent(shoeBox.parent, true);
        lidGrab = ConfigureGrab(boxLid.gameObject);
        lidGrab.selectExited.AddListener(OnLidRemovalReleased);
        stage = Stage.RemoveLid;
        Show("BOXING: REMOVE THE LID", "The shoebox is snapped to the centre.",
            "Grab the lid and move it clear of the box.");
    }

    private void OnLidRemovalReleased(SelectExitEventArgs args)
    {
        if (args.isCanceled || stage != Stage.RemoveLid) return;
        StartCoroutine(AfterRelease(Stage.RemoveLid, boxLid, () =>
        {
            if (!LidIsClear()) return;
            lidGrab.selectExited.RemoveListener(OnLidRemovalReleased);
            session?.RecordEvent("BoxingLidRemoved", "The player removed the lid from the shoebox.");
            PrepareTissuePlacement();
        }));
    }

    private bool LidIsClear()
    {
        Vector3 offset = RenderedCenter(boxLid) - lidStartCenter;
        // Require the released lid to be beside the box, not hovering over the opening.
        return Vector3.ProjectOnPlane(offset, Vector3.up).sqrMagnitude >= 0.17f * 0.17f;
    }

    private static Vector3 RenderedCenter(Transform item) =>
        GetRendererBounds(item.GetComponentsInChildren<Renderer>(false)).center;

    private void PrepareTissuePlacement()
    {
        ApplyOpenTissuePose();
        tissueRoot.gameObject.SetActive(false);

        tissuePickup.gameObject.SetActive(true);
        tissuePickupGrab = ConfigureGrab(tissuePickup.gameObject);
        tissuePickupGrab.selectExited.RemoveListener(OnTissuePickupReleased);
        tissuePickupGrab.selectExited.AddListener(OnTissuePickupReleased);

        CreateTissuePlacementHighlight();
        SetHighlight(tissuePlacementHighlight, true);
        stage = Stage.PlaceTissue;
        Show(
            "BOXING: PREPARE PAPER",
            "The shoebox is open and ready.",
            "Grab TissuePaperMaterials and release it over the green paper guide inside the box.");
    }

    private void ApplyOpenTissuePose()
    {
        tissueRoot.localPosition = TissueRootOpenLocalPosition;
        tissueRoot.localRotation = TissueRootOpenLocalRotation;
        tissueBottom.localPosition = TissueBottomOpenLocalPosition;
        tissueBottom.localRotation = TissueBottomOpenLocalRotation;
        tissueSide.localPosition = TissueSideOpenLocalPosition;
        tissueSide.localRotation = TissueSideOpenLocalRotation;
        tissueTop.localPosition = TissueTopOpenLocalPosition;
        tissueTop.localRotation = TissueTopOpenLocalRotation;
    }

    private void OnTissuePickupReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.PlaceTissue && !args.isCanceled)
            StartCoroutine(AfterRelease(Stage.PlaceTissue, tissuePickup, TryAcceptTissuePickup));
    }

    private void TryAcceptTissuePickup()
    {
        Bounds pickupBounds = GetRendererBounds(tissuePickup.GetComponentsInChildren<Renderer>(true));
        Bounds targetBounds = GetRendererBounds(tissuePlacementHighlight.GetComponentsInChildren<Renderer>(true));
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.12f);
        if (!forgivingTarget.Intersects(pickupBounds) &&
            Vector3.Distance(pickupBounds.center, targetBounds.center) > tissuePlacementTolerance)
        {
            WorkshopUnguidedAssist.RejectedRelease(tissuePickup, pickupBounds.center);
            return;
        }

        tissuePickupGrab.selectExited.RemoveListener(OnTissuePickupReleased);
        tissuePickup.gameObject.SetActive(false);
        tissueRoot.gameObject.SetActive(true);
        ApplyOpenTissuePose();
        SetHighlight(tissuePlacementHighlight, false);
        session?.RecordEvent("BoxingTissuePlaced", "The paper base and sides are fixed inside the box.");
        BeginShoePlacement();
    }

    private IEnumerator AfterRelease(Stage expectedStage, Transform item, Action tryAccept)
    {
        yield return null;
        while (AssessmentPaused) yield return null;
        if (stage == expectedStage && item != null && !IsHeld(item))
            tryAccept();
    }

    private void BeginShoePlacement()
    {
        leftShoeBoxed = false;
        rightShoeBoxed = !requiresRightShoeParking;

        shoeGrab = ConfigureGrab(leftShoe.gameObject);
        shoeGrab.selectExited.RemoveListener(OnLeftShoeReleased);
        shoeGrab.selectExited.AddListener(OnLeftShoeReleased);
        shoeGrab.enabled = !requiresRightShoeParking;
        CreateShoePlacementHighlights();

        if (requiresRightShoeParking)
        {
            rightShoeGrab = ConfigureGrab(rightShoe.gameObject);
            rightShoeGrab.selectExited.RemoveListener(OnRightShoeReleased);
            rightShoeGrab.selectExited.AddListener(OnRightShoeReleased);
            placingRightShoe = true;
            SetHighlight(rightShoePlacementHighlight, true);
            SetHighlight(shoePlacementHighlight, false);
        }
        else
        {
            placingRightShoe = false;
            SetHighlight(shoePlacementHighlight, true);
        }

        stage = Stage.PlaceShoe;
        ShowCurrentShoePlacementInstruction();
    }

    private void OnRightShoeReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.PlaceShoe && placingRightShoe && !args.isCanceled)
            StartCoroutine(AfterRelease(Stage.PlaceShoe, rightShoe, TryAcceptRightShoe));
    }

    private void OnLeftShoeReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.PlaceShoe && !placingRightShoe && !args.isCanceled)
            StartCoroutine(AfterRelease(Stage.PlaceShoe, leftShoe, TryAcceptLeftShoe));
    }

    private void TryAcceptRightShoe()
    {
        if (!placingRightShoe || rightShoeBoxed) return;
        if (!IsShoeOverGuide(rightShoe, rightShoePlacementHighlight))
        {
            WorkshopUnguidedAssist.RejectedRelease(rightShoe, rightShoe.position);
            return;
        }

        rightShoeGrab.selectExited.RemoveListener(OnRightShoeReleased);
        SnapShoeIntoBox(
            rightShoe,
            rightShoeGrab,
            RightShoeBoxLocalPosition,
            RightShoeBoxLocalRotation);
        rightShoeBoxed = true;
        placingRightShoe = false;
        shoeGrab.enabled = true;
        SetHighlight(rightShoePlacementHighlight, false);
        SetHighlight(shoePlacementHighlight, true);
        ShowCurrentShoePlacementInstruction();
    }

    private void TryAcceptLeftShoe()
    {
        if (placingRightShoe || leftShoeBoxed) return;
        if (!IsShoeOverGuide(leftShoe, shoePlacementHighlight))
        {
            WorkshopUnguidedAssist.RejectedRelease(leftShoe, leftShoe.position);
            return;
        }

        shoeGrab.selectExited.RemoveListener(OnLeftShoeReleased);
        SnapShoeIntoBox(
            leftShoe,
            shoeGrab,
            LeftShoeBoxLocalPosition,
            LeftShoeBoxLocalRotation);
        leftShoeBoxed = true;
        SetHighlight(shoePlacementHighlight, false);

        if (leftShoeBoxed && rightShoeBoxed)
            BeginTissueFold();
    }

    private bool IsShoeOverGuide(Transform shoe, GameObject guide)
    {
        if (shoe == null || guide == null || shoe.GetComponentInParent<PatternTray>() != null)
            return false;

        Bounds shoeBounds = GetRendererBounds(shoe.GetComponentsInChildren<Renderer>(true));
        Bounds targetBounds = GetRendererBounds(guide.GetComponentsInChildren<Renderer>(true));
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.14f);
        if (!forgivingTarget.Intersects(shoeBounds) &&
            Vector3.Distance(shoeBounds.center, targetBounds.center) > shoePlacementTolerance)
            return false;

        return true;
    }

    private void SnapShoeIntoBox(
        Transform shoe,
        XRGrabInteractable grab,
        Vector3 localPosition,
        Quaternion localRotation)
    {
        Vector3 shoeWorldScale = shoe.lossyScale;
        shoe.SetParent(shoeBox, true);
        shoe.localPosition = localPosition;
        shoe.localRotation = localRotation;
        SetWorldScale(shoe, shoeWorldScale);
        SetBodyStationary(shoe.gameObject);
        grab.enabled = false;
        // The already boxed shoe shouldn't intercept the next grip near the cover.
        if (shoe.TryGetComponent(out Rigidbody shoeBody)) shoeBody.detectCollisions = false;
    }

    private void ShowCurrentShoePlacementInstruction()
    {
        string shoeName = placingRightShoe ? "OxfordFinishingShoeRight" : "OxfordFinishingShoeLeft";
        Show(
            "BOXING: PLACE " + (placingRightShoe ? "RIGHT SHOE" : "LEFT SHOE"),
            placingRightShoe
                ? "The tissue paper is open. Place the lower shoe first."
                : requiresRightShoeParking
                    ? "The lower shoe is positioned. Place the remaining shoe above it."
                    : "The tissue paper is open inside the box.",
            useTrayHandoff
                ? "Take the highlighted shoe from the Pattern Tray and release it over its green guide inside the box."
                : $"Grab {shoeName} and release it over its green guide inside the box.");
    }

    private void BeginTissueFold()
    {
        session?.RecordEvent("BoxingShoesPlaced", "All required shoes are positioned inside the box.");
        // Use the same solid collider as working XR grabbables: near/ray
        // casts can ignore triggers. Keep the handle and paper anchored.
        if (tissueTop.TryGetComponent(out XRGrabInteractable freeGrab)) freeGrab.enabled = false;
        if (tissueTop.TryGetComponent(out XRSimpleInteractable simpleGrab)) simpleGrab.enabled = false;
        tissueDragHandle = new GameObject("TissueTop Grip Handle").transform;
        tissueDragHandle.gameObject.layer = tissueTop.gameObject.layer;
        tissueGripCollider = tissueDragHandle.gameObject.AddComponent<BoxCollider>();
        MoveTissueHandleToPaper();
        tissueTopGrab = ConfigureGrab(tissueDragHandle.gameObject);
        tissueTopGrab.selectMode = InteractableSelectMode.Single;
        tissueTopGrab.trackPosition = false;
        tissueTopGrab.trackRotation = false;
        tissueTopGrab.selectEntered.AddListener(OnTissueTopGrabbed);
        tissueHandInteractors = FindObjectsByType<XRBaseInputInteractor>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        CreateTissueTopHighlight();
        SetHighlight(tissueTopHighlight, true);
        CreateTissueGripCue();
        tissueFoldTarget = CreateGhost(tissueTop.gameObject, "TissueTop Fold Target", tissueTop.parent);
        tissueFoldTarget.transform.localPosition = TissueTopClosedLocalPosition;
        tissueFoldTarget.transform.localRotation = TissueTopClosedLocalRotation;
        SetGhostOpacity(tissueFoldTarget, 0.085f);
        SetHighlight(tissueFoldTarget, true);
        stage = Stage.FoldTissue;
        Show(
            "BOXING: FOLD THE PAPER",
            requiresRightShoeParking ? "Both shoes are inside the box." : "The shoe is inside the box.",
            "Bring your hand to the small green marker and press Grip once to fold the paper.");
    }

    private void MoveTissueHandleToPaper()
    {
        Bounds bounds = GetRendererBounds(tissueTop.GetComponentsInChildren<Renderer>());
        tissueDragHandle.position = bounds.center;
        // Give the hand more room in front of and behind the thin sheet
        // without expanding the target across the rest of the box.
        tissueGripCollider.size = bounds.size + new Vector3(0.075f, 0.075f, 0.075f);
    }

    private void CreateTissueGripCue()
    {
        tissueGripCue = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        tissueGripCue.name = "TissueTop Grip Cue";
        tissueGripCue.transform.SetParent(tissueDragHandle, false);
        tissueGripCue.transform.localScale = Vector3.one * 0.028f;
        Collider cueCollider = tissueGripCue.GetComponent<Collider>();
        cueCollider.enabled = false;
        Destroy(cueCollider);
        var renderer = tissueGripCue.GetComponent<Renderer>();
        renderer.sharedMaterial = CreateHighlightMaterial();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SetGhostOpacity(tissueGripCue, 0.8f);
        Bounds bounds = GetRendererBounds(tissueTop.GetComponentsInChildren<Renderer>());
        tissueGripCue.transform.position = GetTissueGripCuePosition(bounds);
        WorkshopUnguidedAssist.SetGuide(tissueGripCue, true);
    }

    private static Vector3 GetTissueGripCuePosition(Bounds bounds) =>
        bounds.center + Vector3.up * Mathf.Max(0.01f, bounds.extents.y * 0.65f);

    private void OnTissueTopGrabbed(SelectEnterEventArgs args) => RequestTissueFold();

    private void TryCloseRangeTissueGrip()
    {
        if (stage != Stage.FoldTissue || tissueGripCollider == null || tissueHandInteractors == null) return;
        // A cast can miss a thin cover when the controller is already
        // touching it. Honor a fresh Grip close to the target in that case.
        Bounds area = tissueGripCollider.bounds;
        foreach (XRBaseInputInteractor hand in tissueHandInteractors)
        {
            if (hand == null || !hand.isActiveAndEnabled || hand.interactionManager == null ||
                !(hand is XRDirectInteractor || hand is NearFarInteractor || hand is XRRayInteractor) ||
                hand.handedness == InteractorHandedness.None || hand.hasSelection ||
                hand.isPerformingManualInteraction || !hand.selectInput.ReadWasPerformedThisFrame() ||
                !hand.selectInput.ReadIsPerformed() ||
                area.SqrDistance(hand.transform.position) > TissueNearGripPadding * TissueNearGripPadding)
                continue;

            bool handIsBusy = false;
            foreach (XRBaseInputInteractor other in tissueHandInteractors)
                if (other != null && other != hand && other.isActiveAndEnabled &&
                    other.handedness == hand.handedness && other.hasSelection)
                {
                    handIsBusy = true;
                    break;
                }
            if (handIsBusy) continue;

            RequestTissueFold();
            return;
        }
    }

    private void RequestTissueFold()
    {
        if (stage != Stage.FoldTissue || AssessmentPaused) return;
        stage = Stage.FoldingTissue;
        SetHighlight(tissueTopHighlight, false);
        SetHighlight(tissueGripCue, false);
        StartCoroutine(FinishTissueFold());
    }

    private void ApplyTissueFold(float progress)
    {
        tissueTop.localPosition = Vector3.Lerp(TissueTopOpenLocalPosition, TissueTopClosedLocalPosition, progress);
        tissueTop.localRotation = Quaternion.Slerp(TissueTopOpenLocalRotation, TissueTopClosedLocalRotation, progress);
    }

    private IEnumerator FinishTissueFold()
    {
        yield return null; // Let XRI finish the select event before disabling the handle.
        tissueTopGrab.selectEntered.RemoveListener(OnTissueTopGrabbed);
        tissueDragHandle.gameObject.SetActive(false);
        for (float elapsed = 0f; elapsed < TissueCloseDuration;)
        {
            if (AssessmentPaused) { yield return null; continue; }
            float eased = Mathf.SmoothStep(0f, 1f, elapsed / TissueCloseDuration);
            ApplyTissueFold(eased);
            elapsed += Time.deltaTime;
            yield return null;
        }
        while (AssessmentPaused) yield return null;
        ApplyTissueFold(1f);
        SetHighlight(tissueFoldTarget, false);
        session?.RecordEvent("BoxingTissueFolded", "The paper cover reached its final folded position.");
        BeginLidPlacement();
    }

    private void BeginLidPlacement()
    {
        lidWasGrabbed = false;
        lidGrab.enabled = true;
        lidGrab.selectEntered.AddListener(OnLidGrabbed);
        lidGrab.selectExited.AddListener(OnLidReleased);
        CreateLidPlacementHighlight();
        SetHighlight(lidPlacementHighlight, true);
        stage = Stage.CloseLid;
        Show(
            "BOXING: CLOSE BOX",
            "The tissue paper now covers the contents. The lid is beside the box.",
            "Pick up the Lid, carry it to the green guide, then release it to close the box.");
    }

    private void OnLidGrabbed(SelectEnterEventArgs args)
    {
        if (stage == Stage.CloseLid)
            lidWasGrabbed = true;
    }

    private void OnLidReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.CloseLid && lidWasGrabbed && !args.isCanceled)
            StartCoroutine(AfterRelease(Stage.CloseLid, boxLid, TryAcceptLid));
    }

    private void TryAcceptLid()
    {
        Bounds lidBounds = GetRendererBounds(boxLid.GetComponentsInChildren<Renderer>(true));
        Bounds targetBounds = GetRendererBounds(lidPlacementHighlight.GetComponentsInChildren<Renderer>(true));
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.14f);
        if (!forgivingTarget.Intersects(lidBounds) &&
            Vector3.Distance(lidBounds.center, targetBounds.center) > lidPlacementTolerance)
        {
            WorkshopUnguidedAssist.RejectedRelease(boxLid, lidBounds.center);
            return;
        }

        lidGrab.selectEntered.RemoveListener(OnLidGrabbed);
        lidGrab.selectExited.RemoveListener(OnLidReleased);
        boxLid.SetParent(shoeBox, true);
        boxLid.localPosition = lidClosedLocalPosition;
        boxLid.localRotation = lidClosedLocalRotation;
        SetBodyStationary(boxLid.gameObject);
        lidGrab.enabled = false;
        SetHighlight(lidPlacementHighlight, false);
        stage = Stage.Complete;
        session?.RecordEvent("BoxingLidClosed", "The lid snapped onto the box.");
        FinishingBoxingWorkflowManager finishing = GetComponent<FinishingBoxingWorkflowManager>();
        if (finishing != null && finishing.ShowUnguidedFinishingAssessment()) return;
        finishing?.StopUnguidedFinishingTiming(record: false);
        if (WorkshopGuidanceMode.IsGuided)
            session?.ReportStageScore(WorkshopProcess.FinishingAndBoxing, 100f,
                "All required finishing and boxing steps completed in Guided mode.");
        FinishAndShowOverall();
    }

    private void FinishAndShowOverall()
    {
        if (overallAssessmentOpened) return;
        overallAssessmentOpened = true;
        bool processCompleted = session == null ||
                                session.TryCompleteCurrentProcess(
                                    true,
                                    "The selected shoe order was finished and boxed successfully.");
        ShowOverallAssessment(processCompleted, leftShoe, requiresRightShoeParking ? rightShoe : null);
    }

    internal void StopBoxingAttempt()
    {
        stage = Stage.Complete;
        StopAllCoroutines();
        if (boxGrab != null) boxGrab.selectExited.RemoveListener(OnBoxReleased);
        if (lidGrab != null)
        {
            lidGrab.selectExited.RemoveListener(OnLidRemovalReleased);
            lidGrab.selectEntered.RemoveListener(OnLidGrabbed);
            lidGrab.selectExited.RemoveListener(OnLidReleased);
        }
        if (tissuePickupGrab != null) tissuePickupGrab.selectExited.RemoveListener(OnTissuePickupReleased);
        if (shoeGrab != null) shoeGrab.selectExited.RemoveListener(OnLeftShoeReleased);
        if (rightShoeGrab != null) rightShoeGrab.selectExited.RemoveListener(OnRightShoeReleased);
        if (tissueTopGrab != null) tissueTopGrab.selectEntered.RemoveListener(OnTissueTopGrabbed);
        foreach (XRGrabInteractable grab in new[] { boxGrab, lidGrab, tissuePickupGrab, shoeGrab, rightShoeGrab, tissueTopGrab })
            if (grab != null) grab.enabled = false;
        foreach (GameObject guide in new[] { tissuePlacementHighlight, shoePlacementHighlight, rightShoePlacementHighlight,
                     leftShoeParkingHighlight, rightShoeParkingHighlight, tissueTopHighlight, lidPlacementHighlight,
                     boxPlacementHighlight, tissueFoldTarget, tissueGripCue })
            if (guide != null)
            {
                SetHighlight(guide, false);
                Destroy(guide);
            }
        if (tissueDragHandle != null)
        {
            tissueDragHandle.gameObject.SetActive(false);
            Destroy(tissueDragHandle.gameObject);
        }
        tissuePlacementHighlight = shoePlacementHighlight = rightShoePlacementHighlight = null;
        leftShoeParkingHighlight = rightShoeParkingHighlight = tissueTopHighlight = lidPlacementHighlight = null;
        boxPlacementHighlight = tissueFoldTarget = tissueGripCue = null;
        tissueDragHandle = null;
        boxGrab = tissuePickupGrab = shoeGrab = rightShoeGrab = tissueTopGrab = lidGrab = null;
    }

    internal void ResetBoxingAttempt()
    {
        StopBoxingAttempt();
        if (boxingRetryPoses != null)
            foreach (var pose in boxingRetryPoses) pose.Restore();
        started = false;
        leftShoeParked = rightShoeParked = leftShoeBoxed = rightShoeBoxed = false;
        placingRightShoe = requiresRightShoeParking = lidWasGrabbed = false;
        stage = Stage.Dormant;
    }

    internal void ShowAssessedOverall(WorkshopSessionManager owner, Transform scoredLeft, Transform scoredRight, bool skipped)
    {
        if (overallAssessmentOpened || owner == null) return;
        overallAssessmentOpened = true;
        session = owner;
        if (skipped)
        {
            session.TryAdvanceSkippedProcess(WorkshopProcess.FinishingAndBoxing, "Finishing & Boxing skipped before lid closure.");
            ShowOverallAssessment(false, null, null, skipped: true);
        }
        else
        {
            bool completed = session.TryCompleteCurrentProcess(true, "The assessed pair was finished and boxed.");
            ShowOverallAssessment(completed, scoredLeft, scoredRight);
        }
    }

    private void ShowOverallAssessment(bool processCompleted, Transform scoredLeft, Transform scoredRight, bool skipped = false)
    {
        WorkshopProcess[] productionStages =
        {
            WorkshopProcess.PatternMaking,
            WorkshopProcess.Cutting,
            WorkshopProcess.BondingAndGluing,
            WorkshopProcess.Stitching,
            WorkshopProcess.Lasting,
            WorkshopProcess.FinishingAndBoxing
        };

        int completedStageCount = 0;
        if (session != null)
        {
            foreach (WorkshopProcess process in productionStages)
                if (session.IsProcessCompleted(process))
                    completedStageCount++;
        }
        else if (processCompleted)
        {
            completedStageCount = productionStages.Length;
        }

        bool fullSequencePassed = processCompleted && completedStageCount == productionStages.Length;
        string shoeName = session?.SelectedShoe != null
            ? session.SelectedShoe.DisplayName
            : "Oxford Shoe";
        string scoreSummary = session?.AssessmentTracker != null
            ? session.AssessmentTracker.BuildOverallSummary()
            : "Overall Score: <b>100.0%</b>";
        string status =
            $"Product: <b>{shoeName}</b>\n\n" +
            scoreSummary + "\n\n" +
            $"Sequential Validation: <b>{(fullSequencePassed ? "PASSED" : "REVIEW REQUIRED")}</b>\n" +
            $"Rule-Based Validation: <b>{(processCompleted ? "PASSED" : "REVIEW REQUIRED")}</b>";

        string footer = skipped ? "Finishing & Boxing was skipped. No boxed pair is shown." : fullSequencePassed
            ? "Simulation complete. The finished shoes are boxed and ready for delivery."
            : "Review the incomplete workshop stages before ending the simulation.";
        bool usedThreePanels = WorkshopOverallAssessmentDisplay.TryShow(
            session, scoredLeft, scoredRight, fullSequencePassed, processCompleted);
        if (!usedThreePanels && !WorkshopEditablePanels.TryShowOverall(
                "OVERALL WORKSHOP ASSESSMENT",
                status,
                footer))
        {
            panel ??= CuttingAssessmentPanel.Create();
            panel.ShowFinalSummary("OVERALL WORKSHOP ASSESSMENT", status, footer);
        }

        float measuredScore = 0f;
        string scoreLabel = usedThreePanels
            ? session?.AssessmentTracker?.TryGetMeasuredOverallScore(out measuredScore) == true
                ? $"{measuredScore:0.0}%" : "not scored"
            : $"{session?.AssessmentTracker?.GetOverallScore() ?? 100f:0.0}%";
        session?.RecordEvent(
            "OverallAssessmentShown",
            $"Completed {completedStageCount}/{productionStages.Length} production stages; " +
            $"overall score {scoreLabel}; " +
            $"sequence valid: {fullSequencePassed}.");
    }

    private void CreateTissuePlacementHighlight()
    {
        if (tissuePlacementHighlight != null)
            return;
        tissuePlacementHighlight = CreateGhost(tissueRoot.gameObject, "Tissue Paper Placement Highlight", tissueRoot.parent);
        SetGhostOpacity(tissuePlacementHighlight, 0.18f);
    }

    private void CreateShoePlacementHighlights()
    {
        if (shoePlacementHighlight == null)
        {
            shoePlacementHighlight = CreateGhost(leftShoe.gameObject, "Left Shoe Box Placement Guide", shoeBox);
            Transform leftGuide = shoePlacementHighlight.transform;
            Vector3 leftShoeScale = leftShoe.lossyScale;
            leftGuide.localPosition = LeftShoeBoxLocalPosition;
            leftGuide.localRotation = LeftShoeBoxLocalRotation;
            SetWorldScale(leftGuide, leftShoeScale);
        }

        if (requiresRightShoeParking && rightShoePlacementHighlight == null)
        {
            rightShoePlacementHighlight = CreateGhost(rightShoe.gameObject, "Right Shoe Box Placement Guide", shoeBox);
            Transform rightGuide = rightShoePlacementHighlight.transform;
            Vector3 rightShoeScale = rightShoe.lossyScale;
            rightGuide.localPosition = RightShoeBoxLocalPosition;
            rightGuide.localRotation = RightShoeBoxLocalRotation;
            SetWorldScale(rightGuide, rightShoeScale);
        }
    }

    private static void CreateParkingHighlight(
        ref GameObject highlight,
        Transform shoe,
        string guideName,
        Vector3 targetLocalPosition,
        Quaternion targetLocalRotation)
    {
        if (highlight != null || shoe == null)
            return;

        Bounds shoeBounds = GetRendererBounds(shoe.GetComponentsInChildren<Renderer>(true));
        highlight = GameObject.CreatePrimitive(PrimitiveType.Cube);
        highlight.name = guideName;
        highlight.transform.SetParent(shoe.parent, false);
        highlight.transform.localPosition = targetLocalPosition;
        highlight.transform.localRotation = targetLocalRotation;
        SetWorldScale(highlight.transform, new Vector3(
            Mathf.Max(0.12f, shoeBounds.size.x * 1.08f),
            0.008f,
            Mathf.Max(0.24f, shoeBounds.size.z * 1.08f)));
        Collider collider = highlight.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);
        Renderer renderer = highlight.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = CreateHighlightMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        highlight.SetActive(false);
    }

    private void CreateTissueTopHighlight()
    {
        if (tissueTopHighlight == null)
        {
            tissueTopHighlight = CreateGhost(tissueTop.gameObject, "TissueTop Interaction Guide", tissueTop.parent);
            SetGhostOpacity(tissueTopHighlight, 0.06f);
            tissueTopHighlight.transform.localPosition = TissueTopOpenLocalPosition;
            tissueTopHighlight.transform.localRotation = TissueTopOpenLocalRotation;
        }
    }

    private void CreateLidPlacementHighlight()
    {
        if (lidPlacementHighlight != null)
            return;
        lidPlacementHighlight = CreateGhost(boxLid.gameObject, "Lid Placement Highlight", shoeBox);
        lidPlacementHighlight.transform.localPosition = lidClosedLocalPosition;
        lidPlacementHighlight.transform.localRotation = lidClosedLocalRotation;
    }

    internal static GameObject CreateGhost(GameObject source, string name, Transform parent,
        Predicate<Transform> include = null)
    {
        // A guide only needs meshes. Never clone live XR grabs, tray
        // identities or runtime components from the object being guided.
        GameObject ghost = new(name);
        ghost.SetActive(false);
        ghost.transform.SetParent(parent, false);
        ghost.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
        if (source.transform.parent == parent)
            ghost.transform.localScale = source.transform.localScale;
        else
            SetWorldScale(ghost.transform, source.transform.lossyScale);
        Material material = CreateHighlightMaterial();
        CopyGhostMeshes(source.transform, ghost.transform, material, include);
        return ghost;
    }

    private static void CopyGhostMeshes(Transform source, Transform target, Material material,
        Predicate<Transform> include)
    {
        if (source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null &&
            source.TryGetComponent(out MeshRenderer sourceRenderer) && sourceRenderer.enabled)
        {
            target.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            MeshRenderer renderer = target.gameObject.AddComponent<MeshRenderer>();
            Material[] materials = new Material[Mathf.Max(1, filter.sharedMesh.subMeshCount)];
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        foreach (Transform child in source)
        {
            if (!child.gameObject.activeSelf || (include != null && !include(child))) continue;
            Transform copy = new GameObject(child.name).transform;
            copy.SetParent(target, false);
            copy.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
            copy.localScale = child.localScale;
            CopyGhostMeshes(child, copy, material, include);
        }
    }

    private static void SetGhostOpacity(GameObject ghost, float alpha)
    {
        if (ghost == null)
            return;
        foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material material in renderer.materials)
            {
                Color color = material.color;
                color.a = alpha;
                material.color = color;
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", color);
            }
        }
    }

    private static Material CreateHighlightMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                        Shader.Find("Unlit/Color") ??
                        Shader.Find("Standard");
        Material material = new(shader);
        Color color = new(0.10f, 1f, 0.32f, 0.38f);
        material.color = color;
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 0f);
        if (material.HasProperty("_SrcBlend"))
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend"))
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetOverrideTag("RenderType", "Transparent");
        ConfigureDoubleSided(material);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3000;
        return material;
    }

    private static void ConfigureDoubleSided(Material material)
    {
        if (material == null)
            return;
        if (material.HasProperty("_Cull"))
            material.SetFloat("_Cull", 0f);
        if (material.HasProperty("_CullMode"))
            material.SetFloat("_CullMode", 0f);
        if (material.HasProperty("_RenderFace"))
            material.SetFloat("_RenderFace", 0f);
        material.doubleSidedGI = true;
    }

    private void Show(string title, string status, string instruction)
    {
        panel ??= CuttingAssessmentPanel.Create();
        panel.ShowHandoff(title, status, instruction);
    }

    private static void SetHighlight(GameObject highlight, bool visible)
    {
        if (highlight != null)
        {
            highlight.SetActive(visible);
            WorkshopUnguidedAssist.SetGuide(highlight, visible);
        }
    }

    private static XRGrabInteractable ConfigureGrab(GameObject target)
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
        collider.enabled = true;
        collider.isTrigger = false;

        XRGrabInteractable grab = target.GetComponent<XRGrabInteractable>();
        if (grab == null)
            grab = target.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        grab.colliders.Add(collider);
        grab.movementType = XRBaseInteractable.MovementType.Kinematic;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = true;
        grab.matchAttachPosition = true;
        grab.matchAttachRotation = false;
        grab.snapToColliderVolume = true;
        grab.reinitializeDynamicAttachEverySingleGrab = true;
        grab.attachEaseInTime = 0f;
        grab.trackPosition = true;
        grab.trackRotation = true;
        grab.enabled = true;
        return grab;
    }

    private static Collider AddBoundsCollider(GameObject target)
    {
        Bounds bounds = default;
        bool hasBounds = false;
        foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
        {
            Bounds mesh = renderer.localBounds;
            Matrix4x4 toRoot = target.transform.worldToLocalMatrix * renderer.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new((i & 1) == 0 ? mesh.min.x : mesh.max.x,
                    (i & 2) == 0 ? mesh.min.y : mesh.max.y, (i & 4) == 0 ? mesh.min.z : mesh.max.z);
                Vector3 point = toRoot.MultiplyPoint3x4(corner);
                if (hasBounds) bounds.Encapsulate(point);
                else { bounds = new Bounds(point, Vector3.zero); hasBounds = true; }
            }
        }
        BoxCollider box = target.AddComponent<BoxCollider>();
        box.center = bounds.center;
        Vector3 scale = target.transform.lossyScale;
        box.size = new Vector3(
            Mathf.Max(0.04f / Mathf.Max(0.0001f, Mathf.Abs(scale.x)), bounds.size.x),
            Mathf.Max(0.025f / Mathf.Max(0.0001f, Mathf.Abs(scale.y)), bounds.size.y),
            Mathf.Max(0.04f / Mathf.Max(0.0001f, Mathf.Abs(scale.z)), bounds.size.z));
        return box;
    }

    private static void SetBodyStationary(GameObject target)
    {
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body == null)
            return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.useGravity = false;
        body.isKinematic = true;
    }

    private static bool IsHeld(Transform target)
    {
        XRGrabInteractable grab = target.GetComponentInParent<XRGrabInteractable>();
        return grab != null && grab.isSelected;
    }

    private static Bounds GetRendererBounds(Renderer[] renderers)
    {
        bool found = false;
        Bounds bounds = default;
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer.bounds.size.sqrMagnitude < 0.0000001f)
                continue;
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
                bounds.Encapsulate(renderer.bounds);
        }
        return found ? bounds : new Bounds(Vector3.zero, Vector3.one * 0.05f);
    }

    private static Transform FindTransform(string exactName)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static Transform FindRootTransform(string exactName)
    {
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.parent == null && string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
    }

    private static Transform FindDescendant(Transform root, string exactName)
    {
        if (root == null)
            return null;
        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
            if (string.Equals(candidate.name, exactName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        return null;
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

}
