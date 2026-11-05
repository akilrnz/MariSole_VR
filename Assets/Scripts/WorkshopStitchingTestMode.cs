using System;
using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class WorkshopStitchingTestMode : MonoBehaviour
{
    [Header("Play Mode Test Start")]
    [SerializeField] private bool startAtStitching = true;
    [SerializeField] private string shoeId = "oxford";
    [SerializeField] private Transform sewingMarkplane;
    [SerializeField] private Transform bondedUpperSpawnPoint;

    public bool StartAtStitching => startAtStitching;

    public bool TryBegin(WorkshopSessionManager session)
    {
        if (!startAtStitching || session == null) return false;

        ShoeDefinition shoe = null;
        foreach (ShoeDefinition candidate in session.AvailableShoes)
        {
            if (candidate != null && string.Equals(candidate.ShoeId, shoeId, StringComparison.OrdinalIgnoreCase))
            {
                shoe = candidate;
                break;
            }
        }
        if (shoe == null && session.AvailableShoes.Count > 0)
            shoe = session.AvailableShoes[0];
        GameObject stitchingUpperPrefab = shoe != null
            ? shoe.StitchedUpperPrefab != null ? shoe.StitchedUpperPrefab : shoe.GluedUpperPrefab
            : null;
        if (shoe == null || stitchingUpperPrefab == null)
        {
            Debug.LogError("Stitching Test Mode could not find an Oxford Stitch Upper prefab.", this);
            return false;
        }

        if (sewingMarkplane == null) sewingMarkplane = FindTransform("SewingMarkplane");
        Vector3 spawnPosition = bondedUpperSpawnPoint != null
            ? bondedUpperSpawnPoint.position
            : sewingMarkplane != null
                ? sewingMarkplane.position + sewingMarkplane.forward * 0.48f + sewingMarkplane.right * 0.28f + Vector3.up * 0.92f
                : Vector3.zero;
        Quaternion spawnRotation = bondedUpperSpawnPoint != null
            ? bondedUpperSpawnPoint.rotation
            : sewingMarkplane != null ? Quaternion.Euler(0f, sewingMarkplane.eulerAngles.y, 0f) : Quaternion.identity;

        GameObject bondedUpper = Instantiate(stitchingUpperPrefab, spawnPosition, spawnRotation);
        bondedUpper.name = shoe.StitchedUpperPrefab != null
            ? "Oxford_StitchUpper"
            : "Oxford_GluedUpper";
        PrepareLikeBondingOutput(bondedUpper, shoe, spawnPosition);
        bondedUpper.SetActive(true);
        session.BeginStitchingTestMode(shoe, bondedUpper);
        StartCoroutine(PositionPlayerAtStation());
        return true;
    }

    private static void PrepareLikeBondingOutput(
        GameObject bondedUpper,
        ShoeDefinition shoe,
        Vector3 desiredCenter)
    {
        if (bondedUpper == null) return;
        const float bondingOutputFootprint = 0.42f;
        bondedUpper.transform.localScale = Vector3.one;
        if (TryGetRendererBounds(bondedUpper.transform, out Bounds bounds))
        {
            float largestHorizontalSide = Mathf.Max(bounds.size.x, bounds.size.z);
            if (largestHorizontalSide > 0.0001f)
            {
                bondedUpper.transform.localScale *= bondingOutputFootprint / largestHorizontalSide;
                TryGetRendererBounds(bondedUpper.transform, out bounds);
            }
            bondedUpper.transform.position += desiredCenter - bounds.center;
        }

        Material leatherMaterial = shoe != null ? shoe.LeatherMaterial : null;
        if (leatherMaterial == null)
        {
            LeatherRespawn leather = FindFirstObjectByType<LeatherRespawn>(FindObjectsInactive.Include);
            Renderer leatherRenderer = leather != null
                ? leather.GetComponentInChildren<Renderer>(true)
                : null;
            leatherMaterial = leatherRenderer != null ? leatherRenderer.sharedMaterial : null;
        }
        if (leatherMaterial != null)
        {
            foreach (Renderer renderer in bondedUpper.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                if (IsStitchVisual(renderer.transform.name)) continue;
                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0)
                {
                    renderer.sharedMaterial = leatherMaterial;
                    continue;
                }
                for (int i = 0; i < materials.Length; i++) materials[i] = leatherMaterial;
                renderer.sharedMaterials = materials;
            }
        }
        foreach (Light light in bondedUpper.GetComponentsInChildren<Light>(true))
            if (light != null) light.enabled = false;
    }

    private static bool IsStitchVisual(string objectName)
    {
        if (string.IsNullOrWhiteSpace(objectName)) return false;
        string normalized = objectName.Replace("_", string.Empty).Replace(" ", string.Empty);
        return normalized.Equals("Cube", StringComparison.OrdinalIgnoreCase) ||
               normalized.StartsWith("Cube.", StringComparison.OrdinalIgnoreCase) ||
               normalized.StartsWith("StitchPoint", StringComparison.OrdinalIgnoreCase) ||
               normalized.StartsWith("InvisibleThreadLine", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null) continue;
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else bounds.Encapsulate(renderer.bounds);
        }
        return found;
    }

    private IEnumerator PositionPlayerAtStation()
    {
        yield return null;
        if (sewingMarkplane == null) yield break;
        XROrigin origin = FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
        if (origin == null) yield break;
        Camera camera = origin.Camera != null ? origin.Camera : origin.GetComponentInChildren<Camera>(true);
        if (camera != null)
            origin.MoveCameraToWorldLocation(new Vector3(sewingMarkplane.position.x, camera.transform.position.y, sewingMarkplane.position.z));
    }

    private static Transform FindTransform(string objectName)
    {
        foreach (Transform transform in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (string.Equals(transform.name, objectName, StringComparison.OrdinalIgnoreCase)) return transform;
        return null;
    }
}
