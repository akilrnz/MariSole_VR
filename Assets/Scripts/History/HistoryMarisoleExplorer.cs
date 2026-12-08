using System;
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

    private XRSimpleInteractable interactable;
    private int nextPoint;
    private int travelDirection = 1;
    private float waitUntil;
    private bool roaming;

    public bool IsRoaming => roaming && isActiveAndEnabled;
    public event Action<bool> RoamingChanged;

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
        SetRoaming(false);
        if (interactable != null)
        {
            interactable.selectEntered.RemoveListener(HandleSelected);
            interactable.enabled = false;
        }

        if (selectionCollider != null)
            selectionCollider.enabled = false;
    }

    public void BeginRoaming()
    {
        if (waypoints == null || waypoints.Length < 2 || playerHead == null || choices == null)
        {
            Debug.LogError("Marisole's exploration references are missing.", this);
            return;
        }

        gameObject.SetActive(true);
        enabled = true;
        waitUntil = Time.time + stopDuration;
        SetRoaming(true);
    }

    public void PauseForChoices() => SetRoaming(false);

    public void EndRoaming()
    {
        SetRoaming(false);
        enabled = false;
        gameObject.SetActive(false);
    }

    private void SetRoaming(bool value)
    {
        if (roaming == value)
            return;

        roaming = value;
        RoamingChanged?.Invoke(value);
    }

    private void HandleSelected(SelectEnterEventArgs _)
    {
        if (roaming)
            choices.ReopenExplorationChoices();
    }

    private void Update()
    {
        if (!roaming)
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
