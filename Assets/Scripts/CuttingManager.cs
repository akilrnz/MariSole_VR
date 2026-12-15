using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class CuttingAssessmentResult
{
    public float finalScore;
    public float pathAccuracyScore;
    public float coveragePercent;
    public float averageDeviationMillimeters;
    public float maximumDeviationMillimeters;
    public float withinTolerancePercent;
    public int offPathSamples;
    public int sequenceViolations;
    public int completedPatterns;
    public int totalPatterns;
    public float passingScore;

    public bool Passed => finalScore >= passingScore;
}

/// <summary>
/// Validates scissors movement against the closed outlines produced by tracing.
/// The working blade span is validated once per trigger closure while held.
/// </summary>
public sealed class CuttingManager : MonoBehaviour
{
    [Header("Cut Validation")]
    [SerializeField, Min(0.001f)] private float validTolerance = 0.025f;
    [SerializeField, Min(0.001f)] private float bladeStripTolerance = 0.0105f;
    [SerializeField, Min(0.001f)] private float unguidedBladeStripTolerance = 0.012f;
    [SerializeField, Min(0.001f)] private float bladeHeightTolerance = 0.014f;
    [Tooltip("Extra reach for the middle of a pitched blade, only while one end is close to the leather.")]
    [SerializeField, Min(0f)] private float pitchedBladeHeightAllowance = 0.007f;
    [SerializeField, Range(0f, 90f)] private float maximumBladeLineAngle = 44f;
    [SerializeField, Range(0f, 90f)] private float maximumBladeRoll = 78f;
    [SerializeField, Range(0f, 90f)] private float maximumBladePitch = 54f;
    [Tooltip("Spacing for visible cut targets. Each dash needs one verified snip.")]
    [SerializeField, Min(0.008f)] private float dashSpacing = 0.058f;
    [Tooltip("Small blade movement required to prefer the next dash over an already-cut neighbour.")]
    [SerializeField, Min(0.001f)] private float neighbouringDashMovement = 0.005f;
    [SerializeField, Range(0f, 100f)] private float passingScore = 70f;

    [Header("Haptic Guidance")]
    [SerializeField, Min(0.15f)] private float guidancePulseInterval = 0.55f;
    [SerializeField, Range(0f, 1f)] private float guidancePulseStrength = 0.28f;
    [SerializeField, Range(0f, 1f)] private float acceptedCutPulseStrength = 0.80f;

    [Header("Cutting Sound")]
    [Tooltip("Optional override. Defaults to Resources/Audio/ScissorsSnip.")]
    [SerializeField] private AudioClip cuttingSound;
    [SerializeField, Range(0f, 1f)] private float cuttingSoundVolume = 0.65f;
    [SerializeField, Min(0.05f)] private float cuttingSoundInterval = 0.14f;

    private AudioSource cuttingAudio;
    private float nextCutSoundTime = float.NegativeInfinity;
    private float nextCutFeedbackTime;
    private string cutFeedback;
    private Vector3 lastSnipPosition;
    private Vector3 lastAcceptedBladeStart, lastAcceptedBladeEnd;

    [Header("Guide Colors")]
    [Tooltip("Uncut outline that is not currently available remains white.")]
    [SerializeField] private Color waitingColor = Color.white;
    [Tooltip("The next valid section to cut is yellow.")]
    [SerializeField] private Color activeColor = new(1f, 0.85f, 0.05f, 1f);
    [Tooltip("A successfully cut section becomes green.")]
    [SerializeField] private Color cutColor = new(0.15f, 1f, 0.35f, 1f);
    [SerializeField, Min(0.001f)] private float normalGuideWidth = 0.008f;
    [SerializeField, Min(0.001f)] private float activeGuideWidth = 0.021f;

    private readonly List<CutPattern> patterns = new();
    private WorkshopSessionManager session;
    private TraceLineManager traceLineManager;
    private ScissorsPrimaryButton scissors;
    private Transform scissorsHome;
    private Transform scissorsCueTarget;
    private float nextScissorsLookup;
    private CuttingAssessmentPanel assessmentPanel;
    private int activePatternIndex;
    private bool releaseRequiredForNextPattern;
    private bool cuttingActive;
    private bool awaitingDecision;
    private bool previousTriggerPressed;
    private bool snipPending;
    private bool offPathRecordedThisPress;
    private bool sequenceViolationRecordedThisPress;
    private Collider cuttingTabletop;
    private Collider cuttingLeatherCollider;
    private Renderer cuttingLeatherRenderer;
    private CuttingTableStop tableStop;
    private LeatherCutSlit slit;
    private readonly Dictionary<TraceLineSegment, List<LineRenderer>> splitGuides = new();
    private Material dashedGuideMaterial;
    private MaterialPropertyBlock dashProperties;
    private float deviationSum;
    private float maximumDeviation;
    private int sampleCount;
    private int withinToleranceSamples;
    private int offPathSamples;
    private int sequenceViolations;
    private float totalOutlineLength;
    private float cutOutlineLength;
    private float nextGuidancePulseTime;
    private float nextGuidancePoseCheckTime;
    private int readyDash = -1;
    private float nextPanelRefreshTime;
    private CuttingAssessmentResult latestResult;
    private PatternTray handoffTray;
    private GluingTableTrayZone gluingTrayZone;
    private bool handoffActive;
    private bool scissorsHeldReported;
    private bool timedAttemptRunning, timedCheckpointUsed, timedCheckpointOpen, timedCutSkipped;
    private double timedAttemptStarted, timedCheckpointOpened;
    private int timedRetries, missedSnips;
    private int redDash = -1;
    private float redDashUntil;
    private bool UsesTimedCutting => !WorkshopGuidanceMode.IsGuided;
    private float BladeStripTolerance => UsesTimedCutting
        ? unguidedBladeStripTolerance
        : Mathf.Max(bladeStripTolerance, unguidedBladeStripTolerance);
    private float TimedElapsed => timedAttemptRunning
        ? (float)((timedCheckpointOpen ? timedCheckpointOpened : WorkshopSettingsMenu.ActiveClock) - timedAttemptStarted)
        : 0f;

    public CuttingAssessmentResult LatestResult => latestResult;
    public bool AwaitingDecision => awaitingDecision;

    private void Awake()
    {
        ApplyStandardGuidePalette();
    }

    private void OnValidate()
    {
        ApplyStandardGuidePalette();
    }

    private void ApplyStandardGuidePalette()
    {
        waitingColor = Color.white;
        activeColor = new Color(1f, 0.85f, 0.05f, 1f);
        cutColor = new Color(0.15f, 1f, 0.35f, 1f);
    }

    public void Configure(WorkshopSessionManager owner)
    {
        if (session == owner)
            return;

        Unsubscribe();
        session = owner;
        Subscribe();

        if (session != null && session.CurrentProcess == WorkshopProcess.Cutting)
            BeginCutting();
    }

    private void OnEnable()
    {
        if (session == null)
            session = WorkshopSessionManager.Instance;

        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
        UnsubscribeHandoff();
        ClearScissorsCue();
        ClearCutFeedback();
        if (tableStop != null) tableStop.Configure(null);
        slit?.Dispose();
        slit = null;
        if (cuttingAudio != null)
            cuttingAudio.Stop();
    }

