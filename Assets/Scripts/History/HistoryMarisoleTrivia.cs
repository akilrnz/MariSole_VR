using TMPro;
using UnityEngine;

/// <summary>Plays Marisole's optional exploration lines and keeps their captions beside her.</summary>
[DisallowMultipleComponent]
public sealed class HistoryMarisoleTrivia : MonoBehaviour
{
    [System.Serializable]
    private struct TriviaLine
    {
        public AudioClip clip;
        [TextArea] public string caption;
    }

    [SerializeField] private HistoryMarisoleExplorer explorer;
    [SerializeField] private HistoryNarrationController narration;
    [SerializeField] private AudioSource voiceSource;
    [SerializeField] private Transform playerHead;
    [SerializeField] private GameObject speechCloud;
    [SerializeField] private TMP_Text caption;
    [SerializeField] private TriviaLine[] trivia;
    [SerializeField, Min(0f)] private float openingDelay = 2f;
    [SerializeField, Min(0f)] private float gapSeconds = 10f;

    private int nextLine;
    private float secondsRemaining;
    private string playingId;

    private void Awake()
    {
        secondsRemaining = openingDelay;
        speechCloud.SetActive(false);
    }

    private void OnEnable()
    {
        explorer.RoamingChanged += HandleRoamingChanged;
        narration.NarrationFinished += HandleNarrationFinished;
        narration.NarrationStarted += HandleNarrationStarted;
    }

    private void OnDisable()
    {
        if (explorer != null)
            explorer.RoamingChanged -= HandleRoamingChanged;
        if (narration != null)
        {
            narration.NarrationFinished -= HandleNarrationFinished;
            narration.NarrationStarted -= HandleNarrationStarted;
        }
        StopTrivia();
    }

    private void Update()
    {
        if (!explorer.IsRoaming || playingId != null || nextLine >= trivia.Length)
            return;

        secondsRemaining -= Time.unscaledDeltaTime;
        if (secondsRemaining > 0f)
            return;

        TriviaLine line = trivia[nextLine];
        string id = $"History_Explore_Trivia_{nextLine + 1}";
        if (!narration.PlayAudioOnly(id, line.clip, voiceSource))
            return;

        playingId = id;
        caption.text = line.caption;
        PositionCloud();
        speechCloud.SetActive(true);
    }

    private void LateUpdate()
    {
        if (playingId != null)
            PositionCloud();
    }

    private void PositionCloud()
    {
        Vector3 viewDirection = transform.position - playerHead.position;
        viewDirection.y = 0f;
        if (viewDirection.sqrMagnitude < 0.001f)
            viewDirection = transform.forward;

        Vector3 right = Vector3.Cross(Vector3.up, viewDirection.normalized);
        Vector3 position = transform.position + right * 0.72f + Vector3.up * 0.22f;
        speechCloud.transform.SetPositionAndRotation(
            position, Quaternion.LookRotation(viewDirection, Vector3.up));
    }

    private void HandleRoamingChanged(bool roaming)
    {
        if (!roaming)
            StopTrivia();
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
        nextLine++;
        secondsRemaining = gapSeconds;
    }

    private void StopTrivia()
    {
        if (playingId == null)
            return;

        if (narration != null && narration.IsPlaying && narration.CurrentNarrationId == playingId)
            narration.StopNarration();

        playingId = null;
        secondsRemaining = openingDelay;
        if (speechCloud != null)
            speechCloud.SetActive(false);
    }
}
