using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed partial class LastingWorkflowManager
{
    private enum PairRackState { None, Ready, Drying, Dry, Returned, Resumed }
    private float nextPairHintRefresh;
    private Transform pairBrushHint;
    private Transform pairPlierHint;

    private void RefreshUnguidedLastingHint()
    {
        if (Time.unscaledTime < nextPairHintRefresh)
            return;
        nextPairHintRefresh = Time.unscaledTime + 0.25f;

        var left = unguidedLeftMount;
        var right = unguidedRightMount;
        var camera = Camera.main;
        if (camera != null && left != null && right != null &&
            (right.StandPose.position - camera.transform.position).sqrMagnitude <
            (left.StandPose.position - camera.transform.position).sqrMagnitude)
            (left, right) = (right, left);
        if (!OfferPairHint(left, allowWait: false) && !OfferPairHint(right, allowWait: false) &&
            !OfferPairHint(left, allowWait: true))
            OfferPairHint(right, allowWait: true);
    }

    private bool OfferPairHint(UnguidedMount mount, bool allowWait)
    {
        if (mount == null)
            return false;
        string side = mount.Side.ToString();
        var prep = mount.Preparation;
        if (!mount.IsFitted)
            return Offer("fit", "Match the stitched upper to the Shoe Last on the same side.", mount.Last);
        if (!mount.IsMounted)
            return Offer("stand", "Release the fitted upper over its matching stand.",
                FindNearestNamedTransform(mount.StandPose.position, "ShoeLastStand") ??
                    FindNearestNamedTransform(mount.StandPose.position, "Stand"));
        if (!mount.MidsoleInstalled)
            return Offer("midsole", "Take a midsole from the container and fit it beneath the upper.", midsoleContainer);
        if (prep == null)
            return false;
        switch (prep.RackState)
        {
            case PairRackState.Ready:
                return Offer("rack", "Carry the secured assembly to the drying rack and release it.",
                    dryingZone != null ? dryingZone.parent : null);
            case PairRackState.Drying:
                return allowWait && Offer("waiting", "Wait until this shoe's countdown finishes.", mount.Assembly);
            case PairRackState.Dry:
                return Offer("return", "Take the dried shoe back to its own stand.", mount.Assembly);
            case PairRackState.Returned:
                return Offer("remove-nails", "Return the dried upper to its own stand, then use the hammer claw to pull out its nails.", hammer?.transform);
            case PairRackState.Resumed:
                return OfferUnguidedFinishHint(prep);
        }
        if (!prep.GlueDone)
        {
            if (pairBrushHint == null)
                pairBrushHint = FindTransformByNormalizedName("GlueBrush") ??
                    FindTransformByNormalizedName("PaintBrush3v2");
            return Offer("glue", "Dip the brush in Rugby and coat all the points on the margin.", pairBrushHint ?? prep.Glue?.transform);
        }
        if (prep.CanStretch)
        {
            if (pairPlierHint == null)
                pairPlierHint = FindFirstObjectByType<LastingPlierController>()?.transform;
            return Offer("stretch", "Use the plier to pull the remaining leather tabs down. Any tab can go first.", pairPlierHint);
        }
        if (prep.CanNail && !prep.IsReady)
        {
            foreach (UnguidedNailSite site in prep.Nails)
                if (site.Placed != null && site.Hits < HammerHitsPerNail)
                    return Offer("hammer", "Raise the hammer, then strike a placed nail directly.", hammer?.transform);
            return Offer("nail", "Take a nail from the box and release it on any empty marked site.", lastingNailBox);
        }
        return false;

        bool Offer(string action, string clue, Transform target)
        {
            WorkshopUnguidedAssist.PairLastingHint($"{side}:{action}", $"{side} shoe: {clue}", target);
            return true;
        }
    }

    private void EnableUnguidedRackCarry(UnguidedPreparation prep)
    {
        if (prep?.IsReady != true || prep.RackState != PairRackState.None || prep.Mount.Grab == null)
            return;
        prep.RackState = PairRackState.Ready;
        prep.RackRelease = args =>
        {
            if (!args.isCanceled && !prep.Mount.Grab.isSelected)
                StartCoroutine(ResolveUnguidedRackRelease(prep, prep.RackState));
        };
        prep.Mount.Grab.selectMode = InteractableSelectMode.Single;
        prep.Mount.Grab.selectExited.AddListener(prep.RackRelease);
        prep.Mount.Grab.enabled = true;
        session?.RecordEvent("LastingNailingComplete", $"{prep.Mount.Side}: {prep.Secured} nails secured.");
    }

    private IEnumerator ResolveUnguidedRackRelease(UnguidedPreparation prep, PairRackState releasedFrom)
    {
        yield return null; // XR applies its final hand pose on release.
        if (LastingAssessmentPaused || prep.Mount.Grab == null || prep.Mount.Grab.isSelected || prep.RackRelease == null ||
            prep.RackState != releasedFrom || dryingZone == null)
            yield break;
        if (releasedFrom == PairRackState.Ready)
            TryDockUnguidedShoeForDrying(prep);
        else if (releasedFrom == PairRackState.Dry)
            TryReturnUnguidedDriedShoe(prep);
    }

    private void TryDockUnguidedShoeForDrying(UnguidedPreparation prep)
    {
        if (prep.RackState != PairRackState.Ready)
            return;
        Transform assembly = prep.Mount.Assembly;
        Bounds bounds = GetRendererBoundsOrDefault(assembly);
        Bounds zone = GetColliderOrRendererBounds(dryingZone);
        Bounds tolerance = zone;
        tolerance.Expand(0.55f);
        if (!tolerance.Intersects(bounds) && (bounds.center - zone.center).sqrMagnitude > 0.65f * 0.65f)
            return;

        float side = prep.Mount.Side == WorkshopShoeSide.Left ? -1f : 1f;
        Vector3 axis = zone.size.x >= zone.size.z ? Vector3.right : Vector3.forward;
        assembly.rotation = dryingZone.rotation;
        RestorePreparationNails(prep);
        Bounds rotated = GetRendererBoundsOrDefault(assembly);
        float halfSlotGap = Mathf.Max(0.16f, Vector3.Dot(rotated.extents, axis) + 0.025f,
            Vector3.Dot(zone.extents, axis) * 0.47f);
        // Use a common spacing for both assemblies, even when mirrored geometry differs.
        var other = prep == unguidedLeftMount?.Preparation ? unguidedRightMount : unguidedLeftMount;
        if (other?.Preparation?.RackState == PairRackState.Drying || other?.Preparation?.RackState == PairRackState.Dry)
        {
            Bounds there = GetRendererBoundsOrDefault(other.Assembly);
            halfSlotGap = Mathf.Max(halfSlotGap, Vector3.Dot(there.extents, axis) + 0.025f);
        }
        Vector3 slot = zone.center + axis * side * halfSlotGap;
        assembly.position += slot - rotated.center;
        RestorePreparationNails(prep);
        SetBodyStationary(assembly.gameObject);
        prep.RackState = PairRackState.Drying;
        prep.Mount.Grab.enabled = false;
        prep.RackStarted = Time.time;
        prep.RackDisplay = CreateDryingProgressBar(slot + Vector3.up * (side < 0f ? 0.30f : 0.44f),
            prep.Mount.Side + " · ");
        SetDryingZoneVisuals(false);
        if (dryingTickSource == null || !dryingTickSource.isPlaying)
            StartDryingClock(zone.center);
        session?.RecordEvent("LastingDryingStarted", $"{prep.Mount.Side}: {DryingDuration:0}s.");
    }

    private void UpdateUnguidedRack()
    {
        var left = unguidedLeftMount?.Preparation;
        var right = unguidedRightMount?.Preparation;
        bool wasDrying = left?.RackState == PairRackState.Drying || right?.RackState == PairRackState.Drying;
        UpdateUnguidedDrying(left);
        UpdateUnguidedDrying(right);
        if (wasDrying && left?.RackState != PairRackState.Drying && right?.RackState != PairRackState.Drying)
            dryingTickSource?.Stop();
    }

    private void UpdateUnguidedDrying(UnguidedPreparation prep)
    {
        if (prep?.RackState != PairRackState.Drying)
            return;
        RestorePreparationNails(prep);
        UpdateDryingProgressBar(prep.RackDisplay, prep.RackStarted, prep.Mount.Side + " · ");
        if (Time.time - prep.RackStarted < DryingDuration)
            return;
        prep.RackState = PairRackState.Dry;
        DestroyDryingDisplay(prep.RackDisplay);
        prep.RackDisplay = null;
        prep.Mount.Grab.enabled = true;
        WorkshopSettingsMenu.PlayEffect(WorkshopProceduralSfx.Completion, prep.Mount.Assembly.position, 0.48f);
        session?.RecordEvent(prep.Mount.Side == WorkshopShoeSide.Right ? "RightLastingDryingComplete" :
            "LastingDryingComplete", $"{prep.Mount.Side} drying timer completed.");
    }

    private void TryReturnUnguidedDriedShoe(UnguidedPreparation prep)
    {
        if (prep.RackState != PairRackState.Dry)
            return;
        UnguidedMount mount = prep.Mount;
        Vector3 position = mount.Assembly.position;
        float distance = Vector3.Distance(position, mount.StandPose.position);
        UnguidedMount other = mount == unguidedLeftMount ? unguidedRightMount : unguidedLeftMount;
        float otherDistance = other != null ? Vector3.Distance(position, other.StandPose.position) : float.PositiveInfinity;
        if (distance > StandSnapDistance || distance >= otherDistance)
        {
            if (otherDistance <= StandSnapDistance && otherDistance < distance)
                NoteLastingMistake(mount.Side, 3);
            return;
        }
        mount.Assembly.SetPositionAndRotation(mount.StandPose.position, mount.StandPose.rotation);
        mount.Assembly.localScale = mount.StandScale;
        RestorePreparationNails(prep);
        SetBodyStationary(mount.Assembly.gameObject);
        prep.RackState = PairRackState.Returned;
        mount.Grab.enabled = false;
        BeginUnguidedFinish(prep);
    }

    private static void RestorePreparationNails(UnguidedPreparation prep)
    {
        foreach (LockedNailPose pose in prep.Poses)
            RestoreLockedNailLocalPose(pose);
    }

    private static void UnbindRackRelease(UnguidedPreparation prep)
    {
        if (prep?.RackRelease == null)
            return;
        if (prep.Mount.Grab != null)
            prep.Mount.Grab.selectExited.RemoveListener(prep.RackRelease);
        prep.RackRelease = null;
    }

    private void ClearUnguidedRack()
    {
        foreach (UnguidedPreparation prep in new[] { unguidedLeftMount?.Preparation, unguidedRightMount?.Preparation })
        {
            if (prep == null)
                continue;
            UnbindRackRelease(prep);
            ClearUnguidedFinish(prep.Finish);
            DestroyDryingDisplay(prep.RackDisplay);
            prep.RackDisplay = null;
        }
    }
}
