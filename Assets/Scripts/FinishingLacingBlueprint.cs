using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Static, non-interactive reference. It intentionally never reads live lacing progress.
internal static class FinishingLacingBlueprint
{
    private const string AnchorName = "Lacing Blueprint Anchor";
    private const int Width = 900, Height = 610;
    private static readonly Color Ink = new(0.21f, 0.11f, 0.06f);
    private static readonly Color Paper = new(0.97f, 0.90f, 0.75f);
    private static readonly Color Trim = new(0.64f, 0.40f, 0.19f);

    internal static GameObject Create(Transform table, Transform left, Transform right, string shoeName,
        IReadOnlyList<(int End, string Entry, string Exit, int RevealBar)> route,
        Color first, Color second, bool bOnLeft)
    {
        if (table == null || left == null || right == null || route == null) return null;
        var page = new GameObject("Flat Lacing Blueprint — " + shoeName, typeof(RectTransform), typeof(Canvas));
        page.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)page.transform;
        rect.sizeDelta = new Vector2(Width, Height);
        rect.localScale = Vector3.one * 0.00040f;
        Transform anchor = table.Find(AnchorName);
        if (anchor != null) rect.SetPositionAndRotation(anchor.position, anchor.rotation);
        else PlaceOnTable(rect, table, left, right);
        rect.SetParent(anchor != null ? anchor : table, true);

        // Darken the in-game tip tints for contrast against the parchment.
        Color[] colors = { Color.Lerp(first, Ink, 0.32f), Color.Lerp(second, Ink, 0.32f) };
        colors[0].a = colors[1].a = 1f;
        Block(rect, "Leather frame", 0, 0, Width, Height, Ink);
        Block(rect, "Parchment", 10, 10, Width - 20, Height - 20, Paper);
        Block(rect, "Header", 20, 20, Width - 40, 68, Ink);
        Label(rect, shoeName.ToUpperInvariant() + "  /  LACING BLUEPRINT", 36, 24, Width - 72, 42, 33, Paper);
        Label(rect, "ONE LACE  /  TWO TIPS  /  SIX PAIRS OF EYELETS", 36, 65, Width - 72, 19, 16, Paper);
        Block(rect, "Divider", 364, 107, 2, 438, Trim);
        Label(rect, "HEEL / FINISH", 31, 97, 306, 26, 20, Ink);
        Label(rect, "TOE / START", 31, 490, 306, 27, 20, Ink);
        Label(rect, "Solid: over   /   Dashed: under", 31, 515, 306, 29, 19, Ink);

        Vector2 Eyelet(string id) => new((id[0] == 'B') == bOnLeft ? 112 : 258, 155 + (6 - (id[1] - '0')) * 62);
        // Draw invisible/under-the-tongue transfers first, so visible bars stay on top.
        foreach (var step in route)
        {
            Vector2 a = Eyelet(step.Entry), b = Eyelet(step.Exit);
            Vector2 middle = (a + b) * 0.5f;
            if (step.Entry[0] == step.Exit[0]) middle.x += a.x < 185 ? -28 : 28;
            DashPath(rect, a, middle, b, colors[step.End]);
        }
        Vector2 baseA = Eyelet(route[0].Entry), baseB = Eyelet(route[1].Entry);
        Vector2 baseMiddle = (baseA + baseB) * 0.5f;
        Stroke(rect, baseA, baseMiddle, 8, colors[0]);
        Stroke(rect, baseMiddle, baseB, 8, colors[1]);
        string[] previousExit = new string[2];
        foreach (var step in route)
        {
            if (previousExit[step.End] != null)
                Stroke(rect, Eyelet(previousExit[step.End]), Eyelet(step.Entry), 8, colors[step.End]);
            previousExit[step.End] = step.Exit;
        }
        for (int end = 0; end < previousExit.Length; end++)
        {
            if (previousExit[end] == null) continue;
            Vector2 exit = Eyelet(previousExit[end]);
            Stroke(rect, exit, exit + new Vector2(exit.x < 185 ? -27 : 27, -19), 8, colors[end]);
        }
        for (int row = 1; row <= 6; row++)
            foreach (string side in new[] { "A", "B" })
            {
                string id = side + row;
                Vector2 dot = Eyelet(id);
                Block(rect, id + " eyelet", dot.x - 7, dot.y - 7, 14, 14, Ink);
                Label(rect, id, dot.x < 185 ? 29 : 284, dot.y - 16, 53, 32, 24, Ink);
            }

