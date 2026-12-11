using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>A passive, shoe-specific workbench reference; it never advances bonding or reveals an active slot.</summary>
public sealed class BondingBlueprintSheet : MonoBehaviour
{
    public const string AnchorName = "Bonding Blueprint Anchor";
    public static readonly Vector3 DefaultOffset = new(-0.065f, 0.008f, -0.365f);
    public static readonly Quaternion FlatRotation = Quaternion.Euler(90f, 0f, 0f);
    private static readonly Color Paper = new(0.96f, 0.88f, 0.72f);
    private static readonly Color Ink = new(0.20f, 0.105f, 0.055f);
    private static readonly Color Brass = new(0.78f, 0.51f, 0.23f);
    private const int PageWidth = 920;
    private const int PageHeight = 628;
    private readonly Dictionary<GameObject, RenderTexture> previews = new();
    private Material previewInk;

    public static BondingBlueprintSheet Create(Transform workSurface, ShoeDefinition shoe,
        IReadOnlyList<CutPatternPiece> pieces)
    {
        return CreatePage(workSurface, null, shoe, pieces, false);
    }

#if UNITY_EDITOR
    internal static BondingBlueprintSheet CreateEditorPreview(Transform anchor, ShoeDefinition shoe)
    {
        return CreatePage(anchor.parent, anchor, shoe, null, true);
    }
#endif

