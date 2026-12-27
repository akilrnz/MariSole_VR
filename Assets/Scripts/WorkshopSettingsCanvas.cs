using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
public sealed class WorkshopSettingsCanvas : MonoBehaviour
{
    public const int CurrentLayoutVersion = 2;
    [HideInInspector] public int layoutVersion;

    [Header("Play Mode placement")]
    [Min(0.25f)] public float viewDistance = 1.45f;
    public float heightOffset = -0.05f;

    [Header("Optional workshop station return poses")]
    public Transform shoeSelectionReturn, tracingAndCuttingReturn, bondingReturn;
    public Transform stitchingReturn, lastingReturn, finishingReturn;
    public Collider[] viewHeightFloors;
    public string viewHeightUnavailableMessage = "No clear floor here. Step onto an open part of the floor and try again.";

    [Header("Shared presentation")]
    public TMP_FontAsset uiFont;
    [Tooltip("Reuses the original Tutorial pictures: Left Thumbstick, Right Thumbstick, Grip, Trigger.")]
    public Texture2D[] controllerPictures = new Texture2D[4];
    [TextArea(6, 16)] public string credits =
        "<b>MARISOLE VR</b>\nCreated by the MariSole Development Team.\n\n" +
        "<b>MUSIC</b>\nWorkshop: Laid Back Guitars\nTutorial: Happy Alley\n" +
        "Kevin MacLeod (incompetech.com)\nCC BY 4.0\ncreativecommons.org/licenses/by/4.0\n\n" +
        "<b>BUILT WITH</b>\nUnity and XR Interaction Toolkit";

    [Header("Workshop help")]
    public string pausedMessage = "Workshop paused";
    public string returnUnavailableMessage = "No clear return spot at this station.";
    public string restartTitle = "Restart Workshop?";
    [TextArea] public string restartMessage = "This clears your current run and scores, then returns to Shoe Selection in the same mode.";
    public string exitTitle = "Exit to Main Menu?";
    [TextArea] public string exitMessage = "This ends the current run. Unfinished progress and scores will not be kept.";
    public string scoringTitle = "Scoring Mechanics";
    [TextArea(2, 6)] public string guidedScoring =
        "Guided is untimed. Follow the wrist instructions and tool guides to complete each stage. Open the assessments for the breakdown.";
    [TextArea(4, 10)] public string unguidedScoring =
        "Unguided stage scores use 50 workflow points and 50 time points. Passing is 50%.\n\n" +
        "Full time: 2:00 through Stitching; Lasting 3:30 (active work); Finishing & Boxing 3:00.\n" +
        "After target: up to 10 time points lost per extra 30 seconds.\n\n" +
        "Error deductions and retry/skip availability depend on the stage. See each stage assessment for its breakdown.";

    [Header("Scene UI bindings")]
    public RectTransform home, detail;
    public RectTransform[] categoryPages = new RectTransform[4];
    public Button[] categoryButtons = new Button[4];
    public TMP_Text status, detailTitle, detailBody, musicLabel, effectsLabel;
    public TMP_Text masterLabel, voiceLabel, helpBody, creditsBody, guideTitle, guideBody, guideCounter;
    public RawImage guideImage;
    public Button resumeButton, returnButton, scoringButton, restartButton, exitButton, backButton, confirmButton;
    public Button resetHeightButton, previousGuideButton, nextGuideButton;
    public Slider musicSlider, effectsSlider, masterSlider, voiceSlider;

    internal bool IsWired => layoutVersion == CurrentLayoutVersion && home != null && detail != null &&
        status != null && detailTitle != null && detailBody != null && resumeButton != null &&
        returnButton != null && scoringButton != null && restartButton != null && exitButton != null &&
        backButton != null && confirmButton != null && resetHeightButton != null &&
        musicSlider != null && effectsSlider != null && masterSlider != null && voiceSlider != null &&
        masterLabel != null && musicLabel != null && effectsLabel != null && voiceLabel != null &&
        helpBody != null && creditsBody != null && guideImage != null && guideTitle != null &&
        guideBody != null && guideCounter != null && previousGuideButton != null && nextGuideButton != null &&
        categoryPages != null && categoryPages.Length == 4 && System.Array.TrueForAll(categoryPages, p => p != null) &&
        categoryButtons != null && categoryButtons.Length == 4 && System.Array.TrueForAll(categoryButtons, b => b != null);

    internal Transform GetReturnPose(WorkshopProcess process) => process switch
    {
        WorkshopProcess.ShoeSelection => shoeSelectionReturn,
        WorkshopProcess.PatternMaking or WorkshopProcess.Cutting => tracingAndCuttingReturn,
        WorkshopProcess.BondingAndGluing => bondingReturn,
        WorkshopProcess.Stitching => stitchingReturn,
        WorkshopProcess.Lasting => lastingReturn,
        WorkshopProcess.FinishingAndBoxing or WorkshopProcess.Completed => finishingReturn,
        _ => null
    };
}