    private void OnDestroy()
    {
        if (dashedGuideMaterial != null) Destroy(dashedGuideMaterial);
    }

    private void LateUpdate()
    {
        if (WorkshopSettingsMenu.IsOpen) return;
        if (redDash >= 0 && Time.unscaledTime >= redDashUntil)
            ClearDashFlash();
        if (!cuttingActive || awaitingDecision || timedCheckpointOpen)
            return;

        RefreshScissorsCue();

        if (UsesTimedCutting)
        {
            if (!timedAttemptRunning && scissors != null && scissors.IsHeld)
                StartTimedAttempt();
            if (CheckTimedCheckpoint()) return;
        }

        if (scissors == null || !scissors.IsHeld ||
            !scissors.TryGetCuttingBlade(out Vector3 bladeStart, out Vector3 bladeEnd))
        {
            ResetSamplingState();
            return;
        }

        if (!scissorsHeldReported)
        {
            scissorsHeldReported = true;
            session?.RecordEvent("CuttingScissorsHeld", "The cutting scissors are held and ready.");
        }
        bool triggerPressed = scissors.IsTriggerPressed;
        if (!triggerPressed) releaseRequiredForNextPattern = false;

        if (!triggerPressed)
            UpdateHapticGuidance();
        else
            readyDash = -1;

        if (triggerPressed && !previousTriggerPressed)
            snipPending = true;
        if (triggerPressed && snipPending && scissors.IsBladeClosed)
        {
            snipPending = false;
            RecordBladeSnip(bladeStart, bladeEnd, scissors.transform.up);
        }

        if (!triggerPressed)
        {
            snipPending = false;
            offPathRecordedThisPress = false;
            sequenceViolationRecordedThisPress = false;
        }

        previousTriggerPressed = triggerPressed;

        if (Time.time >= nextPanelRefreshTime)
        {
            nextPanelRefreshTime = Time.time + 0.2f;
            UpdateProgressPanel();
        }
    }

    private void Subscribe()
    {
        if (session == null)
            return;

        session.ProcessChanged -= OnProcessChanged;
        session.ProcessChanged += OnProcessChanged;
    }

    private void Unsubscribe()
    {
        if (session != null)
            session.ProcessChanged -= OnProcessChanged;
    }

    private void OnProcessChanged(WorkshopProcess process)
    {
        if (process == WorkshopProcess.Cutting)
            BeginCutting();
        else
        {
            cuttingActive = false;
            ClearScissorsCue();
            if (tableStop != null) tableStop.Configure(null);
        }
    }

    private void BeginCutting()
    {
        ApplyStandardGuidePalette();
        timedRetries = 0;
        timedCutSkipped = false;
        scissorsHeldReported = false;
        PatternManager patternManager = FindFirstObjectByType<PatternManager>(
            FindObjectsInactive.Include);
        patternManager?.PrepareVisualsForCutting();
        traceLineManager = FindFirstObjectByType<TraceLineManager>();
        scissors = null;
        scissorsHome = GameObject.Find("MaterialTray")?.transform;
        nextScissorsLookup = 0f;

        if (traceLineManager == null || traceLineManager.CompletedSegments.Count == 0)
        {
            Debug.LogError(
                "Cutting cannot start because no completed traced outlines were found.",
                this);
            return;
        }

        BuildPatterns(traceLineManager.CompletedSegments);
        if (patternManager != null && patternManager.TotalPatterns > 0 &&
            patterns.Count != patternManager.TotalPatterns)
        {
            cuttingActive = false;
            string count = $"Only {patterns.Count}/{patternManager.TotalPatterns} distinct outlines reached cutting.";
            Debug.LogError(count, this);
            assessmentPanel ??= CuttingAssessmentPanel.Create();
            assessmentPanel.ShowHandoff("CUTTING OUTLINES MISSING", count,
                "Restart the workshop before cutting so both sides can be traced and cut.");
            return;
        }
        BindCuttingSurface();
        ResetAttempt();
        cuttingActive = patterns.Count > 0;

        if (cuttingActive)
        {
            RefreshScissorsCue();
            assessmentPanel ??= CuttingAssessmentPanel.Create();
            UpdateProgressPanel();
            session?.RecordEvent(
                "CuttingStarted",
                $"Cutting assessment started with {patterns.Count} pattern(s)."
            );
            Debug.Log(
                $"CUTTING STARTED: Cut {patterns[0].PatternId} along the yellow outline.",
                this);
        }
    }

    private void BuildPatterns(IReadOnlyList<TraceLineSegment> segments)
    {
        patterns.Clear();
        totalOutlineLength = 0f;
        var byId = new Dictionary<string, CutPattern>();

        foreach (TraceLineSegment segment in segments)
        {
            if (segment == null)
                continue;

            string patternId = string.IsNullOrWhiteSpace(segment.PatternId)
                ? "Pattern"
                : segment.PatternId;

            if (!byId.TryGetValue(patternId, out CutPattern pattern))
            {
                pattern = new CutPattern(patternId);
                byId.Add(patternId, pattern);
                patterns.Add(pattern);
            }

            pattern.Segments.Add(segment);
            float length = Vector3.Distance(segment.StartPoint, segment.EndPoint);
            pattern.TotalLength += length;
            totalOutlineLength += length;
        }
        patterns.Sort((a, b) => a.Segments[0].transform.parent.GetSiblingIndex()
            .CompareTo(b.Segments[0].transform.parent.GetSiblingIndex()));
    }

    private ScissorsPrimaryButton FindWorkingScissors()
    {
        ScissorsPrimaryButton resting = null;
        float closest = float.PositiveInfinity;
        foreach (ScissorsPrimaryButton candidate in
                 FindObjectsByType<ScissorsPrimaryButton>(
                     FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None))
        {
            if (candidate == null || !candidate.isActiveAndEnabled || !candidate.HasCuttingBlade ||
                candidate.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>() is not { isActiveAndEnabled: true })
                continue;
            if (candidate.IsHeld) return candidate;
            float distance = candidate == scissors ? -1f : scissorsHome != null
                ? (candidate.transform.position - scissorsHome.position).sqrMagnitude : 0f;
            if (distance >= closest) continue;
            closest = distance;
            resting = candidate;
        }

        return resting;
    }

    private void RefreshScissorsCue()
    {
        if ((scissors == null || !scissors.IsHeld) && Time.unscaledTime >= nextScissorsLookup)
        {
            nextScissorsLookup = Time.unscaledTime + 0.20f;
            ScissorsPrimaryButton found = FindWorkingScissors();
            if (found != scissors || (found != null && tableStop == null))
            {
                if (tableStop != null) tableStop.Configure(null);
                scissors = found;
                tableStop = scissors != null
                    ? scissors.GetComponent<CuttingTableStop>() ?? scissors.gameObject.AddComponent<CuttingTableStop>()
                    : null;
                tableStop?.Configure(cuttingTabletop);
            }
        }
        Transform target = scissors != null && scissors.isActiveAndEnabled && !scissors.IsHeld
            ? scissors.transform : null;
        if (target == scissorsCueTarget) return;
        ClearScissorsCue();
        scissorsCueTarget = target;
        if (target != null) GuidedToolCue.Show(target, false);
    }

    private void ClearScissorsCue()
    {
        if (scissorsCueTarget != null) GuidedToolCue.HideFor(scissorsCueTarget);
        scissorsCueTarget = null;
    }

