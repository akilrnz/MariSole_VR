using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed partial class FinishingBoxingWorkflowManager
{
    // The sequential Guided flow uses the default lane. Only Unguided pairs
    // create two independent sets of progress, active materials and XR props.
    private sealed class FinishingLane
    {
        public Stage Stage;
        public Transform FinishingShoe;
        public Transform InstalledInsole;
        public Transform Laces;
        public Vector3 FinishingPosition;
        public Quaternion FinishingRotation;
        public Vector3 FinishingScale;
        public WorkshopShoeSide ActiveFinishingSide = WorkshopShoeSide.Left;
        public GameObject InsolePlacementHighlight;
        public readonly List<SurfaceSection> Sections = new();
        public int ActiveSectionIndex;
        public Vector3 LastToolPosition;
        public bool HasLastToolPosition;
        public Transform LooseInsole;
        public XRGrabInteractable LooseInsoleGrab;
        public int LastShownPercent = -1;
        public Transform InstalledLaceRow;
        public Transform LaceEyeletA;
        public Transform LaceEyeletB;
        public Transform LooseLaceTip;
        public Transform LaceCarryAnchor;
        public readonly List<(Transform Mesh, Transform EyeletA, Transform EyeletB)> LaceRows = new();
        public readonly (XRGrabInteractable Grab, MeshFilter Mesh, BoxCollider Collider, Transform Tip)[] RoutedEnds = new (XRGrabInteractable, MeshFilter, BoxCollider, Transform)[2];
        public readonly Transform[] RoutedEndExits = new Transform[2];
        public (int End, string Entry, string Exit, int RevealBar)[] ActiveLaceRoute;
        public int LaceRouteIndex = -1;
        public bool LaceRouteSidesFlipped;
        public int LaceRowIndex;
        public XRGrabInteractable LooseLaceGrab;
        public readonly HashSet<XRBaseInputInteractor> HeldLaceIndexInputs = new();
        public XRBaseInputInteractor IndexLaceHand;
        public Vector3 IndexLaceOffset;
        public Quaternion IndexLaceRotation;
        public GameObject LaceGuide;
        public LineRenderer LaceBridge;
        public Mesh DispensedLaceMesh;
        public Mesh DispensedAgletMesh;
        public MeshFilter LooseLaceMeshFilter;
        public BoxCollider LooseLaceCollider;
        public Material DispensedLaceMaterial;
        public LacePullPhase LacePullPhase;
        public float LaceFeedElapsed;
        public Vector3 LacePullHandStart;
        public Vector3 LaceFeedTailStart;
        public XRBaseInputInteractor LaceGripToRelease;
        public Vector3 PreviousLaceTip;
        public bool LaceDispensing;
        public bool FirstEyeletThreaded;
        public bool HasLaceTipSample;
        public bool LaceArmed;
        public Transform LatchedWrongEyelet;
        public GameObject WrongEyeletFlash;
        public float WrongEyeletFlashUntil;
        public bool DispensingInsole;
        public bool HintHeldLace, HintHeldInsole;
        public Vector3 HintLacePosition;
    }

    private FinishingLane lane = new();
    private FinishingLane[] parallelFinishingLanes;
    private FinishingLane parallelFocus;
    private (FinishingLane Owner, Stage Step, int Section, int Pass, int Row, LacePullPhase Phase, bool AfterEntry,
        bool HasLace, GameObject Guide) publishedFinishingHint;
    private bool HasParallelFinishing => parallelFinishingLanes != null;
    internal bool WorkshopMenuLaceHeld => indexLaceHand != null || (HasParallelFinishing &&
        (parallelFinishingLanes[0].IndexLaceHand != null || parallelFinishingLanes[1].IndexLaceHand != null));
    private bool InParallelLane => HasParallelFinishing &&
        (lane == parallelFinishingLanes[0] || lane == parallelFinishingLanes[1]);

    private Stage stage { get => lane.Stage; set => lane.Stage = value; }
    private Transform finishingShoe { get => lane.FinishingShoe; set => lane.FinishingShoe = value; }
    private Transform installedInsole { get => lane.InstalledInsole; set => lane.InstalledInsole = value; }
    private Transform laces { get => lane.Laces; set => lane.Laces = value; }
    private Vector3 finishingPosition { get => lane.FinishingPosition; set => lane.FinishingPosition = value; }
    private Quaternion finishingRotation { get => lane.FinishingRotation; set => lane.FinishingRotation = value; }
    private Vector3 finishingScale { get => lane.FinishingScale; set => lane.FinishingScale = value; }
    private WorkshopShoeSide activeFinishingSide { get => lane.ActiveFinishingSide; set => lane.ActiveFinishingSide = value; }
    private GameObject insolePlacementHighlight { get => lane.InsolePlacementHighlight; set => lane.InsolePlacementHighlight = value; }
    private List<SurfaceSection> sections => lane.Sections;
    private int activeSectionIndex { get => lane.ActiveSectionIndex; set => lane.ActiveSectionIndex = value; }
    private Vector3 lastToolPosition { get => lane.LastToolPosition; set => lane.LastToolPosition = value; }
    private bool hasLastToolPosition { get => lane.HasLastToolPosition; set => lane.HasLastToolPosition = value; }
    private Transform looseInsole { get => lane.LooseInsole; set => lane.LooseInsole = value; }
    private XRGrabInteractable looseInsoleGrab { get => lane.LooseInsoleGrab; set => lane.LooseInsoleGrab = value; }
    private int lastShownPercent { get => lane.LastShownPercent; set => lane.LastShownPercent = value; }
    private Transform installedLaceRow { get => lane.InstalledLaceRow; set => lane.InstalledLaceRow = value; }
    private Transform laceEyeletA { get => lane.LaceEyeletA; set => lane.LaceEyeletA = value; }
    private Transform laceEyeletB { get => lane.LaceEyeletB; set => lane.LaceEyeletB = value; }
    private Transform looseLaceTip { get => lane.LooseLaceTip; set => lane.LooseLaceTip = value; }
    private Transform laceCarryAnchor { get => lane.LaceCarryAnchor; set => lane.LaceCarryAnchor = value; }
    private List<(Transform Mesh, Transform EyeletA, Transform EyeletB)> laceRows => lane.LaceRows;
    private (XRGrabInteractable Grab, MeshFilter Mesh, BoxCollider Collider, Transform Tip)[] routedEnds => lane.RoutedEnds;
    private Transform[] routedEndExits => lane.RoutedEndExits;
    private (int End, string Entry, string Exit, int RevealBar)[] activeLaceRoute { get => lane.ActiveLaceRoute; set => lane.ActiveLaceRoute = value; }
    private int laceRouteIndex { get => lane.LaceRouteIndex; set => lane.LaceRouteIndex = value; }
    private bool laceRouteSidesFlipped { get => lane.LaceRouteSidesFlipped; set => lane.LaceRouteSidesFlipped = value; }
    private int laceRowIndex { get => lane.LaceRowIndex; set => lane.LaceRowIndex = value; }
    private XRGrabInteractable looseLaceGrab { get => lane.LooseLaceGrab; set => lane.LooseLaceGrab = value; }
    private HashSet<XRBaseInputInteractor> heldLaceIndexInputs => lane.HeldLaceIndexInputs;
    private XRBaseInputInteractor indexLaceHand { get => lane.IndexLaceHand; set => lane.IndexLaceHand = value; }
    private Vector3 indexLaceOffset { get => lane.IndexLaceOffset; set => lane.IndexLaceOffset = value; }
    private Quaternion indexLaceRotation { get => lane.IndexLaceRotation; set => lane.IndexLaceRotation = value; }
    private GameObject laceGuide { get => lane.LaceGuide; set => lane.LaceGuide = value; }
    private LineRenderer laceBridge { get => lane.LaceBridge; set => lane.LaceBridge = value; }
    private Mesh dispensedLaceMesh { get => lane.DispensedLaceMesh; set => lane.DispensedLaceMesh = value; }
    private Mesh dispensedAgletMesh { get => lane.DispensedAgletMesh; set => lane.DispensedAgletMesh = value; }
    private MeshFilter looseLaceMeshFilter { get => lane.LooseLaceMeshFilter; set => lane.LooseLaceMeshFilter = value; }
    private BoxCollider looseLaceCollider { get => lane.LooseLaceCollider; set => lane.LooseLaceCollider = value; }
    private Material dispensedLaceMaterial { get => lane.DispensedLaceMaterial; set => lane.DispensedLaceMaterial = value; }
    private LacePullPhase lacePullPhase { get => lane.LacePullPhase; set => lane.LacePullPhase = value; }
    private float laceFeedElapsed { get => lane.LaceFeedElapsed; set => lane.LaceFeedElapsed = value; }
    private Vector3 lacePullHandStart { get => lane.LacePullHandStart; set => lane.LacePullHandStart = value; }
    private Vector3 laceFeedTailStart { get => lane.LaceFeedTailStart; set => lane.LaceFeedTailStart = value; }
    private XRBaseInputInteractor laceGripToRelease { get => lane.LaceGripToRelease; set => lane.LaceGripToRelease = value; }
    private Vector3 previousLaceTip { get => lane.PreviousLaceTip; set => lane.PreviousLaceTip = value; }
    private bool laceDispensing { get => lane.LaceDispensing; set => lane.LaceDispensing = value; }
    private bool firstEyeletThreaded { get => lane.FirstEyeletThreaded; set => lane.FirstEyeletThreaded = value; }
    private bool hasLaceTipSample { get => lane.HasLaceTipSample; set => lane.HasLaceTipSample = value; }
    private bool laceArmed { get => lane.LaceArmed; set => lane.LaceArmed = value; }
    private Transform latchedWrongEyelet { get => lane.LatchedWrongEyelet; set => lane.LatchedWrongEyelet = value; }
    private GameObject wrongEyeletFlash { get => lane.WrongEyeletFlash; set => lane.WrongEyeletFlash = value; }
    private float wrongEyeletFlashUntil { get => lane.WrongEyeletFlashUntil; set => lane.WrongEyeletFlashUntil = value; }

    private void WithFinishingLane(FinishingLane target, Action action)
    {
        FinishingLane previous = lane;
        lane = target;
        try { action(); }
        finally { lane = previous; }
    }

    private void BeginParallelFinishing()
    {
        parallelFinishingLanes = new[] { new FinishingLane(), new FinishingLane() };
        parallelFocus = parallelFinishingLanes[0];
        for (int i = 0; i < parallelFinishingLanes.Length; i++)
        {
            WorkshopShoeSide side = i == 0 ? WorkshopShoeSide.Left : WorkshopShoeSide.Right;
            WithFinishingLane(parallelFinishingLanes[i], () => BeginStagedFinishingShoe(side));
        }
        Show("FINISH EITHER SHOE", "Both shoes are ready to brush.",
            "Switch between them any time. Each shoe keeps its own progress.");
        PublishParallelFinishingHint();
    }

    private void TickParallelFinishing()
    {
        foreach (FinishingLane work in parallelFinishingLanes)
            WithFinishingLane(work, TickActiveFinishingStage);

        if (laceDispenser != null)
            SetLaceContainerEnabled(FindSupplyLane(null, CanTakeLace) != null);

        if (parallelFinishingLanes[0].Stage != Stage.InsoleComplete ||
            parallelFinishingLanes[1].Stage != Stage.InsoleComplete)
        {
            PublishParallelFinishingHint();
            return;
        }
        CleanUpParallelFinishing();
        QueuePairReturnToTray();
    }

    private void CleanUpParallelFinishing()
    {
        if (!HasParallelFinishing) return;
        foreach (FinishingLane work in parallelFinishingLanes)
            WithFinishingLane(work, () =>
            {
                StopShoeLacing();
                if (looseInsole != null)
                {
                    looseInsole.gameObject.SetActive(false);
                    Destroy(looseInsole.gameObject);
                    looseInsole = null;
                    looseInsoleGrab = null;
                }
                if (insolePlacementHighlight != null)
                {
                    SetInsolePlacementHighlight(false);
                    Destroy(insolePlacementHighlight);
                    insolePlacementHighlight = null;
                }
            });
        parallelFinishingLanes = null;
        parallelFocus = null;
        publishedFinishingHint = default;
        WorkshopUnguidedAssist.PairFinishingHint(null, null, null, null);
        StopShoeLacing(); // Shared dispenser and blueprint, only after both lanes are done.
    }

    private void FocusFinishingLane()
    {
        if (InParallelLane) parallelFocus = lane;
    }

    private void FollowFinishingLaceInteraction()
    {
        if (!InParallelLane) return;
        bool held = IsLooseLaceHeld() && looseLaceTip != null;
        if (held && (!lane.HintHeldLace ||
            (looseLaceTip.position - lane.HintLacePosition).sqrMagnitude > 0.025f * 0.025f))
        {
            lane.HintLacePosition = looseLaceTip.position;
            FocusFinishingLane();
        }
        lane.HintHeldLace = held;
    }

    private void PublishParallelFinishingHint()
    {
        if (parallelFocus == null) return;
        if (parallelFocus.Stage == Stage.InsoleComplete)
            parallelFocus = parallelFocus == parallelFinishingLanes[0] ? parallelFinishingLanes[1] : parallelFinishingLanes[0];
        FinishingLane work = parallelFocus;
        var current = (work, work.Stage, work.ActiveSectionIndex, work.LaceRouteIndex, work.LaceRowIndex,
            work.LacePullPhase, work.FirstEyeletThreaded, work.LooseLaceGrab != null, work.LaceGuide);
        if (publishedFinishingHint == current) return;
        publishedFinishingHint = current;

        string side = work.ActiveFinishingSide == WorkshopShoeSide.Right ? "Right" : "Left";
        string key = $"finishing-{side}-{work.Stage}";
        Transform section = null;
        string sectionName = "current section";
        if (work.ActiveSectionIndex >= 0 && work.ActiveSectionIndex < work.Sections.Count)
        {
            SurfaceSection currentSection = work.Sections[work.ActiveSectionIndex];
            section = currentSection.Root;
            sectionName = currentSection.Name;
        }
        Transform target;
        string hint;
        switch (work.Stage)
        {
            case Stage.Cleaning:
                key += $"-{work.ActiveSectionIndex}";
                hint = $"Use the shoe brush on {sectionName}.";
                target = section;
                break;
            case Stage.RemovePolishLid:
                hint = "Open the polish container before taking cream.";
                target = polishLid != null ? polishLid : polishRoot;
                break;
            case Stage.ApplyCream:
                key += $"-{work.ActiveSectionIndex}";
                hint = $"Take polish cream, then apply it to {sectionName}.";
                target = section;
                break;
            case Stage.BuffPolish:
                key += $"-{work.ActiveSectionIndex}";
                hint = $"Buff the cream on {sectionName} with the wiping cloth.";
                target = section;
                break;
            case Stage.DispenseInsole:
                hint = "Take the matching insole from the container.";
                target = insoleContainer;
                break;
            case Stage.AttachInsole:
                hint = "Place and release the matching insole inside this shoe.";
                target = work.InsolePlacementHighlight != null ? work.InsolePlacementHighlight.transform : work.FinishingShoe;
                break;
            case Stage.Lacing:
                DescribeFinishingLaceHint(work, ref key, out hint, out target);
                break;
            default:
                return;
        }
        WorkshopUnguidedAssist.PairFinishingHint(key, side, hint, target);
    }

    private void DescribeFinishingLaceHint(FinishingLane work, ref string key, out string hint, out Transform target)
    {
        key += $"-{work.LaceRouteIndex}-{work.LaceRowIndex}-{work.LacePullPhase}-{work.FirstEyeletThreaded}";
        int tip = work.ActiveLaceRoute != null && work.LaceRouteIndex >= 0 &&
            work.LaceRouteIndex < work.ActiveLaceRoute.Length ? work.ActiveLaceRoute[work.LaceRouteIndex].End + 1 : 1;
        target = work.LaceGuide != null ? work.LaceGuide.transform : work.FinishingShoe;
        if (work.LooseLaceGrab == null)
        {
            key += "-pickup";
            hint = "Take a lace from the Shoelace Container.";
            target = laceContainer;
            return;
        }
        switch (work.LacePullPhase)
        {
            case LacePullPhase.Feeding:
                hint = "Wait for the tip to come out of its exit eyelet.";
                target = null; // The tip is briefly inside the shoe.
                break;
            case LacePullPhase.AwaitEndPickup:
                hint = $"Pick up Tip {tip}, the other end of this shoe's lace.";
                break;
            case LacePullPhase.AwaitRegrab:
                hint = $"Re-grab Tip {tip} where it came out.";
                break;
            case LacePullPhase.Pulling:
                hint = $"Hold Tip {tip} and pull up and away until the lace is seated.";
                target = work.LooseLaceGrab.transform;
                break;
            default:
                hint = $"Insert Tip {tip} into the next eyelet shown on the blueprint.";
                break;
        }
    }

    private bool OwnsFinishingContact(Vector3 position, Stage otherStage)
    {
        if (!InParallelLane) return true;
        FinishingLane other = OtherFinishingLane();
        if (other.Stage != otherStage || other.ActiveSectionIndex < 0 ||
            other.ActiveSectionIndex >= other.Sections.Count || !ValidActiveSection()) return true;
        Bounds own = GetRendererBounds(sections[activeSectionIndex].Renderers);
        Bounds competing = GetRendererBounds(other.Sections[other.ActiveSectionIndex].Renderers);
        return (position - own.center).sqrMagnitude <= (position - competing.center).sqrMagnitude;
    }

    private FinishingLane OtherFinishingLane() =>
        lane == parallelFinishingLanes[0] ? parallelFinishingLanes[1] : parallelFinishingLanes[0];

    private bool IsCurrentFinishingLane(FinishingLane work) =>
        HasParallelFinishing ? work == parallelFinishingLanes[0] || work == parallelFinishingLanes[1] : work == lane;

    private FinishingLane FindSupplyLane(IXRSelectInteractor hand, Predicate<FinishingLane> canReceive)
    {
        if (!HasParallelFinishing) return canReceive(lane) ? lane : null;
        FinishingLane left = parallelFinishingLanes[0], right = parallelFinishingLanes[1];
        bool useLeft = canReceive(left), useRight = canReceive(right);
        if (!useLeft) return useRight ? right : null;
        if (!useRight) return left;
        if (hand == null) return parallelFocus ?? left;
        // The two controllers give a deterministic choice when both shoes
        // need stock; one controller can still serve either eligible shoe.
        if (hand.handedness == InteractorHandedness.Left) return left;
        if (hand.handedness == InteractorHandedness.Right) return right;
        return parallelFocus ?? left;
    }

    private bool CanTakeInsole(FinishingLane work) =>
        (work.Stage == Stage.DispenseInsole || work.Stage == Stage.AttachInsole) &&
        work.LooseInsole == null && !work.DispensingInsole;

    private bool CanTakeLace(FinishingLane work) =>
        work.Stage == Stage.Lacing && !work.LaceDispensing &&
        work.LooseLaceGrab == null && work.LacePullPhase == LacePullPhase.None;

    private void SetLaceContainerEnabled(bool enabled)
    {
        if (laceDispenser != null && laceDispenser.enabled != enabled) laceDispenser.enabled = enabled;
    }

    private bool CanUseIndexForCurrentLace(XRBaseInputInteractor hand)
    {
        if (!InParallelLane) return true;
        var other = OtherFinishingLane();
        if (SameLaceHand(hand, other.IndexLaceHand)) return false;
        if (looseLaceCollider == null || !looseLaceCollider.enabled ||
            other.LooseLaceCollider == null || !other.LooseLaceCollider.enabled ||
            other.LooseLaceGrab == null || other.LooseLaceGrab.isSelected ||
            other.IndexLaceHand != null) return true;
        Vector3 point = hand.transform.position;
        return looseLaceCollider.bounds.SqrDistance(point) <= other.LooseLaceCollider.bounds.SqrDistance(point);
    }

    private static bool SameLaceHand(XRBaseInputInteractor a, XRBaseInputInteractor b) =>
        a != null && b != null && (a == b || (a.handedness != InteractorHandedness.None && a.handedness == b.handedness));
}
