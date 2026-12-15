using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed partial class LastingWorkflowManager
{
    private enum PairFinishStep { Nails, Heel, Loosening, Pull, Dock, Glue, Outsole, Done }

    private sealed class UnguidedFinish
    {
        public UnguidedPreparation Prep;
        public PairFinishStep Step;
        public readonly List<Transform> Nails = new();
        public Transform Shoe, Pull, Heel, Preview, SoleReference, Outsole, Final, Output;
        public Bounds OutsoleTarget;
        public XRGrabInteractable Grab, HeelGrab, SoleGrab;
        public UnityAction<SelectExitEventArgs> Released, SoleReleased;
        public PatternGlueZone Glue;
        public Action<PatternGlueZone> GlueCompleted;
        public Coroutine HeelRoutine;
        public Pose PullRest;
        public bool Right => Prep.Mount.Side == WorkshopShoeSide.Right;
        public string Side => Prep.Mount.Side.ToString();
    }

    private UnguidedFinish clawOwner;
    private Transform pairClawNail;
    private Vector3 pairClawStart;
    private Vector3 pairOutsoleSlotAxis;
    private XRBaseInputInteractor[] pairHeelInteractors;

    private UnguidedFinish LeftFinish => unguidedLeftMount?.Preparation?.Finish;
    private UnguidedFinish RightFinish => unguidedRightMount?.Preparation?.Finish;

    private void BeginUnguidedFinish(UnguidedPreparation prep)
    {
        if (prep.RackState != PairRackState.Returned || prep.Finish != null)
            return;
        prep.RackState = PairRackState.Resumed;
        UnbindRackRelease(prep);
        var finish = new UnguidedFinish { Prep = prep, Shoe = prep.Mount.Assembly };
        finish.Final = finish.Right ? finalRightShoeAsset : finalShoeAsset;
        foreach (UnguidedNailSite site in prep.Nails)
        {
            Transform secured = site.Poked != null ? site.Poked : site.Placed;
            if (secured != null && secured.gameObject.activeInHierarchy)
                finish.Nails.Add(secured);
        }
        prep.Finish = finish;
        session?.RecordEvent("LastingNailRemovalStarted", $"{finish.Side} returned to its own stand.");
        if (finish.Nails.Count == 0)
            BeginUnguidedHeel(finish);
    }

    private void UpdateUnguidedFinish()
    {
        if (LeftFinish == null && RightFinish == null)
            return;
        UpdateUnguidedHeelGrip();
        if (hammer == null || !hammer.IsHeld)
        {
            pairClawNail = null;
            clawOwner = null;
            return;
        }
        Vector3 claw = hammer.ClawPosition;
        if (pairClawNail == null)
        {
            float best = ClawLatchDistance * ClawLatchDistance;
            FindClawNail(LeftFinish, claw, ref best);
            FindClawNail(RightFinish, claw, ref best);
            if (pairClawNail != null)
            {
                pairClawStart = claw;
                hammer.SendHapticImpulse(0.24f, 0.035f);
            }
            return;
        }
        if ((claw - pairClawStart).sqrMagnitude < ClawPullDistance * ClawPullDistance)
            return;
        Transform removed = pairClawNail;
        UnguidedFinish owner = clawOwner;
        pairClawNail = null;
        clawOwner = null;
        owner.Nails.Remove(removed);
        SetNailVisualVisible(removed, false);
        WorkshopSettingsMenu.PlayEffect(WorkshopProceduralSfx.NailPull, removed.position, 0.42f);
        hammer.SendHapticImpulse(0.5f, 0.07f);
        session?.RecordEvent("LastingNailRemoved", $"{owner.Side}: {owner.Nails.Count} nails remaining.");
        if (owner.Nails.Count == 0)
            BeginUnguidedHeel(owner);
    }

    private void UpdateUnguidedHeelGrip()
    {
        UnguidedFinish left = LeftFinish;
        UnguidedFinish right = RightFinish;
        if (pairHeelInteractors == null || (left?.Step != PairFinishStep.Heel && right?.Step != PairFinishStep.Heel))
            return;
        foreach (XRBaseInputInteractor hand in pairHeelInteractors)
        {
            if (hand == null || !hand.isActiveAndEnabled || hand.hasSelection ||
                !hand.selectInput.ReadWasPerformedThisFrame())
                continue;
            Vector3 position = hand.transform.position;
            float l = HeelGripDistance(left, position);
            float r = HeelGripDistance(right, position);
            if (Mathf.Min(l, r) <= 0.12f * 0.12f)
                StartUnguidedHeelAnimation(l <= r ? left : right);
        }
    }

    private static float HeelGripDistance(UnguidedFinish finish, Vector3 hand) =>
        finish?.Step == PairFinishStep.Heel && finish.HeelGrab != null
            ? GetColliderOrRendererBounds(finish.HeelGrab.transform).SqrDistance(hand)
            : float.PositiveInfinity;

    private void FindClawNail(UnguidedFinish finish, Vector3 claw, ref float best)
    {
        if (finish?.Step != PairFinishStep.Nails) return;
        foreach (Transform nail in finish.Nails)
        {
            if (nail == null || !nail.gameObject.activeInHierarchy) continue;
            float distance = GetStretchBounds(nail).SqrDistance(claw);
            if (distance > best) continue;
            best = distance;
            pairClawNail = nail;
            clawOwner = finish;
        }
    }

    private void BeginUnguidedHeel(UnguidedFinish finish)
    {
        session?.RecordEvent("LastingNailRemovalComplete", $"{finish.Side}: all nails removed.");
        finish.Pull = FindDescendant(finish.Shoe, "PullFromLasting");
        finish.Heel = FindDescendant(finish.Pull, "PullPart");
        if (finish.Pull == null)
        {
            // Fallback authoring: keep the last mesh on its stand, not in the carried upper.
            Transform lastMesh = FindDescendant(finish.Shoe, "ShoeLastMesh");
            if (lastMesh != null) lastMesh.SetParent(finish.Shoe.parent, true);
            finish.Pull = finish.Shoe;
        }
        else
        {
            ShowOnlyPullingVisualsOnLastingAsset(finish.Shoe, finish.Pull);
            foreach (Collider collider in finish.Shoe.GetComponents<Collider>())
                collider.enabled = false;
            LockNestedLastingPhysics(finish.Pull);
            foreach (Collider collider in finish.Pull.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
        }
        if (finish.Heel == null)
        {
            EnableUnguidedWholePull(finish);
            return;
        }
        finish.Step = PairFinishStep.Heel;
        finish.Heel.SetLocalPositionAndRotation(PullPartDefaultLocalPosition, PullPartDefaultLocalRotation);
        Bounds bounds = GetStretchBounds(finish.Heel);
        var handle = new GameObject($"{finish.Side} Heel Grip");
        handle.transform.SetParent(finish.Heel.parent, true);
        handle.transform.position = bounds.center;
        SetWorldScale(handle.transform, Vector3.one);
        var colliderHandle = handle.AddComponent<BoxCollider>();
        colliderHandle.size = Vector3.Max(bounds.size, Vector3.one * 0.04f);
        colliderHandle.isTrigger = true;
        finish.HeelGrab = ConfigureGrab(handle);
        colliderHandle.isTrigger = true;
        finish.HeelGrab.trackPosition = false;
        finish.HeelGrab.trackRotation = false;
        finish.HeelGrab.selectEntered.AddListener(_ => StartUnguidedHeelAnimation(finish));
        pairHeelInteractors ??= FindObjectsByType<XRBaseInputInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        session?.RecordEvent("LastingPullPartStarted", $"{finish.Side} heel unlocked.");
    }

    private void StartUnguidedHeelAnimation(UnguidedFinish finish)
    {
        if (LastingAssessmentPaused || finish?.Step != PairFinishStep.Heel) return;
        finish.Step = PairFinishStep.Loosening;
        finish.HeelRoutine = StartCoroutine(AnimateUnguidedHeel(finish));
    }

    private IEnumerator AnimateUnguidedHeel(UnguidedFinish finish)
    {
        Vector3 start = finish.Heel.localPosition;
        Quaternion rotation = finish.Heel.localRotation;
        float elapsed = 0f;
        while (elapsed < HeelPullAnimationDuration)
        {
            if (LastingAssessmentPaused) { yield return null; continue; }
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / HeelPullAnimationDuration);
            finish.Heel.SetLocalPositionAndRotation(Vector3.Lerp(start, PullPartPulledLocalPosition, t),
                Quaternion.Slerp(rotation, PullPartPulledLocalRotation, t));
            yield return null;
        }
        finish.Heel.SetLocalPositionAndRotation(PullPartPulledLocalPosition, PullPartPulledLocalRotation);
        if (finish.HeelGrab != null)
        {
            finish.HeelGrab.enabled = false;
            Destroy(finish.HeelGrab.gameObject);
            finish.HeelGrab = null;
        }
        finish.HeelRoutine = null;
        session?.RecordEvent("LastingPullPartComplete", $"{finish.Side} heel loosened.");
        EnableUnguidedWholePull(finish);
    }

    private void EnableUnguidedWholePull(UnguidedFinish finish)
    {
        finish.Step = PairFinishStep.Pull;
        finish.PullRest = new Pose(finish.Pull.position, finish.Pull.rotation);
        finish.Grab = ConfigureGrab(finish.Pull.gameObject);
        finish.Grab.selectMode = InteractableSelectMode.Single;
        finish.Released = args =>
        {
            if (!args.isCanceled && !finish.Grab.isSelected) StartCoroutine(ResolvePairShoeRelease(finish, finish.Step));
        };
        finish.Grab.selectExited.AddListener(finish.Released);
        session?.RecordEvent("LastingWholeShoePullStarted", $"{finish.Side} shoe ready for removal.");
    }

    private IEnumerator ResolvePairShoeRelease(UnguidedFinish finish, PairFinishStep step)
    {
        yield return null;
        if (LastingAssessmentPaused || finish.Grab == null || finish.Grab.isSelected ||
            finish.Step != step || finish.Released == null)
            yield break;
        if (step == PairFinishStep.Pull)
        {
            if ((finish.Pull.position - finish.PullRest.position).sqrMagnitude < LastPullDistance * LastPullDistance)
            {
                finish.Pull.SetPositionAndRotation(finish.PullRest.position, finish.PullRest.rotation);
                yield break;
            }
            UnbendUnguidedShoe(finish);
        }
        if (finish.Step == PairFinishStep.Dock)
        {
            Bounds shoeBounds = GetRendererBoundsOrDefault(finish.Shoe);
            if (IsInsideOutsoleGluingZone(shoeBounds))
                DockUnguidedOutsoleWorkpiece(finish);
        }
    }

    private void UnbendUnguidedShoe(UnguidedFinish finish)
    {
        Vector3 center = GetRendererBoundsOrDefault(finish.Pull).center;
        finish.Grab.selectExited.RemoveListener(finish.Released);
        if (finish.Pull != finish.Shoe)
        {
            finish.Grab.enabled = false;
            finish.Pull.gameObject.SetActive(false);
        }
        SetNamedVisual(finish.Shoe, "ShoeLastMesh", false);
        SetNamedVisual(finish.Shoe, "UnstretchPoints", false);
        SetNamedVisual(finish.Shoe, "UnstretchedUpperMesh", true);
        SetNamedVisual(finish.Shoe, "StretchPointsFinished", true);
        SetNamedVisual(finish.Shoe, "Midsole", true);
        finish.Shoe.position += center - GetRendererBoundsOrDefault(finish.Shoe).center;
        finish.Grab = ConfigureGrab(finish.Shoe.gameObject);
        finish.Grab.selectMode = InteractableSelectMode.Single;
        finish.Grab.selectExited.AddListener(finish.Released);
        finish.Step = PairFinishStep.Dock;
        WorkshopSettingsMenu.PlayEffect(WorkshopProceduralSfx.LeatherPull, center, 0.48f);
        session?.RecordEvent("LastingUpperRemovedFromLast", $"{finish.Side} upper removed and unbent.");
    }

    private static void SetNamedVisual(Transform root, string name, bool active)
    {
        Transform child = FindDescendant(root, name);
        if (child != null) child.gameObject.SetActive(active);
    }

    private void DockUnguidedOutsoleWorkpiece(UnguidedFinish finish)
    {
        if (finish.Step != PairFinishStep.Dock || outsoleGluingZone == null)
            return;
        Bounds zone = GetColliderOrRendererBounds(outsoleGluingZone);
        finish.Grab.selectExited.RemoveListener(finish.Released);
        finish.Grab.enabled = false;
        finish.Preview = finish.Shoe;
        if (FindFinalOutsole(finish.Final) != null)
        {
            finish.Preview = Instantiate(finish.Final.gameObject).transform;
            finish.Preview.name = $"{finish.Side} - Ready for Outsole";
            finish.SoleReference = FindFinalOutsole(finish.Preview);
            finish.SoleReference.gameObject.SetActive(false);
            foreach (XRBaseInteractable interactable in finish.Preview.GetComponentsInChildren<XRBaseInteractable>(true))
                interactable.enabled = false;
            foreach (Collider collider in finish.Preview.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            finish.Preview.gameObject.SetActive(true);
            ApplySelectedLeatherToFinishedShoe(finish.Preview);
        }
        Transform preview = finish.Preview;
        Quaternion authored = finish.Final != null ? finish.Final.rotation : outsoleGluingZone.rotation;
        preview.SetPositionAndRotation(zone.center, authored * Quaternion.Euler(180f, 0f, 0f));
        Bounds shape = GetRendererBoundsOrDefault(preview);
        if (pairOutsoleSlotAxis == Vector3.zero)
            pairOutsoleSlotAxis = shape.size.x <= shape.size.z ? Vector3.right : Vector3.forward;
        Vector3 axis = pairOutsoleSlotAxis;
        float gap = Mathf.Max(0.13f, Vector3.Dot(shape.extents, axis) + 0.055f);
        Vector3 slot = zone.center + (finish.Right ? 1f : -1f) * gap * axis;
        preview.position += new Vector3(slot.x - shape.center.x, zone.max.y + 0.003f - shape.min.y,
            slot.z - shape.center.z);
        SetBodyStationary(preview.gameObject);

        if (finish.SoleReference != null)
        {
            AddOutsolePrepMidsole(preview, finish.Prep.Mount.MidsoleTarget, finish.SoleReference, finish.Shoe.rotation);
            finish.OutsoleTarget = GetStretchBounds(finish.SoleReference);
            finish.Shoe.gameObject.SetActive(false);
        }
        else
            finish.OutsoleTarget = GetRendererBoundsOrDefault(preview);
        Transform midsole = FindDescendant(preview, "Midsole");
        float surface = TryGetRendererBounds(midsole, out Bounds midsoleBounds)
            ? midsoleBounds.max.y : finish.OutsoleTarget.max.y;
        finish.Glue = CreateFallbackOutsoleGlueZone(preview, finish.OutsoleTarget, surface);
        finish.GlueCompleted = _ => EnableUnguidedOutsole(finish);
        finish.Glue.Completed += finish.GlueCompleted;
        finish.Step = PairFinishStep.Glue;
        finish.Glue.ActivateForFreeBonding(1f);
        finish.Glue.RevealFreeBondingPoints(null);
        session?.RecordEvent("LastingOutsoleGlueStarted", $"{finish.Side} outsole margin ready.");
    }

    private void EnableUnguidedOutsole(UnguidedFinish finish)
    {
        if (finish.Step != PairFinishStep.Glue || finish.Glue?.IsComplete != true)
            return;
        finish.Outsole = ResolveOutsolePickup(finish.Right, finish.Final);
        if (finish.Outsole == null)
        {
            Debug.LogError($"Unguided Lasting needs a {finish.Side} outsole pickup.", this);
            return;
        }
        UnbindUnguidedOutsoleGlue(finish);
        finish.Outsole.gameObject.SetActive(true);
        finish.SoleGrab = ConfigureGrab(finish.Outsole.gameObject);
        finish.SoleGrab.selectMode = InteractableSelectMode.Single;
        finish.SoleReleased = args =>
        {
            if (!args.isCanceled && !finish.SoleGrab.isSelected) StartCoroutine(ResolvePairOutsoleRelease(finish));
        };
        finish.SoleGrab.selectExited.AddListener(finish.SoleReleased);
        finish.Step = PairFinishStep.Outsole;
        session?.RecordEvent("LastingOutsoleGlueComplete", $"{finish.Side} outsole unlocked.");
    }

    private IEnumerator ResolvePairOutsoleRelease(UnguidedFinish finish)
    {
        yield return null;
        if (LastingAssessmentPaused || finish.Step != PairFinishStep.Outsole ||
            finish.SoleReleased == null || finish.SoleGrab.isSelected)
            yield break;
        var other = finish.Right ? LeftFinish : RightFinish;
        Bounds bounds = GetRendererBoundsOrDefault(finish.Outsole);
        float d = (bounds.center - finish.OutsoleTarget.center).sqrMagnitude;
        float wrongDistance = other?.Preview != null && (other.Step == PairFinishStep.Glue || other.Step == PairFinishStep.Outsole)
            ? (bounds.center - other.OutsoleTarget.center).sqrMagnitude : float.PositiveInfinity;
        bool wrongSide = wrongDistance < d && wrongDistance <= OutsoleSnapDistance * OutsoleSnapDistance;
        if (d > OutsoleSnapDistance * OutsoleSnapDistance || wrongSide)
        {
            if (wrongSide) NoteLastingMistake(finish.Prep.Mount.Side, 4);
            WorkshopUnguidedAssist.RejectedMeshRelease(finish.Outsole, "Outsole released outside its matching placement.");
            yield break;
        }
        finish.SoleGrab.selectExited.RemoveListener(finish.SoleReleased);
        finish.SoleReleased = null;
        finish.SoleGrab.enabled = false;
        if (finish.Final != null && finish.Preview != finish.Shoe)
        {
            finish.Outsole.gameObject.SetActive(false);
            finish.Preview.gameObject.SetActive(false);
            Destroy(finish.Preview.gameObject);
        }
        else
        {
            finish.Outsole.position += finish.OutsoleTarget.center - bounds.center;
            finish.Outsole.SetParent(finish.Shoe, true);
            SetBodyStationary(finish.Outsole.gameObject);
        }
        CompleteUnguidedFinishedShoe(finish);
    }

    private void CompleteUnguidedFinishedShoe(UnguidedFinish finish)
    {
        Transform output = finish.Final != null && finish.SoleReference != null ? finish.Final : finish.Shoe;
        RegisterLastedShoe(output, finish.Prep.Mount.Side);
        finish.Output = output;
        finish.Step = PairFinishStep.Done;
        session?.RecordEvent(finish.Right ? "RightLastingCompleted" : "LastingCompleted", $"{finish.Side} outsole attached.");
        if (LeftFinish?.Step != PairFinishStep.Done || RightFinish?.Step != PairFinishStep.Done ||
            session?.CurrentProcess != WorkshopProcess.Lasting)
            return;

        ReviewUnguidedLastingAttempt();
    }

    private WorkshopTrayAccessory RegisterLastedShoe(Transform output, WorkshopShoeSide side)
    {
        ApplySelectedLeatherToFinishedShoe(output);
        output.gameObject.SetActive(true);
        var grab = ConfigureGrab(output.gameObject);
        grab.selectMode = InteractableSelectMode.Single;
        var identity = output.GetComponent<WorkshopTrayItemIdentity>() ??
            output.gameObject.AddComponent<WorkshopTrayItemIdentity>();
        identity.Configure(session?.SelectedShoe?.ShoeId, side, WorkshopTrayItemStage.LastedShoe);
        var accessory = output.GetComponent<WorkshopTrayAccessory>() ??
            output.gameObject.AddComponent<WorkshopTrayAccessory>();
        accessory.Configure(grab);
        return accessory;
    }

    private bool OfferUnguidedFinishHint(UnguidedPreparation prep)
    {
        UnguidedFinish finish = prep.Finish;
        if (finish == null) return false;
        (string clue, Transform target) = finish.Step switch
        {
            PairFinishStep.Nails => ("Use the hammer claw to lift the remaining nails.", hammer?.transform),
            PairFinishStep.Heel => ("Grip the heel to loosen it.", finish.Heel),
            PairFinishStep.Pull => ("Lift the loosened upper off the last.", finish.Pull),
            PairFinishStep.Dock => ("Place the removed upper in the outsole gluing area.", outsoleGluingZone),
            PairFinishStep.Glue => ("Coat the outsole bonding points completely.", pairBrushHint ?? finish.Glue?.transform),
            PairFinishStep.Outsole => ("Attach the outsole that matches this side.", finish.Outsole),
            _ => (null, null)
        };
        if (clue == null) return false;
        WorkshopUnguidedAssist.PairLastingHint($"{finish.Side}:{finish.Step}", $"{finish.Side} shoe: {clue}", target);
        return true;
    }

    private static void UnbindUnguidedOutsoleGlue(UnguidedFinish finish)
    {
        if (finish.Glue == null || finish.GlueCompleted == null) return;
        finish.Glue.Completed -= finish.GlueCompleted;
        finish.GlueCompleted = null;
        finish.Glue.Deactivate();
    }

    private void ClearUnguidedFinish(UnguidedFinish finish)
    {
        if (finish == null) return;
        if (finish.HeelRoutine != null) StopCoroutine(finish.HeelRoutine);
        if (finish.HeelGrab != null) Destroy(finish.HeelGrab.gameObject);
        if (finish.Grab != null && finish.Released != null)
            finish.Grab.selectExited.RemoveListener(finish.Released);
        if (finish.SoleGrab != null && finish.SoleReleased != null)
            finish.SoleGrab.selectExited.RemoveListener(finish.SoleReleased);
        finish.Released = null;
        finish.SoleReleased = null;
        UnbindUnguidedOutsoleGlue(finish);
        if (finish.Preview != null && finish.Preview != finish.Shoe)
            Destroy(finish.Preview.gameObject);
        pairClawNail = null;
        clawOwner = null;
    }
}