    private void ResetAttempt()
    {
        activePatternIndex = 0;
        releaseRequiredForNextPattern = false;
        ClearCutFeedback();
        awaitingDecision = false;
        timedAttemptRunning = timedCheckpointOpen = timedCheckpointUsed = false;
        missedSnips = 0;
        redDash = -1;
        previousTriggerPressed = true;
        snipPending = false;
        offPathRecordedThisPress = false;
        sequenceViolationRecordedThisPress = false;
        slit?.Clear();
        deviationSum = 0f;
        maximumDeviation = 0f;
        sampleCount = 0;
        withinToleranceSamples = 0;
        offPathSamples = 0;
        sequenceViolations = 0;
        cutOutlineLength = 0f;
        nextGuidancePulseTime = 0f;
        nextGuidancePoseCheckTime = 0f;
        readyDash = -1;
        nextPanelRefreshTime = 0f;
        latestResult = null;

        foreach (CutPattern pattern in patterns)
        {
            pattern.Reset(dashSpacing);
            RefreshGuide(pattern, pattern == patterns[0]);
        }

        UpdateProgressPanel();
    }

    private void BindCuttingSurface()
    {
        GameObject table = GameObject.Find("TracingTable");
        cuttingTabletop = table != null ? table.GetComponent<Collider>() : null;
        GameObject sheet = null;
        foreach (LeatherRespawn leather in FindObjectsByType<LeatherRespawn>(FindObjectsSortMode.None))
        {
            if (!leather.IsPlaced || !leather.TryGetComponent(out LeatherSwitcher switcher)) continue;
            sheet = switcher.leatherStatic;
            if (sheet != null) break;
        }
        sheet ??= GameObject.Find("Leather_Static");
        cuttingLeatherRenderer = sheet != null ? sheet.GetComponentInChildren<Renderer>() : null;
        cuttingLeatherCollider = sheet != null ? sheet.GetComponentInChildren<Collider>() : null;
        slit?.Dispose();
        slit = new LeatherCutSlit(sheet);
        if (cuttingTabletop == null || cuttingLeatherRenderer == null)
            Debug.LogError("Cutting requires the TracingTable collider and the placed Leather_Static surface.", this);
    }

    private bool TryGetLeatherHeight(Vector3 at, out float height)
    {
        height = 0f;
        if (cuttingLeatherRenderer == null || cuttingTabletop == null ||
            !cuttingLeatherRenderer.gameObject.activeInHierarchy || !cuttingTabletop.enabled) return false;
        Bounds sheet = cuttingLeatherRenderer.bounds;
        if (at.x < sheet.min.x || at.x > sheet.max.x || at.z < sheet.min.z || at.z > sheet.max.z)
            return false;
        height = sheet.center.y;
        if (cuttingLeatherCollider != null && cuttingLeatherCollider.enabled &&
            cuttingLeatherCollider.Raycast(new Ray(new Vector3(at.x, sheet.max.y + 0.05f, at.z),
                Vector3.down), out RaycastHit hit, sheet.size.y + 0.1f))
            height = hit.point.y;
        return true;
    }

    private void RecordBladeSnip(Vector3 bladeStart, Vector3 bladeEnd, Vector3 bladeUp)
    {
        if (releaseRequiredForNextPattern || timedCheckpointOpen || awaitingDecision ||
            activePatternIndex < 0 || activePatternIndex >= patterns.Count)
            return;

        CutPattern pattern = patterns[activePatternIndex];
        SnipOutcome outcome = ResolveSnip(pattern, bladeStart, bladeEnd, bladeUp,
            out int bestDash, out Vector3 bestContact, out string guidance);
        if (outcome == SnipOutcome.AlreadyCut)
        {
            if (!UsesTimedCutting) ShowCutFeedback(guidance);
            return;
        }
        if (outcome != SnipOutcome.Ready)
        {
            if (outcome == SnipOutcome.WrongSequence && !sequenceViolationRecordedThisPress)
            {
                sequenceViolations++;
                sequenceViolationRecordedThisPress = true;
            }
            RejectCut(guidance, bladeStart, bladeEnd, bestDash);
            return;
        }

        DashSpan accepted = pattern.Dashes[bestDash];
        float deviation = float.PositiveInfinity;
        for (int i = accepted.FirstEdge; i <= accepted.LastEdge; i++)
        {
            TraceLineSegment original = pattern.Segments[i];
            deviation = Mathf.Min(deviation, DistanceToSegment(bestContact, original.StartPoint, original.EndPoint));
        }
        sampleCount++;
        deviationSum += deviation;
        maximumDeviation = Mathf.Max(maximumDeviation, deviation);
        if (deviation <= validTolerance) withinToleranceSamples++;
        lastSnipPosition = bestContact;
        lastAcceptedBladeStart = bladeStart;
        lastAcceptedBladeEnd = bladeEnd;
        ClearCutFeedback();
        redDash = -1;

        pattern.Accept(bestDash);
        cutOutlineLength += accepted.OutlineLength;
        slit?.Mark(accepted.Start, accepted.End);
        RefreshGuide(pattern, true);
        scissors?.SendHapticImpulse(acceptedCutPulseStrength, 0.08f);
        PlayCutSound();

        if (pattern.CompletedDashCount == pattern.Dashes.Count)
            CompleteActivePattern();
        else
            UpdateProgressPanel();
    }

    private enum SnipOutcome { Ready, Miss, AlreadyCut, WrongSequence }

