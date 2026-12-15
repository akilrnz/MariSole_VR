using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class ButtonClickSound : MonoBehaviour
{
    private static ButtonClickSound instance;

    private readonly HashSet<Button> registeredButtons = new();
    private AudioSource audioSource;
    private AudioClip clickClip;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateManager()
    {
        if (instance != null)
            return;

        var managerObject = new GameObject(nameof(ButtonClickSound));
        instance = managerObject.AddComponent<ButtonClickSound>();
        DontDestroyOnLoad(managerObject);
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        clickClip = Resources.Load<AudioClip>("ButtonClick");

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        RegisterButtons();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RegisterButtons();
        StartCoroutine(RegisterButtonsAfterSceneStart());
    }

    private IEnumerator RegisterButtonsAfterSceneStart()
    {
        yield return null;
        RegisterButtons();
    }

    private void RegisterButtons()
    {
        registeredButtons.RemoveWhere(button => button == null);

        Button[] buttons = FindObjectsByType<Button>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (Button button in buttons)
        {
            if (registeredButtons.Add(button))
                button.onClick.AddListener(PlayClick);
        }
    }

    private void PlayClick()
    {
        if (clickClip != null)
            audioSource.PlayOneShot(clickClip, WorkshopSettingsMenu.EffectGain);
    }

    public static void Play()
    {
        instance?.PlayClick();
    }

    private void OnDestroy()
    {
        if (instance != this)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;

        foreach (Button button in registeredButtons)
        {
            if (button != null)
                button.onClick.RemoveListener(PlayClick);
        }

        instance = null;
    }
}
