using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

internal sealed class HistoryExplorationExhibit
{
    private static readonly (string GroupName, string GuidePath, int[] Entries)[] Definitions =
    {
        ("ALTAR OF PORTRAITS", "AIS_NarrationTrigger", new[] { 5, 4, 3, 2 }),
        ("WELL", "WIS_NarrationTrigger/triggerpoint", new[] { 1 }),
        ("SHOE RACKS", "SIS_NarrationTrigger", new[] { 7, 8 }),
        ("MARCOS", "MIS_NarrationTrigger", new[] { 9 }),
        ("Marikina Giant Shoe", "MG_NarratonTrigger", new[] { 14 })
    };

    private readonly BoxCollider zone;
    private readonly Renderer narrationGuide;
    public readonly XRSimpleInteractable Interactable;
    public readonly List<HistoryTourStop> Entries;
    public bool PlaysOnEntry => narrationGuide != null && GuideNarration != null;
    public AudioClip GuideNarration { get; }
    public string GuideTitle { get; }
    public string GuideDescription { get; }

    private HistoryExplorationExhibit(BoxCollider zone, XRSimpleInteractable interactable,
        List<HistoryTourStop> entries, Renderer narrationGuide, HistoryExhibitFact fact)
    {
        this.zone = zone;
        Interactable = interactable;
        Entries = entries;
        this.narrationGuide = narrationGuide;
        if (narrationGuide != null)
        {
            HistoryTourStop firstStand = entries[0];
            var content = HistoryExplorationStandContent.Get(firstStand);
            GuideNarration = fact != null && fact.Narration != null ? fact.Narration : firstStand.Narration;
            GuideTitle = fact != null && !string.IsNullOrWhiteSpace(fact.FactTitle) ? fact.FactTitle : content.Title;
            GuideDescription = fact != null && !string.IsNullOrWhiteSpace(fact.FactText)
                ? fact.FactText : content.Description;
        }
    }

    public bool ContainsNarrationGuide(Vector3 head)
    {
        if (!PlaysOnEntry || !narrationGuide.enabled || !narrationGuide.gameObject.activeInHierarchy)
            return false;

        Bounds bounds = narrationGuide.bounds;
        // Extend the floor marker upward to reach a seated or standing headset.
        bounds.SetMinMax(bounds.min - new Vector3(0.1f, 0.25f, 0.1f),
            bounds.max + new Vector3(0.1f, 2.4f, 0.1f));
        return bounds.Contains(head);
    }

    public bool Contains(Vector3 head)
    {
        Vector3 local = zone.transform.InverseTransformPoint(head) - zone.center;
        Vector3 extents = zone.size * 0.5f;
        return Mathf.Abs(local.x) <= extents.x && Mathf.Abs(local.y) <= extents.y &&
               Mathf.Abs(local.z) <= extents.z;
    }

    public static List<HistoryExplorationExhibit> CreateAll(Scene scene)
    {
        var exhibits = new List<HistoryExplorationExhibit>();
        Transform infoStands = FindInfoStands(scene);
        if (infoStands == null)
        {
            Debug.LogWarning("Free Exploration could not find Environment/KapitanMoy/INFOSTAND.");
            return exhibits;
        }

        foreach (var definition in Definitions)
        {
            Transform group = infoStands.Find(definition.GroupName);
            HistoryExplorationExhibit exhibit = group == null
                ? null
                : Create(group, definition.Entries, group.Find(definition.GuidePath)?.GetComponent<Renderer>());
            if (exhibit != null)
                exhibits.Add(exhibit);
            else
                Debug.LogWarning($"Free Exploration has no selectable signs for {definition.GroupName}.", infoStands);
        }

        return exhibits;
    }

    public static List<Renderer> FindGuideMarkers(Scene scene)
    {
        var markers = new List<Renderer>();
        Transform infoStands = FindInfoStands(scene);
        if (infoStands == null)
            return markers;

        foreach (var definition in Definitions)
        {
            Renderer marker = infoStands.Find(definition.GroupName + "/" + definition.GuidePath)?.GetComponent<Renderer>();
            if (marker != null)
                markers.Add(marker);
        }

        return markers;
    }

    private static Transform FindInfoStands(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == "Environment")
                return root.transform.Find("KapitanMoy/INFOSTAND");
        }

        return null;
    }

    private static HistoryExplorationExhibit Create(Transform group, int[] displayNumbers, Renderer guide)
    {
        var entries = new List<HistoryTourStop>();
        var signs = new List<Collider>();
        HistoryTourStop[] stops = group.GetComponentsInChildren<HistoryTourStop>();
        foreach (int number in displayNumbers)
        {
            HistoryTourStop stop = System.Array.Find(stops, item => item.DisplayNumber == number);
            if (stop == null)
                continue;

            Collider[] colliders = stop.GetComponentsInChildren<Collider>();
            foreach (Collider collider in colliders)
            {
                if (collider.enabled && !collider.isTrigger &&
                    collider.GetComponentInParent<HistoryTourStop>() == stop &&
                    collider.GetComponentInParent<HistoryNarrationTrigger>() == null)
                    signs.Add(collider);
            }
            entries.Add(stop);
        }

        if (signs.Count == 0)
            return null;

        Bounds bounds = signs[0].bounds;
        foreach (Collider sign in signs)
            bounds.Encapsulate(sign.bounds);
        if (guide != null)
            bounds.Encapsulate(guide.bounds);

        foreach (HistoryNarrationTrigger legacy in group.GetComponentsInChildren<HistoryNarrationTrigger>(true))
        {
            Collider volume = legacy.GetComponent<Collider>();
            if (volume != null && volume.enabled && volume.gameObject.activeInHierarchy)
                bounds.Encapsulate(volume.bounds);

            legacy.enabled = false;
            if (volume != null)
                volume.enabled = false;

            // The Well's extra capsule belongs to the old volume, not the sign.
            Transform extra = legacy.transform.Find("triggerpoint");
            if (extra != null && extra.TryGetComponent(out Collider extraVolume))
                extraVolume.enabled = false;
        }

        // Give the existing floor-level markers room for a standing VR headset.
        bounds.SetMinMax(bounds.min - new Vector3(0.65f, 0.35f, 0.65f),
            bounds.max + new Vector3(0.65f, 0.9f, 0.65f));
        var zoneObject = new GameObject("Exploration Trigger Zone");
        zoneObject.SetActive(false);
        zoneObject.transform.position = bounds.center;
        zoneObject.transform.SetParent(group, true);
        var zone = zoneObject.AddComponent<BoxCollider>();
        zone.isTrigger = true;
        zone.size = bounds.size;

        var interactable = zoneObject.AddComponent<XRSimpleInteractable>();
        interactable.colliders.AddRange(signs);
        interactable.enabled = false;
        zoneObject.SetActive(true);
        return new HistoryExplorationExhibit(zone, interactable, entries, guide, group.GetComponent<HistoryExhibitFact>());
    }
}