    // Shared by hover and the trigger: the preview never marks a dash,
    // updates the score, or shows error feedback.
    private SnipOutcome ResolveSnip(CutPattern pattern, Vector3 bladeStart, Vector3 bladeEnd,
        Vector3 bladeUp, out int bestDash, out Vector3 bestContact, out string guidance)
    {
        bestDash = -1;
        bestContact = default;
        guidance = null;
        Vector3 blade = bladeEnd - bladeStart;
        Vector3 bladeForward = blade.normalized;
        if (blade.sqrMagnitude < 0.000001f)
        {
            guidance = "Re-grab the scissors before snipping.";
            return SnipOutcome.Miss;
        }
        if (Mathf.Abs(bladeForward.y) > Mathf.Sin(maximumBladePitch * Mathf.Deg2Rad))
        {
            guidance = "Bring the blades closer to level with the leather.";
            return SnipOutcome.Miss;
        }

        Vector3 upright = Vector3.ProjectOnPlane(Vector3.up, bladeForward).normalized;
        float uprightAmount = Vector3.Dot(bladeUp, upright);
        if (uprightAmount < Mathf.Cos(maximumBladeRoll * Mathf.Deg2Rad))
        {
            guidance = uprightAmount < 0f
                ? "Flip the scissors so the upper blade faces up."
                : "Roll the scissors a little more upright.";
            return SnipOutcome.Miss;
        }

        BladeContact bladeContact = new(bladeStart, blade);
        float alignment = Mathf.Cos(maximumBladeLineAngle * Mathf.Deg2Rad);
        float bestCost = float.PositiveInfinity;
        float nextCost = float.PositiveInfinity;
        int nextDash = -1;
        Vector3 nextContact = default;
        DashMiss nearestMiss = DashMiss.OffMark;
        for (int i = 0; i < pattern.Dashes.Count; i++)
        {
            DashSpan dash = pattern.Dashes[i];
            bool allowed = pattern.CanCut(i);
            bool aligned = Mathf.Abs(Vector3.Dot(dash.Tangent, bladeContact.Direction)) >= alignment;
            if (!aligned && !allowed) continue;

            // Sample across the printed portion, not just a hidden midpoint.
            // The printed gap itself is not a separate task for the player.
            int probeCount = Mathf.Max(9, Mathf.CeilToInt(Vector3.Distance(dash.Start, dash.End) / 0.004f));
            for (int sample = 0; sample < probeCount; sample++)
            {
                float t = Mathf.Lerp(0.17f, 0.83f, sample / (float)(probeCount - 1));
                DashMiss miss = CheckBladeDashContact(bladeContact, Vector3.Lerp(dash.Start, dash.End, t),
                    aligned, out Vector3 contact, out float gap);
                if (miss != DashMiss.None)
                {
                    if (allowed && miss > nearestMiss) nearestMiss = miss;
                    continue;
                }
                float cost = gap + 0.3f * Vector3.Distance(contact, bladeEnd);
                if (allowed && cost < nextCost)
                {
                    nextCost = cost;
                    nextDash = i;
                    nextContact = contact;
                }
                if (cost >= bestCost) continue;
                bestCost = cost;
                bestDash = i;
                bestContact = contact;
            }
        }

        if (bestDash < 0)
        {
            guidance = nearestMiss switch
            {
                DashMiss.Crosswise => "Aim the blades along the yellow dash, not across it.",
                DashMiss.TooHigh => "Lower the blades until they are just above the leather.",
                DashMiss.TooLow => "Lift the blades just above the tabletop.",
                _ => "Move the working edge onto a yellow dash before pressing the trigger."
            };
            return SnipOutcome.Miss;
        }
        if (pattern.WasCut(bestDash))
        {
            // The previous dash often remains under the same physical blade.
            // Accept a genuinely lined-up neighbour after a small move toward
            // it, while a second press in the same pose adds nothing.
            if (nextDash < 0 || nextCost > bestCost + 0.012f ||
                !MovedTowardDash(pattern.Dashes[nextDash], bladeStart, bladeEnd))
            {
                guidance = "That dash is already cut. Slide the blades to the next yellow dash.";
                return SnipOutcome.AlreadyCut;
            }
            bestDash = nextDash;
            bestContact = nextContact;
        }
        if (!pattern.CanCut(bestDash))
        {
            guidance = "Follow the next yellow dash; the other dashes are not active yet.";
            return SnipOutcome.WrongSequence;
        }

        return SnipOutcome.Ready;
    }

    private bool MovedTowardDash(DashSpan dash, Vector3 start, Vector3 end)
    {
        Vector3 center = Vector3.Lerp(dash.Start, dash.End, 0.5f);
        center.y = 0f;
        Vector3 previous = lastAcceptedBladeEnd;
        previous.y = 0f;
        Vector3 current = end;
        current.y = 0f;
        Vector3 startMovement = Vector3.ProjectOnPlane(start - lastAcceptedBladeStart, Vector3.up);
        if (Mathf.Max(startMovement.sqrMagnitude, (current - previous).sqrMagnitude) <
            neighbouringDashMovement * neighbouringDashMovement) return false;
        return Vector3.Distance(center, current) + neighbouringDashMovement * 0.5f <
               Vector3.Distance(center, previous);
    }

    private enum DashMiss { OffMark, Crosswise, TooLow, TooHigh, None }

    private DashMiss CheckBladeDashContact(BladeContact blade, Vector3 mark, bool aligned,
        out Vector3 contact, out float gap)
    {
        Vector3 offset = Vector3.ProjectOnPlane(mark - blade.Start, Vector3.up);
        float along = Vector3.Dot(offset, blade.Direction);
        gap = (offset - blade.Direction * along).magnitude;
        contact = blade.Start + blade.Vector * (along / blade.PlanarLength);
        if (along < 0f || along > blade.PlanarLength || gap > BladeStripTolerance) return DashMiss.OffMark;
        if (!aligned) return DashMiss.Crosswise;
        if (!TryGetLeatherHeight(contact, out float sheetHeight)) return DashMiss.OffMark;
        if (contact.y < cuttingTabletop.bounds.max.y || contact.y < sheetHeight - bladeHeightTolerance)
            return DashMiss.TooLow;
        if (!IsBladeAtLeatherHeight(contact.y, sheetHeight, blade.Start.y, blade.End.y))
            return DashMiss.TooHigh;
        return IsCloserToAnotherPattern(contact, gap, onSheet: true) ? DashMiss.OffMark : DashMiss.None;
    }

    private bool IsBladeAtLeatherHeight(float bladeY, float sheetY, float startY, float endY)
    {
        float extra = Mathf.Min(startY, endY) <= sheetY + bladeHeightTolerance &&
                      Mathf.Max(startY, endY) >= sheetY - bladeHeightTolerance
            ? pitchedBladeHeightAllowance : 0f;
        return bladeY >= sheetY - bladeHeightTolerance &&
               bladeY <= sheetY + bladeHeightTolerance + extra;
    }

    private void RejectCut(string guidance, Vector3 bladeStart, Vector3 bladeEnd, int attemptedDash)
    {
        if (offPathRecordedThisPress) return;
        offPathSamples++;
        offPathRecordedThisPress = true;
        bool nearLeather = IsNearLeather(bladeStart, bladeEnd);
        if (nearLeather)
            missedSnips++;
        if (UsesTimedCutting)
        {
            if (nearLeather)
                FlashNearbyDash(bladeStart, bladeEnd, attemptedDash);
        }
        else
        {
            ShowCutFeedback(guidance);
        }
    }

    private bool IsNearLeather(Vector3 start, Vector3 end)
    {
        for (int i = 0; i <= 8; i++)
        {
            Vector3 point = Vector3.Lerp(start, end, i / 8f);
            if (TryGetLeatherHeight(point, out float sheetY) && Mathf.Abs(point.y - sheetY) <= 0.035f)
                return true;
        }
        return false;
    }

    private void FlashNearbyDash(Vector3 start, Vector3 end, int attemptedDash)
    {
        CutPattern pattern = patterns[activePatternIndex];
        if (attemptedDash < 0)
        {
            start.y = end.y = 0f;
            float nearestDistance = 0.045f;
            for (int i = 0; i < pattern.Dashes.Count; i++)
            {
                if (!pattern.CanCut(i)) continue;
                DashSpan dash = pattern.Dashes[i];
                for (int probe = 0; probe <= 6; probe++)
                {
                    Vector3 point = Vector3.Lerp(dash.Start, dash.End, probe / 6f);
                    point.y = 0f;
                    float distance = DistanceToSegment(point, start, end);
                    if (distance >= nearestDistance) continue;
                    nearestDistance = distance;
                    attemptedDash = i;
                }
            }
        }
        if (attemptedDash < 0 || pattern.WasCut(attemptedDash)) return;
        redDash = attemptedDash;
        redDashUntil = Time.unscaledTime + 0.35f;
        RefreshGuide(pattern, true);
    }

    private void ClearDashFlash()
    {
        if (redDash < 0) return;
        redDash = -1;
        if (activePatternIndex >= 0 && activePatternIndex < patterns.Count)
            RefreshGuide(patterns[activePatternIndex], true);
    }

