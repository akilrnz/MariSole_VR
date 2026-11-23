using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Left-shoe packaging flow used after the finishing insole is installed.
/// Uses authored transform poses instead of cloth simulation.
/// </summary>
public sealed class BoxingWorkflowManager : MonoBehaviour
{
    private enum Stage
    {
        Dormant,
        ParkShoes,
        PlaceTissue,
        PlaceShoe,
        FoldTissue,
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

    private static readonly Vector3 RemovedLidLocalPosition = new(5.04f, -0.73f, -2.59f);
    private static readonly Quaternion RemovedLidLocalRotation = Quaternion.Euler(-5.307f, 19.538f, -18.802f);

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
    private static readonly Vector3 LeftShoeBoxLocalPosition = new(0.26f, 0.856f, 1.11f);
    private static readonly Quaternion LeftShoeBoxLocalRotation = Quaternion.Euler(90f, 180f, 0.03300476f);
    private static readonly Vector3 RightShoeBoxLocalPosition = new(-0.2964863f, 0.0968f, 0.6384552f);
    private static readonly Quaternion RightShoeBoxLocalRotation = Quaternion.Euler(90f, 90f, 180f);

    [SerializeField] private float tissuePlacementTolerance = 0.28f;
    [SerializeField] private float shoePlacementTolerance = 0.34f;
    [SerializeField] private float shoeParkingTolerance = 0.30f;
    [SerializeField] private float tissueFoldAnimationDuration = 1.15f;
    [SerializeField] private float lidPlacementTolerance = 0.38f;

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

    private Coroutine tissueFoldAnimation;
    private bool started;
    private bool leftShoeParked;
    private bool rightShoeParked;
    private bool requiresRightShoeParking;
    private bool leftShoeBoxed;
    private bool rightShoeBoxed;
    private bool placingRightShoe;
    private bool lidWasGrabbed;

    public void Begin(
        WorkshopSessionManager owner,
        Transform finishedLeftShoe,
        CuttingAssessmentPanel assistantPanel)
    {
        if (started)
            return;

        session = owner;
        panel = assistantPanel ?? CuttingAssessmentPanel.Create();
        leftShoe = finishedLeftShoe;
        ResolveSceneReferences();
        if (!ValidateSetup())
            return;

        started = true;
        BeginShoeParking();
    }

    private void Update()
    {
        switch (stage)
        {
            case Stage.ParkShoes:
                UpdateShoeParking();
                break;
            case Stage.PlaceTissue:
                UpdateTissuePlacement();
                break;
            case Stage.PlaceShoe:
                UpdateShoePlacement();
                break;
            case Stage.FoldTissue:
                break;
            case Stage.CloseLid:
                UpdateLidPlacement();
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
        PrepareBoxingStation();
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

    private void PrepareBoxingStation()
    {
        shoeBox.SetPositionAndRotation(BoxingBoxPosition, BoxingBoxRotation);

        // Author the removed pose relative to the box first, then detach the
        // lid while preserving that world pose. This makes it a genuinely
        // separate object that the user must pick up before closing the box.
        boxLid.SetParent(shoeBox, false);
        boxLid.localPosition = RemovedLidLocalPosition;
        boxLid.localRotation = RemovedLidLocalRotation;
        boxLid.SetParent(shoeBox.parent, true);
        lidGrab = ConfigureGrab(boxLid.gameObject);
        lidGrab.enabled = false;
        lidWasGrabbed = false;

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

    private void UpdateTissuePlacement()
    {
        if (tissuePickup == null || IsHeld(tissuePickup))
            return;
        TryAcceptTissuePickup();
    }

    private void OnTissuePickupReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.PlaceTissue)
            TryAcceptTissuePickup();
    }

    private void TryAcceptTissuePickup()
    {
        Bounds pickupBounds = GetRendererBounds(tissuePickup.GetComponentsInChildren<Renderer>(true));
        Bounds targetBounds = GetRendererBounds(tissuePlacementHighlight.GetComponentsInChildren<Renderer>(true));
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.12f);
        if (!forgivingTarget.Intersects(pickupBounds) &&
            Vector3.Distance(pickupBounds.center, targetBounds.center) > tissuePlacementTolerance)
            return;

        tissuePickupGrab.selectExited.RemoveListener(OnTissuePickupReleased);
        tissuePickup.gameObject.SetActive(false);
        tissueRoot.gameObject.SetActive(true);
        ApplyOpenTissuePose();
        SetHighlight(tissuePlacementHighlight, false);
        session?.RecordEvent("BoxingTissuePlaced", "The paper base and sides are fixed inside the box.");
        BeginShoePlacement();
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

    private void UpdateShoePlacement()
    {
        if (placingRightShoe)
        {
            if (rightShoe != null && !IsHeld(rightShoe))
                TryAcceptRightShoe();
        }
        else if (leftShoe != null && !IsHeld(leftShoe))
        {
            TryAcceptLeftShoe();
        }
    }

    private void OnRightShoeReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.PlaceShoe && placingRightShoe)
            TryAcceptRightShoe();
    }

