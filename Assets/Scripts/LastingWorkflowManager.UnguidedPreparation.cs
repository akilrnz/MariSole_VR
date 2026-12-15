using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed partial class LastingWorkflowManager
{
    private sealed class UnguidedPreparation
    {
        public UnguidedMount Mount;
        public PatternGlueZone Glue;
        public Action<PatternGlueZone> GlueCompleted;
        public bool GlueDone;
        public readonly List<StretchPair> Points = new();
        public readonly Dictionary<int, Bounds> RestingPoints = new();
        public readonly HashSet<int> Stretched = new();
        public readonly List<UnguidedNailSite> Nails = new();
        public readonly List<Transform> Unpoked = new();
        public readonly List<Transform> Poked = new();
        public readonly List<LockedNailPose> Poses = new();
        public int Secured;
        public float AccuracyTotal;
        public PairRackState RackState;
        public DryingDisplay RackDisplay;
        public float RackStarted;
        public UnityEngine.Events.UnityAction<UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs> RackRelease;
        public UnguidedFinish Finish;
        public bool CanStretch => GlueDone && Stretched.Count < Points.Count;
        public bool CanNail => GlueDone && Points.Count > 0 && Stretched.Count == Points.Count;
        public bool IsReady => CanNail && Secured == Nails.Count;
    }

    private sealed class UnguidedNailSite
    {
        public StretchPair Point;
        public Transform Unpoked;
        public Transform Poked;
        public Transform Placed;
        public GameObject Marker;
        public Vector3 Position;
        public float Radius;
        public bool Armed;
        public int Hits;
        public float StrikeAccuracy;
    }

    private bool unguidedPreparationActive;
    private UnguidedPreparation unguidedStretchOwner;
    private StretchPair unguidedLatchedPoint;
    private Vector3 unguidedStretchStart;
    private Vector3 unguidedJawOffset;
    private bool unguidedWaitForOpen;
    private float unguidedNextStrike;

    private void BeginUnguidedPreparation(UnguidedMount mount)
    {
        if (mount.Preparation != null)
            return;
        if (!unguidedPreparationActive)
        {
            unguidedPreparationActive = true;
            unguidedNextStrike = 0f;
            WorkshopNailPickup.ReleasedAny += OnUnguidedNailReleased;
            ResolveLastingHammer();
        }

        Transform assembly = mount.Assembly;
        LastingGluePointBootstrap.EnsureForRoot(assembly);
        var prep = new UnguidedPreparation
        {
            Mount = mount,
            Glue = FindDescendant(assembly, "LastingMarginGlue")?.GetComponent<PatternGlueZone>()
        };
        mount.Preparation = prep;
        Transform unstretched = FindDescendant(assembly, "UnstretchPoints");
        Transform finished = FindDescendant(assembly, "StretchPointsFinished");
        if (prep.Glue == null || unstretched == null || finished == null)
        {
            Debug.LogError($"Unguided Lasting: {mount.Side} is missing its margin glue zone or stretch points.", assembly);
            return;
        }
        var indices = new HashSet<int>();
        foreach (Transform point in unstretched)
        {
            if (!TryReadTrailingNumber(point.name, out int index))
                continue;
            Transform target = FindNumberedChild(finished, index);
            if (target == null || !indices.Add(index))
            {
                Debug.LogError($"Unguided Lasting: {mount.Side} stretch point {index} has a missing or duplicate match.", point);
                return;
            }
            prep.Points.Add(new StretchPair { Index = index, Unstretched = point, Finished = target });
        }
        if (prep.Points.Count == 0)
        {
            Debug.LogError($"Unguided Lasting: no numbered stretch points on {mount.Side}.", assembly);
            return;
        }
        prep.Points.Sort((left, right) => left.Index.CompareTo(right.Index));
        foreach (StretchPair point in prep.Points)
        {
            point.Unstretched.gameObject.SetActive(true);
            point.Finished.gameObject.SetActive(false);
            prep.RestingPoints.Add(point.Index, GetStretchBounds(point.Unstretched));
        }
        unstretched.gameObject.SetActive(true);
        finished.gameObject.SetActive(true);

        Transform unpoked = FindDescendant(assembly, "NailPlacement");
        Transform poked = FindDescendant(assembly, "NailPlacementPokedVisuals");
        CaptureAuthoredNailPoses(assembly, unpoked, poked, prep.Unpoked, prep.Poked, prep.Poses);
        foreach (Transform pose in prep.Unpoked)
        {
            Transform guide = FindAuthoredNailGuideFor(pose, unpoked);
            Transform driven = TryReadTrailingNumber(pose.name, out int number) && poked != null
                ? FindNumberedChild(poked, number)
                : null;
            prep.Nails.Add(new UnguidedNailSite
            {
                Unpoked = pose,
                Poked = driven != null && prep.Poked.Contains(driven) ? driven : null,
                Position = guide != null ? guide.position : GetStretchBounds(pose).center,
                Radius = guide != null ? Mathf.Max(0.04f, GetStretchBounds(guide).extents.magnitude + 0.035f) : 0.05f
            });
        }
        if (prep.Unpoked.Count == 0)
            foreach (StretchPair point in prep.Points)
                if (LastingPointRules.RequiresNail(point.Index))
                    prep.Nails.Add(new UnguidedNailSite { Point = point, Radius = 0.05f });

        prep.GlueCompleted = zone =>
        {
            prep.GlueDone = true;
            UnbindUnguidedGlue(prep);
            session?.RecordEvent("LastingGlueComplete", $"{mount.Side} margin glued; its stretch points are unlocked.");
        };
        prep.Glue.Completed += prep.GlueCompleted;
        prep.Glue.ActivateForFreeBonding(1f);
        prep.Glue.RevealFreeBondingPoints(null);
        WorkshopUnguidedAssist.Context("Prepare both shoes for drying");
    }

    private static void UnbindUnguidedGlue(UnguidedPreparation prep)
    {
        if (prep?.Glue == null || prep.GlueCompleted == null)
            return;
        prep.Glue.Completed -= prep.GlueCompleted;
        prep.GlueCompleted = null;
        prep.Glue.Deactivate();
    }

    private void UpdateUnguidedPreparation()
    {
        UnguidedPreparation left = unguidedLeftMount?.Preparation;
        UnguidedPreparation right = unguidedRightMount?.Preparation;
        UpdateUnguidedStretching(left, right);
        UpdateUnguidedHammering(left, right);
        if (dryingZone != null)
        {
            EnableUnguidedRackCarry(left);
            EnableUnguidedRackCarry(right);
        }
        if (left?.IsReady != true || right?.IsReady != true)
            return;

        StopUnguidedPreparation();
        if (dryingZone == null)
            ResumeUnguidedPreparedShoe(left);
        else
            stage = Stage.PairRack;
    }

    private void UpdateUnguidedStretching(UnguidedPreparation left, UnguidedPreparation right)
    {
        if (lastingPlier == null && (left?.CanStretch == true || right?.CanStretch == true))
            lastingPlier = FindFirstObjectByType<LastingPlierController>();
        if (lastingPlier == null || !lastingPlier.IsHeld || !lastingPlier.IsClosed || lastingPlier.JawPoint == null)
        {
            CancelUnguidedStretch();
            return;
        }
        if (unguidedWaitForOpen)
            return;

        Vector3 jaw = lastingPlier.JawPoint.position;
        if (unguidedLatchedPoint == null)
        {
            float best = 0.075f * 0.075f;
            FindUnguidedStretchPoint(left, jaw, ref best);
            FindUnguidedStretchPoint(right, jaw, ref best);
            if (unguidedLatchedPoint == null)
                return;
            unguidedStretchStart = unguidedLatchedPoint.Unstretched.localPosition;
            unguidedJawOffset = unguidedLatchedPoint.Unstretched.position - jaw;
            lastingPlier.SendHapticImpulse(0.35f, 0.08f);
        }
        Transform point = unguidedLatchedPoint.Unstretched;
        Vector3 origin = point.parent.TransformPoint(unguidedStretchStart);
        point.position = jaw + unguidedJawOffset;
        if ((point.position - origin).sqrMagnitude < 0.008f * 0.008f)
            return;
        Bounds moving = GetStretchBounds(point);
        Bounds target = GetStretchBounds(unguidedLatchedPoint.Finished);
        Bounds forgiving = target;
        forgiving.Expand(0.06f);
        if (forgiving.Intersects(moving) || (moving.center - target.center).sqrMagnitude <= 0.055f * 0.055f)
        {
            CompleteUnguidedStretch(unguidedStretchOwner, unguidedLatchedPoint);
            unguidedLatchedPoint = null;
            unguidedStretchOwner = null;
            unguidedWaitForOpen = true;
        }
    }

    private void FindUnguidedStretchPoint(UnguidedPreparation prep, Vector3 jaw, ref float best)
    {
        if (prep?.CanStretch != true)
            return;
        foreach (StretchPair point in prep.Points)
        {
            if (prep.Stretched.Contains(point.Index))
                continue;
            float distance = prep.RestingPoints[point.Index].SqrDistance(jaw);
            if (distance > best)
                continue;
            best = distance;
            unguidedStretchOwner = prep;
            unguidedLatchedPoint = point;
        }
    }

    private void CancelUnguidedStretch()
    {
        if (unguidedLatchedPoint?.Unstretched != null)
            unguidedLatchedPoint.Unstretched.localPosition = unguidedStretchStart;
        unguidedLatchedPoint = null;
        unguidedStretchOwner = null;
        unguidedWaitForOpen = false;
    }

    private void CompleteUnguidedStretch(UnguidedPreparation prep, StretchPair point)
    {
        if (!prep.CanStretch || !prep.Stretched.Add(point.Index))
            return;
        point.Unstretched.gameObject.SetActive(false);
        point.Finished.gameObject.SetActive(true);
        WorkshopSettingsMenu.PlayEffect(WorkshopProceduralSfx.LeatherStretch, point.Finished.position, 0.38f);
        lastingPlier?.SendHapticImpulse(0.72f, 0.13f);
        session?.RecordEvent("LastingPointStretched", $"{prep.Mount.Side} StretchPoint{point.Index} completed.");
        if (prep.CanNail)
            ShowUnguidedNailSites(prep);
    }

    private void ShowUnguidedNailSites(UnguidedPreparation prep)
    {
        foreach (UnguidedNailSite site in prep.Nails)
        {
            if (site.Point != null)
                site.Position = GetStretchBounds(site.Point.Finished).center;
            site.Marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            site.Marker.name = $"{prep.Mount.Side} Nail Site";
            site.Marker.transform.SetPositionAndRotation(site.Position, prep.Mount.Assembly.rotation);
            site.Marker.transform.localScale = new Vector3(0.018f, 0.004f, 0.018f);
            site.Marker.GetComponent<Collider>().enabled = false;
            GluingPatternSlot.SetGuideColor(site.Marker.GetComponent<Renderer>(), new Color(0.96f, 0.88f, 0.71f));
        }
        session?.RecordEvent("LastingNailingStarted", $"{prep.Mount.Side}: {prep.Nails.Count} nail sites unlocked.");
    }

    private void OnUnguidedNailReleased(WorkshopNailPickup nail)
    {
        if (LastingAssessmentPaused || !unguidedPreparationActive || nail == null || nail.IsHeld)
            return;
        Vector3 center = GetRendererBoundsOrDefault(nail.transform).center;
        UnguidedPreparation owner = null;
        UnguidedNailSite site = null;
        float best = float.PositiveInfinity;
        FindUnguidedNailSite(unguidedLeftMount?.Preparation, center, ref owner, ref site, ref best);
        FindUnguidedNailSite(unguidedRightMount?.Preparation, center, ref owner, ref site, ref best);
        if (!TryPlaceUnguidedNail(owner, site, nail, center))
        {
            if (owner != null && site?.Placed != null)
                NoteLastingMistake(owner.Mount.Side, 2);
            WorkshopUnguidedAssist.RejectedNailRelease(nail.transform);
        }
    }

    private static void FindUnguidedNailSite(UnguidedPreparation prep, Vector3 center,
        ref UnguidedPreparation owner, ref UnguidedNailSite chosen, ref float best)
    {
        if (prep?.CanNail != true)
            return;
        foreach (UnguidedNailSite site in prep.Nails)
        {
            float distance = (site.Position - center).sqrMagnitude;
            // Include occupied sites in proximity ranking so a second drop on
            // the same site cannot silently fill its neighbour.
            if (distance > site.Radius * site.Radius || distance >= best)
                continue;
            best = distance;
            owner = prep;
            chosen = site;
        }
    }

    private bool TryPlaceUnguidedNail(UnguidedPreparation prep, UnguidedNailSite site, WorkshopNailPickup nail, Vector3 center)
    {
        if (prep?.CanNail != true || site == null || site.Placed != null || site.Hits > 0 ||
            (site.Position - center).sqrMagnitude > site.Radius * site.Radius)
            return false;

        Quaternion rotation = site.Unpoked != null ? site.Unpoked.rotation : AlignNailToLasting(nail.transform, prep.Mount.Assembly);
        nail.ConsumeForWorkflow();
        site.Placed = site.Unpoked != null ? site.Unpoked : nail.transform;
        SetNailVisualVisible(site.Placed, true);
        if (site.Unpoked == null)
        {
            site.Placed.SetPositionAndRotation(site.Position, rotation);
            site.Placed.position += site.Position - GetRendererBoundsOrDefault(site.Placed).center;
            site.Placed.SetParent(prep.Mount.Assembly, true);
        }
        LockNailVisualToAssembly(site.Placed);
        ClearUnguidedNailMarker(site);
        return true;
    }

    private void UpdateUnguidedHammering(UnguidedPreparation left, UnguidedPreparation right)
    {
        bool held = hammer != null && hammer.IsHeld;
        UnguidedPreparation owner = null;
        UnguidedNailSite chosen = null;
        float best = HammerContactRadius;
        float accuracy = 0f;
        FindUnguidedStrike(left, held, ref owner, ref chosen, ref best, ref accuracy);
        FindUnguidedStrike(right, held, ref owner, ref chosen, ref best, ref accuracy);
        if (chosen == null)
            return;
        unguidedNextStrike = Time.time + 0.2f;
        RegisterUnguidedStrike(owner, chosen, accuracy);
    }

    private void FindUnguidedStrike(UnguidedPreparation prep, bool held,
        ref UnguidedPreparation owner, ref UnguidedNailSite chosen, ref float best, ref float accuracy)
    {
        if (prep?.CanNail != true || prep.IsReady)
            return;
        foreach (UnguidedNailSite site in prep.Nails)
        {
            if (site.Placed == null || site.Hits >= HammerHitsPerNail)
                continue;
            if (!held)
            {
                site.Armed = false;
                continue;
            }
            Vector3 contact = GetRendererBoundsOrDefault(site.Placed).center;
            float distance = Vector3.Distance(hammer.HeadPosition, contact);
            if (distance >= HammerWindupDistance)
                site.Armed = true;
            if (distance > best || !site.Armed || Time.time < unguidedNextStrike)
                continue;
            float approach = hammer.GetApproachSpeed(contact);
            float speed = hammer.HeadVelocity.magnitude;
            float alignment = speed > 0.001f ? approach / speed : 0f;
            if (approach < MinimumHammerApproachSpeed || alignment < MinimumStrikeAlignment)
                continue;
            owner = prep;
            chosen = site;
            best = distance;
            accuracy = 0.6f * (1f - Mathf.Clamp01(distance / HammerContactRadius)) +
                0.4f * Mathf.InverseLerp(MinimumStrikeAlignment, 1f, alignment);
        }
    }

    private void RegisterUnguidedStrike(UnguidedPreparation prep, UnguidedNailSite site, float accuracy)
    {
        if (!prep.CanNail || site.Placed == null || site.Hits >= HammerHitsPerNail)
            return;
        site.Armed = false;
        site.Hits++;
        site.StrikeAccuracy += accuracy;
        hammer?.PlayImpactFeedback(site.Hits >= HammerHitsPerNail ? 0.85f : 0.68f,
            site.Hits >= HammerHitsPerNail ? 0.14f : 0.09f, Mathf.Lerp(0.78f, 1f, accuracy));
        session?.RecordEvent("LastingNailStrike", $"{prep.Mount.Side} {site.Placed.name}: {site.Hits}/{HammerHitsPerNail}.");
        if (site.Hits < HammerHitsPerNail)
            return;
        prep.AccuracyTotal += site.StrikeAccuracy / HammerHitsPerNail;
        prep.Secured++;
        Transform finalVisual = site.Poked != null ? site.Poked : site.Placed;
        if (finalVisual != site.Placed)
            SetNailVisualVisible(site.Placed, false);
        SetNailVisualVisible(finalVisual, true);
        LockNailVisualToAssembly(finalVisual);
        session?.RecordEvent("LastingNailSecured", $"{prep.Mount.Side} nail {prep.Secured}/{prep.Nails.Count}.");
    }

    private static void ClearUnguidedNailMarker(UnguidedNailSite site)
    {
        if (site.Marker == null)
            return;
        site.Marker.SetActive(false);
        Destroy(site.Marker.GetComponent<Renderer>().sharedMaterial);
        Destroy(site.Marker);
        site.Marker = null;
    }

    private void StopUnguidedPreparation()
    {
        if (!unguidedPreparationActive)
            return;
        unguidedPreparationActive = false;
        CancelUnguidedStretch();
        WorkshopNailPickup.ReleasedAny -= OnUnguidedNailReleased;
        foreach (UnguidedPreparation prep in new[] { unguidedLeftMount?.Preparation, unguidedRightMount?.Preparation })
        {
            if (prep == null)
                continue;
            UnbindUnguidedGlue(prep);
            foreach (UnguidedNailSite site in prep.Nails)
                ClearUnguidedNailMarker(site);
        }
    }

    private void ResumeUnguidedPreparedShoe(UnguidedPreparation prep)
    {
        authoredNailPoses.Clear();
        pokedNailPoses.Clear();
        lockedNailPoses.Clear();
        nailTargets.Clear();
        activeNailVisual = null;
        lastingNailsScored = prep.Secured;
        lastingNailAccuracyTotal = prep.AccuracyTotal;
        foreach (UnguidedNailSite site in prep.Nails)
        {
            if (site.Point != null)
                nailTargets.Add(site.Point);
            Transform finalVisual = site.Poked != null ? site.Poked : site.Placed;
            if (site.Unpoked != null && site.Unpoked != finalVisual)
                authoredNailPoses.Add(site.Unpoked);
            pokedNailPoses.Add(finalVisual);
            lockedNailPoses.Add(prep.Poses.Find(pose => pose.Nail == finalVisual) ?? new LockedNailPose
            {
                Nail = finalVisual, Parent = finalVisual.parent, LocalPosition = finalVisual.localPosition,
                LocalRotation = finalVisual.localRotation, LocalScale = finalVisual.localScale
            });
        }
        activeNailTarget = prep.Nails.Count;
        FinishNailing();
    }

    private void ResolveLastingHammer()
    {
        hammer = FindFirstObjectByType<WorkshopHammerController>(FindObjectsInactive.Include);
        if (hammer != null)
            return;
        Transform root = FindTransformByNormalizedName("Hammer");
        if (root == null)
            return;
        XRGrabInteractable grab = root.GetComponent<XRGrabInteractable>() ?? ConfigureGrab(root.gameObject);
        hammer = root.gameObject.AddComponent<WorkshopHammerController>();
        hammer.Configure(grab);
    }
}
