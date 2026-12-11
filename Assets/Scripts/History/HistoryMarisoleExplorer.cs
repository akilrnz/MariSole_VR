using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Lets Marisole patrol the gallery and reopen the closing choices.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(XRSimpleInteractable))]
public sealed class HistoryMarisoleExplorer : MonoBehaviour
{
    [SerializeField] private HistoryClosingNarration choices;
    [SerializeField] private Transform playerHead;
    [SerializeField] private Collider selectionCollider;
    [SerializeField] private Transform[] waypoints;
    [SerializeField, Min(0.1f)] private float speed = 0.65f;
    [SerializeField, Min(0f)] private float stopDuration = 1.1f;

    private const float StopForPlayerDistance = 2f;
    private const float ResumeRoamingDistance = 2.35f;
    private const float TriviaHintScale = 0.001f;

    private XRSimpleInteractable interactable;
    private int nextPoint;
    private int travelDirection = 1;
    private float waitUntil;
    private bool roaming;
    private bool guidingToPortal;
    private bool nearPlayer;
    private RectTransform triviaHint;
    private Camera hintCamera;

    public bool IsRoaming => roaming && isActiveAndEnabled;
    public bool CanOpenChoices => isActiveAndEnabled && (roaming || guidingToPortal);

    private void Awake() => interactable = GetComponent<XRSimpleInteractable>();

    private void OnEnable()
    {
        if (selectionCollider != null)
            selectionCollider.enabled = true;
        interactable.enabled = true;
        interactable.selectEntered.AddListener(HandleSelected);
        if (selectionCollider == null || playerHead == null)
            return;

        // The controller rays ignore triggers. Keep this collider selectable
        // while allowing the XR rig to move through the floating character.
        foreach (Collider playerCollider in playerHead.root.GetComponentsInChildren<Collider>())
            Physics.IgnoreCollision(selectionCollider, playerCollider);
    }

    private void OnDisable()
    {
        guidingToPortal = false;
        SetRoaming(false);
        if (interactable != null)
        {
            interactable.selectEntered.RemoveListener(HandleSelected);
            interactable.enabled = false;
        }

        if (selectionCollider != null)
            selectionCollider.enabled = false;
    }

    private void OnDestroy()
    {
        if (triviaHint != null)
            Destroy(triviaHint.gameObject);
    }

    public void BeginRoaming()
    {
        if (waypoints == null || waypoints.Length < 2 || playerHead == null || choices == null)
        {
            Debug.LogError("Marisole's exploration references are missing.", this);
            return;
        }

        gameObject.SetActive(true);
        guidingToPortal = false;
        enabled = true;
        waitUntil = Time.time + stopDuration;
        SetRoaming(true);
    }

    public void BeginPortalInteraction()
    {
        guidingToPortal = true;
        enabled = true;
        SetRoaming(false);
    }

    public void PauseForChoices()
    {
        guidingToPortal = false;
        SetRoaming(false);
    }

    public void EndRoaming()
    {
        SetRoaming(false);
        enabled = false;
    }

    private void SetRoaming(bool value)
    {
        roaming = value;
        if (!value)
        {
            nearPlayer = false;
            if (triviaHint != null)
                triviaHint.gameObject.SetActive(false);
        }
    }

    private void HandleSelected(SelectEnterEventArgs _)
    {
        if (CanOpenChoices)
            choices?.ReopenExplorationChoices();
    }

    private void Update()
    {
        if (guidingToPortal || playerHead == null)
            return;

        if (!roaming)
        {
            TurnToward(playerHead.position);
            return;
        }

        float range = nearPlayer ? ResumeRoamingDistance : StopForPlayerDistance;
        nearPlayer = (playerHead.position - transform.position).sqrMagnitude <= range * range;
        if (nearPlayer)
        {
            TurnToward(playerHead.position);
            return;
        }

        if (Time.time < waitUntil)
            return;

        Vector3 destination = waypoints[nextPoint].position;
        TurnToward(destination);
        transform.position = Vector3.MoveTowards(transform.position, destination, speed * Time.deltaTime);
        if ((transform.position - destination).sqrMagnitude > 0.0001f)
            return;

        if (nextPoint == waypoints.Length - 1)
            travelDirection = -1;
        else if (nextPoint == 0)
            travelDirection = 1;

        nextPoint += travelDirection;
        waitUntil = Time.time + stopDuration;
    }

    private void LateUpdate()
    {
        if (!IsRoaming || !nearPlayer)
        {
            if (triviaHint != null)
                triviaHint.gameObject.SetActive(false);
            return;
        }

        hintCamera ??= playerHead.GetComponent<Camera>() ?? Camera.main;
        if (hintCamera == null)
            return;

        if (triviaHint == null)
            BuildTriviaHint();

        Transform eye = hintCamera.transform;
        Vector3 corner = hintCamera.ViewportToWorldPoint(new Vector3(0.94f, 0.12f, 1.2f));
        Vector3 inset = eye.right * (triviaHint.rect.width * TriviaHintScale * 0.5f);
        triviaHint.SetPositionAndRotation(corner - inset, eye.rotation);
        triviaHint.gameObject.SetActive(true);
    }

    private void BuildTriviaHint()
    {
        var hint = new GameObject("Marisole Trivia Hint", typeof(RectTransform), typeof(Canvas));
        hint.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        triviaHint = hint.GetComponent<RectTransform>();
        triviaHint.sizeDelta = new Vector2(700f, 64f);
        triviaHint.localScale = Vector3.one * TriviaHintScale;
        var text = HistoryVrUiFactory.CreateText(triviaHint, "Trivia Hint Text",
            "Select Marisole to hear a random trivia fact.", 30f, Vector2.zero, triviaHint.sizeDelta);
        text.alignment = TextAlignmentOptions.MidlineRight;
        text.raycastTarget = false;
    }

    private void TurnToward(Vector3 position)
    {
        Vector3 heading = position - transform.position;
        heading.y = 0f;
        if (heading.sqrMagnitude < 0.001f)
            return;

        Quaternion target = Quaternion.LookRotation(heading, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, target, 150f * Time.deltaTime);
    }
}
