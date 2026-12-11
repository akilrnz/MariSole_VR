using UnityEngine;

/// <summary>Moves Marisole between exhibits and turns her toward the visitor for narration.</summary>
[DisallowMultipleComponent]
public sealed class HistoryMarisoleWelcomeHost : MonoBehaviour
{
    [SerializeField] private Transform playerHead;
    [SerializeField, Min(0.1f)] private float travelSpeed = 1.8f;
    [SerializeField, Min(0.1f)] private float stationCatchUpSpeed = 4f;
    [SerializeField, Min(0.1f)] private float turnSpeed = 340f;

    private HistoryMarisoleExplorer explorer;
    private HistoryMarisoleFaceAnimator faceAnimator;
    private Renderer bodyRenderer;
    private Transform flight;
    private int nextPoint;
    private bool playerAtStation;
    private bool followingPortal;

    private void Awake()
    {
        explorer = GetComponent<HistoryMarisoleExplorer>();
        faceAnimator = GetComponent<HistoryMarisoleFaceAnimator>();
        Transform visual = transform.Find("Floating Visual");
        if (visual != null)
            bodyRenderer = visual.GetComponentInChildren<Renderer>(true);
    }

    public bool TryGetVisualBounds(out Bounds bounds)
    {
        Renderer renderer = faceAnimator != null ? faceAnimator.ActiveRenderer ?? bodyRenderer : bodyRenderer;
        if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy)
        {
            bounds = renderer.bounds;
            return true;
        }

        bounds = default;
        return false;
    }

    public void BeginStationTravel(Transform flightPath)
    {
        if (!isActiveAndEnabled || flightPath == null || flightPath.childCount == 0)
            return;

        flight = flightPath;
        nextPoint = 0;
        playerAtStation = false;
    }

    public bool IsFacingAtStation()
    {
        playerAtStation = true;
        return flight == null && (playerHead == null ||
            Quaternion.Angle(transform.rotation, Facing(playerHead.position)) <= 4f);
    }

    public void FacePlayerForNarration()
    {
        if (isActiveAndEnabled && playerHead != null)
            transform.rotation = Facing(playerHead.position);
    }

    public void FollowPortalCue(Vector3 cue, Vector3 direction)
    {
        if (!isActiveAndEnabled || playerHead == null)
            return;

        followingPortal = true;
        flight = null;
        Vector3 side = Vector3.Cross(Vector3.up, direction);
        Vector3 target = new Vector3(cue.x, playerHead.position.y + 0.08f, cue.z) + side * 0.4f;
        float distance = Vector3.Distance(transform.position, target);
        float speed = distance > 2f ? stationCatchUpSpeed : travelSpeed;
        transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
        TurnToward(distance > 0.5f ? target : playerHead.position);
    }

    public void EndPortalGuidance() => followingPortal = false;

    private void Update()
    {
        if (followingPortal || (explorer != null && explorer.isActiveAndEnabled))
            return;

        if (flight == null)
        {
            if (playerHead != null)
                TurnToward(playerHead.position);
            return;
        }

        Vector3 point = flight.GetChild(nextPoint).position;
        TurnToward(point);
        float speed = playerAtStation ? stationCatchUpSpeed : travelSpeed;
        transform.position = Vector3.MoveTowards(transform.position, point, speed * Time.deltaTime);
        if (transform.position != point)
            return;

        nextPoint++;
        if (nextPoint >= flight.childCount)
            flight = null;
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
