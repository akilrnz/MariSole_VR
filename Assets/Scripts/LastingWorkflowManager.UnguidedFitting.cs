using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed partial class LastingWorkflowManager
{
    private sealed class UnguidedMount
    {
        public WorkshopShoeSide Side;
        public Transform Last;
        public Bounds FitBounds;
        public Transform Assembly;
        public Pose StandPose;
        public Vector3 StandScale;
        public XRGrabInteractable Grab;
        public UnityAction<SelectExitEventArgs> Release;
        public bool IsFitted;
        public bool IsMounted;
        public bool SnapQueued;
        public Transform MidsoleTarget;
        public bool MidsoleInstalled;
        public UnguidedPreparation Preparation;
        public Transform ConsumedUpper;
        public readonly int[] AssessmentMistakes = new int[5];
    }

    private UnguidedMount unguidedLeftMount;
    private UnguidedMount unguidedRightMount;
    private bool unguidedPairFittingActive;
    private bool unguidedPairMidsoleActive;
    private bool unguidedMidsoleDropQueued;

    private bool BeginUnguidedPairFitting()
    {
        if (lastingRight == null || plainLastRight == null)
            return false;

        SetupUnguidedLastingAssessment();
        plainLast.gameObject.SetActive(true);
        plainLastRight.gameObject.SetActive(true);
        unguidedLeftMount = CreateUnguidedMount(WorkshopShoeSide.Left, plainLast, lastingLeft,
            new Pose(authoredStandPosition, authoredStandRotation), authoredStandScale);
        unguidedRightMount = CreateUnguidedMount(WorkshopShoeSide.Right, plainLastRight, lastingRight,
            new Pose(rightStandPosition, rightStandRotation), rightStandScale);
        unguidedPairFittingActive = true;
        stage = Stage.WaitingForUpper;
        nextUpperSearch = 0f;
        WorkshopUnguidedAssist.Context("Fit and mount both uppers");
        session.RecordEvent("LastingStarted", "Both matching lasts and stand positions are available in either order.");
        return true;
    }

    private static UnguidedMount CreateUnguidedMount(WorkshopShoeSide side, Transform last, Transform assembly,
        Pose stand, Vector3 scale) => new()
    {
        Side = side,
        Last = last,
        FitBounds = GetRendererBoundsOrDefault(last),
        Assembly = assembly,
        StandPose = stand,
        StandScale = scale
    };

    private void UpdateUnguidedPairFitting()
    {
        if (Time.unscaledTime < nextUpperSearch) return;
        nextUpperSearch = Time.unscaledTime + 0.12f;
        TryFitUnguidedUpper(unguidedLeftMount, unguidedRightMount);
        TryFitUnguidedUpper(unguidedRightMount, unguidedLeftMount);
    }

    private bool TryFitUnguidedUpper(UnguidedMount mount, UnguidedMount other)
    {
        if (LastingAssessmentPaused || mount.IsFitted) return false;
        Transform upper = FindTaggedStitchedUpper(mount.Side, includeTray: false);
        if (upper == null || IsHeld(upper) || !TryGetRendererBounds(upper, out Bounds upperBounds) ||
            !upper.TryGetComponent(out WorkshopTrayItemIdentity identity))
            return false;

        Vector3 center = upperBounds.center;
        float distance = (center - mount.FitBounds.center).sqrMagnitude;
        if (distance >= (center - other.FitBounds.center).sqrMagnitude)
            return false; // Never consume a left upper over the right last (or vice versa).
        Bounds tolerance = mount.FitBounds;
        tolerance.Expand(UpperFitDistance * 2f);
        if (!tolerance.Intersects(upperBounds) && distance > UpperFitDistance * UpperFitDistance)
            return false;

        Transform assembly = mount.Assembly;
        assembly.gameObject.SetActive(true);
        LockNestedLastingPhysics(assembly);
        Transform finishedPoints = FindDescendant(assembly, "StretchPointsFinished");
        if (finishedPoints != null) finishedPoints.gameObject.SetActive(false);
        Transform midsole = mount.Side == WorkshopShoeSide.Left ? installedMidsole : FindDescendant(assembly, "Midsole");
        if (midsole != null) midsole.gameObject.SetActive(false);
        ApplySelectedLeatherToLastingAssembly(assembly, upper);
        WorkshopTrayItemIdentity workpiece = assembly.GetComponent<WorkshopTrayItemIdentity>() ??
            assembly.gameObject.AddComponent<WorkshopTrayItemIdentity>();
        workpiece.Configure(identity.ShoeId, mount.Side, WorkshopTrayItemStage.LastingWorkpiece);
        assembly.localScale = mount.StandScale;
        assembly.SetPositionAndRotation(mount.FitBounds.center, ResolveFittedAssemblyRotation());
        if (TryGetRendererBounds(assembly, out Bounds fittedBounds))
            assembly.position += mount.FitBounds.center - fittedBounds.center;
        upper.gameObject.SetActive(false);
        mount.ConsumedUpper = upper;
        mount.Last.gameObject.SetActive(false);

        mount.IsFitted = true;
        StartUnguidedLastingClock();
        mount.Grab = ConfigureGrab(assembly.gameObject);
        mount.Release = args => OnUnguidedAssemblyReleased(mount, other, args);
        mount.Grab.selectExited.AddListener(mount.Release);
        session.RecordEvent(mount.Side == WorkshopShoeSide.Left ? "LastingUpperFitted" : "RightLastingUpperFitted",
            $"{mount.Side} upper fitted to its matching Shoe Last.");
        return true;
    }

    private void OnUnguidedAssemblyReleased(UnguidedMount mount, UnguidedMount other, SelectExitEventArgs args)
    {
        if (!unguidedPairFittingActive || mount.IsMounted || mount.SnapQueued ||
            mount.Grab == null || mount.Grab.isSelected || args.isCanceled)
            return;
        mount.SnapQueued = true;
        StartCoroutine(SnapUnguidedAssemblyAfterRelease(mount, other));
    }

    private IEnumerator SnapUnguidedAssemblyAfterRelease(UnguidedMount mount, UnguidedMount other)
    {
        yield return null; // Let XRI apply its final release pose.
        mount.SnapQueued = false;
        TryMountUnguidedAssembly(mount, other);
    }

    private bool TryMountUnguidedAssembly(UnguidedMount mount, UnguidedMount other)
    {
        if (LastingAssessmentPaused || !unguidedPairFittingActive || !mount.IsFitted ||
            mount.IsMounted || mount.Grab == null || mount.Grab.isSelected)
            return false;

        const float mountRadius = 0.30f;
        Vector3 position = mount.Assembly.position;
        float distance = (position - mount.StandPose.position).sqrMagnitude;
        float otherDistance = (position - other.StandPose.position).sqrMagnitude;
        if (distance > mountRadius * mountRadius || distance >= otherDistance)
        {
            if (otherDistance <= mountRadius * mountRadius && otherDistance < distance)
                NoteLastingMistake(mount.Side, 0);
            return false;
        }

        mount.IsMounted = true;
        UnbindUnguidedRelease(mount);
        mount.Assembly.SetPositionAndRotation(mount.StandPose.position, mount.StandPose.rotation);
        mount.Assembly.localScale = mount.StandScale;
        SetBodyStationary(mount.Assembly.gameObject);
        mount.Grab.enabled = false;
        session.RecordEvent("UnguidedLastingStandMounted",
            $"{mount.Side} assembly snapped to its own stand pose.");

        if (unguidedLeftMount.IsMounted && unguidedRightMount.IsMounted)
        {
            unguidedPairFittingActive = false;
            AttachActiveLastingGrab(unguidedLeftMount.Grab);
            if (!BeginUnguidedPairMidsolePlacement())
                SnapActiveAssemblyForMidsole();
        }
        return true;
    }

    private bool BeginUnguidedPairMidsolePlacement()
    {
        if (midsoleContainer == null)
            return false;
        unguidedLeftMount.MidsoleTarget = installedMidsole;
        unguidedRightMount.MidsoleTarget = FindDescendant(unguidedRightMount.Assembly, "Midsole");
        if (unguidedLeftMount.MidsoleTarget == null || unguidedRightMount.MidsoleTarget == null)
            return false;

        stage = Stage.WaitingForMidsole;
        unguidedPairMidsoleActive = true;
        unguidedMidsoleDropQueued = false;
        WorkshopUnguidedAssist.Context("Place both midsoles");
        SetupMidsoleDispenser();
        session.RecordEvent("UnguidedPairMidsoleReady", "Both mounted assemblies are ready for a midsole, in either order.");
        return true;
    }

    private Transform GetMidsoleDispenseTemplate()
    {
        if (!unguidedPairMidsoleActive) return installedMidsole;
        if (!unguidedLeftMount.MidsoleInstalled) return unguidedLeftMount.MidsoleTarget;
        return !unguidedRightMount.MidsoleInstalled ? unguidedRightMount.MidsoleTarget : null;
    }

    private void QueueUnguidedMidsoleDrop(SelectExitEventArgs args)
    {
        if (args.isCanceled || unguidedMidsoleDropQueued || midsoleSource == null ||
            midsoleGrab == null || midsoleGrab.isSelected)
            return;
        unguidedMidsoleDropQueued = true;
        StartCoroutine(PlaceUnguidedMidsoleAfterRelease(midsoleSource));
    }

    private IEnumerator PlaceUnguidedMidsoleAfterRelease(Transform released)
    {
        yield return null;
        unguidedMidsoleDropQueued = false;
        if (released != null && released == midsoleSource &&
            midsoleGrab != null && !midsoleGrab.isSelected)
            TryPlaceUnguidedMidsole(released);
    }

    private bool TryPlaceUnguidedMidsole(Transform released)
    {
        if (LastingAssessmentPaused || !unguidedPairMidsoleActive || stage != Stage.WaitingForMidsole || released == null ||
            released != midsoleSource)
            return false;

        Bounds pickup = GetRendererBoundsOrDefault(released);
        Bounds leftBounds = GetStretchBounds(unguidedLeftMount.MidsoleTarget);
        Bounds rightBounds = GetStretchBounds(unguidedRightMount.MidsoleTarget);
        float leftDistance = (pickup.center - leftBounds.center).sqrMagnitude;
        float rightDistance = (pickup.center - rightBounds.center).sqrMagnitude;
        if (Mathf.Approximately(leftDistance, rightDistance))
            return false;

        bool nearLeft = leftDistance < rightDistance;
        UnguidedMount target = nearLeft ? unguidedLeftMount : unguidedRightMount;
        Bounds targetBounds = nearLeft ? leftBounds : rightBounds;
        Bounds tolerance = targetBounds;
        tolerance.Expand(MidsoleSnapDistance * 2f);
        // Resolve the closest stand before checking availability. Dropping a
        // midsole over an occupied stand must not fill the other stand instead.
        if (target.MidsoleInstalled ||
            (!tolerance.Intersects(pickup) && Mathf.Min(leftDistance, rightDistance) > MidsoleSnapDistance * MidsoleSnapDistance))
            return false;

        if (midsoleGrab != null)
        {
            midsoleGrab.selectExited.RemoveListener(OnMidsoleReleased);
            midsoleGrab.enabled = false;
        }
        released.gameObject.SetActive(false);
        Destroy(released.gameObject);
        midsoleSource = null;
        midsoleGrab = null;
        target.MidsoleInstalled = true;
        target.MidsoleTarget.gameObject.SetActive(true);
        session.RecordEvent("UnguidedMidsoleInstalled", $"{target.Side} midsole snapped to its own stand.");
        BeginUnguidedPreparation(target);

        if (unguidedLeftMount.MidsoleInstalled && unguidedRightMount.MidsoleInstalled)
        {
            unguidedPairMidsoleActive = false;
            if (midsoleDispenser != null) midsoleDispenser.enabled = false;
            GuidedToolCue.Hide();
            stage = Stage.ApplyingLastingGlue;
        }
        else
            GuidedToolCue.Show(midsoleContainer, false);
        return true;
    }

    private void AttachActiveLastingGrab(XRGrabInteractable grab)
    {
        if (lastingGrab != null)
            lastingGrab.selectExited.RemoveListener(OnLastingReleased);
        lastingGrab = grab;
        if (lastingGrab != null)
            lastingGrab.selectExited.AddListener(OnLastingReleased);
    }

    private static void UnbindUnguidedRelease(UnguidedMount mount)
    {
        if (mount == null || mount.Grab == null || mount.Release == null)
            return;
        mount.Grab.selectExited.RemoveListener(mount.Release);
        mount.Release = null;
    }

    private void UnbindUnguidedFitting()
    {
        ClearUnguidedRack();
        StopUnguidedPreparation();
        unguidedPairFittingActive = false;
        unguidedPairMidsoleActive = false;
        UnbindUnguidedRelease(unguidedLeftMount);
        UnbindUnguidedRelease(unguidedRightMount);
    }
}
