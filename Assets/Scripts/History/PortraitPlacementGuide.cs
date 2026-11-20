using UnityEngine;

/// <summary>
/// Visual altar guide for one portrait placement target. Interaction remains
/// handled by the placement point collider; this component only controls the
/// visible guide cube.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitPlacementGuide : MonoBehaviour
{
    [SerializeField] private string portraitId;

    public string PortraitId => portraitId;

    public void SetVisible(bool visible)
    {
        if (gameObject.activeSelf != visible)
            gameObject.SetActive(visible);
    }
}
