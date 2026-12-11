using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

internal sealed class HistoryExplorationExhibit
{
    private static readonly (string GroupName, int[] Entries)[] Definitions =
    {
        ("ALTAR OF PORTRAITS", new[] { 5, 4, 3, 2 }),
        ("WELL", new[] { 1 }),
        ("SHOE RACKS", new[] { 7, 8 }),
        ("MARCOS", new[] { 9 }),
        ("Marikina Giant Shoe", new[] { 14 })
    };

    private readonly BoxCollider zone;
    public readonly XRSimpleInteractable Interactable;
    public readonly List<HistoryTourStop> Entries;

    private HistoryExplorationExhibit(BoxCollider zone, XRSimpleInteractable interactable, List<HistoryTourStop> entries)
    {
        this.zone = zone;
        Interactable = interactable;
        Entries = entries;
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
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != "Environment")
                continue;

            Transform infoStands = root.transform.Find("KapitanMoy/INFOSTAND");
            if (infoStands == null)
                break;

            foreach (var definition in Definitions)
            {
                Transform group = infoStands.Find(definition.GroupName);
                HistoryExplorationExhibit exhibit = group == null ? null : Create(group, definition.Entries);
                if (exhibit != null)
                    exhibits.Add(exhibit);
                else
                    Debug.LogWarning($"Free Exploration has no selectable signs for {definition.GroupName}.", infoStands);
            }

            return exhibits;
        }

        Debug.LogWarning("Free Exploration could not find Environment/KapitanMoy/INFOSTAND.");
        return exhibits;
    }

    private static HistoryExplorationExhibit Create(Transform group, int[] displayNumbers)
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
        return new HistoryExplorationExhibit(zone, interactable, entries);
    }
}
