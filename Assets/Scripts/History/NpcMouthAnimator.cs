using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Alternates between the existing open- and closed-mouth NPC models while an
/// assigned narration AudioSource is actively playing.
/// </summary>
[DisallowMultipleComponent]
public sealed class NpcMouthAnimator : MonoBehaviour
{
    [Header("Existing Mouth-State Models")]
    [Tooltip("The existing NPC model with its mouth open.")]
    [SerializeField] private GameObject openMouthModel;
    [Tooltip("The existing NPC model with its mouth closed.")]
    [SerializeField] private GameObject closedMouthModel;

    [Header("Talking")]
    [Tooltip("Time each mouth pose remains visible. A slower value avoids a flickering appearance.")]
    [SerializeField, Min(0.08f)] private float mouthSwitchInterval = 0.2f;

    private AudioSource narrationSource;
    private bool narrationIsForThisNpc;
    private bool isTalking;
    private bool showingOpenMouth;
    private float timeUntilSwitch;
    private Renderer[] openMouthRenderers;
    private Renderer[] closedMouthRenderers;

    public bool IsTalking => isTalking;

    private void Awake()
    {
        CacheRenderers();
        ShowClosedMouth();
    }

    private void Update()
    {
        bool shouldTalk = narrationIsForThisNpc &&
                          narrationSource != null &&
                          narrationSource.clip != null &&
                          narrationSource.isPlaying;

        if (!shouldTalk)
        {
            if (isTalking || showingOpenMouth)
                ShowClosedMouth();
            return;
        }

        if (!isTalking)
        {
            isTalking = true;
            showingOpenMouth = true;
            timeUntilSwitch = mouthSwitchInterval;
            ApplyMouthState();
            return;
        }

        timeUntilSwitch -= Time.unscaledDeltaTime;
        if (timeUntilSwitch > 0f)
            return;

        showingOpenMouth = !showingOpenMouth;
        timeUntilSwitch = mouthSwitchInterval;
        ApplyMouthState();
    }

    private void OnDisable() => ShowClosedMouth();

    /// <summary>Uses the project's existing narration AudioSource.</summary>
    public void SetNarrationSource(AudioSource source)
    {
        if (narrationSource == source)
            return;

        narrationSource = source;
        ShowClosedMouth();
    }

    /// <summary>
    /// Arms this NPC for the current stall narration. The AudioSource still
    /// controls the exact start, pause, resume, interruption, and end times.
    /// </summary>
    public void SetNarrationActive(bool active)
    {
        narrationIsForThisNpc = active;
        if (!active)
            ShowClosedMouth();
    }

    /// <summary>Rebuilds the model cache and immediately restores the idle pose.</summary>
    public void ResetToClosedMouth()
    {
        narrationIsForThisNpc = false;
        CacheRenderers();
        ShowClosedMouth();
    }

    private void ShowClosedMouth()
    {
        isTalking = false;
        showingOpenMouth = false;
        timeUntilSwitch = 0f;
        ApplyMouthState();
    }

    private void ApplyMouthState()
    {
        if (openMouthRenderers == null || closedMouthRenderers == null)
            CacheRenderers();

        SetRenderersEnabled(openMouthRenderers, showingOpenMouth);
        SetRenderersEnabled(closedMouthRenderers, !showingOpenMouth);
    }

    private void CacheRenderers()
    {
        openMouthRenderers = CollectRenderers(openMouthModel, closedMouthModel);
        closedMouthRenderers = CollectRenderers(closedMouthModel, openMouthModel);
    }

    private static Renderer[] CollectRenderers(GameObject model, GameObject excludedModel)
    {
        if (model == null)
            return System.Array.Empty<Renderer>();

        Renderer[] candidates = model.GetComponentsInChildren<Renderer>(true);
        if (excludedModel == null || !excludedModel.transform.IsChildOf(model.transform))
            return candidates;

        List<Renderer> renderers = new(candidates.Length);
        foreach (Renderer candidate in candidates)
        {
            if (candidate != null && !candidate.transform.IsChildOf(excludedModel.transform))
                renderers.Add(candidate);
        }
        return renderers.ToArray();
    }

    private static void SetRenderersEnabled(Renderer[] renderers, bool enabled)
    {
        if (renderers == null)
            return;

        foreach (Renderer modelRenderer in renderers)
        {
            if (modelRenderer != null)
                modelRenderer.enabled = enabled;
        }
    }

    private void OnValidate()
    {
        mouthSwitchInterval = Mathf.Max(0.08f, mouthSwitchInterval);
    }
}