    private static BondingBlueprintSheet CreatePage(Transform workSurface, Transform explicitAnchor,
        ShoeDefinition shoe, IReadOnlyList<CutPatternPiece> pieces, bool editPreview)
    {
        if (workSurface == null || shoe == null ||
            (shoe.BondingBlueprintArtwork == null && !shoe.HasAssemblyRecipe)) return null;
        Transform anchor = explicitAnchor != null ? explicitAnchor : workSurface.Find(AnchorName);
        var page = new GameObject("Flat Bonding Blueprint — " + shoe.DisplayName,
            typeof(RectTransform), typeof(Canvas), typeof(BondingBlueprintSheet));
        var rect = (RectTransform)page.transform;
        rect.SetParent(anchor != null ? anchor : workSurface, false);
        rect.localPosition = anchor != null ? Vector3.zero : DefaultOffset;
        rect.localRotation = anchor != null ? Quaternion.identity : FlatRotation;
        if (anchor == null) RestOnTabletop(workSurface, rect);
        // Authored world footprint, about 42 x 29 cm. No raycaster or colliders.
        rect.localScale = Vector3.one * 0.00046f;
        rect.sizeDelta = new Vector2(PageWidth, PageHeight);
        page.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        if (editPreview)
            page.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable;

        BondingBlueprintSheet sheet = page.GetComponent<BondingBlueprintSheet>();
        try
        {
            if (shoe.BondingBlueprintArtwork != null)
            {
                Image artwork = sheet.Block(rect, "Custom Blueprint Artwork", 0f, 0f, PageWidth, PageHeight, Color.white);
                artwork.sprite = shoe.BondingBlueprintArtwork;
                artwork.preserveAspect = true;
            }
            else
            {
                sheet.BuildReference(rect, shoe, pieces);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Failed to create the {shoe.DisplayName} bonding reference: {exception.Message}", workSurface);
            Release(page);
            return null;
        }
        if (editPreview)
            foreach (Transform child in page.GetComponentsInChildren<Transform>(true))
                child.gameObject.hideFlags = page.hideFlags;
        return sheet;
    }

    public static void RestOnTabletop(Transform workSurface, Transform sheet)
    {
        Vector3 point = sheet.position;
        var ray = new Ray(point + Vector3.up * 0.25f, Vector3.down);
        Transform station = workSurface;
        while (station.parent != null && station.name != "GluingTable")
            station = station.parent;
        if (station.name != "GluingTable") return;
        foreach (BoxCollider collider in station.GetComponentsInChildren<BoxCollider>())
        {
            if (collider.isTrigger || collider.transform.name != "GluingTable" ||
                !collider.Raycast(ray, out RaycastHit hit, 0.55f) || hit.normal.y < 0.8f) continue;
            point.y = hit.point.y + 0.003f;
            sheet.position = point;
            return;
        }
    }

    private void BuildReference(RectTransform page, ShoeDefinition shoe, IReadOnlyList<CutPatternPiece> pieces)
    {
        Block(page, "Backing", 0, 0, PageWidth, PageHeight, Ink);
        Block(page, "Paper", 10, 10, PageWidth - 20, PageHeight - 20, Paper);
        Block(page, "Title strip", 22, 20, PageWidth - 44, 83, Ink);
        Block(page, "Brass clip left", 76, 3, 60, 13, Brass);
        Block(page, "Brass clip right", PageWidth - 136, 3, 60, 13, Brass);
        Label(page, shoe.DisplayName.ToUpperInvariant() + " — BONDING BLUEPRINT",
            36, 29, PageWidth - 72, 46, 33f, Paper);
        Label(page, "ASSEMBLY REFERENCE", 32, 75, PageWidth - 64, 20, 16f, Brass);

        var parts = new Dictionary<string, (GameObject model, string label)>(StringComparer.OrdinalIgnoreCase);
        foreach (ShoePatternDefinition part in shoe.Patterns)
            if (part != null && !string.IsNullOrWhiteSpace(part.PatternId))
                parts[part.PatternId] = (FindPieceModel(shoe, part, pieces), part.DisplayName);

        int row = 0;
        float rowHeight = (PageHeight - 120f) / shoe.AssemblySteps.Count;
        (GameObject model, string label) previous = default;
        foreach (ShoeAssemblyStepDefinition step in shoe.AssemblySteps)
        {
            if (step == null) continue;
            var primary = ResolveInput(step.PrimaryInputId, previous, parts);
            var secondary = ResolveInput(step.SecondaryInputId, previous, parts);
            var output = (step.OutputPrefab, step.ProducesGluedUpper ? "Finished upper" : $"Assembly {row + 1}");
            float top = 110f + row * rowHeight;
            if (row > 0) Block(page, "Row rule", 26f, top, PageWidth - 52f, 1.3f, Brass);
            Label(page, (row + 1).ToString("00"), 28f, top + 4f, 76f, rowHeight - 8f, 32f, Ink);
            DrawCell(page, primary, 120f, top, rowHeight);
            if (!string.IsNullOrWhiteSpace(step.SecondaryInputId))
            {
                Label(page, "+", 340f, top + 4f, 44f, rowHeight - 8f, 36f, Ink);
                DrawCell(page, secondary, 389f, top, rowHeight);
            }
            Label(page, "→", 610f, top + 4f, 55f, rowHeight - 8f, 36f, Ink);
            DrawCell(page, output, 671f, top, rowHeight);
            previous = output;
            row++;
        }
    }

    private static GameObject FindPieceModel(ShoeDefinition shoe, ShoePatternDefinition part,
        IReadOnlyList<CutPatternPiece> pieces)
    {
        string id = shoe.ShoeId + "_" + part.PatternId;
        if (pieces != null)
            for (int i = 0; i < pieces.Count; i++)
            {
                var piece = pieces[i];
                if (piece != null && (string.Equals(piece.PatternId, id, StringComparison.OrdinalIgnoreCase) ||
                    piece.PatternId?.StartsWith(id + "_", StringComparison.OrdinalIgnoreCase) == true))
                    return piece.gameObject;
            }
        return part.PatternPrefab;
    }

    private static (GameObject model, string label) ResolveInput(string id,
        (GameObject model, string label) previous,
        Dictionary<string, (GameObject model, string label)> parts)
    {
        if (string.IsNullOrWhiteSpace(id)) return default;
        if (string.Equals(id, ShoeAssemblyStepDefinition.PreviousResultInputId, StringComparison.OrdinalIgnoreCase))
            return previous;
        return parts.TryGetValue(id, out var found) ? found : (null, id);
    }

    private void DrawCell(RectTransform parent, (GameObject model, string label) cell, float x, float top, float height)
    {
        if (string.IsNullOrWhiteSpace(cell.label)) return;
        Texture image = GetPreview(cell.model);
        if (image != null)
        {
            // The capture and visible area have identical aspect; no mesh stretching.
            float imageHeight = Mathf.Min(110f, Mathf.Max(20f, height - 36f));
            float imageWidth = imageHeight * 2f;
            RectTransform box = NewRect(parent, cell.label + " model", x + (220f - imageWidth) / 2f,
                top + 6f, imageWidth, imageHeight);
            var raw = box.gameObject.AddComponent<RawImage>();
            raw.texture = image;
            raw.raycastTarget = false;
        }
        Label(parent, cell.label, x, top + height - 28f, 220f, 24f, 22f, Ink);
    }

    private Texture GetPreview(GameObject source)
    {
        if (source == null) return null;
        if (previews.TryGetValue(source, out RenderTexture previous)) return previous;
        if (previewInk == null)
        {
            Shader shader = Resources.Load<Shader>("BondingBlueprintInk");
            if (shader == null || !shader.isSupported) return null;
            previewInk = new Material(shader);
        }

        Matrix4x4 toLocal = source.transform.worldToLocalMatrix;
        var models = new List<(Mesh mesh, Matrix4x4 matrix)>();
        Bounds modelBounds = default;
        foreach (MeshFilter filter in source.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || IsHelper(filter.transform, source.transform)) continue;
            Matrix4x4 matrix = toLocal * filter.transform.localToWorldMatrix;
            models.Add((filter.sharedMesh, matrix));
            Bounds meshBounds = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = matrix.MultiplyPoint3x4(meshBounds.center + new Vector3(
                    (i & 1) == 0 ? -meshBounds.extents.x : meshBounds.extents.x,
                    (i & 2) == 0 ? -meshBounds.extents.y : meshBounds.extents.y,
                    (i & 4) == 0 ? -meshBounds.extents.z : meshBounds.extents.z));
                if (models.Count == 1 && i == 0) modelBounds = new Bounds(p, Vector3.zero);
                else modelBounds.Encapsulate(p);
            }
        }
        if (models.Count == 0 || modelBounds.size.sqrMagnitude < 0.0000000001f) return null;

