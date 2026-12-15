using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Presentation only: no collider, snap, or scoring state is changed here.
public sealed class WorkshopUnguidedAssist : MonoBehaviour
{
    private sealed class Guide
    {
        public Renderer Renderer;
        public bool Requested;
        public WorkshopProcess Process;
        public int Order;
        public bool WasForcedOff;
        public Transform VisualRoot;
    }

    private sealed class Release
    {
        public XRGrabInteractable Grab;
        public float Time;
        public Vector3 Position;
        public bool Rejected;
        public bool ReceiverChecked;
    }

    private readonly Dictionary<Renderer, Guide> guides = new();
    private readonly List<Renderer> staleGuides = new();
    private readonly Dictionary<XRGrabInteractable, Release> releases = new();
    private readonly List<XRGrabInteractable> staleGrabs = new();
    private readonly HashSet<XRGrabInteractable> subscribed = new();
    private readonly Dictionary<string, int> hintCounts = new();
    private readonly List<(Transform item, Vector3 contact, Renderer triedGuide, string meshRejection)> pendingRejections = new();
    private WorkshopSessionManager session;
    private int guideOrder;
    private WorkshopProcess process;
    private string step;
    private string clue;
    private Transform suggestedObject;
    private int suggestedOrder;
    private Transform highlightedTarget;
    private bool pairLastingContext;
    private Transform pairLastingTarget;
    private string pairFinishingSide;
    private Transform pairFinishingTarget;
    private GameObject toolHint;
    private GameObject rejectionMarker;
    private readonly Dictionary<Renderer, Material[]> rejectedMeshMaterials = new();
    private Material rejectedMeshTint;
    private float meshFlashUntil;
    private AudioSource errorSource;
    private AudioClip errorClip;
    private float hintUntil, errorUntil, nextScan;

    public string HintText { get; private set; }
    internal string HintSideLabel => pairFinishingSide;
    public bool CanAsk => session != null && session.CurrentProcess > WorkshopProcess.ShoeSelection &&
        session.CurrentProcess < WorkshopProcess.Completed &&
        (!hintCounts.TryGetValue(StepKey, out int count) || count < 2);
    private string StepKey => ((int)process).ToString() + ":" + (step ?? string.Empty);

    private static WorkshopUnguidedAssist Current
    {
        get
        {
            if (WorkshopGuidanceMode.IsGuided || !Application.isPlaying || WorkshopSessionManager.Instance == null)
                return null;
            GameObject owner = WorkshopSessionManager.Instance.gameObject;
            var assist = owner.GetComponent<WorkshopUnguidedAssist>() ?? owner.AddComponent<WorkshopUnguidedAssist>();
            assist.OnProcessChanged(WorkshopSessionManager.Instance.CurrentProcess);
            return assist;
        }
    }

    internal static WorkshopUnguidedAssist ForWrist() => Current;

    public static void SetGuide(GameObject visual, bool requested)
    {
        if (visual == null || Current is not WorkshopUnguidedAssist assist) return;
        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            assist.TrackGuide(renderer, requested, visual.transform);
    }

    public static void SetGuide(Renderer renderer, bool requested)
    {
        if (renderer != null) Current?.TrackGuide(renderer, requested, renderer.transform);
    }

    public static void Suggest(Transform target)
    {
        if (target == null || Current is not WorkshopUnguidedAssist assist) return;
        if (assist.suggestedObject == target) return;
        assist.suggestedObject = target;
        assist.suggestedOrder = ++assist.guideOrder;
    }

    public static void Context(string title) => Current?.UpdateContext(title);

    internal static void PairFinishingHint(string key, string side, string hint, Transform target)
    {
        if (Current is not WorkshopUnguidedAssist assist) return;
        if (key == null)
        {
            if (assist.pairFinishingSide == null) return;
            assist.pairFinishingSide = null;
            assist.pairFinishingTarget = null;
            assist.step = null;
            assist.clue = null;
            assist.suggestedObject = null;
            assist.ClearHint();
            return;
        }
        if (assist.step != key || assist.pairFinishingTarget != target) assist.ClearHint();
        assist.pairFinishingSide = side;
        assist.pairFinishingTarget = target;
        assist.step = key;
        assist.clue = hint;
    }

