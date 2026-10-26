using TMPro;
using UnityEngine;

/// <summary>
/// Owns the one shared exhibit-fact panel. Showing a new fact replaces the
/// previous one, so exhibit panels and their optional narration never overlap.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryExhibitFactPresenter : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float panelDistance = 1.35f;
    [SerializeField] private float panelVerticalOffset = -0.05f;
    [SerializeField, Min(0.0005f)] private float panelScale = 0.00145f;

    private HistoryTourSystem tourSystem;
    private Canvas canvas;
    private Canvas promptCanvas;
    private TMP_Text titleText;
    private TMP_Text bodyText;
    private TMP_Text promptText;
    private AudioSource factAudioSource;
    private Camera playerCamera;

    public bool IsShowing => canvas != null && canvas.gameObject.activeInHierarchy;

    public void Configure(HistoryTourSystem system)
    {
        tourSystem = system;
        BuildInterface();
    }

    private void Awake() => BuildInterface();

    private void OnDestroy()
    {
        factAudioSource?.Stop();
        if (canvas != null)
            Destroy(canvas.gameObject);
        if (promptCanvas != null)
            Destroy(promptCanvas.gameObject);
    }

    public void Show(string factTitle, string factBody, AudioClip optionalNarration)
    {
        if (tourSystem == null || !tourSystem.IsFreeExplorationActive)
            return;

        BuildInterface();
        if (canvas == null)
            return;

        titleText.text = string.IsNullOrWhiteSpace(factTitle) ? "Exhibit" : factTitle;
        bodyText.text = string.IsNullOrWhiteSpace(factBody)
            ? "No additional information has been assigned yet."
            : factBody;
        PositionInFrontOfVisitor();
        HidePrompt();
        canvas.gameObject.SetActive(true);

        factAudioSource.Stop();
        factAudioSource.clip = optionalNarration;
        if (optionalNarration != null)
            factAudioSource.Play();
    }

    public void Hide()
    {
        factAudioSource?.Stop();
        if (canvas != null)
            canvas.gameObject.SetActive(false);
        HidePrompt();
    }

    public void ShowPrompt(string exhibitTitle)
    {
        if (tourSystem == null || !tourSystem.IsFreeExplorationActive || IsShowing)
            return;

        BuildInterface();
        promptText.text = $"{exhibitTitle}\nPOINT AND PRESS TRIGGER TO VIEW FACT";
        PositionCanvasInFrontOfVisitor(promptCanvas, 1.1f, -0.12f);
        promptCanvas.gameObject.SetActive(true);
    }

    public void HidePrompt()
    {
        if (promptCanvas != null)
            promptCanvas.gameObject.SetActive(false);
    }

    private void BuildInterface()
    {
        if (canvas != null)
            return;

        HistoryVrUiFactory.EnsureXrEventSystem();
        canvas = HistoryVrUiFactory.CreateWorldCanvas(
            "History Exhibit Fact Panel",
            new Vector2(900f, 610f),
            panelScale,
            190);
        canvas.transform.SetParent(transform, false);

        promptCanvas = HistoryVrUiFactory.CreateWorldCanvas(
            "History Exhibit Interaction Prompt",
            new Vector2(720f, 190f),
            0.00125f,
            195);
        promptCanvas.transform.SetParent(transform, false);
        GameObject promptPanel = HistoryVrUiFactory.CreatePanel(
            promptCanvas.transform,
            "Prompt Panel",
            new Vector2(700f, 170f)).gameObject;
        promptText = HistoryVrUiFactory.CreateText(
            promptPanel.transform,
            "Prompt Text",
            "POINT AND PRESS TRIGGER TO VIEW FACT",
            27f,
            Vector2.zero,
            new Vector2(650f, 130f));
        promptText.fontStyle = FontStyles.Bold;
        promptCanvas.gameObject.SetActive(false);

        GameObject panel = HistoryVrUiFactory.CreatePanel(
            canvas.transform,
            "Fact Panel",
            new Vector2(870f, 580f)).gameObject;
        titleText = HistoryVrUiFactory.CreateText(
            panel.transform,
            "Fact Title",
            "Exhibit",
            42f,
            new Vector2(0f, 215f),
            new Vector2(780f, 80f));
        titleText.fontStyle = FontStyles.Bold;
        bodyText = HistoryVrUiFactory.CreateText(
            panel.transform,
            "Fact Body",
            string.Empty,
            29f,
            new Vector2(0f, 25f),
            new Vector2(760f, 280f));
        HistoryVrUiFactory.CreateButton(
            panel.transform,
            "Close Fact Button",
            "CLOSE",
            new Vector2(0f, -225f),
            new Vector2(340f, 68f),
            Hide);

        factAudioSource = canvas.gameObject.AddComponent<AudioSource>();
        factAudioSource.playOnAwake = false;
        factAudioSource.loop = false;
        factAudioSource.spatialBlend = 0f;
        canvas.gameObject.SetActive(false);
    }

    private void PositionInFrontOfVisitor()
    {
        playerCamera = playerCamera != null && playerCamera.isActiveAndEnabled
            ? playerCamera
            : Camera.main;
        if (playerCamera == null)
            return;

        Vector3 forward = Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f)
            forward = Vector3.forward;

        Vector3 position = playerCamera.transform.position + forward * panelDistance +
                           Vector3.up * panelVerticalOffset;
        canvas.transform.SetPositionAndRotation(
            position,
            Quaternion.LookRotation(forward, Vector3.up));
    }

    private void PositionCanvasInFrontOfVisitor(Canvas targetCanvas, float distance, float verticalOffset)
    {
        playerCamera = playerCamera != null && playerCamera.isActiveAndEnabled
            ? playerCamera
            : Camera.main;
        if (playerCamera == null || targetCanvas == null)
            return;

        Vector3 forward = Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f)
            forward = Vector3.forward;
        targetCanvas.transform.SetPositionAndRotation(
            playerCamera.transform.position + forward * distance + Vector3.up * verticalOffset,
            Quaternion.LookRotation(forward, Vector3.up));
    }
}
