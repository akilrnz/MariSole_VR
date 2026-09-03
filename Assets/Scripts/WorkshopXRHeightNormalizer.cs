using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the Workshop XR Origin at real-world scale. Scaling an XR rig also
/// scales the headset's tracked height and makes the user feel abnormally tall.
/// </summary>
public static class WorkshopXRHeightNormalizer
{
    private static bool subscribed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        if (subscribed)
            SceneManager.sceneLoaded -= OnSceneLoaded;
        subscribed = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        NormalizeScene(SceneManager.GetActiveScene());
        if (subscribed)
            return;
        SceneManager.sceneLoaded += OnSceneLoaded;
        subscribed = true;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) =>
        NormalizeScene(scene);

    private static void NormalizeScene(Scene scene)
    {
        if (!scene.IsValid() ||
            !scene.name.Contains("Workshop", System.StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (XROrigin origin in Object.FindObjectsByType<XROrigin>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None))
        {
            if (origin.gameObject.scene != scene)
                continue;

            if (origin.transform.localScale != Vector3.one)
            {
                Debug.LogWarning(
                    $"Workshop XR Origin scale was {origin.transform.localScale}; " +
                    "resetting it to (1, 1, 1) for correct player height.",
                    origin);
                origin.transform.localScale = Vector3.one;
            }

            // Clear saved editor/device-simulator offsets on the tracked
            // camera itself. The XR tracking provider supplies its real pose.
            if (origin.Camera != null)
                origin.Camera.transform.localPosition = Vector3.zero;
        }
    }
}