    private void OnLeftShoeReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.PlaceShoe && !placingRightShoe)
            TryAcceptLeftShoe();
    }

    private void TryAcceptRightShoe()
    {
        if (!IsShoeOverGuide(rightShoe, rightShoePlacementHighlight))
            return;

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
        if (!IsShoeOverGuide(leftShoe, shoePlacementHighlight))
            return;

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
        if (shoe == null || guide == null)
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
            $"Grab {shoeName} and release it over its green guide inside the box.");
    }

    private void BeginTissueFold()
    {
        session?.RecordEvent("BoxingShoesPlaced", "All required shoes are positioned inside the box.");
        MakeRenderersDoubleSided(tissueTop);
        tissueTopGrab = ConfigureGrab(tissueTop.gameObject);
        tissueTopGrab.trackPosition = false;
        tissueTopGrab.trackRotation = false;
        tissueTopGrab.selectEntered.RemoveListener(OnTissueTopGrabbed);
        tissueTopGrab.selectEntered.AddListener(OnTissueTopGrabbed);
        CreateTissueTopHighlight();
        SetHighlight(tissueTopHighlight, true);
        stage = Stage.FoldTissue;
        Show(
            "BOXING: COVER SHOE",
            "OxfordFinishingShoeLeft is positioned inside the box.",
            "Grip the highlighted upright TissueTop. It will fold automatically toward the green cover guide.");
    }

    private void OnTissueTopGrabbed(SelectEnterEventArgs args)
    {
        if (stage != Stage.FoldTissue || tissueFoldAnimation != null)
            return;

        SetHighlight(tissueTopHighlight, false);
        tissueTopGrab.selectEntered.RemoveListener(OnTissueTopGrabbed);
        tissueTopGrab.enabled = false;
        tissueFoldAnimation = StartCoroutine(AnimateTissueTopToCoveredPose());
        Show(
            "BOXING: FOLDING PAPER",
            "TissueTop is moving into its covered position.",
            "Follow the green cover guide. The Lid will unlock when the fold is complete.");
    }

    private IEnumerator AnimateTissueTopToCoveredPose()
    {
        Vector3 startPosition = tissueTop.localPosition;
        Quaternion startRotation = tissueTop.localRotation;
        float duration = Mathf.Max(0.15f, tissueFoldAnimationDuration);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / duration);
            float eased = normalized * normalized * (3f - (2f * normalized));
            tissueTop.localPosition = Vector3.LerpUnclamped(startPosition, TissueTopClosedLocalPosition, eased);
            tissueTop.localRotation = Quaternion.SlerpUnclamped(startRotation, TissueTopClosedLocalRotation, eased);
            yield return null;
        }

        tissueFoldAnimation = null;
        CompleteTissueFold();
    }

    private void CompleteTissueFold()
    {
        tissueTop.localPosition = TissueTopClosedLocalPosition;
        tissueTop.localRotation = TissueTopClosedLocalRotation;
        tissueTopGrab.selectEntered.RemoveListener(OnTissueTopGrabbed);
        tissueTopGrab.enabled = false;
        SetBodyStationary(tissueTop.gameObject);
        SetHighlight(tissueTopHighlight, false);
        session?.RecordEvent("BoxingTissueFolded", "The paper cover reached its final folded position.");
        BeginLidPlacement();
    }

    private void BeginLidPlacement()
    {
        lidWasGrabbed = false;
        lidGrab.enabled = true;
        lidGrab.selectEntered.RemoveListener(OnLidGrabbed);
        lidGrab.selectExited.RemoveListener(OnLidReleased);
        lidGrab.selectEntered.AddListener(OnLidGrabbed);
        lidGrab.selectExited.AddListener(OnLidReleased);
        CreateLidPlacementHighlight();
        SetHighlight(lidPlacementHighlight, true);
        stage = Stage.CloseLid;
        Show(
            "BOXING: CLOSE BOX",
            "The tissue paper now covers the shoe. The Lid is detached beside the box.",
            "Pick up the Lid, carry it to the green guide, then release it to close the box.");
    }

    private void OnLidGrabbed(SelectEnterEventArgs args)
    {
        if (stage == Stage.CloseLid)
            lidWasGrabbed = true;
    }

    private void UpdateLidPlacement()
    {
        if (!lidWasGrabbed || boxLid == null || IsHeld(boxLid))
            return;
        TryAcceptLid();
    }

    private void OnLidReleased(SelectExitEventArgs args)
    {
        if (stage == Stage.CloseLid && lidWasGrabbed)
            TryAcceptLid();
    }

    private void TryAcceptLid()
    {
        Bounds lidBounds = GetRendererBounds(boxLid.GetComponentsInChildren<Renderer>(true));
        Bounds targetBounds = GetRendererBounds(lidPlacementHighlight.GetComponentsInChildren<Renderer>(true));
        Bounds forgivingTarget = targetBounds;
        forgivingTarget.Expand(0.14f);
        if (!forgivingTarget.Intersects(lidBounds) &&
            Vector3.Distance(lidBounds.center, targetBounds.center) > lidPlacementTolerance)
            return;

        lidGrab.selectEntered.RemoveListener(OnLidGrabbed);
        lidGrab.selectExited.RemoveListener(OnLidReleased);
        boxLid.SetParent(shoeBox, true);
        boxLid.localPosition = Vector3.zero;
        boxLid.localRotation = Quaternion.identity;
        SetBodyStationary(boxLid.gameObject);
        lidGrab.enabled = false;
        SetHighlight(lidPlacementHighlight, false);
        stage = Stage.Complete;
        session?.RecordEvent("BoxingLidClosed", "The lid snapped onto the box.");
        session?.ReportStageScore(
            WorkshopProcess.FinishingAndBoxing,
            100f,
            "Cleaning, polishing, insole placement, tissue folding, shoe placement, and lid closure completed.");
        bool processCompleted = session == null ||
                                session.TryCompleteCurrentProcess(
                                    true,
                                    "Oxford shoes were finished and boxed successfully.");
        ShowOverallAssessment(processCompleted);
    }

    private void ShowOverallAssessment(bool processCompleted)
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

        string footer = fullSequencePassed
            ? "Simulation complete. The finished shoes are boxed and ready for delivery."
            : "Review the incomplete workshop stages before ending the simulation.";
        if (!WorkshopEditablePanels.TryShowOverall(
                "OVERALL WORKSHOP ASSESSMENT",
                status,
                footer))
        {
            Show("OVERALL WORKSHOP ASSESSMENT", status, footer);
        }

        float overallScore = session?.AssessmentTracker?.GetOverallScore() ?? 100f;
        session?.RecordEvent(
            "OverallAssessmentShown",
            $"Completed {completedStageCount}/{productionStages.Length} production stages; " +
            $"overall score {overallScore:0.0}%; " +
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
            SetGhostOpacity(tissueTopHighlight, 0.18f);
            tissueTopHighlight.transform.localPosition = TissueTopOpenLocalPosition;
            tissueTopHighlight.transform.localRotation = TissueTopOpenLocalRotation;
        }
    }

    private void CreateLidPlacementHighlight()
    {
        if (lidPlacementHighlight != null)
            return;
        lidPlacementHighlight = CreateGhost(boxLid.gameObject, "Lid Placement Highlight", shoeBox);
        lidPlacementHighlight.transform.localPosition = Vector3.zero;
        lidPlacementHighlight.transform.localRotation = Quaternion.identity;
    }

    private static GameObject CreateGhost(GameObject source, string name, Transform parent)
    {
        GameObject ghost = Instantiate(source, parent);
        ghost.name = name;
        foreach (XRGrabInteractable grab in ghost.GetComponentsInChildren<XRGrabInteractable>(true))
            grab.enabled = false;
        foreach (Collider collider in ghost.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        foreach (Rigidbody body in ghost.GetComponentsInChildren<Rigidbody>(true))
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = false;
        }

        Material material = CreateHighlightMaterial();
        foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            if (materials == null || materials.Length == 0)
                renderer.sharedMaterial = material;
            else
            {
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = material;
                renderer.sharedMaterials = materials;
            }
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        ghost.SetActive(false);
        return ghost;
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
        ConfigureDoubleSided(material);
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
                ConfigureDoubleSided(material);
        }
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
            highlight.SetActive(visible);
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
        Bounds bounds = GetRendererBounds(target.GetComponentsInChildren<Renderer>(true));
        BoxCollider box = target.AddComponent<BoxCollider>();
        box.center = target.transform.InverseTransformPoint(bounds.center);
        Vector3 scale = target.transform.lossyScale;
        box.size = new Vector3(
            Mathf.Max(0.04f, bounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x))),
            Mathf.Max(0.025f, bounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y))),
            Mathf.Max(0.04f, bounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z))));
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
