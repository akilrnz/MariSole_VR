using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;

public static class FredokaFontMenu
{
    private const string FontFolder = "Assets/UI/MariSole/Fonts/Fredoka/";
    private const string RegularPath = FontFolder + "Fredoka-Regular SDF.asset";
    private const string SemiBoldPath = FontFolder + "Fredoka-SemiBold SDF.asset";

    [MenuItem("MariSole/UI/Fonts/Apply Fredoka Regular to Selected Panel")]
    private static void ApplyRegular()
    {
        ApplyToSelection(RegularPath, "Fredoka Regular");
    }

    [MenuItem("MariSole/UI/Fonts/Apply Fredoka SemiBold to Selected Panel")]
    private static void ApplySemiBold()
    {
        ApplyToSelection(SemiBoldPath, "Fredoka SemiBold");
    }

    [MenuItem("MariSole/UI/Fonts/Apply Fredoka Regular to Selected Panel", true)]
    [MenuItem("MariSole/UI/Fonts/Apply Fredoka SemiBold to Selected Panel", true)]
    private static bool CanApplyToSelection()
    {
        return Selection.gameObjects.Length > 0;
    }

    private static void ApplyToSelection(string assetPath, string undoName)
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (font == null)
        {
            Debug.LogError("Fredoka TMP font asset is missing at " + assetPath);
            return;
        }

        HashSet<int> editedTextIds = new();
        int changedCount = 0;

        foreach (GameObject selected in Selection.gameObjects)
        {
            TMP_Text[] labels = selected.GetComponentsInChildren<TMP_Text>(true);
            foreach (TMP_Text label in labels)
            {
                if (!editedTextIds.Add(label.GetInstanceID()) || label.font == font)
                    continue;

                Undo.RecordObject(label, undoName);
                label.font = font;
                EditorUtility.SetDirty(label);
                changedCount++;
            }
        }

        Debug.Log($"Applied {font.name} to {changedCount} text object(s). Use Ctrl+Z to undo.");
    }
}
