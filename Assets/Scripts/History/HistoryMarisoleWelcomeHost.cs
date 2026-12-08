using UnityEngine;

/// <summary>Hosts the welcome narration and guides the player to the portrait exhibit.</summary>
[DisallowMultipleComponent]
public sealed class HistoryMarisoleWelcomeHost : MonoBehaviour
{
    [SerializeField] private HistoryNarrationController narration;
    [SerializeField] private Transform playerHead;
    [SerializeField] private Transform[] portraitFlight;
    [SerializeField] private GameObject calm;
    [SerializeField] private GameObject sad;
    [SerializeField, Min(0.1f)] private float travelSpeed = 1.8f;
    [SerializeField, Min(0.1f)] private float stationCatchUpSpeed = 4f;
    [SerializeField, Min(0.1f)] private float turnSpeed = 340f;

    private int nextPoint;
    private bool playerAtPortraits;
    private bool traveling;

    private void OnEnable()
    {
        SetSad(false);
        if (narration == null)
            return;

        narration.NarrationStarted += OnNarrationStarted;
        narration.NarrationContinued += OnNarrationContinued;
    }

    private void OnDisable()
    {
        if (narration == null)
            return;

        narration.NarrationStarted -= OnNarrationStarted;
        narration.NarrationContinued -= OnNarrationContinued;
    }

    public void BeginPortraitTravel()
    {
        if (portraitFlight == null || portraitFlight.Length == 0)
            return;

        SetSad(false);
        nextPoint = 0;
        playerAtPortraits = false;
        traveling = true;
    }

    public bool IsReadyToWelcomePlayerAtPortraits()
    {
        playerAtPortraits = true;
        return !traveling && (playerHead == null ||
            Quaternion.Angle(transform.rotation, Facing(playerHead.position)) <= 4f);
    }

    private void Update()
    {
        if (!traveling)
        {
            if (playerHead != null)
                TurnToward(playerHead.position);
            return;
        }

        Vector3 point = portraitFlight[nextPoint].position;
        TurnToward(point);
        float speed = playerAtPortraits ? stationCatchUpSpeed : travelSpeed;
        transform.position = Vector3.MoveTowards(transform.position, point, speed * Time.deltaTime);
        if (transform.position != point)
            return;

        nextPoint++;
        traveling = nextPoint < portraitFlight.Length;
    }

    private void OnNarrationStarted(string id)
    {
        if (id == "History_Welcome_VO01" || id == "History_Welcome_VO02" ||
            id == "History_Welcome_VO03" || id == "History_Portrait_VO04")
            SetSad(id == "History_Welcome_VO02");
    }

    private void OnNarrationContinued(string id)
    {
        if (id == "History_Portrait_VO04")
            gameObject.SetActive(false);
    }

    private void SetSad(bool showSad)
    {
        if (calm != null)
            calm.SetActive(!showSad);
        if (sad != null)
            sad.SetActive(showSad);
    }

    private void TurnToward(Vector3 point)
    {
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation, Facing(point), turnSpeed * Time.deltaTime);
    }

    private Quaternion Facing(Vector3 point)
    {
        Vector3 heading = point - transform.position;
        heading.y = 0f;
        return heading.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(heading, Vector3.up)
            : transform.rotation;
    }
}