    internal static void PairLastingHint(string key, string hint, Transform target)
    {
        if (Current is not WorkshopUnguidedAssist assist)
            return;
        if (key == null)
        {
            if (assist.pairLastingContext)
            {
                assist.pairLastingContext = false;
                assist.pairLastingTarget = null;
                assist.step = null;
                assist.clue = null;
                assist.ClearHint();
            }
            return;
        }
        if (assist.step != key || assist.pairLastingTarget != target)
            assist.ClearHint();
        assist.pairLastingContext = true;
        assist.pairLastingTarget = target;
        assist.step = key;
        assist.clue = hint;
    }

    public static void ClearSuggestion(Transform target = null)
    {
        if (Current is WorkshopUnguidedAssist assist &&
            (target == null || assist.suggestedObject == target)) assist.suggestedObject = null;
    }

    // A validator calls this only for a rejected interaction. The XR release
    // record prevents hover, physics Stay, or repeated polling from counting.
    public static void RejectedRelease(Transform item, Vector3 contact, Renderer triedGuide = null)
    {
        if (item != null && Current is WorkshopUnguidedAssist assist)
            assist.pendingRejections.Add((item, contact, triedGuide, null));
    }

    internal static void RejectedNailRelease(Transform nail)
        => RejectedMeshRelease(nail, "Nail released outside an available nail site.");

    internal static void RejectedMeshRelease(Transform item, string details)
    {
        if (item != null && Current is WorkshopUnguidedAssist assist)
            assist.pendingRejections.Add((item, default, null, details));
    }

    // Free bonding validates the actual XR release itself. Do not play the
    // generic placement sound or show the generic rejection toast here.
    internal static void FlashFreeBondingRejection(Transform pattern)
    {
        if (!WorkshopGuidanceMode.IsGuided && Current is WorkshopUnguidedAssist assist)
            assist.FlashRejectedMesh(pattern, "Released pattern was rejected.");
    }

    internal static void RestoreFreeBondingMeshColors()
    {
        if (Current is WorkshopUnguidedAssist assist)
            assist.RestoreRejectedMeshes();
    }

