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
/// The scissors CutPoint is sampled only while the tool is held and its index
/// trigger is pressed.
/// </summary>
public sealed class CuttingManager : MonoBehaviour
{
    [Header("Cut Validation")]
    [SerializeField, Min(0.001f)] private float validTolerance = 0.025f;
    [SerializeField, Min(0.001f)] private float sampleSpacing = 0.010f;
    [SerializeField, Range(0f, 100f)] private float passingScore = 70f;

    [Header("Haptic Guidance")]
    [SerializeField, Min(0.001f)] private float guidanceTolerance = 0.050f;
    [SerializeField, Min(0.05f)] private float guidancePulseInterval = 0.25f;
    [SerializeField, Range(0f, 1f)] private float guidancePulseStrength = 0.35f;
    [SerializeField, Range(0f, 1f)] private float acceptedCutPulseStrength = 0.80f;

    [Header("Cutting Sound")]
    [Tooltip("Optional override. Defaults to Resources/Audio/ScissorsSnip.")]
    [SerializeField] private AudioClip cuttingSound;
    [SerializeField, Range(0f, 1f)] private float cuttingSoundVolume = 0.65f;
    [SerializeField, Min(0.05f)] private float cuttingSoundInterval = 0.14f;

    private AudioSource cuttingAudio;
    private float nextCutSoundTime = float.NegativeInfinity;

    [Header("Guide Colors")]
    [Tooltip("Uncut outline that is not currently available remains white.")]
    [SerializeField] private Color waitingColor = Color.white;
    [Tooltip("The next valid section to cut is yellow.")]
    [SerializeField] private Color activeColor = new(1f, 0.85f, 0.05f, 1f);
    [Tooltip("A successfully cut section becomes green.")]
    [SerializeField] private Color cutColor = new(0.15f, 1f, 0.35f, 1f);
    [SerializeField, Min(0.001f)] private float normalGuideWidth = 0.005f;
    [SerializeField, Min(0.001f)] private float activeGuideWidth = 0.012f;

