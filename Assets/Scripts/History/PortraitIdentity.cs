using UnityEngine;

/// <summary>
/// Stable identity for one portrait. Placement logic should use this value
/// instead of relying on a GameObject name.
/// </summary>
[DisallowMultipleComponent]
public sealed class PortraitIdentity : MonoBehaviour
{
    [SerializeField] private string portraitId;

    public string PortraitId => portraitId;

    public void SetPortraitId(string value)
    {
        portraitId = value;
    }
}
