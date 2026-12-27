using UnityEngine;

/// <summary>Preserves existing button bindings while using the shared MariSole loading transition.</summary>
public class SceneTransitionManager : MonoBehaviour
{
    public FadeScreen fadeScreen;
    public static SceneTransitionManager singleton;

    private void Awake()
    {
        if (singleton && singleton != this)
            Destroy(singleton);
        singleton = this;
    }

    public void GoToScene(int sceneIndex) => MariSoleSceneLoader.Load(sceneIndex);
    public void GoToSceneAsync(int sceneIndex) => MariSoleSceneLoader.Load(sceneIndex);
}