        var rt = new RenderTexture(224, 112, 24, RenderTextureFormat.ARGB32)
            { name = "Bonding artwork — " + source.name, filterMode = FilterMode.Bilinear };
        if (!rt.Create())
        {
            Release(rt);
            return null;
        }
        previews.Add(source, rt);

        Vector3 size = modelBounds.size;
        // View the broad face, rather than the edge of flat leather pieces.
        Vector3 normal = size.x <= size.y && size.x <= size.z ? Vector3.right :
            size.y <= size.z ? Vector3.up : Vector3.forward;
        Vector3 up = normal == Vector3.up ? Vector3.forward : Vector3.up;
        Vector3 right = Vector3.Cross(up, normal).normalized;
        float halfWidth = Vector3.Dot(Abs(right), size) * 0.5f;
        float halfHeight = Vector3.Dot(Abs(up), size) * 0.5f;
        float zoom = Mathf.Max(halfWidth * 0.5f, halfHeight) * 1.13f;
        float depth = Mathf.Max(0.01f, size.magnitude);
        Matrix4x4 view = Matrix4x4.Scale(new Vector3(1, 1, -1)) *
            Matrix4x4.TRS(modelBounds.center + normal * depth, Quaternion.LookRotation(-normal, up), Vector3.one).inverse;
        Matrix4x4 projection = GL.GetGPUProjectionMatrix(
            Matrix4x4.Ortho(-zoom * 2f, zoom * 2f, -zoom, zoom, depth * 0.01f, depth * 2.1f), true);

        using (var commands = new CommandBuffer { name = "Draw passive bonding reference" })
        {
            commands.SetRenderTarget(rt);
            commands.ClearRenderTarget(true, true, Color.clear);
            int index = 0;
            foreach (var model in models)
            {
                commands.SetGlobalMatrix("_BlueprintMvp", projection * view * model.matrix);
                for (int submesh = 0; submesh < model.mesh.subMeshCount; submesh++)
                {
                    float shade = ((index + submesh) % 3) * 0.065f;
                    commands.SetGlobalColor("_BlueprintTint", new Color(0.62f + shade, 0.35f + shade, 0.16f + shade));
                    commands.DrawMesh(model.mesh, model.matrix, previewInk, submesh, 0);
                }
                index++;
            }
            Graphics.ExecuteCommandBuffer(commands);
        }
        return rt;
    }

    private static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    private static bool IsHelper(Transform item, Transform root)
    {
        for (Transform node = item; node != null && node != root; node = node.parent)
            if (node.name.StartsWith("Cube", StringComparison.OrdinalIgnoreCase) ||
                node.name.Contains("guide", StringComparison.OrdinalIgnoreCase) ||
                node.GetComponent<TracePoint>() != null || node.GetComponent<PatternGlueZone>() != null)
                return true;
        return false;
    }

    private static RectTransform NewRect(RectTransform parent, string name, float x, float y, float w, float h)
    {
        var item = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)item.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        return rect;
    }

    private Image Block(RectTransform parent, string name, float x, float y, float w, float h, Color color)
    {
        var image = NewRect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Label(RectTransform parent, string label, float x, float y, float w, float h,
        float fontSize, Color color)
    {
        var text = NewRect(parent, label, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        text.text = label;
        text.fontSize = text.fontSizeMax = fontSize;
        text.fontSizeMin = fontSize * 0.6f;
        text.enableAutoSizing = true;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.alignment = TextAlignmentOptions.Center;
        text.color = color;
        text.raycastTarget = false;
    }

    private void OnDestroy()
    {
        foreach (RenderTexture texture in previews.Values) Release(texture);
        if (previewInk != null) Release(previewInk);
    }

    private static void Release(UnityEngine.Object value)
    {
        if (Application.isPlaying) Destroy(value);
        else DestroyImmediate(value);
    }
}