    private readonly List<CutPattern> patterns = new();
    private WorkshopSessionManager session;
    private TraceLineManager traceLineManager;
    private ScissorsPrimaryButton scissors;
    private CuttingAssessmentPanel assessmentPanel;
    private int activePatternIndex;
    private bool cuttingActive;
    private bool awaitingDecision;
    private bool previousTriggerPressed;
    private bool offPathRecordedThisPress;
    private bool sequenceViolationRecordedThisPress;
    private bool hasPreviousSample;
    private Vector3 previousSample;
    private float deviationSum;
    private float maximumDeviation;
    private int sampleCount;
    private int withinToleranceSamples;
    private int offPathSamples;
    private int sequenceViolations;
    private float totalOutlineLength;
    private float cutOutlineLength;
    private float nextGuidancePulseTime;
    private float nextPanelRefreshTime;
    private CuttingAssessmentResult latestResult;
    private PatternTray handoffTray;
    private GluingTableTrayZone gluingTrayZone;
    private bool handoffActive;
    private bool scissorsHeldReported;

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
        if (cuttingAudio != null)
            cuttingAudio.Stop();
    }

    private void Update()
    {
        if (!cuttingActive || awaitingDecision)
            return;

        // Never keep listening to an arbitrary scissors-like scene object.
        // Decorative labels used to be bootstrapped as tools, and the first
        // component returned was not necessarily the one held by the user.
        if (scissors == null || !scissors.IsHeld)
            scissors = FindHeldScissors();

        if (scissors == null || scissors.CutPoint == null || !scissors.IsHeld)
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
        Vector3 cutPosition = scissors.CutPoint.position;

        UpdateHapticGuidance(cutPosition);

        if (triggerPressed && !previousTriggerPressed)
        {
            RecordCutSample(cutPosition);
            previousSample = cutPosition;
            hasPreviousSample = true;
        }
        else if (triggerPressed &&
                 (!hasPreviousSample ||
                  Vector3.Distance(previousSample, cutPosition) >= sampleSpacing))
        {
            RecordCutSample(cutPosition);
            previousSample = cutPosition;
            hasPreviousSample = true;
        }

        if (!triggerPressed)
        {
            hasPreviousSample = false;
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
            cuttingActive = false;
    }

    private void BeginCutting()
    {
        ApplyStandardGuidePalette();
        PatternManager patternManager = FindFirstObjectByType<PatternManager>(
            FindObjectsInactive.Include);
        patternManager?.PrepareVisualsForCutting();
        traceLineManager = FindFirstObjectByType<TraceLineManager>();
        scissors = FindHeldScissors();

        if (traceLineManager == null || traceLineManager.CompletedSegments.Count == 0)
        {
            Debug.LogError(
                "Cutting cannot start because no completed traced outlines were found.",
                this);
            return;
        }

        BuildPatterns(traceLineManager.CompletedSegments);
        ResetAttempt();
        cuttingActive = patterns.Count > 0;

        if (cuttingActive)
        {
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
    }

    private static ScissorsPrimaryButton FindHeldScissors()
    {
        foreach (ScissorsPrimaryButton candidate in
                 FindObjectsByType<ScissorsPrimaryButton>(
                     FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None))
        {
            if (candidate != null && candidate.IsHeld)
                return candidate;
        }

        return null;
    }

    private void ResetAttempt()
    {
        activePatternIndex = 0;
        awaitingDecision = false;
        previousTriggerPressed = false;
        offPathRecordedThisPress = false;
        sequenceViolationRecordedThisPress = false;
        hasPreviousSample = false;
        deviationSum = 0f;
        maximumDeviation = 0f;
        sampleCount = 0;
        withinToleranceSamples = 0;
        offPathSamples = 0;
        sequenceViolations = 0;
        cutOutlineLength = 0f;
        nextGuidancePulseTime = 0f;
        nextPanelRefreshTime = 0f;
        latestResult = null;

        foreach (CutPattern pattern in patterns)
        {
            pattern.Reset();
            foreach (TraceLineSegment segment in pattern.Segments)
                SetSegmentVisual(segment, waitingColor, normalGuideWidth);
        }

        if (patterns.Count > 0)
            SetPatternColor(
                patterns[0],
                activeColor,
                includeCutSegments: false,
                activeGuide: true);

        UpdateProgressPanel();
    }

    private void RecordCutSample(Vector3 cutPosition)
    {
        if (activePatternIndex < 0 || activePatternIndex >= patterns.Count)
            return;

        CutPattern pattern = patterns[activePatternIndex];
        int nearestIndex = FindNearestSegment(
            pattern,
            cutPosition,
            out float nearestDistance,
            onlyAllowed: false,
            includeCutSegments: true);

        // Do not let controller travel through open space destroy the path
        // score. Far trigger presses are assessed separately as off-path
        // mistakes; path accuracy measures movement in the guidance zone.
        if (nearestDistance > guidanceTolerance)
        {
            if (!offPathRecordedThisPress)
            {
                offPathSamples++;
                offPathRecordedThisPress = true;
            }
            return;
        }

        sampleCount++;
        deviationSum += nearestDistance;
        maximumDeviation = Mathf.Max(maximumDeviation, nearestDistance);

        if (nearestDistance <= validTolerance)
            withinToleranceSamples++;

        int allowedIndex = FindNearestSegment(
            pattern,
            cutPosition,
            out float allowedDistance,
            onlyAllowed: true,
            includeCutSegments: false);

        if (allowedIndex < 0 || allowedDistance > validTolerance)
        {
            if (nearestIndex >= 0 && !pattern.CutIndices.Contains(nearestIndex))
            {
                if (!sequenceViolationRecordedThisPress)
                {
                    sequenceViolations++;
                    sequenceViolationRecordedThisPress = true;
                }
            }
            return;
        }

        CutSegment(pattern, allowedIndex);
    }

    private int FindNearestSegment(
        CutPattern pattern,
        Vector3 point,
        out float nearestDistance,
        bool onlyAllowed,
        bool includeCutSegments)
    {
        nearestDistance = float.PositiveInfinity;
        int nearestIndex = -1;

        for (int i = 0; i < pattern.Segments.Count; i++)
        {
            if (!includeCutSegments && pattern.CutIndices.Contains(i))
                continue;

            if (onlyAllowed && !IsAllowedNextSegment(pattern, i))
                continue;

            TraceLineSegment segment = pattern.Segments[i];
            float distance = DistanceToSegment(
                point,
                segment.StartPoint,
                segment.EndPoint);
            if (distance >= nearestDistance)
                continue;

            nearestDistance = distance;
            nearestIndex = i;
        }

        return nearestIndex;
    }

    private static bool IsAllowedNextSegment(CutPattern pattern, int index)
    {
        int segmentCount = pattern.Segments.Count;
        if (segmentCount == 0)
            return false;

        if (pattern.CutIndices.Count == 0)
            return true;

        if (pattern.CutIndices.Count == 1)
        {
            return index == Wrap(pattern.CurrentSegment + 1, segmentCount) ||
                   index == Wrap(pattern.CurrentSegment - 1, segmentCount);
        }

        return index == Wrap(
            pattern.CurrentSegment + pattern.Direction,
            segmentCount);
    }

    private void CutSegment(CutPattern pattern, int index)
    {
        if (!pattern.CutIndices.Add(index))
            return;

        if (pattern.CutIndices.Count == 1)
        {
            pattern.CurrentSegment = index;
        }
        else
        {
            if (pattern.Direction == 0)
            {
                pattern.Direction = index == Wrap(
                    pattern.CurrentSegment + 1,
                    pattern.Segments.Count) ? 1 : -1;
            }

            pattern.CurrentSegment = index;
        }

        TraceLineSegment segment = pattern.Segments[index];
        cutOutlineLength += Vector3.Distance(segment.StartPoint, segment.EndPoint);
        SetSegmentVisual(segment, cutColor, normalGuideWidth);
        scissors?.SendHapticImpulse(acceptedCutPulseStrength, 0.08f);
        PlayCutSound();

        if (pattern.CutIndices.Count >= pattern.Segments.Count)
        {
            CompleteActivePattern();
            return;
        }

        RefreshActiveGuideColors(pattern);
        UpdateProgressPanel();
    }

    private void PlayCutSound()
    {
        if (Time.unscaledTime < nextCutSoundTime || scissors == null ||
            scissors.CutPoint == null)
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

        cuttingAudio.transform.position = scissors.CutPoint.position;
        cuttingAudio.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
        cuttingAudio.PlayOneShot(cuttingSound, cuttingSoundVolume);
        nextCutSoundTime = Time.unscaledTime + cuttingSoundInterval;
    }

    private void CompleteActivePattern()
    {
        CutPattern completed = patterns[activePatternIndex];
        session?.RecordEvent("CutPatternCompleted", completed.PatternId);
        activePatternIndex++;

        if (activePatternIndex < patterns.Count)
        {
            CutPattern next = patterns[activePatternIndex];
            SetPatternColor(
                next,
                activeColor,
                includeCutSegments: false,
                activeGuide: true);
            UpdateProgressPanel();
            Debug.Log($"NEXT CUTTING PATTERN: {next.PatternId}", this);
            return;
        }

        FinishCuttingAttempt();
    }

    private void FinishCuttingAttempt()
    {
        cuttingActive = false;
        awaitingDecision = true;
        latestResult = CalculateResult();
        session?.RecordEvent(
            "CuttingAssessmentCompleted",
            $"Score {latestResult.finalScore:0.0}%, " +
            $"average deviation {latestResult.averageDeviationMillimeters:0.0} mm."
        );
        session?.ReportStageScore(
            WorkshopProcess.Cutting,
            latestResult.finalScore,
            $"Path accuracy {latestResult.pathAccuracyScore:0.0}%, " +
            $"coverage {latestResult.coveragePercent:0.0}%, " +
            $"within tolerance {latestResult.withinTolerancePercent:0.0}%.");

        assessmentPanel ??= CuttingAssessmentPanel.Create();
        assessmentPanel.Show(latestResult, RetryCutting, ContinueAfterAssessment);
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

    private void UpdateHapticGuidance(Vector3 cutPosition)
    {
        if (scissors == null || activePatternIndex < 0 ||
            activePatternIndex >= patterns.Count || Time.time < nextGuidancePulseTime)
        {
            return;
        }

        CutPattern pattern = patterns[activePatternIndex];
        int validSegment = FindNearestSegment(
            pattern,
            cutPosition,
            out float distance,
            onlyAllowed: true,
            includeCutSegments: false);

        if (validSegment < 0 || distance > guidanceTolerance)
            return;

        float proximity = 1f - Mathf.Clamp01(distance / guidanceTolerance);
        float strength = Mathf.Lerp(
            guidancePulseStrength * 0.5f,
            guidancePulseStrength,
            proximity);
        scissors.SendHapticImpulse(strength, 0.045f);
        nextGuidancePulseTime = Time.time + guidancePulseInterval;
    }

    private void RefreshActiveGuideColors(CutPattern pattern)
    {
        for (int i = 0; i < pattern.Segments.Count; i++)
        {
            Color color;
            if (pattern.CutIndices.Contains(i))
                color = cutColor;
            else if (IsAllowedNextSegment(pattern, i))
                color = activeColor;
            else
                color = waitingColor;

            bool isNextCut = !pattern.CutIndices.Contains(i) && IsAllowedNextSegment(pattern, i);
            float width = isNextCut ? activeGuideWidth : normalGuideWidth;
            SetSegmentVisual(pattern.Segments[i], color, width);
        }
    }

    private void UpdateProgressPanel()
    {
        if (assessmentPanel == null || awaitingDecision || patterns.Count == 0 ||
            activePatternIndex < 0 || activePatternIndex >= patterns.Count)
        {
            return;
        }

        CutPattern pattern = patterns[activePatternIndex];
        float patternProgress = pattern.Segments.Count > 0
            ? (float)pattern.CutIndices.Count / pattern.Segments.Count * 100f
            : 0f;
        float overallProgress = totalOutlineLength > 0f
            ? cutOutlineLength / totalOutlineLength * 100f
            : 0f;
        float averageDeviationMillimeters = sampleCount > 0
            ? deviationSum / sampleCount * 1000f
            : 0f;
        string instruction = pattern.CutIndices.Count == 0
            ? "Start anywhere on the yellow outline. A gentle vibration means the blades are positioned correctly."
            : "Follow the yellow section. A stronger vibration confirms an accepted cut.";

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
            "Cutting is complete.",
            "Please wait while the excess leather is removed."
        );

        LeatherRespawn leather = FindFirstObjectByType<LeatherRespawn>(
            FindObjectsInactive.Include
        );
        if (leather != null)
            leather.FadeOutExcess(1.25f, RevealCutPieces);
        else
            RevealCutPieces();
    }

    private void RevealCutPieces()
    {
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

        if (!session.TryCompleteCurrentProcess(
            true,
            "All cut patterns were collected and delivered to the Gluing Table."
        ))
        {
            return;
        }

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
        previousTriggerPressed = false;
        hasPreviousSample = false;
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

    private void SetPatternColor(
        CutPattern pattern,
        Color color,
        bool includeCutSegments,
        bool activeGuide = false)
    {
        for (int i = 0; i < pattern.Segments.Count; i++)
        {
            if (includeCutSegments || !pattern.CutIndices.Contains(i))
            {
                SetSegmentVisual(
                    pattern.Segments[i],
                    color,
                    activeGuide ? activeGuideWidth : normalGuideWidth);
            }
        }
    }

    private static void SetSegmentVisual(
        TraceLineSegment segment,
        Color color,
        float width)
    {
        if (segment == null || !segment.TryGetComponent(out LineRenderer line))
            return;

        line.startColor = color;
        line.endColor = color;
        line.startWidth = width;
        line.endWidth = width;
    }

    private sealed class CutPattern
    {
        public string PatternId { get; }
        public List<TraceLineSegment> Segments { get; } = new();
        public HashSet<int> CutIndices { get; } = new();
        public float TotalLength { get; set; }
        public int CurrentSegment { get; set; } = -1;
        public int Direction { get; set; }

        public CutPattern(string patternId)
        {
            PatternId = patternId;
        }

        public void Reset()
        {
            CutIndices.Clear();
            CurrentSegment = -1;
            Direction = 0;
        }
    }
}
