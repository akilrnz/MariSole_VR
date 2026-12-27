using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Applies the project's Fredoka assets and reviewed panel copy to enabled game scenes.</summary>
public static class MariSolePanelCleanup
{
    private const string FontFolder = "Assets/UI/MariSole/Fonts/Fredoka/";
    private static TMP_FontAsset regular, semiBold;
    private static Font legacyFont;
    private static int fontChanges, copyChanges, templateFixes;

    [MenuItem("MariSole/UI/Clean Panel Text and Apply Fredoka")]
    public static void ApplyAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before editing panel assets.");
        regular = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontFolder + "Fredoka-Regular SDF.asset");
        semiBold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontFolder + "Fredoka-SemiBold SDF.asset");
        legacyFont = AssetDatabase.LoadAssetAtPath<Font>(FontFolder + "Fredoka-Regular.ttf");
        if (regular == null || semiBold == null || legacyFont == null)
            throw new InvalidOperationException("The existing Fredoka font assets could not be found.");

        TMP_Settings.defaultFontAsset = regular;
        EditorUtility.SetDirty(TMP_Settings.instance);
        AssetDatabase.SaveAssetIfDirty(TMP_Settings.instance);
        fontChanges = copyChanges = templateFixes = 0;
        var previous = SceneManager.GetActiveScene();
        foreach (var build in EditorBuildSettings.scenes)
        {
            if (!build.enabled) continue;
            var scene = SceneManager.GetSceneByPath(build.path);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(build.path, OpenSceneMode.Additive);
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var entry in root.GetComponentsInChildren<WorkshopPanelContentEntry>(true))
                        CleanEntry(entry);
                    foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                        ApplyLabel(text);
                    foreach (var text in root.GetComponentsInChildren<Text>(true))
                        if (text.font != legacyFont)
                        {
                            Undo.RecordObject(text, "Apply Fredoka");
                            text.font = legacyFont;
                            EditorUtility.SetDirty(text);
                            fontChanges++;
                        }
                    foreach (var text in root.GetComponentsInChildren<TextMesh>(true))
                        if (text.font != legacyFont)
                        {
                            Undo.RecordObject(text, "Apply Fredoka");
                            text.font = legacyFont;
                            EditorUtility.SetDirty(text);
                            fontChanges++;
                        }
                    foreach (var view in root.GetComponentsInChildren<WorkshopSettingsCanvas>(true))
                    {
                        Undo.RecordObject(view, "Clean Settings copy");
                        view.uiFont = regular;
                        MariSoleSettingsLayout.ConfigureModule(view, scene.name == "Tutorial Module");
                        view.guideBody.text = "<b>LEFT THUMBSTICK</b>\n\nUse the left thumbstick to move.";
                        view.credits = MariSolePanelCopy.Clean(view.credits);
                        EditorUtility.SetDirty(view);
                    }
                }
                Canvas.ForceUpdateCanvases();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException("Could not save " + build.path);
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }
        if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        Debug.Log("Panel cleanup saved: " + fontChanges + " fonts, " + copyChanges +
            " copy edits, " + templateFixes + " preview placeholders protected.");
    }

    private static void ApplyLabel(TMP_Text text)
    {
        bool heading = text.name.IndexOf("title", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.name.IndexOf("header", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.name.IndexOf("heading", StringComparison.OrdinalIgnoreCase) >= 0 ||
            (text.fontStyle & FontStyles.Bold) != 0 ||
            (text.font != null && text.font.name.Contains("SemiBold")) ||
            text.GetComponentInParent<Button>(true) != null;
        var font = heading ? semiBold : regular;
        string value = text.text;
        if (!MariSolePanelCopy.IsTemplate(value)) value = MariSolePanelCopy.Clean(value);
        bool fitChecklist = text.name == "Checklist Title" && text.fontSize > 40f && text.rectTransform.rect.height <= 100f;
        if (text.font == font && text.text == value && !fitChecklist) return;
        Undo.RecordObject(text, "Clean panel and apply Fredoka");
        if (text.font != font) { text.font = font; fontChanges++; }
        if (fitChecklist) text.fontSize = 40f;
        if (text.text != value) { text.text = value; copyChanges++; }
        EditorUtility.SetDirty(text);
    }

    private static void CleanEntry(WorkshopPanelContentEntry entry)
    {
        var data = new SerializedObject(entry);
        string[] fields = { "titleText", "statusText", "instructionText" };
        var labels = new TMP_Text[3];
        var values = new string[3];
        for (int i = 0; i < fields.Length; i++)
        {
            labels[i] = data.FindProperty(fields[i]).objectReferenceValue as TMP_Text;
            values[i] = labels[i] != null ? labels[i].text : "";
        }
        if (MariSolePanelCopy.IsSetupIssue(entry.TitleMatch))
            MariSolePanelCopy.CleanGuide(entry.TitleMatch, ref values[0], ref values[1], ref values[2]);
        else
            for (int i = 0; i < values.Length; i++)
                if (MariSolePanelCopy.IsTemplate(values[i]))
                {
                    if (values[i] != WorkshopPanelContentEntry.RuntimeValueMarker) templateFixes++;
                    values[i] = WorkshopPanelContentEntry.RuntimeValueMarker;
                }
                else values[i] = MariSolePanelCopy.Clean(values[i]);
        for (int i = 0; i < labels.Length; i++)
            if (labels[i] != null && labels[i].text != values[i])
            {
                Undo.RecordObject(labels[i], "Clean guide preview");
                labels[i].text = values[i];
                EditorUtility.SetDirty(labels[i]);
                copyChanges++;
            }
    }
}
