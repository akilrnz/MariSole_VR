using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed class OxfordStitchPointModelPostprocessor : AssetPostprocessor
{
    private const string TargetAsset =
        "Assets/Prefabs/Models/ShoePattern/OxfordShoes/Oxford(1-3)Stitch.fbx";

    private void OnPostprocessModel(GameObject importedRoot)
    {
        if (!assetPath.Equals(TargetAsset, StringComparison.OrdinalIgnoreCase))
            return;

        List<(int index, Transform point)> points = new();
        foreach (Transform child in importedRoot.GetComponentsInChildren<Transform>(true))
        {
            if (TryGetCubeIndex(child.name, out int index))
                points.Add((index, child));
        }

        points.Sort((a, b) => a.index.CompareTo(b.index));
        for (int i = 0; i < points.Count; i++)
            points[i].point.name = i < 28
                ? $"StitchPoint{i + 1:00}"
                : $"InvisibleThreadLine{i - 27:00}";
    }

    private static bool TryGetCubeIndex(string objectName, out int index)
    {
        index = -1;
        if (objectName.Equals("Cube", StringComparison.OrdinalIgnoreCase))
        {
            index = 0;
            return true;
        }

        return objectName.StartsWith("Cube.", StringComparison.OrdinalIgnoreCase) &&
               int.TryParse(objectName.Substring(5), out index);
    }
}
