using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
public sealed class CutPatternPiece : MonoBehaviour
{
    [SerializeField] private string patternId;

    public string PatternId => patternId;

    public void Configure(string stablePatternId, Material leatherMaterial)
    {
        patternId = stablePatternId;

        ApplyMaterial(leatherMaterial);

        Rigidbody body = GetComponent<Rigidbody>();
        if (body == null)
            body = gameObject.AddComponent<Rigidbody>();

        body.useGravity = false;
        body.isKinematic = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        if (GetComponentInChildren<Collider>(true) == null)
            CreateBoundsCollider();

        if (GetComponent<XRGrabInteractable>() == null)
            gameObject.AddComponent<XRGrabInteractable>();
    }

    private void ApplyMaterial(Material material)
    {
        if (material == null)
            return;

        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (renderer is LineRenderer ||
                renderer.GetComponentInParent<TracePoint>(true) != null)
            {
                continue;
            }

            renderer.sharedMaterial = material;
        }
    }

    private void CreateBoundsCollider()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        bool hasBounds = false;
        Bounds localBounds = default;

        foreach (Renderer renderer in renderers)
        {
            if (renderer is LineRenderer ||
                renderer.GetComponentInParent<TracePoint>(true) != null)
            {
                continue;
            }

            Bounds worldBounds = renderer.bounds;
            Vector3 localCenter = transform.InverseTransformPoint(worldBounds.center);
            Vector3 localSize = transform.InverseTransformVector(worldBounds.size);
            localSize = new Vector3(
                Mathf.Abs(localSize.x),
                Mathf.Abs(localSize.y),
                Mathf.Abs(localSize.z)
            );
            Bounds rendererBounds = new(localCenter, localSize);

            if (!hasBounds)
            {
                localBounds = rendererBounds;
                hasBounds = true;
            }
            else
            {
                localBounds.Encapsulate(rendererBounds.min);
                localBounds.Encapsulate(rendererBounds.max);
            }
        }

        BoxCollider collider = gameObject.AddComponent<BoxCollider>();
        collider.center = hasBounds ? localBounds.center : Vector3.zero;
        Vector3 size = hasBounds ? localBounds.size : Vector3.one * 0.05f;
        collider.size = new Vector3(
            Mathf.Max(size.x, 0.005f),
            Mathf.Max(size.y, 0.005f),
            Mathf.Max(size.z, 0.005f)
        );
    }
}
