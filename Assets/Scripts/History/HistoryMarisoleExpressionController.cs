using UnityEngine;

[DisallowMultipleComponent]
public sealed class HistoryMarisoleExpressionController : MonoBehaviour
{
    private GameObject closedMouthState;
    private GameObject amazedState;
    private GameObject[] worriedStates;
    private HistoryNarrationController narrationController;

    private void Awake()
    {
        CacheStates();
        SetSpeaking(false);
        SetEmotion(HistoryMarisoleEmotion.Neutral);

        narrationController = FindFirstObjectByType<HistoryNarrationController>();
        if (narrationController == null)
            return;

        narrationController.NarrationStarted += HandleNarrationStarted;
        narrationController.NarrationFinished += HandleNarrationFinished;
        narrationController.NarrationClosed += HandleNarrationFinished;
    }

    private void OnDestroy()
    {
        if (narrationController == null)
            return;

        narrationController.NarrationStarted -= HandleNarrationStarted;
        narrationController.NarrationFinished -= HandleNarrationFinished;
        narrationController.NarrationClosed -= HandleNarrationFinished;
    }

    private void HandleNarrationStarted(string id)
    {
        string key = (id ?? string.Empty).ToLowerInvariant();

        // No talking animation. Narration is audio/subtitle only.
        SetSpeaking(false);

        if (key.Contains("storm"))
            SetEmotion(HistoryMarisoleEmotion.Worried);
        else if (key.Contains("bigshoe") || key.Contains("reveal"))
            SetEmotion(HistoryMarisoleEmotion.Amazed);
        else
            SetEmotion(HistoryMarisoleEmotion.Neutral);
    }

    private void HandleNarrationFinished(string id)
    {
        SetSpeaking(false);
        SetEmotion(HistoryMarisoleEmotion.Neutral);
    }

    public void SetSpeaking(bool value)
    {
        if (closedMouthState != null)
            closedMouthState.SetActive(true);

        foreach (Transform child in transform)
        {
            if (child.name.StartsWith("Open mouth"))
                child.gameObject.SetActive(false);
        }
    }

    public void SetEmotion(HistoryMarisoleEmotion emotion)
    {
        if (amazedState != null)
            amazedState.SetActive(emotion == HistoryMarisoleEmotion.Amazed);

        bool sad = emotion == HistoryMarisoleEmotion.Worried;
        if (worriedStates == null)
            return;

        foreach (GameObject state in worriedStates)
        {
            if (state != null)
                state.SetActive(sad);
        }
    }

    public void Blink() { }

    private void CacheStates()
    {
        closedMouthState = FindChild("close mouth");
        amazedState = FindChild("AMAZE");
        worriedStates = new[] { FindChild("SAD"), FindChild("sad") };

        GameObject semiEye = FindChild("semi close eye");
        if (semiEye != null)
            semiEye.SetActive(false);

        foreach (Transform child in transform)
        {
            if (child.name.StartsWith("Open mouth"))
                child.gameObject.SetActive(false);
        }
    }

    private GameObject FindChild(string childName)
    {
        Transform child = transform.Find(childName);
        return child != null ? child.gameObject : null;
    }
}