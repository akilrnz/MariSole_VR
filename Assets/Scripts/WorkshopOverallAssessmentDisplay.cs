using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Populates the authored results board without rebuilding its layout.</summary>
[DisallowMultipleComponent]
public sealed class WorkshopOverallAssessmentDisplay : MonoBehaviour
{
    [Serializable]
    public sealed class ScoreRow
    {
        public WorkshopProcess process;
        public TMP_Text value;
        public TMP_Text deductions;
        public RectTransform progressFill;
    }

    [Serializable]
    public sealed class ShopMatch
    {
        public Transform card;
        [Tooltip("ShoeDefinition IDs promoted to the top for this card (for example: derby).")]
        public string[] shoeIds;
    }

    [SerializeField] private GameObject board;
    [SerializeField] private TMP_Text overallScore;
    [SerializeField] private TMP_Text retryCount;
    [SerializeField] private TMP_Text sequenceValidation;
    [SerializeField] private TMP_Text ruleValidation;
    [SerializeField] private ScoreRow[] scoreRows;
    [SerializeField] private TMP_Text shoeName;
    [SerializeField] private TMP_Text leatherLabel;
    [SerializeField] private Transform leftDisplayPosition;
    [SerializeField] private Transform rightDisplayPosition;
    [SerializeField] private GameObject editModeShoePreview;
    [SerializeField, Min(0f)] private float floatHeight = 8f;
    [SerializeField, Min(0f)] private float floatSpeed = 1.6f;
    [SerializeField, Range(0f, 45f)] private float yawSway = 12f;
    [SerializeField] private ScrollRect shopScroll;
    [SerializeField] private Button playAgain;
    [SerializeField] private ShopMatch[] shopMatches;

    private Transform leftPreview;
    private Transform rightPreview;
    private Vector3 leftRest;
    private Vector3 rightRest;
    private bool shown;
    private bool restarting;

    private void Awake()
    {
        if (board != null) board.SetActive(false);
        if (editModeShoePreview != null) editModeShoePreview.SetActive(false);
    }

