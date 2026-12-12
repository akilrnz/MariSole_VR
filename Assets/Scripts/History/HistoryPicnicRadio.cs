using TMPro;
using UnityEngine;

/// <summary>Controls the exterior picnic radio while the player is seated.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class HistoryPicnicRadio : MonoBehaviour
{
    [SerializeField] private VRSeat seat;
    [SerializeField] private Transform controlsAnchor;
    [SerializeField] private AudioClip[] songs;
    [SerializeField] private HistoryNarrationController narration;
    [SerializeField, Range(0f, 1f)] private float volume = 0.55f;

    private AudioSource speaker;
    private Canvas controls;
    private TMP_Text status;

    private void Awake() => speaker = GetComponent<AudioSource>();

    private void Update()
    {
        bool seated = seat != null && seat.IsSeated;
        if (!seated)
        {
            if (controls != null && controls.gameObject.activeSelf)
            {
                StopRadio();
                controls.gameObject.SetActive(false);
            }
            return;
        }

        if (controls == null)
            BuildControls();
        if (!controls.gameObject.activeSelf)
            controls.gameObject.SetActive(true);

        float targetVolume = narration != null && narration.IsPlaying ? volume * 0.2f : volume;
        speaker.volume = Mathf.MoveTowards(speaker.volume, targetVolume, volume * 4f * Time.unscaledDeltaTime);
    }

    private void OnDisable()
    {
        StopRadio();
        if (controls != null)
            controls.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (controls != null)
            Destroy(controls.gameObject);
    }

    private void PlaySong(int index)
    {
        if (seat == null || !seat.IsSeated || songs[index] == null)
            return;

        AudioClip song = songs[index];
        if (speaker.isPlaying && speaker.clip == song)
            return;

        speaker.clip = song;
        speaker.Play();
        status.text = $"Playing Song {index + 1}";
    }

    private void StopRadio()
    {
        if (speaker != null)
            speaker.Stop();
        if (status != null)
            status.text = "Vintage Radio";
    }

    private void BuildControls()
    {
        HistoryVrUiFactory.EnsureXrEventSystem();
        Vector2 size = new(530f, 144f);
        controls = HistoryVrUiFactory.CreateWorldCanvas("Picnic Radio Controls", size, 0.0011f, 50);
        controls.transform.SetPositionAndRotation(controlsAnchor.position, controlsAnchor.rotation);
        Transform face = HistoryVrUiFactory.CreatePanel(controls.transform, "Radio Face", size).transform;
        status = HistoryVrUiFactory.CreateText(face, "Radio Status", "Vintage Radio", 29f,
            new Vector2(0f, 35f), new Vector2(480f, 40f));

        for (int index = 0; index < songs.Length; index++)
        {
            int songIndex = index;
            var songButton = HistoryVrUiFactory.CreateButton(face, $"Song {index + 1}", $"Song {index + 1}",
                new Vector2(-191f + index * 127f, -23f), new Vector2(120f, 58f), () => PlaySong(songIndex));
            songButton.interactable = songs[index] != null;
        }

        HistoryVrUiFactory.CreateButton(face, "Stop Radio", "Stop", new Vector2(190f, -23f),
            new Vector2(120f, 58f), StopRadio);
    }
}
