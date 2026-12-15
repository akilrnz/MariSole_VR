using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public sealed partial class FinishingBoxingWorkflowManager
{
    // Restore authored work positions without reloading the workshop or changing
    // the pair/material supplied by Lasting.
    internal sealed class FinishingRetryPose
    {
        private readonly Transform item, parent;
        private readonly Vector3 position, scale;
        private readonly Quaternion rotation;
        private readonly bool active, grabEnabled, colliderEnabled, isKinematic, gravity;

        internal FinishingRetryPose(Transform item)
        {
            this.item = item;
            parent = item.parent;
            position = item.localPosition;
            scale = item.localScale;
            rotation = item.localRotation;
            active = item.gameObject.activeSelf;
            grabEnabled = item.TryGetComponent(out XRGrabInteractable grab) && grab.enabled;
            colliderEnabled = item.TryGetComponent(out Collider collider) && collider.enabled;
            Rigidbody body = item.GetComponent<Rigidbody>();
            isKinematic = body == null || body.isKinematic;
            gravity = body != null && body.useGravity;
        }

        internal void Restore()
        {
            if (item == null) return;
            XRGrabInteractable grab = item.GetComponent<XRGrabInteractable>();
            if (grab != null) grab.enabled = false;
            item.SetParent(parent, false);
            item.SetLocalPositionAndRotation(position, rotation);
            item.localScale = scale;
            if (item.TryGetComponent(out Rigidbody body))
            {
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                body.isKinematic = isKinematic;
                body.useGravity = gravity;
            }
            if (item.TryGetComponent(out Collider collider)) collider.enabled = colliderEnabled;
            item.gameObject.SetActive(active);
            if (grab != null) grab.enabled = grabEnabled;
        }
    }

    private readonly WorkshopTrayAccessory[] retryLastedInputs = new WorkshopTrayAccessory[2];
    private List<FinishingRetryPose> retryFinishingPoses;
    private Transform firstBoxedLeft, firstBoxedRight;
    private GameObject firstBoxedPreview;
    private readonly List<Material> firstBoxedMaterials = new();

    private bool CanRestoreFinishingInputs => finishingPair && finishingTray != null && retryFinishingPoses != null &&
        retryLastedInputs[0] != null && retryLastedInputs[1] != null;

    private void CaptureFinishingRetryPoses()
    {
        if (retryFinishingPoses != null) return;
        retryFinishingPoses = new List<FinishingRetryPose>();
        foreach (Transform target in new[] { finishingShoeLeft, finishingShoeRight, shoeBrush, wipingCloth, polishLid })
            if (target != null) retryFinishingPoses.Add(new FinishingRetryPose(target));
    }

    private void RestoreFinishingInputs()
    {
        CleanUpParallelFinishing();
        StopShoeLacing();
        ClearFingerCream();
        foreach (Transform shoe in new[] { finishingShoeLeft, finishingShoeRight })
        {
            foreach (Transform child in shoe.GetComponentsInChildren<Transform>(true))
                if (child.name.StartsWith("Finished Lace End ", System.StringComparison.Ordinal) ||
                    child.name.EndsWith(" Polish Cream", System.StringComparison.Ordinal))
                {
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }
        }

        foreach (FinishingRetryPose pose in retryFinishingPoses) pose.Restore();
        finishingTray.ProductionItemAccepted -= OnFinishedShoeReturned;
        finishingTray.HoldLastedShoesForDelivery(true);
        foreach (WorkshopTrayAccessory input in retryLastedInputs)
        {
            input.gameObject.SetActive(true);
            finishingTray.AcceptAccessory(input);
        }
        AcceptFinishingTray(finishingTray); // Waits for a new Start Finishing before restarting the timer.
    }

    private void SaveFirstBoxedPairPreview()
    {
        if (firstBoxedPreview != null) return;
        firstBoxedPreview = new GameObject("Saved First Finishing Pair");
        firstBoxedPreview.transform.SetParent(transform, false);
        firstBoxedPreview.SetActive(false);
        firstBoxedLeft = SaveBoxedShoe(finishingShoeLeft);
        firstBoxedRight = SaveBoxedShoe(finishingShoeRight);
    }

    private Transform SaveBoxedShoe(Transform source)
    {
        if (source == null) return null;
        Transform copy = new GameObject(source.name).transform;
        copy.SetParent(firstBoxedPreview.transform, false);
        copy.localScale = source.localScale;
        WorkshopOverallAssessmentDisplay.CopyMeshes(source, copy, new MaterialPropertyBlock());
        foreach (var renderer in copy.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) continue;
                materials[i] = new Material(materials[i]);
                firstBoxedMaterials.Add(materials[i]);
            }
            renderer.sharedMaterials = materials;
        }
        return copy;
    }

    private void DisposeFinishingRetryPreview()
    {
        if (firstBoxedPreview != null) Destroy(firstBoxedPreview);
        foreach (Material material in firstBoxedMaterials)
            if (material != null) Destroy(material);
        firstBoxedMaterials.Clear();
    }
}