    private void ShowCutFeedback(string message)
    {
        if (cutFeedback == message && Time.unscaledTime < nextCutFeedbackTime) return;
        if (WorkshopEditablePanels.Instance == null) return;
        cutFeedback = message;
        nextCutFeedbackTime = Time.unscaledTime + 0.8f;
        WorkshopEditablePanels.Instance.ShowCuttingToast(message);
    }

    private void ClearCutFeedback()
    {
        if (cutFeedback == null) return;
        WorkshopEditablePanels.Instance?.ClearToastIfCurrent(cutFeedback);
        cutFeedback = null;
    }

    private bool IsCloserToAnotherPattern(Vector3 point, float activeDistance, bool onSheet = false)
    {
        float threshold = Mathf.Min(validTolerance, activeDistance - 0.0005f);
        if (threshold <= 0f) return false;
        for (int i = 0; i < patterns.Count; i++)
        {
            if (i == activePatternIndex) continue;
            foreach (TraceLineSegment segment in patterns[i].Segments)
                if ((onSheet
                        ? DistanceToSegment(new Vector3(point.x, 0f, point.z),
                            new Vector3(segment.StartPoint.x, 0f, segment.StartPoint.z),
                            new Vector3(segment.EndPoint.x, 0f, segment.EndPoint.z))
                        : DistanceToSegment(point, segment.StartPoint, segment.EndPoint)) < threshold)
                    return true;
        }
        return false;
    }

    private void ApplyDashedGuide(LineRenderer line, int dashCount, Color color, float width)
    {
        if (dashedGuideMaterial == null)
        {
            Shader shader = Resources.Load<Shader>("CuttingDashGuide");
            if (shader != null && shader.isSupported)
                dashedGuideMaterial = new Material(shader) { name = "Cutting guide dashes" };
        }
        if (dashedGuideMaterial != null)
        {
            line.sharedMaterial = dashedGuideMaterial;
            line.textureMode = LineTextureMode.Stretch;
            dashProperties ??= new MaterialPropertyBlock();
            dashProperties.SetFloat("_DashCount", dashCount);
            line.SetPropertyBlock(dashProperties);
        }
        line.startColor = line.endColor = color;
        line.startWidth = line.endWidth = width;
        line.enabled = true;
    }

    private void RefreshGuide(CutPattern pattern, bool isActive)
    {
        bool maskReady = slit?.IsReady == true;
        // Some adjacent trace segments may now share one straight guide run.
        foreach (TraceLineSegment segment in pattern.Segments)
        {
            if (segment == null) continue;
            if (segment.TryGetComponent(out LineRenderer original)) original.enabled = false;
            if (splitGuides.TryGetValue(segment, out List<LineRenderer> fragments))
                foreach (LineRenderer part in fragments)
                    if (part != null) part.enabled = false;
        }

        foreach (GuideRun run in pattern.GuideRuns)
        {
            TraceLineSegment edge = pattern.Segments[run.Owner];
            if (edge == null || !edge.TryGetComponent(out LineRenderer original)) continue;
            splitGuides.TryGetValue(edge, out List<LineRenderer> parts);
            int offset = run.Offset;
            int count = run.Count;

            int used = 0;
            for (int slot = 0; slot < count;)
            {
                int start = slot;
                int state = GuideState(pattern, offset + slot++, isActive);
                while (slot < count && GuideState(pattern, offset + slot, isActive) == state)
                    slot++;
                if (state == 2 && maskReady) continue;

                Color color = state == 3 ? new Color(1f, 0.18f, 0.12f) :
                    state == 2 ? cutColor : state == 1 ? activeColor : waitingColor;
                float width = state == 1 || state == 3 ? activeGuideWidth : normalGuideWidth;
                if (start == 0 && slot == count)
                {
                    original.SetPosition(0, pattern.Dashes[offset].Start);
                    original.SetPosition(1, pattern.Dashes[offset + count - 1].End);
                    ApplyDashedGuide(original, count, color, width);
                    continue;
                }

                if (parts == null) splitGuides[edge] = parts = new List<LineRenderer>();
                if (used == parts.Count)
                {
                    LineRenderer part = new GameObject("Cutting dash run").AddComponent<LineRenderer>();
                    part.transform.SetParent(edge.transform, false);
                    part.useWorldSpace = true;
                    part.sharedMaterial = original.sharedMaterial;
                    part.sortingOrder = original.sortingOrder;
                    part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    part.receiveShadows = false;
                    part.positionCount = 2;
                    parts.Add(part);
                }
                LineRenderer renderer = parts[used++];
                renderer.SetPosition(0, pattern.Dashes[offset + start].Start);
                renderer.SetPosition(1, pattern.Dashes[offset + slot - 1].End);
                // Keep the number and location of dashes stable as neighbours disappear.
                ApplyDashedGuide(renderer, slot - start, color, width);
            }
        }
    }

    private int GuideState(CutPattern pattern, int dash, bool isActive) =>
        pattern.WasCut(dash) ? 2 : isActive && dash == redDash ? 3 :
        isActive && pattern.CanCut(dash) ? 1 : 0;

    private void PlayCutSound()
    {
        if (Time.unscaledTime < nextCutSoundTime || scissors == null)
            return;

        if (cuttingSound == null)
            cuttingSound = Resources.Load<AudioClip>("Audio/ScissorsSnip");
        if (cuttingSound == null)
            return;

        if (cuttingAudio == null)
        {
            GameObject emitter = new("Cutting Sound");
            emitter.transform.SetParent(transform, false);
            cuttingAudio = emitter.AddComponent<AudioSource>();
            cuttingAudio.playOnAwake = false;
            cuttingAudio.loop = false;
            cuttingAudio.spatialBlend = 1f;
            cuttingAudio.rolloffMode = AudioRolloffMode.Logarithmic;
            cuttingAudio.minDistance = 0.4f;
            cuttingAudio.maxDistance = 8f;
            cuttingAudio.dopplerLevel = 0f;
        }

        cuttingAudio.transform.position = lastSnipPosition;
        cuttingAudio.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
        cuttingAudio.PlayOneShot(cuttingSound, cuttingSoundVolume * WorkshopSettingsMenu.EffectGain);
        nextCutSoundTime = Time.unscaledTime + cuttingSoundInterval;
    }

    private void CompleteActivePattern()
    {
        CutPattern completed = patterns[activePatternIndex];
        session?.RecordEvent("CutPatternCompleted", completed.PatternId);
        activePatternIndex++;

        if (activePatternIndex < patterns.Count)
        {
            releaseRequiredForNextPattern = true;
            CutPattern next = patterns[activePatternIndex];
            RefreshGuide(next, true);
            UpdateProgressPanel();
            Debug.Log($"NEXT CUTTING PATTERN: {next.PatternId}", this);
            return;
        }

        FinishCuttingAttempt();
    }

