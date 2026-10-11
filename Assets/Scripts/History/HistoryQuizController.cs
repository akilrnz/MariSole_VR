using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Reusable, controller-selectable world-space quiz presentation for History stations.
/// The controller owns no score and releases the tour only after the visitor closes
/// the completion page.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryQuizController : MonoBehaviour
{
    private static readonly Color PanelColor = new(0.105f, 0.058f, 0.032f, 0.98f);
    private static readonly Color ButtonColor = new(0.19f, 0.105f, 0.055f, 1f);
    private static readonly Color CorrectColor = new(0.12f, 0.38f, 0.20f, 1f);
    private static readonly Color IncorrectColor = new(0.50f, 0.16f, 0.11f, 1f);
    private static readonly Color Gold = new(0.78f, 0.58f, 0.27f, 1f);
    private static readonly Color Cream = new(0.96f, 0.90f, 0.76f, 1f);

    [Header("Comfortable VR Placement")]
    [SerializeField, Min(0.5f)] private float preferredDistance = 1.8f;
    [SerializeField, Min(0.5f)] private float minimumComfortDistance = 1.35f;
    [SerializeField, Min(0.5f)] private float maximumComfortDistance = 2.35f;
    [SerializeField, Min(0f)] private float verticalOffset = -0.05f;
    [SerializeField, Min(0f)] private float obstacleClearance = 0.08f;
    [SerializeField] private LayerMask obstacleLayers = ~0;

    [Header("Repositioning")]
    [SerializeField, Min(0.05f)] private float placementCheckInterval = 0.15f;
    [SerializeField, Range(2f, 45f)] private float viewFollowDeadZone = 8f;
    [SerializeField, Min(0.01f)] private float positionSmoothTime = 0.18f;
    [SerializeField, Min(0.1f)] private float maximumMoveSpeed = 4f;
    [SerializeField, Min(0.1f)] private float rotationFollowSpeed = 8f;

    private static readonly float[] CandidateYawOffsets =
        { 0f, -16f, 16f, -30f, 30f, -45f, 45f, -58f, 58f, -72f, 72f, -82f, 82f };
    private static readonly float[] CandidateHeightAdjustments =
        { 0f, 0.18f, -0.12f, 0.38f, -0.28f, 0.65f, 0.85f };
    private const float PanelDepth = 0.06f;
    private const int PhysicsHitCapacity = 128;

    private readonly HashSet<string> completedStationIds = new();
    private readonly Button[] answerButtons = new Button[4];
    private readonly Image[] answerImages = new Image[4];
    private readonly TMP_Text[] answerLabels = new TMP_Text[4];

    private GameObject canvasRoot;
    private TMP_Text stationTitle;
    private TMP_Text progressText;
    private TMP_Text questionText;
    private TMP_Text feedbackText;
    private Button continueButton;
    private TMP_Text continueLabel;
    private HistoryQuizCatalog.StationQuiz activeQuiz;
    private int questionIndex;
    private bool answerSelected;
    private bool showingCompletion;
    private Action completionCallback;
    private Camera playerCamera;
    private readonly Collider[] physicsHits = new Collider[PhysicsHitCapacity];
    private readonly RaycastHit[] lineOfSightHits = new RaycastHit[PhysicsHitCapacity];
    private Vector3 targetPosition;
    private Quaternion targetRotation;
    private Vector3 placementVelocity;
    private float nextPlacementCheckTime;
    private bool movingToSafePose;

    public bool IsQuizActive => activeQuiz != null;

    private void Awake()
    {
        BuildInterface();
        canvasRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        completionCallback = null;
    }

    private void LateUpdate()
    {
        if (!IsQuizActive || canvasRoot == null || !canvasRoot.activeInHierarchy)
            return;

        if (!ResolvePlayerCamera())
            return;

        if (Time.unscaledTime >= nextPlacementCheckTime)
        {
            nextPlacementCheckTime = Time.unscaledTime + placementCheckInterval;
            bool targetUnsafe = movingToSafePose &&
                                !IsPoseSafe(targetPosition, targetRotation, true);
            if (targetUnsafe || NeedsRepositioning())
                RequestSafePose(false);
        }

        if (!movingToSafePose)
            return;

        Vector3 nextPosition = Vector3.SmoothDamp(
            canvasRoot.transform.position,
            targetPosition,
            ref placementVelocity,
            positionSmoothTime,
            maximumMoveSpeed,
            Time.unscaledDeltaTime);
        float rotationBlend = 1f - Mathf.Exp(-rotationFollowSpeed * Time.unscaledDeltaTime);
        Quaternion nextRotation = Quaternion.Slerp(
            canvasRoot.transform.rotation,
            targetRotation,
            rotationBlend);

        // Never let smoothing carry the panel through a collider on its way to a safe pose.
        if (IsPoseSafe(nextPosition, nextRotation, true) &&
            IsTransitionSafe(canvasRoot.transform.position, nextPosition, canvasRoot.transform.rotation))
        {
            canvasRoot.transform.SetPositionAndRotation(nextPosition, nextRotation);
        }
        else
        {
            placementVelocity = Vector3.zero;
            RequestSafePose(false);
        }

        if (Vector3.Distance(canvasRoot.transform.position, targetPosition) <= 0.015f &&
            Quaternion.Angle(canvasRoot.transform.rotation, targetRotation) <= 1f)
        {
            canvasRoot.transform.SetPositionAndRotation(targetPosition, targetRotation);
            placementVelocity = Vector3.zero;
            movingToSafePose = false;
        }
    }

    public void ResetSession()
    {
        activeQuiz = null;
        completionCallback = null;
        completedStationIds.Clear();
        movingToSafePose = false;
        placementVelocity = Vector3.zero;
        if (canvasRoot != null)
            canvasRoot.SetActive(false);
    }

    public bool TryBeginQuiz(int completedTourStopNumber, Action onCompleted)
    {
        if (IsQuizActive ||
            !HistoryQuizCatalog.TryGetQuizAfterStop(completedTourStopNumber, out HistoryQuizCatalog.StationQuiz quiz) ||
            completedStationIds.Contains(quiz.Id))
        {
            return false;
        }

        if (canvasRoot == null)
            BuildInterface();
        if (canvasRoot == null)
        {
            Debug.LogWarning("History quiz UI could not be created; continuing the tour.", this);
            return false;
        }

        activeQuiz = quiz;
        completionCallback = onCompleted;
        questionIndex = 0;
        showingCompletion = false;
        PositionInFrontOfVisitor();
        canvasRoot.SetActive(true);
        ShowQuestion();
        return true;
    }

    private void ShowQuestion()
    {
        if (activeQuiz == null || questionIndex < 0 || questionIndex >= activeQuiz.Questions.Length)
        {
            ShowCompletion();
            return;
        }

        answerSelected = false;
        showingCompletion = false;
        HistoryQuizCatalog.Question question = activeQuiz.Questions[questionIndex];
        stationTitle.text = activeQuiz.Title;
        progressText.text = $"Question {questionIndex + 1} of {activeQuiz.Questions.Length}";
        questionText.text = question.Prompt;
        feedbackText.text = string.Empty;
        feedbackText.gameObject.SetActive(false);
        SetContinueVisible(false);

        for (int i = 0; i < answerButtons.Length; i++)
        {
            answerLabels[i].text = question.Answers[i];
            answerImages[i].color = ButtonColor;
            answerButtons[i].gameObject.SetActive(true);
            answerButtons[i].interactable = true;
        }
    }

    private void SelectAnswer(int selectedIndex)
    {
        if (activeQuiz == null || answerSelected || showingCompletion)
            return;

        answerSelected = true;
        HistoryQuizCatalog.Question question = activeQuiz.Questions[questionIndex];
        bool correct = selectedIndex == question.CorrectAnswerIndex;

        for (int i = 0; i < answerButtons.Length; i++)
        {
            answerButtons[i].interactable = false;
            if (i == question.CorrectAnswerIndex)
                answerImages[i].color = CorrectColor;
            else if (i == selectedIndex)
                answerImages[i].color = IncorrectColor;
        }

        feedbackText.text = correct
            ? $"<b>Correct! Well done!</b>\n{question.Explanation}"
            : $"<b>Not quite! Here's the correct answer.</b>\n{question.Answers[question.CorrectAnswerIndex]}\n{question.Explanation}";
        feedbackText.gameObject.SetActive(true);
        continueLabel.text = "Continue";
        SetContinueVisible(true);
    }

    private void Continue()
    {
        if (activeQuiz == null)
            return;

        if (showingCompletion)
        {
            string completedId = activeQuiz.Id;
            Action callback = completionCallback;
            activeQuiz = null;
            completionCallback = null;
            movingToSafePose = false;
            placementVelocity = Vector3.zero;
            canvasRoot.SetActive(false);
            completedStationIds.Add(completedId);
            callback?.Invoke();
            return;
        }

        if (!answerSelected)
            return;

        questionIndex++;
        if (questionIndex >= activeQuiz.Questions.Length)
            ShowCompletion();
        else
            ShowQuestion();
    }

    private void ShowCompletion()
    {
        showingCompletion = true;
        answerSelected = true;
        progressText.text = "Complete";
        questionText.text = $"{activeQuiz.Title} quiz complete";
        feedbackText.text = "Thank you! You can now return to exploring the History Module.";
        feedbackText.gameObject.SetActive(true);
        foreach (Button answer in answerButtons)
            answer.gameObject.SetActive(false);
        continueLabel.text = "Return to Exploration";
        SetContinueVisible(true);
    }

    private void SetContinueVisible(bool visible)
    {
        continueButton.gameObject.SetActive(visible);
        continueButton.interactable = visible;
    }

    private void PositionInFrontOfVisitor()
    {
        if (!ResolvePlayerCamera())
        {
            Debug.LogWarning("History quiz could not find an active player camera; using its scene position.", this);
            return;
        }

        RequestSafePose(true);
    }

    private bool ResolvePlayerCamera()
    {
        if (playerCamera != null && playerCamera.isActiveAndEnabled)
            return true;

        playerCamera = Camera.main;
        if (playerCamera != null && playerCamera.isActiveAndEnabled)
            return true;

        foreach (Camera candidate in FindObjectsByType<Camera>(
                     FindObjectsInactive.Exclude,
                     FindObjectsSortMode.None))
        {
            if (candidate != null && candidate.isActiveAndEnabled)
            {
                playerCamera = candidate;
                return true;
            }
        }

        return false;
    }

    private bool NeedsRepositioning()
    {
        Vector3 toPanel = canvasRoot.transform.position - playerCamera.transform.position;
        float distance = Vector3.ProjectOnPlane(toPanel, Vector3.up).magnitude;
        if (distance < minimumComfortDistance || distance > maximumComfortDistance)
            return true;

        Vector3 cameraForward = GetHorizontalForward(playerCamera.transform.forward);
        Vector3 preferredPosition = playerCamera.transform.position +
                                    cameraForward * preferredDistance +
                                    Vector3.up * verticalOffset;
        if (Vector3.Distance(canvasRoot.transform.position, preferredPosition) > 0.12f)
            return true;

        Vector3 horizontalToPanel = Vector3.ProjectOnPlane(toPanel, Vector3.up).normalized;
        if (horizontalToPanel.sqrMagnitude < 0.1f ||
            Vector3.Angle(cameraForward, horizontalToPanel) > viewFollowDeadZone)
        {
            return true;
        }

        return !IsPoseSafe(canvasRoot.transform.position, canvasRoot.transform.rotation, true);
    }

    private void RequestSafePose(bool immediate)
    {
        if (!TryFindNearestSafePose(out Vector3 safePosition, out Quaternion safeRotation))
        {
            // A previously safe world-space pose is preferable to forcing the panel into an obstacle.
            if (canvasRoot.activeInHierarchy &&
                IsPoseSafe(canvasRoot.transform.position, canvasRoot.transform.rotation, true))
            {
                movingToSafePose = false;
                placementVelocity = Vector3.zero;
                return;
            }

            Debug.LogWarning(
                "No collision-free History quiz panel position was found in the visitor's view.",
                this);
            return;
        }

        targetPosition = safePosition;
        targetRotation = safeRotation;
        nextPlacementCheckTime = Time.unscaledTime + placementCheckInterval;

        if (immediate || !canvasRoot.activeInHierarchy || ShouldResetPoseImmediately())
        {
            canvasRoot.transform.SetPositionAndRotation(targetPosition, targetRotation);
            placementVelocity = Vector3.zero;
            movingToSafePose = false;
            return;
        }

        movingToSafePose = true;
    }

    private bool ShouldResetPoseImmediately()
    {
        if (playerCamera == null || canvasRoot == null)
            return false;

        Vector3 toPanel = canvasRoot.transform.position - playerCamera.transform.position;
        Vector3 horizontalToPanel = Vector3.ProjectOnPlane(toPanel, Vector3.up);
        float distance = horizontalToPanel.magnitude;
        if (distance > maximumComfortDistance + 0.75f)
            return true;

        if (horizontalToPanel.sqrMagnitude <= 0.001f)
            return true;

        Vector3 cameraForward = GetHorizontalForward(playerCamera.transform.forward);
        return Vector3.Dot(cameraForward, horizontalToPanel.normalized) < -0.15f;
    }

    private bool TryFindNearestSafePose(out Vector3 safePosition, out Quaternion safeRotation)
    {
        Vector3 cameraPosition = playerCamera.transform.position;
        Vector3 cameraForward = GetHorizontalForward(playerCamera.transform.forward);
        Vector3 defaultPosition = cameraPosition +
                                  cameraForward * preferredDistance +
                                  Vector3.up * verticalOffset;
        float bestScore = float.PositiveInfinity;
        safePosition = default;
        safeRotation = default;
        bool found = false;
        float[] distanceCandidates =
        {
            preferredDistance,
            preferredDistance - 0.25f,
            preferredDistance + 0.25f,
            minimumComfortDistance,
            maximumComfortDistance
        };

        foreach (float heightAdjustment in CandidateHeightAdjustments)
        {
            float height = verticalOffset + heightAdjustment;
            foreach (float distanceCandidate in distanceCandidates)
            {
                float distance = Mathf.Clamp(
                    distanceCandidate,
                    minimumComfortDistance,
                    maximumComfortDistance);
                foreach (float yaw in CandidateYawOffsets)
                {
                    Vector3 direction = Quaternion.AngleAxis(yaw, Vector3.up) * cameraForward;
                    Vector3 candidatePosition = cameraPosition +
                                                direction * distance +
                                                Vector3.up * height;
                    Quaternion candidateRotation = Quaternion.LookRotation(direction, Vector3.up);
                    if (!IsPoseSafe(candidatePosition, candidateRotation, true))
                        continue;

                    float score = (candidatePosition - defaultPosition).sqrMagnitude +
                                  Mathf.Abs(yaw) * 0.004f +
                                  Mathf.Abs(height - verticalOffset) * 0.35f;
                    if (score >= bestScore)
                        continue;

                    bestScore = score;
                    safePosition = candidatePosition;
                    safeRotation = candidateRotation;
                    found = true;
                }
            }
        }

        return found;
    }

    private bool IsPoseSafe(Vector3 position, Quaternion rotation, bool requireLineOfSight)
    {
        Vector3 halfExtents = GetPanelHalfExtents();
        int overlapCount = Physics.OverlapBoxNonAlloc(
            position,
            halfExtents,
            physicsHits,
            rotation,
            obstacleLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < overlapCount; i++)
        {
            Collider hit = physicsHits[i];
            if (IsRelevantObstacle(hit))
                return false;
        }

        if (!requireLineOfSight || playerCamera == null)
            return true;

        Vector3 origin = playerCamera.transform.position;
        Vector3 toPanel = position - origin;
        float distance = toPanel.magnitude;
        if (distance <= 0.01f)
            return false;

        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            0.06f,
            toPanel / distance,
            lineOfSightHits,
            distance - 0.05f,
            obstacleLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            if (IsRelevantObstacle(lineOfSightHits[i].collider))
                return false;
        }

        return true;
    }

    private bool IsTransitionSafe(Vector3 from, Vector3 to, Quaternion rotation)
    {
        Vector3 delta = to - from;
        float distance = delta.magnitude;
        if (distance <= 0.001f)
            return true;

        int hitCount = Physics.BoxCastNonAlloc(
            from,
            GetPanelHalfExtents(),
            delta / distance,
            lineOfSightHits,
            rotation,
            distance,
            obstacleLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            if (IsRelevantObstacle(lineOfSightHits[i].collider))
                return false;
        }

        return true;
    }

    private bool IsRelevantObstacle(Collider candidate)
    {
        if (candidate == null || !candidate.enabled || candidate.isTrigger)
            return false;
        if (canvasRoot != null && candidate.transform.IsChildOf(canvasRoot.transform))
            return false;
        if (playerCamera != null &&
            candidate.transform.root == playerCamera.transform.root)
        {
            return false;
        }

        return true;
    }

    private Vector3 GetPanelHalfExtents()
    {
        RectTransform rect = canvasRoot.GetComponent<RectTransform>();
        Vector3 scale = rect.lossyScale;
        return new Vector3(
            rect.rect.width * Mathf.Abs(scale.x) * 0.5f + obstacleClearance,
            rect.rect.height * Mathf.Abs(scale.y) * 0.5f + obstacleClearance,
            PanelDepth + obstacleClearance);
    }

    private static Vector3 GetHorizontalForward(Vector3 forward)
    {
        Vector3 horizontal = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
        return horizontal.sqrMagnitude >= 0.1f ? horizontal : Vector3.forward;
    }

    private void BuildInterface()
    {
        if (canvasRoot != null)
            return;

        EnsureXRUIEventSystem();
        canvasRoot = new GameObject(
            "History Quiz Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(TrackedDeviceGraphicRaycaster));
        canvasRoot.transform.SetParent(transform, false);
        Canvas canvas = canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 110;
        CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 12f;
        RectTransform canvasRect = canvasRoot.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(1080f, 900f);
        canvasRect.localScale = Vector3.one * 0.00155f;

        GameObject panel = CreateUiObject("Quiz Panel", canvasRoot.transform, typeof(Image));
        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = PanelColor;
        panelImage.raycastTarget = false;
        SetRect(panel.GetComponent<RectTransform>(), Vector2.zero, new Vector2(1060f, 880f));
        Outline outline = panel.AddComponent<Outline>();
        outline.effectColor = Gold;
        outline.effectDistance = new Vector2(4f, -4f);

        stationTitle = CreateText(panel.transform, "Quiz Title", string.Empty, 50f, FontStyles.Bold, TextAlignmentOptions.Center);
        SetRect(stationTitle.rectTransform, new Vector2(0f, 372f), new Vector2(940f, 72f));
        stationTitle.color = Gold;

        progressText = CreateText(panel.transform, "Question Progress", string.Empty, 28f, FontStyles.Bold, TextAlignmentOptions.Center);
        SetRect(progressText.rectTransform, new Vector2(0f, 317f), new Vector2(900f, 45f));

        questionText = CreateText(panel.transform, "Question", string.Empty, 37f, FontStyles.Bold, TextAlignmentOptions.Center);
        questionText.enableAutoSizing = true;
        questionText.fontSizeMin = 29f;
        questionText.fontSizeMax = 37f;
        SetRect(questionText.rectTransform, new Vector2(0f, 230f), new Vector2(940f, 115f));

        for (int i = 0; i < answerButtons.Length; i++)
        {
            int capturedIndex = i;
            CreateButton(panel.transform, $"Answer {i + 1} Button", new Vector2(0f, 110f - i * 105f), new Vector2(920f, 86f), out Button button, out Image image, out TMP_Text label);
            label.fontSize = 29f;
            label.enableAutoSizing = true;
            label.fontSizeMin = 22f;
            label.fontSizeMax = 29f;
            button.onClick.AddListener(() => SelectAnswer(capturedIndex));
            answerButtons[i] = button;
            answerImages[i] = image;
            answerLabels[i] = label;
        }

        feedbackText = CreateText(panel.transform, "Feedback", string.Empty, 28f, FontStyles.Normal, TextAlignmentOptions.Center);
        feedbackText.enableAutoSizing = true;
        feedbackText.fontSizeMin = 22f;
        feedbackText.fontSizeMax = 28f;
        SetRect(feedbackText.rectTransform, new Vector2(0f, -315f), new Vector2(920f, 100f));

        CreateButton(panel.transform, "Continue Button", new Vector2(0f, -401f), new Vector2(520f, 72f), out continueButton, out _, out continueLabel);
        continueLabel.fontSize = 30f;
        continueButton.onClick.AddListener(Continue);

        // Apply the same wood-and-gold treatment used by the project's other VR panels.
        // Applying it now also prevents the periodic theme scan from replacing answer feedback colors.
        MariSoleUITheme.Apply(canvas);
    }

    private static GameObject CreateButton(Transform parent, string name, Vector2 position, Vector2 size, out Button buttonComponent, out Image image, out TMP_Text label)
    {
        GameObject button = CreateUiObject(name, parent, typeof(Image), typeof(Button));
        SetRect(button.GetComponent<RectTransform>(), position, size);
        image = button.GetComponent<Image>();
        image.color = ButtonColor;
        image.raycastTarget = true;
        buttonComponent = button.GetComponent<Button>();
        buttonComponent.targetGraphic = image;
        ColorBlock colors = buttonComponent.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 0.90f, 0.65f, 1f);
        colors.selectedColor = colors.highlightedColor;
        colors.pressedColor = new Color(0.72f, 0.58f, 0.40f, 1f);
        colors.disabledColor = Color.white;
        buttonComponent.colors = colors;
        label = CreateText(button.transform, "Label", string.Empty, 29f, FontStyles.Bold, TextAlignmentOptions.Center);
        SetRect(label.rectTransform, Vector2.zero, size - new Vector2(32f, 12f));
        return button;
    }

    private static void EnsureXRUIEventSystem()
    {
        EventSystem eventSystem = FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
        if (eventSystem == null)
        {
            GameObject eventObject = new("XR UI EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
            eventSystem = eventObject.GetComponent<EventSystem>();
        }

        XRUIInputModule xrModule = eventSystem.GetComponent<XRUIInputModule>();
        if (xrModule == null)
            xrModule = eventSystem.gameObject.AddComponent<XRUIInputModule>();

        foreach (BaseInputModule module in eventSystem.GetComponents<BaseInputModule>())
            module.enabled = module == xrModule;
        xrModule.enableXRInput = true;
    }

    private static TMP_Text CreateText(Transform parent, string name, string value, float size, FontStyles style, TextAlignmentOptions alignment)
    {
        GameObject textObject = CreateUiObject(name, parent, typeof(TextMeshProUGUI));
        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = Cream;
        text.richText = true;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }

    private static GameObject CreateUiObject(string name, Transform parent, params Type[] components)
    {
        GameObject child = new(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        foreach (Type component in components)
            child.AddComponent(component);
        return child;
    }

    private static void SetRect(RectTransform rect, Vector2 anchoredPosition, Vector2 size)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;
        rect.localScale = Vector3.one;
    }
}
