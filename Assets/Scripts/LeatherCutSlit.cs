using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Reveals the tabletop through a narrow world-space mask on just the snapped sheet.</summary>
internal sealed class LeatherCutSlit : IDisposable
{
    private const int Width = 512;
    private const int Height = 1024;
    private const float SlitRadius = 0.0024f;
    private static readonly string[] LeatherTextures =
        { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_SpecGlossMap", "_OcclusionMap", "_EmissionMap" };
    private static readonly string[] LeatherFloats =
        { "_Smoothness", "_Metallic", "_BumpScale", "_OcclusionStrength", "_WorkflowMode", "_Cull" };
    private static readonly string[] LeatherColors = { "_BaseColor", "_SpecColor", "_EmissionColor" };
    private static readonly string[] LeatherKeywords =
        { "_NORMALMAP", "_METALLICSPECGLOSSMAP", "_SPECULAR_SETUP", "_OCCLUSIONMAP", "_EMISSION" };
    private readonly List<(Renderer renderer, Material[] original, Material[] masked)> slots = new();
    private readonly Texture2D mask;
    private readonly Bounds bounds;

    internal LeatherCutSlit(GameObject leather)
    {
        if (leather == null) return;
        Shader shader = Resources.Load<Shader>("LeatherCutSlit");
        if (shader == null || !shader.isSupported)
        {
            Debug.LogError("The leather slit shader is unavailable.", leather);
            return;
        }

        Renderer[] renderers = leather.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        if (bounds.size.x < 0.01f || bounds.size.z < 0.01f) return;
        mask = new Texture2D(Width, Height, TextureFormat.R8, false, true)
        {
            name = "Cutting leather slit mask",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        Clear();
        Vector4 worldBounds = new(bounds.min.x, bounds.min.z, 1f / bounds.size.x, 1f / bounds.size.z);
        foreach (Renderer renderer in renderers)
        {
            Material[] original = renderer.sharedMaterials;
            Material[] replacement = new Material[original.Length];
            for (int i = 0; i < original.Length; i++)
            {
                if (original[i] == null) continue;
                Material material = new(shader);
                Material source = original[i];
                // Copy compatible values only. CopyPropertiesFromMaterial can carry
                // the source shader's texture-slot table into the mask material.
                foreach (string key in LeatherTextures)
                {
                    if (!source.HasProperty(key)) continue;
                    Texture texture = source.GetTexture(key);
                    if (texture == null) continue;
                    material.SetTexture(key, texture);
                    material.SetTextureScale(key, source.GetTextureScale(key));
                    material.SetTextureOffset(key, source.GetTextureOffset(key));
                }
                foreach (string key in LeatherFloats)
                    if (source.HasProperty(key)) material.SetFloat(key, source.GetFloat(key));
                foreach (string key in LeatherColors)
                    if (source.HasProperty(key)) material.SetColor(key, source.GetColor(key));
                foreach (string keyword in LeatherKeywords)
                    if (source.IsKeywordEnabled(keyword)) material.EnableKeyword(keyword);
                material.SetTexture("_CutMask", mask);
                material.SetVector("_CutMaskBounds", worldBounds);
                replacement[i] = material;
            }
            slots.Add((renderer, original, replacement));
            renderer.sharedMaterials = replacement;
        }
    }

    internal bool IsReady => mask != null;

    internal void Mark(Vector3 start, Vector3 end)
    {
        if (mask == null) return;
        Vector2 a = new(start.x, start.z);
        Vector2 b = new(end.x, end.z);
        Vector2 delta = b - a;
        Vector2 min = Vector2.Min(a, b) - Vector2.one * SlitRadius;
        Vector2 max = Vector2.Max(a, b) + Vector2.one * SlitRadius;
        float stepX = bounds.size.x / Width;
        float stepZ = bounds.size.z / Height;
        var bytes = mask.GetRawTextureData<byte>();
        for (int y = Mathf.Max(0, Mathf.FloorToInt((min.y - bounds.min.z) / stepZ));
             y < Height && bounds.min.z + y * stepZ <= max.y; y++)
            for (int x = Mathf.Max(0, Mathf.FloorToInt((min.x - bounds.min.x) / stepX));
                 x < Width && bounds.min.x + x * stepX <= max.x; x++)
            {
                Vector2 pixel = new(bounds.min.x + (x + 0.5f) * stepX,
                    bounds.min.z + (y + 0.5f) * stepZ);
                float t = delta.sqrMagnitude > 0f
                    ? Mathf.Clamp01(Vector2.Dot(pixel - a, delta) / delta.sqrMagnitude) : 0f;
                if ((pixel - a - t * delta).sqrMagnitude <= SlitRadius * SlitRadius)
                    bytes[y * Width + x] = 255;
            }
        mask.Apply(false);
    }

    internal void Clear()
    {
        if (mask == null) return;
        var bytes = mask.GetRawTextureData<byte>();
        for (int i = 0; i < bytes.Length; i++) bytes[i] = 0;
        mask.Apply(false);
    }

    public void Dispose()
    {
        foreach (var slot in slots)
        {
            if (slot.renderer != null) slot.renderer.sharedMaterials = slot.original;
            foreach (Material m in slot.masked)
                if (m != null) UnityEngine.Object.Destroy(m);
        }
        slots.Clear();
        if (mask != null) UnityEngine.Object.Destroy(mask);
    }
}