    private void FinishCuttingAttempt()
    {
        if (UsesTimedCutting)
        {
            FinishTimedCutting(false);
            return;
        }
        cuttingActive = false;
        ClearScissorsCue();
        awaitingDecision = true;
        latestResult = CalculateResult();
        // Guided assesses successful completion, not speed, blade
        // deviation, or missed snips. Keep the diagnostic metrics available.
        latestResult.finalScore = 100f;
        string completedPatterns = $"Patterns cut: {latestResult.completedPatterns}/{latestResult.totalPatterns}";
        string practiceFeedback = $"Missed snips: {missedSnips} (practice feedback only)";
        session?.RecordEvent(
            "CuttingAssessmentCompleted",
            $"Passed. {completedPatterns}. {practiceFeedback}."
        );
        session?.ReportStageScore(
            WorkshopProcess.Cutting,
            latestResult.finalScore,
            $"{completedPatterns}. {practiceFeedback}.");

        assessmentPanel ??= CuttingAssessmentPanel.Create();
        CuttingAssessmentPanel.ShowGuidedCompletion("CUTTING ASSESSMENT",
            $"<b>Passed</b>\n{completedPatterns}\n{practiceFeedback}",
            "Next Stage opens cutout collection.", ContinueAfterAssessment);
    }

    private void StartTimedAttempt()
    {
        timedAttemptStarted = WorkshopSettingsMenu.ActiveClock;
        timedAttemptRunning = true;
        timedCheckpointUsed = timedCheckpointOpen = false;
    }

    private bool CheckTimedCheckpoint()
    {
        if (!timedAttemptRunning || timedCheckpointUsed ||
            TimedElapsed < WorkshopTimedStageRules.CheckpointSeconds) return false;
        timedCheckpointUsed = true;
        if (sampleCount > 0) return false;

        timedCheckpointOpened = WorkshopSettingsMenu.ActiveClock;
        timedCheckpointOpen = true;
        ClearDashFlash();
        ResetSamplingState();
        if (WorkshopEditablePanels.Instance?.ShowTimedStage(
                "CUTTING CHECKPOINT",
                "No dashes cut after 3:00.",
                "Continue this attempt, restart (maximum 50%), or skip for 0%.",
                "Continue", ContinueTimedCutting, RetryTimedCutting, SkipTimedCutting) != true)
        {
            Debug.LogWarning("Cutting checkpoint UI is not wired. Continuing the active attempt.", this);
            ContinueTimedCutting();
        }
        return timedCheckpointOpen;
    }

    private void ContinueTimedCutting()
    {
        if (!timedCheckpointOpen) return;
        timedAttemptStarted += WorkshopSettingsMenu.ActiveClock - timedCheckpointOpened;
        timedCheckpointOpen = false;
    }

    private void RetryTimedCutting()
    {
        if (!timedCheckpointOpen) return;
        timedRetries++;
        session?.RecordEvent("StageRetried", "Cutting restarted with a fresh timer and a 50% score cap.");
        ResetAttempt();
        StartTimedAttempt();
    }

    private void SkipTimedCutting()
    {
        if (!timedCheckpointOpen) return;
        FinishTimedCutting(true);
    }

    private void FinishTimedCutting(bool skipped)
    {
        if (awaitingDecision) return;
        float elapsed = TimedElapsed;
        timedAttemptRunning = timedCheckpointOpen = false;
        timedCutSkipped = skipped;
        cuttingActive = false;
        awaitingDecision = true;
        ClearScissorsCue();
        ClearDashFlash();

        int dashes = 0;
        foreach (CutPattern pattern in patterns) dashes += pattern.Dashes.Count;
        float workflow = skipped ? 0f : 100f;
        float time = skipped ? 0f : WorkshopTimedStageRules.TimeScore(elapsed);
        string details = skipped ? "Cutting skipped. Workshop-supplied cutouts used for the tray handoff." :
            $"All {dashes} dashes cut. Missed snips: {missedSnips} (feedback only).";
        WorkshopStageAssessmentResult result = session.AssessmentTracker.LockTimedStageScore(
            WorkshopProcess.Cutting, workflow, time, timedRetries, skipped, details);
        latestResult = new CuttingAssessmentResult
        {
            finalScore = result.finalScore,
            coveragePercent = workflow,
            offPathSamples = missedSnips,
            completedPatterns = skipped ? 0 : patterns.Count,
            totalPatterns = patterns.Count,
            passingScore = 50f
        };

        int seconds = Mathf.FloorToInt(elapsed);
        string body = skipped ? "<b>0% — Skipped</b>" :
            $"<b>{result.finalScore:0.#}% — Passed</b>\n" +
            $"Coverage: {workflow * 0.5f:0.#}/50 pts   |   Time: {time * 0.5f:0.#}/50 pts";
        body += $"\nElapsed: {seconds / 60}:{seconds % 60:00}   |   Dashes cut: {(skipped ? 0 : dashes)}/{dashes}" +
            $"\nMissed snips: {missedSnips} (feedback only)";
        string footer = skipped ? "Next Stage supplies cutouts for the Pattern Tray." :
            timedRetries > 0 ? "Retry capped at 50%. Next Stage opens tray collection." :
            "Score locked. Next Stage opens tray collection.";
        session.RecordEvent("StageScoreLocked", $"Cutting: {result.finalScore:0.#}%. {details}");
        if (WorkshopEditablePanels.Instance?.ShowTimedStage("CUTTING ASSESSMENT", body, footer,
                "Next Stage", BeginTimedCuttingHandoff) != true)
        {
            Debug.LogError("Cutting assessment UI is not wired. Opening the tray handoff with the locked score.", this);
            BeginTimedCuttingHandoff();
        }
    }

    private void BeginTimedCuttingHandoff()
    {
        if (!awaitingDecision || handoffActive) return;
        awaitingDecision = false;
        BeginCutPieceHandoff();
    }

    private CuttingAssessmentResult CalculateResult()
    {
        float averageDeviation = sampleCount > 0
            ? deviationSum / sampleCount
            : validTolerance * 2f;
        float accuracy = sampleCount > 0
            ? Mathf.Clamp01(1f - averageDeviation / (validTolerance * 3f)) * 100f
            : 0f;
        float coverage = totalOutlineLength > 0f
            ? Mathf.Clamp01(cutOutlineLength / totalOutlineLength) * 100f
            : 0f;
        float withinTolerance = sampleCount > 0
            ? (float)withinToleranceSamples / sampleCount * 100f
            : 0f;
        float compliance = Mathf.Clamp(
            100f - offPathSamples * 2f - sequenceViolations * 5f,
            0f,
            100f);
        float finalScore = accuracy * 0.50f + coverage * 0.35f + compliance * 0.15f;

        return new CuttingAssessmentResult
        {
            finalScore = finalScore,
            pathAccuracyScore = accuracy,
            coveragePercent = coverage,
            averageDeviationMillimeters = averageDeviation * 1000f,
            maximumDeviationMillimeters = maximumDeviation * 1000f,
            withinTolerancePercent = withinTolerance,
            offPathSamples = offPathSamples,
            sequenceViolations = sequenceViolations,
            completedPatterns = patterns.Count,
            totalPatterns = patterns.Count,
            passingScore = passingScore
        };
    }

    private void RetryCutting()
    {
        if (!awaitingDecision || handoffActive)
            return;
        session?.RegisterStageRetry(
            WorkshopProcess.Cutting,
            "The user restarted the cutting assessment.");
        ResetAttempt();
        cuttingActive = true;
        session?.RecordEvent("CuttingRetried", "The user started another cutting attempt.");
    }

