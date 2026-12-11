using UnityEngine;

/// <summary>Saved placement and edit-mode preview for the stationary bonding sheet.</summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class BondingBlueprintAuthoring : MonoBehaviour
{
    [SerializeField] private bool showPreviewInEditMode = true;
    [SerializeField] private ShoeDefinition previewShoe;

#if UNITY_EDITOR
    private BondingBlueprintSheet preview;

    private void OnEnable() => QueuePreview();
    private void OnValidate() => QueuePreview();
    private void OnDisable()
    {
        UnityEditor.EditorApplication.delayCall -= RefreshPreview;
        BondingBlueprintSheet old = preview;
        preview = null;
        if (old != null)
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (old != null) DestroyImmediate(old.gameObject);
            };
    }

    public void QueuePreview()
    {
        UnityEditor.EditorApplication.delayCall -= RefreshPreview;
        UnityEditor.EditorApplication.delayCall += RefreshPreview;
    }

    public void ClearEditorPreview()
    {
        UnityEditor.EditorApplication.delayCall -= RefreshPreview;
        if (preview != null) DestroyImmediate(preview.gameObject);
        preview = null;
    }

    private void RefreshPreview()
    {
        if (this == null) return;
        ClearEditorPreview();
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode ||
            !isActiveAndEnabled || !showPreviewInEditMode || previewShoe == null ||
            !gameObject.scene.IsValid() || !gameObject.scene.isLoaded) return;
        preview = BondingBlueprintSheet.CreateEditorPreview(transform, previewShoe);
    }
#endif
}
