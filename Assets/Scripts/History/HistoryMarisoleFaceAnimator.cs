using UnityEngine;

[DisallowMultipleComponent]
public sealed class HistoryMarisoleFaceAnimator : MonoBehaviour
{
    [SerializeField] private Renderer eyesOpenMouthClosed;
    [SerializeField] private Renderer eyesOpenMouthOpen;
    [SerializeField] private Renderer eyesClosedMouthClosed;
    [SerializeField] private Renderer eyesClosedMouthOpen;
    [SerializeField] private Renderer sadExpression;
    [SerializeField] private Renderer sadMouthOpen;
    [SerializeField] private Renderer amazedExpression;
    [SerializeField] private Renderer amazedMouthOpen;

    [Header("Idle Blink")]
    [SerializeField, Min(0.1f)] private float minimumBlinkInterval = 2.5f;
    [SerializeField, Min(0.1f)] private float maximumBlinkInterval = 5f;
    [SerializeField, Min(0.01f)] private float blinkDuration = 0.12f;

    [Header("Talking")]
    [SerializeField, Min(0.01f)] private float talkingStateDuration = 0.16f;

    private HistoryMarisoleExplorer explorer;
    private HistoryNarrationController narration;
    private bool idle;
    private float nextBlink;

    public Renderer ActiveRenderer { get; private set; }

    private void Awake()
    {
        if (eyesOpenMouthClosed == null || eyesOpenMouthOpen == null ||
            eyesClosedMouthClosed == null)
        {
            Debug.LogWarning("Assign Marisole's two talking faces and idle blink face.", this);
            enabled = false;
            return;
        }

        explorer = GetComponent<HistoryMarisoleExplorer>();
        narration = FindFirstObjectByType<HistoryNarrationController>();
        eyesOpenMouthClosed.gameObject.SetActive(true);
        eyesOpenMouthOpen.gameObject.SetActive(false);
        eyesClosedMouthClosed.gameObject.SetActive(false);
        if (eyesClosedMouthOpen != null)
            eyesClosedMouthOpen.gameObject.SetActive(false);
        if (sadExpression != null)
            sadExpression.gameObject.SetActive(false);
        if (sadMouthOpen != null)
            sadMouthOpen.gameObject.SetActive(false);
        if (amazedExpression != null)
            amazedExpression.gameObject.SetActive(false);
        if (amazedMouthOpen != null)
            amazedMouthOpen.gameObject.SetActive(false);
        ActiveRenderer = eyesOpenMouthClosed;
    }

    private void OnEnable() => BeginIdle();

    private void Update()
    {
        string narrationId = narration != null ? narration.CurrentNarrationId : null;
        float elapsed = 0f;
        bool speaking = narration != null && narration.TryGetPlaybackTime(narrationId, out elapsed);
        bool mouthOpen = speaking && Mathf.FloorToInt(elapsed / talkingStateDuration) % 2 == 1;
        if (explorer != null && explorer.isActiveAndEnabled)
        {
            idle = false;
            bool npcVoice = narrationId == HistoryClosingNarration.InteractionVoiceId ||
                narrationId?.StartsWith(HistoryMarisoleTrivia.NarrationIdPrefix, System.StringComparison.Ordinal) == true;
            SetFace(npcVoice && mouthOpen ? eyesOpenMouthOpen : eyesOpenMouthClosed);
            return;
        }

        // The narration ID remains current through Continue, so expressions hold across pauses.
        Renderer emotion = narrationId switch
        {
            "History_Welcome_VO02" => mouthOpen ? sadMouthOpen ?? sadExpression : sadExpression,
            "History_Portrait_VO05" or "History_BigShoe_VO08" or "History_Tools_VO11"
                => mouthOpen ? amazedMouthOpen ?? amazedExpression : amazedExpression,
            _ => null
        };
        if (emotion != null)
        {
            idle = false;
            SetFace(emotion);
            return;
        }

        if (speaking)
        {
            idle = false;
            SetFace(mouthOpen ? eyesOpenMouthOpen : eyesOpenMouthClosed);
            return;
        }

        if (!idle)
            BeginIdle();

        if (Time.unscaledTime < nextBlink)
            return;

        if (ActiveRenderer == eyesClosedMouthClosed)
            BeginIdle();
        else
        {
            SetFace(eyesClosedMouthClosed);
            nextBlink = Time.unscaledTime + blinkDuration;
        }
    }

    private void BeginIdle()
    {
        idle = true;
        SetFace(eyesOpenMouthClosed);
        nextBlink = Time.unscaledTime + Random.Range(minimumBlinkInterval,
            Mathf.Max(minimumBlinkInterval, maximumBlinkInterval));
    }

    private void SetFace(Renderer state)
    {
        if (state == ActiveRenderer)
            return;

        if (ActiveRenderer != null)
            ActiveRenderer.gameObject.SetActive(false);
        state.gameObject.SetActive(true);
        ActiveRenderer = state;
    }
}