    private bool TryProbeReadyDash(out int dash)
    {
        dash = -1;
        if (releaseRequiredForNextPattern || scissors == null || activePatternIndex < 0 ||
            activePatternIndex >= patterns.Count) return false;
        if (tableStop != null && tableStop.TryPreviewClosedEdge(scissors,
            out Vector3 start, out Vector3 end, out Vector3 up))
            return ResolveSnip(patterns[activePatternIndex], start, end, up,
                out dash, out _, out _) == SnipOutcome.Ready;
        if (!scissors.TryGetCuttingBlade(out start, out end)) return false;
        return ResolveSnip(patterns[activePatternIndex], start, end, scissors.transform.up,
            out dash, out _, out _) == SnipOutcome.Ready;
    }

    private void UpdateHapticGuidance()
    {
        float now = Time.unscaledTime;
        if (now < nextGuidancePoseCheckTime) return;
        nextGuidancePoseCheckTime = now + 0.085f;
        if (!TryProbeReadyDash(out int dash))
        {
            readyDash = -1;
            return;
        }
        bool newlyReady = dash != readyDash;
        readyDash = dash;
        // Stay gentle, and don't buzz continuously or repeatedly as the
        // blades brush a target boundary under natural hand jitter.
        float earliest = newlyReady ? nextGuidancePulseTime - guidancePulseInterval + 0.17f
                                    : nextGuidancePulseTime;
        if (now < earliest) return;
        scissors.SendHapticImpulse(guidancePulseStrength, 0.048f);
        nextGuidancePulseTime = now + guidancePulseInterval;
    }

    private void UpdateProgressPanel()
    {
        if (assessmentPanel == null || awaitingDecision || patterns.Count == 0 ||
            activePatternIndex < 0 || activePatternIndex >= patterns.Count)
        {
            return;
        }

        CutPattern pattern = patterns[activePatternIndex];
        float patternProgress = pattern.Dashes.Count > 0
            ? (float)pattern.CompletedDashCount / pattern.Dashes.Count * 100f
            : 0f;
        float overallProgress = totalOutlineLength > 0f
            ? cutOutlineLength / totalOutlineLength * 100f
            : 0f;
        float averageDeviationMillimeters = sampleCount > 0
            ? deviationSum / sampleCount * 1000f
            : 0f;
        string instruction = pattern.CompletedDashCount == 0
            ? "Start at any yellow dash. A light pulse means ready to press the trigger."
            : pattern.CompletedDashCount == 1
                ? "Choose either yellow dash to set your cutting direction."
                : "Follow the next yellow dash. Press the trigger when you feel a light pulse.";

        assessmentPanel.ShowProgress(
            pattern.PatternId,
            activePatternIndex + 1,
            patterns.Count,
            patternProgress,
            overallProgress,
            averageDeviationMillimeters,
            instruction);
    }

    private void ContinueAfterAssessment()
    {
        if (!awaitingDecision || handoffActive || latestResult == null)
            return;

        WorkshopRuleResult result = WorkshopRuleValidator.ValidateCutting(
            latestResult.completedPatterns == latestResult.totalPatterns,
            latestResult.finalScore,
            latestResult.passingScore);

        if (!result.IsValid)
            return;

        awaitingDecision = false;
        BeginCutPieceHandoff();
    }

    private void BeginCutPieceHandoff()
    {
        handoffActive = true;
        SetTraceOutlinesVisible(false);
        assessmentPanel ??= CuttingAssessmentPanel.Create();
        assessmentPanel.ShowHandoff(
            "PREPARING CUT PIECES",
            timedCutSkipped ? "Cutting skipped. Preparing workshop-supplied cutouts." : "Cutting is complete.",
            "Please wait while the excess leather is removed."
        );

        LeatherRespawn leather = null;
        foreach (LeatherRespawn candidate in FindObjectsByType<LeatherRespawn>(FindObjectsSortMode.None))
            if (candidate.IsPlaced) { leather = candidate; break; }
        if (leather != null)
            leather.FadeOutExcess(1.25f, RevealCutPieces);
        else
            RevealCutPieces();
    }

    private void RevealCutPieces()
    {
        slit?.Dispose();
        slit = null;
        PatternManager patternManager = FindFirstObjectByType<PatternManager>(
            FindObjectsInactive.Include
        );
        patternManager?.PrepareCutPiecesForHandoff();

        handoffTray = FindFirstObjectByType<PatternTray>(FindObjectsInactive.Include);
        gluingTrayZone = FindActualGluingTrayZone();

        if (handoffTray == null || gluingTrayZone == null)
        {
            string missing = handoffTray == null && gluingTrayZone == null
                ? "PatternTray and GluingTableTrayZone"
                : handoffTray == null ? "PatternTray" : "GluingTableTrayZone";
            Debug.LogError(
                $"Cut-piece handoff needs {missing}. Run " +
                "Tools > MariSole > Create Pattern Tray Handoff Setup in Edit Mode.",
                this
            );
            assessmentPanel?.ShowHandoff(
                "TRAY SETUP REQUIRED",
                $"Missing: <b>{missing}</b>",
                "Stop Play Mode and create the editable tray handoff setup from the MariSole Tools menu."
            );
            return;
        }

        handoffTray.gameObject.SetActive(true);
        gluingTrayZone.gameObject.SetActive(true);
        handoffTray.Configure(patterns.Count);
        handoffTray.ShowCollectionCue();
        SubscribeHandoff();
        UpdateTrayPanel(0, patterns.Count);

        session?.RecordEvent(
            "CutPiecesReady",
            $"Created {patterns.Count} grabbable cut pattern piece(s) for tray handoff."
        );
    }

    private static GluingTableTrayZone FindActualGluingTrayZone()
    {
        foreach (GluingTableTrayZone zone in
                 FindObjectsByType<GluingTableTrayZone>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (zone == null || !zone.enabled ||
                zone.GetComponent<StitchingTableTrayZone>() != null)
            {
                continue;
            }

            if (zone.gameObject.name.Equals(
                    "GluingTableTrayZone",
                    StringComparison.OrdinalIgnoreCase))
            {
                return zone;
            }
        }

        return null;
    }

    private void SetTraceOutlinesVisible(bool visible)
    {
        foreach (CutPattern pattern in patterns)
        {
            foreach (TraceLineSegment segment in pattern.Segments)
            {
                if (segment != null &&
                    segment.TryGetComponent(out LineRenderer line))
                {
                    line.enabled = visible;
                    if (splitGuides.TryGetValue(segment, out var fragments))
                        foreach (LineRenderer fragment in fragments)
                            if (fragment != null) fragment.enabled = false;
                }
            }
        }
    }

    private void SubscribeHandoff()
    {
        UnsubscribeHandoff();
        if (handoffTray != null)
        {
            handoffTray.PieceCountChanged += UpdateTrayPanel;
            handoffTray.AllPiecesCollected += OnAllPiecesCollected;
        }
        if (gluingTrayZone != null)
            gluingTrayZone.CompleteTrayPlaced += OnCompleteTrayPlaced;
    }

    private void UnsubscribeHandoff()
    {
        if (handoffTray != null)
        {
            handoffTray.PieceCountChanged -= UpdateTrayPanel;
            handoffTray.AllPiecesCollected -= OnAllPiecesCollected;
        }
        if (gluingTrayZone != null)
            gluingTrayZone.CompleteTrayPlaced -= OnCompleteTrayPlaced;
    }

