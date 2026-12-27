using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>Runs every user-requested scene transition through the existing MariSole loading artwork.</summary>
public sealed class MariSoleSceneLoader : MonoBehaviour, IXRSelectFilter
{
    private static MariSoleSceneLoader instance;
    public static bool IsLoading => instance != null;

    private readonly List<BaseRaycaster> raycasters = new();
    private readonly List<LocomotionProvider> locomotion = new();
    private readonly List<XRInteractionManager> managers = new();
    private MariSoleLoadingScreen screen;
    private float previousTimeScale;
    private bool sceneActivated, restored;

    public bool canProcess => isActiveAndEnabled;
    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) => false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    public static bool Load(int buildIndex, Camera camera = null)
    {
        string path = buildIndex >= 0 && buildIndex < SceneManager.sceneCountInBuildSettings ? SceneUtility.GetScenePathByBuildIndex(buildIndex) : null;
        if (string.IsNullOrEmpty(path))
        {
            Debug.LogError("Cannot load scene: invalid build index " + buildIndex);
            return false;
        }
        return Load(path, camera);
    }

    public static bool Load(string sceneName, Camera camera = null)
    {
        if (IsLoading) return false;
        if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError("Cannot load scene '" + sceneName + "': it is not enabled in Build Settings.");
            return false;
        }
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Scene transitions are available in Play Mode.");
            return false;
        }

        var runner = new GameObject("MariSole Scene Loader").AddComponent<MariSoleSceneLoader>();
        instance = runner;
        DontDestroyOnLoad(runner.gameObject);
        runner.previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        EventSystem.current?.SetSelectedGameObject(null);
        runner.SuspendInput();
        runner.StartCoroutine(runner.LoadRoutine(sceneName, camera != null ? camera : Camera.main));
        return true;
    }

    private IEnumerator LoadRoutine(string sceneName, Camera camera)
    {
        try
        {
            screen = MariSoleLoadingScreen.Show(camera);
            yield return screen.FadeIn();
            // Let the fully opaque loading screen render before Unity begins loading the destination.
            yield return null;
            AsyncOperation operation = BeginLoad(sceneName);
            if (operation == null) yield break;
            operation.allowSceneActivation = false;

            const float revealSeconds = 3.1f;
            float started = Time.unscaledTime;
            float progress = 0f;
            while (progress < 1f)
            {
                float elapsed = Time.unscaledTime - started;
                float limit = operation.progress >= 0.9f ? 1f : 0.9f;
                progress = Mathf.Min(elapsed / revealSeconds, limit);
                screen.ShowProgress(progress, elapsed);
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.15f);

            SceneManager.sceneLoaded += OnSceneLoaded;
            // New scene Awake/Start code should see normal time, including when the source was paused.
            Time.timeScale = previousTimeScale > 0f ? previousTimeScale : 1f;
            screen.ActivateAndFadeOut(operation);
            yield return operation;
            sceneActivated = true;
            SuspendInput();
            // The artwork owns its existing camera reattachment and fade-out animation.
            while (screen != null) yield return null;
        }
        finally
        {
            RestoreInputAndTime();
            if (screen != null) screen.Close();
            Destroy(gameObject);
        }
    }

    private static AsyncOperation BeginLoad(string sceneName)
    {
        try { return SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single); }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        sceneActivated = true;
        SuspendInput();
    }

    private void SuspendInput()
    {
        foreach (var raycaster in FindObjectsByType<BaseRaycaster>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (raycaster.enabled)
            {
                raycasters.Add(raycaster);
                raycaster.enabled = false;
            }
        foreach (var provider in FindObjectsByType<LocomotionProvider>(FindObjectsSortMode.None))
            if (provider.enabled)
            {
                locomotion.Add(provider);
                provider.enabled = false;
            }
        foreach (var manager in FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None))
            if (!managers.Contains(manager))
            {
                managers.Add(manager);
                manager.selectFilters.Add(this);
            }
    }

    private void RestoreInputAndTime()
    {
        if (restored) return;
        restored = true;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Time.timeScale = sceneActivated && previousTimeScale <= 0f ? 1f : previousTimeScale;
        foreach (var raycaster in raycasters)
            if (raycaster != null) raycaster.enabled = true;
        foreach (var provider in locomotion)
            if (provider != null) provider.enabled = true;
        foreach (var manager in managers)
            if (manager != null) manager.selectFilters.Remove(this);
        if (instance == this) instance = null;
    }

    private void OnDestroy() => RestoreInputAndTime();
}