    private void FlashRejectedMesh(Transform item, string details)
    {
        if (item == null)
            return;
        RestoreRejectedMeshes();
        if (rejectedMeshTint == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return;
            rejectedMeshTint = new Material(shader) { name = "Unguided Placement Rejection Tint" };
            rejectedMeshTint.SetColor("_BaseColor", new Color(1f, 0.12f, 0.08f));
        }

        foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || (renderer is not MeshRenderer && renderer is not SkinnedMeshRenderer) ||
                PatternGlueZone.IsGlueMarker(renderer.transform))
                continue;
            Material[] original = renderer.sharedMaterials;
            if (original.Length == 0)
                continue;
            rejectedMeshMaterials.Add(renderer, original);
            Material[] red = new Material[original.Length];
            for (int i = 0; i < red.Length; i++)
                red[i] = rejectedMeshTint;
            renderer.sharedMaterials = red;
        }
        meshFlashUntil = Time.unscaledTime + 0.5f;
        session.RecordEvent("UnguidedPlacementRejected", details);
    }

    private void RestoreRejectedMeshes()
    {
        foreach (var entry in rejectedMeshMaterials)
            if (entry.Key != null)
                entry.Key.sharedMaterials = entry.Value;
        rejectedMeshMaterials.Clear();
    }

    private void Awake()
    {
        session = GetComponent<WorkshopSessionManager>();
        process = session.CurrentProcess;
        session.ProcessChanged += OnProcessChanged;
        ScanGrabs();
    }

    private void OnDestroy()
    {
        if (session != null) session.ProcessChanged -= OnProcessChanged;
        foreach (XRGrabInteractable grab in subscribed)
            if (grab != null) grab.selectExited.RemoveListener(OnReleased);
        foreach (Guide guide in guides.Values)
            if (guide.Renderer != null) guide.Renderer.forceRenderingOff = guide.WasForcedOff;
        RestoreRejectedMeshes();
        if (rejectedMeshTint != null) Destroy(rejectedMeshTint);
        if (errorClip != null) Destroy(errorClip);
    }

    private void OnProcessChanged(WorkshopProcess next)
    {
        if (process == next) return;
        RestoreRejectedMeshes();
        process = next;
        pairLastingContext = false;
        pairLastingTarget = null;
        pairFinishingSide = null;
        pairFinishingTarget = null;
        step = null;
        clue = null;
        ClearHint();
        suggestedObject = null;
    }

    private void TrackGuide(Renderer renderer, bool requested, Transform visualRoot)
    {
        if (!guides.TryGetValue(renderer, out Guide entry))
        {
            entry = new Guide { Renderer = renderer, WasForcedOff = renderer.forceRenderingOff };
            guides.Add(renderer, entry);
        }
        if (requested && (!entry.Requested || entry.Process != process)) entry.Order = ++guideOrder;
        entry.Requested = requested;
        entry.Process = process;
        entry.VisualRoot = visualRoot;
        ApplyGuide(entry);
    }

    private void ApplyGuide(Guide guide)
    {
        Renderer renderer = guide.Renderer;
        bool isHint = guide.Requested && highlightedTarget != null && Time.unscaledTime < hintUntil &&
            (renderer.transform == highlightedTarget || renderer.transform.IsChildOf(highlightedTarget));
        renderer.forceRenderingOff = guide.WasForcedOff || !isHint;
    }

    private void ScanGrabs()
    {
        foreach (XRGrabInteractable grab in FindObjectsByType<XRGrabInteractable>(FindObjectsSortMode.None))
            if (grab.gameObject.scene == gameObject.scene && subscribed.Add(grab))
                grab.selectExited.AddListener(OnReleased);
        staleGrabs.Clear();
        foreach (XRGrabInteractable grab in subscribed)
            if (grab == null) staleGrabs.Add(grab);
        foreach (XRGrabInteractable grab in staleGrabs)
        {
            subscribed.Remove(grab);
            releases.Remove(grab);
        }
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        if (args.isCanceled || args.interactableObject is not XRGrabInteractable grab || grab.isSelected) return;
        releases[grab] = new Release { Grab = grab, Time = Time.unscaledTime, Position = grab.transform.position };
    }

    private void LateUpdate()
    {
        float now = Time.unscaledTime;
        if (now >= nextScan) { nextScan = now + 0.35f; ScanGrabs(); }
        if (hintUntil > 0f && now >= hintUntil)
        {
            hintUntil = 0f;
            highlightedTarget = null;
            if (toolHint != null) toolHint.SetActive(false);
        }
        if (rejectionMarker != null && now >= errorUntil) rejectionMarker.SetActive(false);
        if (rejectedMeshMaterials.Count > 0 && now >= meshFlashUntil) RestoreRejectedMeshes();
        staleGuides.Clear();
        foreach (var pair in guides)
            if (pair.Key == null) staleGuides.Add(pair.Key); else ApplyGuide(pair.Value);
        foreach (Renderer stale in staleGuides) guides.Remove(stale);
        foreach (var attempt in pendingRejections)
        {
            if (attempt.item == null) continue;
            XRGrabInteractable grab = attempt.item.GetComponentInParent<XRGrabInteractable>();
            if (grab == null) grab = attempt.item.GetComponentInChildren<XRGrabInteractable>(true);
            if (grab != null && releases.TryGetValue(grab, out Release release) &&
                !release.Rejected && now - release.Time < 0.45f)
            {
                release.Rejected = true;
                if (attempt.meshRejection != null)
                    FlashRejectedMesh(attempt.item, attempt.meshRejection);
                else
                    FlashRejection(attempt.contact, attempt.triedGuide);
            }
        }
        pendingRejections.Clear();
        foreach (Release release in releases.Values)
        {
            if (release.Rejected || release.ReceiverChecked || now - release.Time < 0.07f ||
                now - release.Time > 0.35f || release.Grab == null) continue;
            release.ReceiverChecked = true;
            CheckWrongReceiver(release);
        }
    }

    private void CheckWrongReceiver(Release release)
    {
        if (release.Grab.TryGetComponent(out PatternTray tray))
        {
            CheckWrongTrayStation(release, tray);
            return;
        }
        if (process != WorkshopProcess.Lasting ||
            !release.Grab.TryGetComponent(out WorkshopTrayItemIdentity item) ||
            item.Stage != WorkshopTrayItemStage.StitchedUpper || item.ShoeSide == WorkshopShoeSide.Unspecified)
            return;
        string wrongLast = item.ShoeSide == WorkshopShoeSide.Left ? "ShoeLastRight" : "ShoeLastLeft";
        string correctLast = item.ShoeSide == WorkshopShoeSide.Left ? "ShoeLastLeft" : "ShoeLastRight";
        GameObject last = GameObject.Find(wrongLast);
        if (last == null) return;
        Renderer renderer = last.GetComponentInChildren<Renderer>();
        if (renderer == null || Vector3.Distance(release.Position, renderer.bounds.center) > 0.19f) return;
        Renderer correct = GameObject.Find(correctLast)?.GetComponentInChildren<Renderer>();
        if (correct != null && correct.bounds.SqrDistance(release.Position) <= renderer.bounds.SqrDistance(release.Position))
            return;
        release.Rejected = true;
        session.GetComponent<LastingWorkflowManager>()?.NoteLastingMistake(item.ShoeSide, 0);
        FlashRejection(renderer.bounds.center, renderer);
    }

    private void CheckWrongTrayStation(Release release, PatternTray tray)
    {
        if (!tray.NeedsDelivery) return;
        Transform[] stations =
        {
            FindFirstObjectByType<GluingTableTrayZone>()?.transform,
            FindFirstObjectByType<StitchingTableTrayZone>()?.transform,
            LastingTrayPlacement.FindLastingStation()?.transform,
            GameObject.Find("FinishingTableTrayZone")?.transform
        };
        int expected = process switch
        {
            WorkshopProcess.Cutting => 0,
            WorkshopProcess.BondingAndGluing => 1,
            WorkshopProcess.Stitching => 2,
            WorkshopProcess.FinishingAndBoxing => 3,
            _ => -1
        };
        if (expected < 0) return;
        int closest = -1;
        float nearest = 0.26f * 0.26f;
        for (int i = 0; i < stations.Length; i++)
        {
            if (stations[i] == null) continue;
            Collider zone = stations[i].GetComponent<Collider>();
            Vector3 center = zone != null && zone.enabled ? zone.bounds.center : stations[i].position;
            float distance = (center - release.Position).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            closest = i;
        }
        if (closest < 0 || closest == expected) return;
        release.Rejected = true;
        FlashRejection(stations[closest].position);
    }

    private void FlashRejection(Vector3 position, Renderer triedGuide = null)
    {
        if (rejectionMarker == null)
        {
            rejectionMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rejectionMarker.name = "Unguided Invalid Placement Flash";
            rejectionMarker.transform.SetParent(transform);
            Collider collider = rejectionMarker.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            GluingPatternSlot.SetGuideColor(rejectionMarker.GetComponent<Renderer>(), new Color(1f, 0.07f, 0.04f, 0.75f));
        }
        Bounds bounds = triedGuide != null ? triedGuide.bounds : new Bounds(position, Vector3.one * 0.12f);
        rejectionMarker.transform.SetPositionAndRotation(
            new Vector3(bounds.center.x, bounds.max.y + 0.012f, bounds.center.z), Quaternion.identity);
        rejectionMarker.transform.localScale = new Vector3(Mathf.Clamp(bounds.size.x, 0.10f, 0.38f),
            0.009f, Mathf.Clamp(bounds.size.z, 0.10f, 0.38f));
        rejectionMarker.SetActive(true);
        errorUntil = Time.unscaledTime + 0.6f;
        errorSource ??= gameObject.AddComponent<AudioSource>();
        errorSource.playOnAwake = false;
        errorSource.spatialBlend = 0f;
        errorClip ??= CreateErrorSound();
        errorSource.PlayOneShot(errorClip, 0.45f * WorkshopSettingsMenu.EffectGain);
        WorkshopEditablePanels.Instance?.ShowToast("Placement not accepted");
        session.RecordEvent("UnguidedPlacementRejected", "Released item was rejected.");
    }

    private static AudioClip CreateErrorSound()
    {
        const int rate = 22050;
        var samples = new float[rate / 5];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            float fade = Mathf.Sin(Mathf.PI * i / samples.Length);
            samples[i] = Mathf.Sin(2f * Mathf.PI * (370f * t - 260f * t * t)) * fade * 0.65f;
        }
        AudioClip clip = AudioClip.Create("Workshop Placement Rejected", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    public void RequestHint()
    {
        if (!CanAsk) return;
        hintCounts.TryGetValue(StepKey, out int currentCount);
        if (currentCount == 0)
        {
            HintText = LabelFinishingHint(clue ?? "Look at the tools and work surface for the current stage.");
        }
        else
        {
            if (!RevealCurrentTarget())
            {
                HintText = LabelFinishingHint((clue ?? "Check the current workpiece.") +
                    " The task has no placement target to highlight right now.");
                return;
            }
            HintText = LabelFinishingHint("Look for the highlighted target. It will fade in a few seconds.");
        }
        hintCounts[StepKey] = currentCount + 1;
        session.RecordEvent("UnguidedHintUsed", currentCount == 0 ? "Clue requested." : "Temporary target highlight requested.");
    }

    private string LabelFinishingHint(string message) =>
        pairFinishingSide == null ? message : $"{pairFinishingSide} shoe: {message}";

    private bool RevealCurrentTarget()
    {
        if (pairFinishingSide != null) return RevealFinishingTarget();
        if (pairLastingContext)
            return RevealHintObject(pairLastingTarget);

        Guide latest = null;
        foreach (Guide candidate in guides.Values)
            if (candidate.Process == process && candidate.Requested && candidate.Renderer != null &&
                candidate.Renderer.enabled && candidate.Renderer.gameObject.activeInHierarchy &&
                (latest == null || candidate.Order > latest.Order))
                latest = candidate;

        if (latest == null && (suggestedObject == null || !suggestedObject.gameObject.activeInHierarchy)) return false;
        hintUntil = Time.unscaledTime + 4f;
        if (latest != null && (suggestedObject == null || !suggestedObject.gameObject.activeInHierarchy || latest.Order >= suggestedOrder))
        {
            highlightedTarget = latest.VisualRoot;
            return true;
        }
        return RevealHintObject(suggestedObject);
    }

    private bool RevealFinishingTarget()
    {
        Transform target = pairFinishingTarget;
        if (target == null || !target.gameObject.activeInHierarchy) return false;
        foreach (Guide guide in guides.Values)
            if (guide.VisualRoot == target && guide.Requested && guide.Process == process &&
                guide.Renderer != null && guide.Renderer.enabled && guide.Renderer.gameObject.activeInHierarchy)
            {
                // Reveal this shoe's exact authored guide, including its lace color.
                // Do not borrow the last registered guide from the other shoe.
                highlightedTarget = target;
                hintUntil = Time.unscaledTime + 4f;
                return true;
            }
        return RevealHintObject(target);
    }

    private bool RevealHintObject(Transform target)
    {
        if (target == null || !target.gameObject.activeInHierarchy)
            return false;
        hintUntil = Time.unscaledTime + 4f;
        if (toolHint != null) Destroy(toolHint);
        // A render-only copy avoids tinting or changing the usable tool.
        toolHint = BoxingWorkflowManager.CreateGhost(target.gameObject, "Unguided Tool Hint", target);
        toolHint.transform.SetPositionAndRotation(target.position, target.rotation);
        toolHint.transform.localScale *= 1.025f;
        toolHint.SetActive(true);
        return true;
    }

    private void ClearHint()
    {
        HintText = null;
        hintUntil = 0f;
        highlightedTarget = null;
        if (toolHint != null) toolHint.SetActive(false);
    }

    private void UpdateContext(string title)
    {
        if (pairLastingContext || pairFinishingSide != null || string.IsNullOrWhiteSpace(title)) return;
        string upper = title.ToUpperInvariant();
        if (upper.Contains("NOT YET") || upper.Contains("INCOMPLETE") || upper.StartsWith("ALIGN ") ||
            upper.Contains("WRONG") || upper.Contains("OUTSIDE") || upper.Contains("ERROR")) return;
        string key = null;
        string hint = null;
        if (upper.Contains("OUTSOLE")) { key = upper.Contains("GLUE") || upper.Contains("RUGBY") ? "outsole-glue" : "outsole"; hint = "Check the underside of the shoe and match the sole to its side."; }
        else if (upper.Contains("SHOELACE CONTAINER")) { key = "lace-pickup"; hint = "Take a loose lace from the container beside the finishing work area."; }
        else if (upper.Contains("LACE FIRST EYELET")) { key = "lace-first"; hint = "Feed the lace tip into one hole of the first row."; }
        else if (upper.Contains("LACE SECOND EYELET")) { key = "lace-second"; hint = "Cross the first row and feed the tip into the opposite hole."; }
        else if (upper.Contains("MIDSOLE")) { key = "midsole"; hint = "Look for the layer that fits between the last and the bottom of the upper."; }
        else if (process == WorkshopProcess.Lasting && upper.Contains("STRETCH")) { key = upper.Contains("RUGBY") || upper.Contains("GLUE") ? "margin-glue" : "stretch"; hint = key == "margin-glue" ? "Dip the brush and coat the bottom margin before stretching." : "Use the plier to pull the leather toward the bottom of the last."; }
        else if (upper.Contains("IN SOLE") || upper.Contains("INSOLE")) { key = "insole"; hint = "Which part belongs inside the finished shoe? Check the side before fitting it."; }
        else if (upper.Contains("DRY")) { key = upper.Contains("RETURN") ? "return" : "dry"; hint = "The glued upper needs time to set before it can move to the next operation."; }
        else if (upper.Contains("NAIL")) { key = upper.Contains("REMOV") ? "nail-removal" : upper.Contains("HAMMER") ? "hammer" : "nail"; hint = "Check whether the holding nails still need to be secured or removed."; }
        else if (upper.Contains("LASTING") || upper.Contains("SHOE LAST") || upper.Contains("UPPER FITTED")) { key = upper.Contains("STAND") || upper.Contains("FITTED") ? "stand" : "fit"; hint = "Check whether the upper and shoe last are for the same side."; }
        else if (upper.Contains("TISSUE") || upper.Contains("PAPER")) { key = upper.Contains("FOLD") || upper.Contains("COVER") ? "fold" : "paper"; hint = "Think about what should sit underneath the shoes and what folds over them."; }
        else if (upper.Contains("LID")) { key = upper.Contains("LIFT") || upper.Contains("REMOV") ? "lid-off" : "lid-on"; hint = "Check whether the paper and shoes are ready before closing the box."; }
        else if (upper.Contains("BOX")) { key = upper.Contains("RIGHT SHOE") ? "box-right" : upper.Contains("LEFT SHOE") ? "box-left" : "box"; hint = "Look at the empty work area and what still needs to go into the box."; }
        else if (upper.Contains("PLACE BOTH SHOES")) { key = "finish-pair"; hint = "Each shoe has its own work position. Check left versus right."; }
        else if (upper.Contains("TRAY") || upper.StartsWith("MOVE TO ") || upper.StartsWith("MOVE BOTH ")) { key = upper.Contains("COLLECT") || upper.Contains("LOAD") || upper.Contains("RETURN") ? "load" : "delivery"; hint = "Check both sides of the order before carrying the tray to the next station."; }
        else if (upper.Contains("TRACING") || upper.Contains("CHALK")) { key = "tracing"; hint = "Look for the outline points and the tool that marks leather."; }
        else if (upper.Contains("LEATHER")) { key = upper.Contains("SNAP") || upper.Contains("PLACE") || upper.Contains("BRING") ? "leather-snap" : "leather"; hint = "The patterns need a flat sheet of leather before any outline can be drawn."; }
        else if (upper.Contains("CUTTING")) { key = "cutting"; hint = "Follow the current outline with the scissors before moving to another piece."; }
        else if (upper.Contains("STITCH") || upper.Contains("SEAM") || upper.Contains("SPOOL") || upper.Contains("SEW")) { key = upper.Contains("SPOOL") ? "spool" : "sew"; hint = "Check whether the machine is threaded and the seam is lined up with the needle."; }
        else if (upper.Contains("CLEAN") || upper.Contains("POLISH")) { key = upper.Contains("CLEAN") ? "clean" : "polish"; hint = "Check whether the surface still needs brushing, cream, or buffing."; }
        else if (upper.Contains("GLUE") || upper.Contains("RUGBY") || upper.Contains("BOND")) { key = upper.Contains("ASIDE") ? "set-aside" : "bond"; hint = "Check which pieces belong together and whether their bonding surfaces have been prepared."; }

        if (key == null || key == step) return;
        step = key;
        clue = hint;
        ClearHint();
    }
}
