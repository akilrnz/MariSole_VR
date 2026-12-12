using TMPro;
using UnityEngine;

/// <summary>Plays Marisole's optional exploration lines and keeps their captions beside her.</summary>
[DisallowMultipleComponent]
public sealed class HistoryMarisoleTrivia : MonoBehaviour
{
    internal const string NarrationIdPrefix = "History_Explore_Trivia_";

    [System.Serializable]
    private struct TriviaLine
    {
        public AudioClip clip;
        [TextArea] public string caption;
    }

    [SerializeField] private HistoryNarrationController narration;
    [SerializeField] private AudioSource voiceSource;
    [SerializeField] private GameObject speechCloud;
    [SerializeField] private TMP_Text caption;
    [SerializeField] private TriviaLine[] trivia;
    private int lastLine = -1;
    private string playingId;

    internal RectTransform CaptionRect => (RectTransform)speechCloud.transform;

    private void Awake()
    {
        speechCloud.SetActive(false);
    }

    private void OnEnable()
    {
        narration.NarrationFinished += HandleNarrationFinished;
        narration.NarrationStarted += HandleNarrationStarted;
    }

    private void OnDisable()
    {
        if (narration != null)
        {
            narration.NarrationFinished -= HandleNarrationFinished;
            narration.NarrationStarted -= HandleNarrationStarted;
        }
        StopTrivia();
    }

    public string PlayRandomTrivia()
    {
        if (!isActiveAndEnabled || playingId != null)
            return null;

        int selected = -1;
        int choices = 0;
        for (int i = 0; i < trivia.Length; i++)
        {
            if (i != lastLine && trivia[i].clip != null && Random.Range(0, ++choices) == 0)
                selected = i;
        }

        if (selected < 0)
            selected = lastLine;
        if (selected < 0)
            return null;

        TriviaLine line = trivia[selected];
        string id = NarrationIdPrefix + (selected + 1);
        if (!narration.PlayAudioOnly(id, line.clip, voiceSource))
            return null;

        lastLine = selected;
        playingId = id;
        caption.text = line.caption;
        speechCloud.SetActive(true);
        return id;
    }

    private void HandleNarrationStarted(string id)
    {
        if (playingId != null && id != playingId)
            StopTrivia();
    }

    private void HandleNarrationFinished(string id)
    {
        if (id != playingId)
            return;

        playingId = null;
        speechCloud.SetActive(false);
    }

    public void StopTrivia()
    {
        if (playingId == null)
            return;

        if (narration != null && narration.IsPlaying && narration.CurrentNarrationId == playingId)
            narration.StopNarration();

        playingId = null;
        if (speechCloud != null)
            speechCloud.SetActive(false);
    }
}
