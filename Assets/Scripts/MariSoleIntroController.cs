using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>The standalone workbench introduction. Owns no menu objects or menu behaviour.</summary>
public sealed class MariSoleIntroController : MonoBehaviour
{
    public const string IntroScene = "MariSole Intro";
    public const string MenuScene = "Start Scene";
    [SerializeField] private Transform shoe;
    [SerializeField] private Transform sole;
    [SerializeField] private Transform leather;
    [SerializeField] private Transform details;
    [SerializeField] private GameObject[] stitches;
    [SerializeField] private Light workLight;
    [SerializeField] private CanvasGroup title;
    [SerializeField] private CanvasGroup entry;
    [SerializeField] private Button continueButton;
    [SerializeField] private TMP_Text continueLabel;
    [SerializeField] private TMP_Text continueHint;
    [SerializeField] private TMP_Text caption;
    [SerializeField] private CanvasGroup fade;
    [SerializeField] private Camera viewCamera;
    [SerializeField] private Camera desktopCamera;
    [SerializeField] private GameObject xrPlayer;
    private float elapsed;
    private bool loading;
    private bool ready;
    private int lastPhase = -1;
    private InputAction continueWithA;
    private Camera xrCamera;
    private bool usingHeadset;

    // Keep every existing build index intact. Only the first launch into Start Scene is routed
    // through the intro; loading Start Scene again from Continue does not run this callback.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ShowIntroOnApplicationStart()
    {
        if (SceneManager.GetActiveScene().name == MenuScene && Application.CanStreamedLevelBeLoaded(IntroScene))
            SceneManager.LoadScene(IntroScene);
    }

    private void Awake()
    {
        xrCamera = viewCamera;
        desktopCamera.stereoTargetEye = StereoTargetEyeMask.None;
        continueWithA = new InputAction("Continue to Start Menu", InputActionType.Button,
            "<XRController>{RightHand}/primaryButton");
        continueButton.onClick.AddListener(ContinueFromDesktop);
        SetPresentationMode(UnityEngine.XR.XRSettings.isDeviceActive);
    }

    private void OnEnable() => continueWithA?.Enable();

    private void OnDisable() => continueWithA?.Disable();

    private void Update()
    {
        if (loading) return;
        // OpenXR can start after Awake, especially when entering Play with Quest Link.
        // Replay from the beginning when the headset takes over from the desktop camera.
        if (!usingHeadset && UnityEngine.XR.XRSettings.isDeviceActive)
            SetPresentationMode(true);

        if (ready && continueWithA.WasPressedThisFrame())
        {
            ContinueToMenu();
            return;
        }
        elapsed += Time.unscaledDeltaTime;
        ShowTime(elapsed);
        fade.alpha = 1f - Ease(elapsed / .85f);
    }

    private void LateUpdate() => PlaceFade();

    private void SetPresentationMode(bool vr)
    {
        usingHeadset = vr;
        viewCamera = vr ? xrCamera : desktopCamera;
        xrPlayer.SetActive(vr);
        desktopCamera.gameObject.SetActive(!vr);
        ConfigureInput(vr);
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (canvas.gameObject.scene == gameObject.scene) canvas.worldCamera = viewCamera;
        continueLabel.text = vr ? "PRESS A TO CONTINUE" : "PUMASOK SA MENU  →";
        continueHint.text = vr ? "Right controller" : "I-click para magpatuloy";
        elapsed = 0f;
        fade.alpha = 1f;
        fade.gameObject.SetActive(true);
        PlaceFade();
        ShowTime(0f);
    }

    private void ConfigureInput(bool vr)
    {
        foreach (EventSystem events in FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (events.gameObject.scene != gameObject.scene) continue;
            XRUIInputModule xrInput = events.GetComponent<XRUIInputModule>();
            if (xrInput != null) xrInput.enabled = false;
            InputSystemUIInputModule mouseInput = events.GetComponent<InputSystemUIInputModule>();
            if (vr)
            {
                if (mouseInput != null) mouseInput.enabled = false;
            }
            else
            {
                if (mouseInput == null) mouseInput = events.gameObject.AddComponent<InputSystemUIInputModule>();
                if (mouseInput.point == null) mouseInput.AssignDefaultActions();
                mouseInput.enabled = true;
            }
        }
    }