        Label(rect, "PASS", 383, 100, 76, 30, 20, Ink);
        Label(rect, "TIP", 465, 100, 88, 30, 20, Ink);
        Label(rect, "INSERT", 567, 100, 133, 30, 20, Ink);
        Label(rect, "PULL FROM", 708, 100, 159, 30, 20, Ink);
        for (int i = 0; i < route.Count; i++)
        {
            var step = route[i];
            int y = 137 + 69 * i;
            Block(rect, "Row rule", 382, y, 487, 1.5f, Trim);
            Label(rect, (i + 1).ToString("00"), 383, y + 4, 76, 52, 29, Ink);
            Block(rect, "Tip color", 471, y + 18, 18, 18, colors[step.End]);
            Label(rect, (step.End + 1).ToString(), 491, y + 4, 48, 52, 29, Ink);
            Label(rect, step.Entry, 567, y + 4, 133, 52, 33, colors[step.End]);
            Label(rect, step.Exit, 708, y + 4, 159, 52, 33, colors[step.End]);
        }
        Block(rect, "Footer", 20, 553, Width - 40, 38, Ink);
        Label(rect, "Insert at the first hole. Re-grab the exposed tip and pull at the exit.",
            32, 555, Width - 64, 33, 23, Paper);
        return page;
    }

    private static void PlaceOnTable(Transform sheet, Transform table, Transform left, Transform right)
    {
        // The player approaches from the west. Put the sheet just behind the
        // work positions, keeping the approach and the shoe targets clear.
        Vector3 point = (left.position + right.position) * 0.5f + Vector3.right * 0.34f;
        var ray = new Ray(point + Vector3.up * 0.30f, Vector3.down);
        foreach (Collider collider in table.GetComponentsInChildren<Collider>())
            if (!collider.isTrigger && collider.Raycast(ray, out RaycastHit hit, 0.60f) && hit.normal.y > 0.75f)
            {
                point.y = hit.point.y;
                break;
            }
        sheet.SetPositionAndRotation(point + Vector3.up * 0.007f,
            Quaternion.LookRotation(Vector3.down, Vector3.right));
    }

    private static void DashPath(RectTransform page, Vector2 a, Vector2 mid, Vector2 b, Color color)
    {
        color.a = 0.66f;
        for (int i = 0; i < 12; i += 2)
        {
            Vector2 Point(float t) => Vector2.Lerp(Vector2.Lerp(a, mid, t), Vector2.Lerp(mid, b, t), t);
            Stroke(page, Point(i / 12f), Point((i + 1) / 12f), 5, color);
        }
    }

    private static void Stroke(RectTransform page, Vector2 a, Vector2 b, float width, Color color)
    {
        Vector2 d = b - a, mid = (a + b) * 0.5f;
        RectTransform line = Block(page, "Route line", mid.x, mid.y, d.magnitude, width, color);
        line.pivot = new Vector2(0.5f, 0.5f);
        line.anchoredPosition = new Vector2(mid.x, -mid.y);
        line.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
    }

    private static RectTransform Rect(RectTransform parent, string name, float x, float y, float w, float h)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        return rect;
    }

    private static RectTransform Block(RectTransform parent, string name, float x, float y, float w, float h, Color color)
    {
        RectTransform rect = Rect(parent, name, x, y, w, h);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return rect;
    }

    private static void Label(RectTransform parent, string value, float x, float y, float w, float h, float size, Color color)
    {
        var label = Rect(parent, value, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        label.text = value;
        label.fontSize = size;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
    }
}