    public static bool TryShow(WorkshopSessionManager session, Transform left, Transform right,
        bool sequencePassed, bool rulePassed)
    {
        var displays = FindObjectsByType<WorkshopOverallAssessmentDisplay>(
            FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (WorkshopOverallAssessmentDisplay display in displays)
        {
            if (display.board == null || (session != null && display.gameObject.scene != session.gameObject.scene))
                continue;
            display.Show(session, left, right, sequencePassed, rulePassed);
            return true;
        }
        return false;
    }

    private void Show(WorkshopSessionManager session, Transform left, Transform right,
        bool sequencePassed, bool rulePassed)
    {
        if (shown) return;
        shown = true;
        WorkshopEditablePanels.HideForOverallDisplay();
        foreach (CuttingAssessmentPanel legacy in FindObjectsByType<CuttingAssessmentPanel>(
                     FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            legacy.Hide();

        WorkshopAssessmentTracker tracker = session?.AssessmentTracker;
        int retries = 0;
        if (scoreRows != null)
            foreach (ScoreRow row in scoreRows)
            {
                if (row == null) continue;
                WorkshopStageAssessmentResult result = tracker?.GetResult(row.process);
                bool measured = result != null && (result.completed || result.skipped) && result.hasDetailedScore;
                bool completed = result?.completed == true || session?.IsProcessCompleted(row.process) == true;
                if (row.value != null)
                    row.value.text = measured ? $"{result.finalScore:0.#}%" : completed ? "Not scored" : "Incomplete";
                if (row.deductions != null)
                    row.deductions.text = result?.skipped == true
                        ? row.process == WorkshopProcess.FinishingAndBoxing ? "Skipped" : "Skipped (assisted)" :
                        result?.usesTimedStageRules == true && result.retryCount > 0
                        ? row.process == WorkshopProcess.FinishingAndBoxing ? "Retry: best kept" : "Retry: 50% maximum" :
                        result != null && (result.retryPenalty > 0f || result.rulePenalty > 0f)
                        ? $"Retry -{result.retryPenalty:0}  /  Rules -{result.rulePenalty:0}" : string.Empty;
                if (row.progressFill != null)
                {
                    row.progressFill.gameObject.SetActive(measured && result.finalScore > 0f);
                    Vector2 anchor = row.progressFill.anchorMax;
                    anchor.x = measured ? result.finalScore / 100f : 0f;
                    row.progressFill.anchorMax = anchor;
                }
                retries += result?.retryCount ?? 0;
            }
        float score;
        if (overallScore != null)
            overallScore.text = tracker != null && tracker.TryGetMeasuredOverallScore(out score)
                ? $"{score:0.#}%" : "Not scored";
        if (retryCount != null) retryCount.text = retries.ToString();
        if (sequenceValidation != null) sequenceValidation.text = sequencePassed ? "Passed" : "Review";
        if (ruleValidation != null) ruleValidation.text = rulePassed ? "Passed" : "Review";

        if (shoeName != null) shoeName.text = session?.SelectedShoe?.DisplayName ?? "Finished Shoes";
        if (leatherLabel != null)
        {
            string choice = LeatherMaterialSelection.CurrentChoiceId;
            if (string.IsNullOrWhiteSpace(choice)) leatherLabel.text = string.Empty;
            else
            {
                string name = choice.Replace('_', ' ').Trim();
                const string suffix = "leather";
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - suffix.Length).TrimEnd();
                leatherLabel.text = System.Globalization.CultureInfo.InvariantCulture.TextInfo
                    .ToTitleCase(name.ToLowerInvariant()) + " leather";
            }
        }
        Canvas canvas = board.GetComponent<Canvas>();
        if (canvas != null) canvas.worldCamera = Camera.main;
        if (editModeShoePreview != null) editModeShoePreview.SetActive(false);
        board.SetActive(true);
        if (left != null && leftDisplayPosition != null)
        {
            leftPreview = BuildShoePreview(left, leftDisplayPosition, false);
            leftRest = right == null && rightDisplayPosition != null
                ? leftDisplayPosition.InverseTransformPoint((leftDisplayPosition.position + rightDisplayPosition.position) * 0.5f)
                : Vector3.zero;
        }
        if (right != null && rightDisplayPosition != null)
        {
            rightPreview = BuildShoePreview(right, rightDisplayPosition, true);
            rightRest = Vector3.zero;
        }
        SortShops(session?.SelectedShoe?.ShoeId);
    }

    private void SortShops(string shoeId)
    {
        if (shopScroll == null || shopScroll.content == null) return;
        var cards = new List<Transform>();
        foreach (Transform card in shopScroll.content)
            if (card.gameObject.activeSelf && MatchesShoe(card, shoeId)) cards.Add(card);
        for (int i = 0; i < cards.Count; i++) cards[i].SetSiblingIndex(i);
        LayoutRebuilder.ForceRebuildLayoutImmediate(shopScroll.content);
        Canvas.ForceUpdateCanvases();
        shopScroll.StopMovement();
        shopScroll.verticalNormalizedPosition = 1f;
    }

    private bool MatchesShoe(Transform card, string shoeId)
    {
        if (shopMatches == null || string.IsNullOrWhiteSpace(shoeId)) return false;
        foreach (ShopMatch entry in shopMatches)
            if (entry?.card == card && entry.shoeIds != null)
                foreach (string id in entry.shoeIds)
                    if (string.Equals(id, shoeId, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public void PlayAgain()
    {
        if (!shown || restarting || MariSoleSceneLoader.IsLoading) return;
        Scene scene = gameObject.scene;
        if (scene.buildIndex < 0)
        {
            Debug.LogWarning("Play Again needs the Workshop scene in the build scene list.", this);
            return;
        }
        restarting = true;
        if (playAgain != null) playAgain.interactable = false;
        WorkshopSessionManager.Instance?.RecordEvent("WorkshopReplayRequested", "Starting a new Workshop run.");
        WorkshopSessionManager.BeginReplay();
        MariSoleSceneLoader.Load(scene.buildIndex);
    }

    private void LateUpdate()
    {
        if (!shown || board == null || !board.activeInHierarchy) return;
        float t = Time.unscaledTime * floatSpeed;
        FloatShoe(leftPreview, leftRest, t);
        FloatShoe(rightPreview, rightRest, t + 0.7f);
    }

    private void FloatShoe(Transform shoe, Vector3 rest, float t)
    {
        if (shoe == null) return;
        shoe.localPosition = rest + Vector3.up * (Mathf.Sin(t) * floatHeight);
        shoe.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 0.55f) * yawSway, 0f);
    }

    // Render-only copy: boxed originals, materials and interaction state stay put.
    public static Transform BuildShoePreview(Transform source, Transform anchor, bool right)
    {
        Transform pivot = new GameObject(right ? "Right Floating Shoe" : "Left Floating Shoe").transform;
        pivot.SetParent(anchor, false);
        Transform model = new GameObject("Shoe Geometry").transform;
        model.SetParent(pivot, false);
        model.localRotation = Quaternion.Euler(12f, right ? 38f : 60f, -8f);
        model.localScale = source.localScale;
        var block = new MaterialPropertyBlock();
        CopyMeshes(source, model, block);
        Bounds bounds = default;
        bool found = false;
        foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>())
        {
            Matrix4x4 toPivot = pivot.worldToLocalMatrix * renderer.localToWorldMatrix;
            Bounds b = renderer.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = toPivot.MultiplyPoint3x4(new Vector3(
                    (i & 1) == 0 ? b.min.x : b.max.x,
                    (i & 2) == 0 ? b.min.y : b.max.y,
                    (i & 4) == 0 ? b.min.z : b.max.z));
                if (found) bounds.Encapsulate(p);
                else { bounds = new Bounds(p, Vector3.zero); found = true; }
            }
        }
        if (found)
        {
            float size = Mathf.Max(0.001f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)));
            float scale = 218f / size;
            model.localScale *= scale;
            model.localPosition = -bounds.center * scale;
        }
        return pivot;
    }

    internal static void CopyMeshes(Transform source, Transform copy, MaterialPropertyBlock block)
    {
        if (source.TryGetComponent(out MeshFilter mesh) && mesh.sharedMesh != null &&
            source.TryGetComponent(out MeshRenderer original) && original.enabled)
        {
            copy.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            var renderer = copy.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = original.sharedMaterials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            original.GetPropertyBlock(block);
            if (!block.isEmpty) renderer.SetPropertyBlock(block);
            for (int i = 0; i < original.sharedMaterials.Length; i++)
            {
                original.GetPropertyBlock(block, i);
                if (!block.isEmpty) renderer.SetPropertyBlock(block, i);
            }
        }
        foreach (Transform child in source)
        {
            if (!child.gameObject.activeSelf) continue;
            Transform next = new GameObject(child.name).transform;
            next.SetParent(copy, false);
            next.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
            next.localScale = child.localScale;
            CopyMeshes(child, next, block);
        }
    }
}
