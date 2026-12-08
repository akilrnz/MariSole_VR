using UnityEngine;

/// <summary>Plays the museum soundtrack and lowers it underneath narration.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class HistoryMuseumMusic : MonoBehaviour
{
    [SerializeField] private HistoryNarrationController narration;
    [SerializeField, Range(0f, 1f)] private float normalVolume = 0.20f;
    [SerializeField, Range(0f, 1f)] private float narrationVolume = 0.045f;

    private AudioSource music;

    private void Awake() => music = GetComponent<AudioSource>();

    private void OnEnable()
    {
        music.volume = narration != null && narration.IsPlaying ? narrationVolume : normalVolume;
        if (music.clip != null)
            music.Play();
    }

    private void Update()
    {
        bool speaking = narration != null && narration.IsPlaying;
        float target = speaking ? narrationVolume : normalVolume;
        float seconds = speaking ? 0.12f : 0.65f;
        float speed = Mathf.Abs(normalVolume - narrationVolume) / seconds;
        music.volume = Mathf.MoveTowards(music.volume, target, speed * Time.unscaledDeltaTime);
    }

    private void OnDisable() => music.Stop();
}