    private void UpdateTrayPanel(int collected, int required)
    {
        if (!handoffActive)
            return;

        assessmentPanel?.ShowHandoff(
            "COLLECT THE CUT PIECES",
            $"Patterns in tray: <b>{collected}/{required}</b>",
            "Grab each leather cutout with Grip and place it inside the PatternTray."
        );
    }

    private void OnAllPiecesCollected()
    {
        gluingTrayZone?.SetReady(true);
        handoffTray?.PrepareForNextDelivery();
        assessmentPanel?.ShowHandoff(
            "MOVE TO BONDING",
            $"All <b>{patterns.Count}</b> patterns are in the tray.",
            "Grab the PatternTray and place it in the highlighted zone on the Gluing Table."
        );
        session?.RecordEvent(
            "AllCutPiecesInTray",
            $"All {patterns.Count} cut pieces were collected."
        );
    }

    private void OnCompleteTrayPlaced(PatternTray tray)
    {
        if (!handoffActive || tray != handoffTray)
            return;

        bool advanced = timedCutSkipped
            ? session.TryAdvanceSkippedProcess(WorkshopProcess.Cutting,
                "Cutting skipped; workshop-supplied cutouts were delivered to the Gluing Table.")
            : session.TryCompleteCurrentProcess(true,
                "All cut patterns were collected and delivered to the Gluing Table.");
        if (!advanced) return;

        handoffActive = false;
        UnsubscribeHandoff();
        assessmentPanel?.Hide();
        session?.RecordEvent(
            "PatternTrayDelivered",
            "The complete PatternTray reached the Gluing Table."
        );
    }

    private void ResetSamplingState()
    {
        previousTriggerPressed = true;
        snipPending = false;
        readyDash = -1;
        offPathRecordedThisPress = false;
        sequenceViolationRecordedThisPress = false;
    }

    private static float DistanceToSegment(Vector3 point, Vector3 start, Vector3 end)
    {
        Vector3 segment = end - start;
        float lengthSquared = segment.sqrMagnitude;
        if (lengthSquared <= Mathf.Epsilon)
            return Vector3.Distance(point, start);

        float t = Mathf.Clamp01(Vector3.Dot(point - start, segment) / lengthSquared);
        return Vector3.Distance(point, start + segment * t);
    }

    private static int Wrap(int index, int count)
    {
        return (index % count + count) % count;
    }

    private readonly struct BladeContact
    {
        public readonly Vector3 Start, End, Vector, Direction;
        public readonly float PlanarLength;
        public BladeContact(Vector3 start, Vector3 vector)
        {
            Start = start;
            End = start + vector;
            Vector = vector;
            Vector3 planar = Vector3.ProjectOnPlane(vector, Vector3.up);
            PlanarLength = planar.magnitude;
            Direction = planar / PlanarLength;
        }
    }

    private readonly struct DashSpan
    {
        public readonly Vector3 Start, End, Tangent;
        public readonly int FirstEdge, LastEdge;
        public readonly float OutlineLength;
        public DashSpan(Vector3 start, Vector3 end, int firstEdge, int lastEdge, float outlineLength)
        {
            Start = start;
            End = end;
            Tangent = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
            FirstEdge = firstEdge;
            LastEdge = lastEdge;
            OutlineLength = outlineLength;
        }
    }

    private readonly struct GuideRun
    {
        public readonly int Owner, Offset, Count;
        public GuideRun(int owner, int offset, int count)
        {
            Owner = owner;
            Offset = offset;
            Count = count;
        }
    }

    private sealed class CutPattern
    {
        public string PatternId { get; }
        public List<TraceLineSegment> Segments { get; } = new();
        public List<DashSpan> Dashes { get; } = new();
        public List<GuideRun> GuideRuns { get; } = new();
        public float TotalLength { get; set; }
        public int CompletedDashCount { get; private set; }
        private bool[] cut;
        private int last = -1;
        private int direction;

        public CutPattern(string patternId) => PatternId = patternId;

        public bool WasCut(int dash) => cut[dash];

        public bool CanCut(int dash)
        {
            if (cut[dash]) return false;
            if (last < 0) return true;
            return (direction >= 0 && dash == Wrap(last + 1, Dashes.Count)) ||
                   (direction <= 0 && dash == Wrap(last - 1, Dashes.Count));
        }

        public void Accept(int dash)
        {
            if (last >= 0 && direction == 0)
                direction = dash == Wrap(last + 1, Dashes.Count) ? 1 : -1;
            cut[dash] = true;
            CompletedDashCount++;
            last = dash;
        }

        public void Reset(float spacing)
        {
            Dashes.Clear();
            GuideRuns.Clear();
            for (int first = 0; first < Segments.Count;)
            {
                TraceLineSegment edge = Segments[first];
                float arcLength = Vector3.Distance(edge.StartPoint, edge.EndPoint);
                if (arcLength <= 0.0001f)
                {
                    first++;
                    continue;
                }
                int lastInRun = first;
                while (lastInRun + 1 < Segments.Count && IsStraightRun(first, lastInRun + 1))
                {
                    lastInRun++;
                    TraceLineSegment next = Segments[lastInRun];
                    arcLength += Vector3.Distance(next.StartPoint, next.EndPoint);
                }
                Vector3 start = edge.StartPoint;
                Vector3 end = Segments[lastInRun].EndPoint;
                float length = Vector3.Distance(start, end);
                bool straightRun = lastInRun > first;
                float targetSpacing = straightRun ? spacing : Mathf.Min(spacing, 0.035f);
                float maximumDashLength = straightRun ? 0.082f : 0.045f;
                int count = Mathf.Max(1, Mathf.Max(Mathf.CeilToInt(length / maximumDashLength),
                    Mathf.RoundToInt(length / targetSpacing)));
                GuideRuns.Add(new GuideRun(first, Dashes.Count, count));
                for (int slot = 0; slot < count; slot++)
                    Dashes.Add(new DashSpan(
                        Vector3.Lerp(start, end, (float)slot / count),
                        Vector3.Lerp(start, end, (float)(slot + 1) / count),
                        first, lastInRun, arcLength / count));
                first = lastInRun + 1;
            }
            cut = new bool[Dashes.Count];
            last = -1;
            direction = 0;
            CompletedDashCount = 0;
        }

        private bool IsStraightRun(int first, int candidate)
        {
            const float maximumJoinError = 0.0015f;
            // Mildly angled subdivisions can share a dash, but a sharp
            // corner or a chord that leaves the marked strip starts a new run.
            const float maximumChordError = 0.0045f;
            const float minimumDirectionDot = 0.9659258f; // cos(15 degrees)
            TraceLineSegment previous = Segments[candidate - 1];
            TraceLineSegment next = Segments[candidate];
            Vector3 a = previous.EndPoint - previous.StartPoint;
            Vector3 b = next.EndPoint - next.StartPoint;
            if ((previous.EndPoint - next.StartPoint).sqrMagnitude > maximumJoinError * maximumJoinError ||
                Vector3.Dot(a.normalized, b.normalized) < minimumDirectionDot) return false;
            Vector3 start = Segments[first].StartPoint;
            Vector3 end = next.EndPoint;
            for (int i = first; i < candidate; i++)
            {
                Vector3 vertex = Segments[i].EndPoint;
                if (DistanceToSegment(vertex, start, end) > maximumChordError) return false;
            }
            return true;
        }
    }
}