    public void ShowTime(float time)
    {
        sole.localPosition = Vector3.up * (1.1f * (1f - Ease((time - .5f) / 2f)));
        leather.localPosition = Vector3.up * (2.05f * (1f - Ease((time - 2f) / 2.5f)));
        details.localPosition = leather.localPosition;
        sole.gameObject.SetActive(time > .4f);
        leather.gameObject.SetActive(time > 1.5f);
        details.gameObject.SetActive(time > 4.4f);
        float stitchProgress = Mathf.Clamp01((time - 4.4f) / 2f);
        for (int i = 0; i < stitches.Length; i++)
            stitches[i].SetActive((float)i / stitches.Length < stitchProgress);
        shoe.localRotation = Quaternion.Euler(0f, (-.23f + Ease((time - 6.2f) / 2.2f) * .28f) * Mathf.Rad2Deg, 0f);
        workLight.intensity = .3f + Ease(time / 1.7f) * 2.9f;
        title.alpha = Ease((time - 7.2f) / 1.2f);
        entry.alpha = Ease((time - 9.2f) / 1f);
        ready = time >= 9.2f;
        bool desktopClickReady = ready && !usingHeadset;
        entry.interactable = desktopClickReady;
        entry.blocksRaycasts = desktopClickReady;
        continueButton.interactable = desktopClickReady;
        caption.alpha = 1f - Ease((time - 9.2f) / .6f);
        int phase = time < 2f ? 0 : time < 4.4f ? 1 : time < 6.8f ? 2 : 3;
        if (phase != lastPhase)
        {
            lastPhase = phase;
            caption.text = phase switch
            {
                0 => "Nagsisimula sa isang pundasyon.",
                1 => "Hinuhubog sa bawat piraso.",
                2 => "Pinagdurugtong ng bawat tahi.",
                _ => "Isang likhang may kuwento."
            };
        }
    }

    private void ContinueFromDesktop()
    {
        if (!usingHeadset) ContinueToMenu();
    }

    public void ContinueToMenu()
    {
        if (!ready || loading) return;
        if (!Application.CanStreamedLevelBeLoaded(MenuScene))
        {
            Debug.LogError("MariSole Intro: existing Start Scene is not enabled in Build Settings.", this);
            return;
        }
        loading = true;
        entry.interactable = false;
        continueButton.interactable = false;
        StartCoroutine(EnterExistingMenu());
    }

    private IEnumerator EnterExistingMenu()
    {
        // Only the fade and its controller survive; the workbench/XR player/UI unload normally.
        fade.transform.SetParent(transform, true);
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += AttachToMenuCamera;
        yield return FadeTo(1f, .65f);
        yield return SceneManager.LoadSceneAsync(MenuScene, LoadSceneMode.Single);
        yield return null;
        yield return FadeTo(0f, .65f);
        SceneManager.sceneLoaded -= AttachToMenuCamera;
        Destroy(gameObject);
    }

    private void AttachToMenuCamera(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != MenuScene) return;
        viewCamera = Camera.main;
        fade.GetComponent<Canvas>().worldCamera = viewCamera;
        PlaceFade();
    }

    private IEnumerator FadeTo(float target, float duration)
    {
        float start = fade.alpha;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            fade.alpha = Mathf.Lerp(start, target, Ease(t / duration));
            yield return null;
        }
        fade.alpha = target;
    }

    private void PlaceFade()
    {
        if (viewCamera == null || fade == null) return;
        fade.transform.SetPositionAndRotation(viewCamera.transform.position + viewCamera.transform.forward * .18f,
            viewCamera.transform.rotation);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= AttachToMenuCamera;
        continueWithA?.Dispose();
    }
    private static float Ease(float value) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(value));
}
