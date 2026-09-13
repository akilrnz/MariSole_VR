using UnityEngine;

/// <summary>
/// Inspector data and guidance controls for one information stand.
/// Tour order is owned by HistoryTourSystem, not by this component.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryTourStop : MonoBehaviour
{
    [SerializeField, Min(1)] private int displayNumber = 1;
    [SerializeField] private AudioClip narration;
    [SerializeField] private HistoryTourGuidance guidance;

    public int DisplayNumber => displayNumber;
    public AudioClip Narration => narration;
    public bool IsCompleted { get; private set; }

    private void Awake()
    {
        guidance ??= GetComponentInChildren<HistoryTourGuidance>(true);
        SetGuidanceActive(false);
    }

    public void SetGuidanceActive(bool active) => guidance?.SetActive(active);

    public void MarkCompleted() => IsCompleted = true;

    public void ResetStop()
    {
        IsCompleted = false;
        SetGuidanceActive(false);
    }
}
