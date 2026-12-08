using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class HistoryMarisoleRouteController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HistoryMarisoleNpcController npc;
    [SerializeField] private HistoryActivityFlowController activityFlow;
    [SerializeField] private Transform player;

    [Header("Comfort")]
    [SerializeField, Min(0.5f)] private float playerCatchUpDistance = 5f;
    [SerializeField, Min(0.1f)] private float waypointArrivalDistance = 0.35f;

    private readonly List<Transform> routePoints = new();
    private Transform activeRoute;
    private int routeIndex = -1;
    private bool guiding;    private HistoryActivityId pendingActivity;    private HistoryMarisoleEmotion pendingEmotion;


    public bool IsAtDestination { get; private set; }
    public event Action<HistoryActivityId> DestinationReached;


    private void Awake()
    {
        npc ??= FindFirstObjectByType<HistoryMarisoleNpcController>();
        activityFlow ??= FindFirstObjectByType<HistoryActivityFlowController>();
        player ??= GameObject.Find("VR PLAYER")?.transform ?? Camera.main?.transform;

        if (npc != null)
            npc.SetComfortableSpeed(1.2f);
    }

    private void OnEnable()
    {
        if (activityFlow == null)
            return;

        activityFlow.ActivityReady += OnActivityReady;
        activityFlow.ClosingNarrationRequested += OnClosingNarrationRequested;
    }

    private void OnDisable()
    {
        if (activityFlow == null)
            return;

        activityFlow.ActivityReady -= OnActivityReady;
        activityFlow.ClosingNarrationRequested -= OnClosingNarrationRequested;
    }

    private void Update()
    {
        if (!guiding || npc == null || routeIndex < 0 || routeIndex >= routePoints.Count)
            return;

        if (player != null &&
            Vector3.Distance(npc.transform.position, player.position) > playerCatchUpDistance)
        {
            npc.StopMoving();
            return;
        }

        Transform point = routePoints[routeIndex];
        if (Vector3.Distance(npc.transform.position, point.position) <= waypointArrivalDistance)
        {
            routeIndex++;
            if (routeIndex >= routePoints.Count)
            {
                guiding = false;
                                npc.SetEmotion(pendingEmotion);
npc.StopAndFace(player);                IsAtDestination = true;
                DestinationReached?.Invoke(pendingActivity);
                activityFlow?.RestorePanelsAfterExternalNarration();

                SetArrowsVisible(false);
                return;
            }
        }

        if (guiding && routeIndex < routePoints.Count)
            npc.MoveTo(routePoints[routeIndex].position);
    }

    private void OnActivityReady(HistoryActivityId activity)
    {
        pendingActivity = activity;
        IsAtDestination = false;

        switch (activity)
        {
            case HistoryActivityId.PortraitMatching:
                BeginRoute("Welcome To Portraits", HistoryMarisoleEmotion.Happy);
                break;
            case HistoryActivityId.BigShoePuzzle:
                BeginRoute("Portraits To Big Shoe", HistoryMarisoleEmotion.Neutral);
                break;
            case HistoryActivityId.ToolsHuntSorting:
                BeginRoute("Big Shoe To Tools", HistoryMarisoleEmotion.Neutral);
                break;
        }
    }

    private void OnClosingNarrationRequested()
    {
        BeginRoute("Tools To Closing", HistoryMarisoleEmotion.Thankful);
    }

    public void BeginRoute(string routeName)
    {
        BeginRoute(routeName, HistoryMarisoleEmotion.Neutral);
    }

    public void BeginRoute(string routeName, HistoryMarisoleEmotion emotion)
    {
        if (npc == null)
            return;

        Transform route = transform.Find(routeName);
        if (route == null)
        {
            Debug.LogWarning($"History Marisole route not found: {routeName}", this);
            return;
        }

        routePoints.Clear();
        foreach (Transform child in route)
        {
            if (child.name.StartsWith("Waypoint_", StringComparison.Ordinal))
                routePoints.Add(child);
        }

        routePoints.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        Transform destination = route.Find("Destination");
        if (destination != null)
            routePoints.Add(destination);

        if (routePoints.Count == 0)
        {
            Debug.LogWarning($"History Marisole route has no points: {routeName}", this);
            return;
        }

                activityFlow?.HidePanelsForExternalNarration();

        IsAtDestination = false;
activeRoute = route;
        routeIndex = 0;
        guiding = true;
        SetArrowsVisible(true);
                pendingEmotion = emotion;
        npc.SetSpeaking(false);
        npc.MoveTo(routePoints[routeIndex].position);
    }

    public void StopGuidance()
    {
        guiding = false;
        routeIndex = -1;
        routePoints.Clear();
        SetArrowsVisible(false);
        npc?.StopMoving();
    }

    private void SetArrowsVisible(bool visible)
    {
        if (activeRoute == null)
            return;

        Transform arrows = activeRoute.Find("Arrows");
        if (arrows != null)
            arrows.gameObject.SetActive(visible);
    }
}
