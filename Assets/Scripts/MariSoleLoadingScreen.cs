using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Displays the approved loading artwork and animates its wordmark and stitches.</summary>
public sealed class MariSoleLoadingScreen : MonoBehaviour
{
    private const float WordmarkWidth = 352f;
    private const int StitchCount = 40;
    private const int ThreadSegments = 12;
    private static readonly Vector2 EmblemSize = new(480f, 175f);
    private static readonly Color32 Thread = new(255, 215, 132, 255);
    private static readonly Color32 StitchShadow = new(92, 52, 16, 255);
    private RectTransform wordmarkReveal;
    private Canvas loadingCanvas;
    private CanvasGroup fadeGroup;
    private readonly RawImage[] stitchMarks = new RawImage[StitchCount];
    private readonly RawImage[] thread = new RawImage[ThreadSegments];
    private RawImage needle;
    private RawImage needleShadow;
    private RectTransform sewing;

    public static MariSoleLoadingScreen Show(Camera camera)
    {
        var root = new GameObject("MariSole Loading Screen", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        var canvas = root.GetComponent<Canvas>();
        canvas.sortingOrder = short.MaxValue;
        var group = root.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
        PositionCanvas(canvas, camera);

        var backdrop = Child(root.transform, "Dark Brown Backdrop", Vector2.zero, new Vector2(12000f, 12000f));
        var color = backdrop.gameObject.AddComponent<Image>();
        color.color = new Color32(28, 19, 15, 255);
        color.raycastTarget = false;

        var emblem = Resources.Load<Texture2D>("MariSoleLoading/Emblem");
        var emblemPosition = new Vector2(0f, 25f);
        AddArtwork(root.transform, "Gold M and Shoe", emblem, emblemPosition, EmblemSize);
        var stitches = Child(root.transform, "Gold Needle and Stitches", emblemPosition, EmblemSize);
        var loading = stitches.gameObject.AddComponent<MariSoleLoadingScreen>();
        loading.loadingCanvas = canvas;
        loading.fadeGroup = group;

        var wordmark = Resources.Load<Texture2D>("MariSoleLoading/Wordmark");
        var labelSize = new Vector2(WordmarkWidth, 66f);
        var labelPosition = new Vector2(0f, -82f);
        var dimLabel = AddArtwork(root.transform, "Dim Wordmark", wordmark, labelPosition, labelSize);
        dimLabel.color = new Color(1f, 1f, 1f, 0.28f);
        var reveal = Child(root.transform, "Wordmark Reveal",
            labelPosition - Vector2.right * (WordmarkWidth / 2f), new Vector2(0f, labelSize.y));
        reveal.pivot = new Vector2(0f, 0.5f);
        var mask = reveal.gameObject.AddComponent<RectMask2D>();
        mask.softness = new Vector2Int(18, 0);
        var brightLabel = AddArtwork(reveal, "Gold Wordmark", wordmark, Vector2.zero, labelSize).rectTransform;
        brightLabel.anchorMin = brightLabel.anchorMax = new Vector2(0f, 0.5f);
        brightLabel.anchoredPosition = Vector2.right * (WordmarkWidth / 2f);
        loading.wordmarkReveal = reveal;
        // Render the sewing marks after the emblem, including when the wordmark mask is active.
        stitches.SetAsLastSibling();
        loading.BuildStitching(stitches);
        loading.ShowProgress(0f, 0f);
        return loading;
    }

    public void ShowProgress(float value, float time)
    {
        float progress = Mathf.Clamp01(value);
        wordmarkReveal.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, progress * (WordmarkWidth + 18f));
        UpdateStitching(progress, time);
    }

    public void Close() => Destroy(loadingCanvas.gameObject);

    public IEnumerator FadeIn() => FadeTo(1f, 0.32f);

    public void ActivateAndFadeOut(AsyncOperation operation)
    {
        loadingCanvas.transform.SetParent(null, true);
        DontDestroyOnLoad(loadingCanvas.gameObject);
        StartCoroutine(FadeIntoLoadedScene(operation));
    }

    private IEnumerator FadeIntoLoadedScene(AsyncOperation operation)
    {
        SceneManager.sceneLoaded += AttachToLoadedCamera;
        operation.allowSceneActivation = true;
        yield return operation;
        SceneManager.sceneLoaded -= AttachToLoadedCamera;
        yield return FadeTo(0f, 0.48f);
        Close();
    }

    private void AttachToLoadedCamera(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single)
            PositionCanvas(loadingCanvas, Camera.main);
    }

    private void OnDestroy() => SceneManager.sceneLoaded -= AttachToLoadedCamera;

    private IEnumerator FadeTo(float target, float duration)
    {
        float initial = fadeGroup.alpha;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            yield return null;
            // Keep the fade visible even when loading or XR initialization stalls a frame.
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            fadeGroup.alpha = Mathf.SmoothStep(initial, target, Mathf.Clamp01(elapsed / duration));
        }
    }

    private static void PositionCanvas(Canvas canvas, Camera camera)
    {
        var rect = (RectTransform)canvas.transform;
        if (camera != null)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            rect.SetParent(camera.transform, false);
            rect.localPosition = Vector3.forward * (camera.nearClipPlane + 0.48f);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one * 0.0012f;
            rect.sizeDelta = new Vector2(860f, 500f);
            return;
        }

        rect.SetParent(null, false);
        canvas.worldCamera = null;
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(860f, 500f);
    }

    private void BuildStitching(RectTransform parent)
    {
        for (int i = 0; i < StitchCount; i++)
        {
            Vector2 point = Seam(i / (StitchCount - 1f));
            stitchMarks[i] = Stroke(parent, "Stitch");
            PlaceStroke(stitchMarks[i], point + new Vector2(-3f, 1f), point + new Vector2(3f, 3f), 1.7f);
        }
        sewing = Child(parent, "Moving Needle and Thread", Vector2.zero, EmblemSize);
        for (int i = 0; i < ThreadSegments; i++)
        {
            thread[i] = Stroke(sewing, "Thread");
            thread[i].color = Thread;
        }
        needleShadow = Stroke(sewing, "Needle Outline");
        needleShadow.color = StitchShadow;
        needle = Stroke(sewing, "Needle");
        needle.color = new Color32(255, 245, 204, 255);
    }

    private void UpdateStitching(float progress, float time)
    {
        for (int i = 0; i < StitchCount; i++)
            stitchMarks[i].color = i / (StitchCount - 1f) <= progress
                ? new Color32(255, 231, 168, 255) : StitchShadow;
        sewing.gameObject.SetActive(progress < 1f);
        if (progress >= 1f)
            return;

        Vector2 tip = Seam(progress);
        tip.y += 3f - 13f * Mathf.Abs(Mathf.Sin(time * 6f * Mathf.PI));
        Vector2 eye = new(24f, -55f);
        Vector2 previous = tip + eye;
        for (int i = 0; i < ThreadSegments; i++)
        {
            float t = (i + 1f) / ThreadSegments;
            float remaining = 1f - t;
            Vector2 point = tip + remaining * remaining * remaining * eye
                + 3f * remaining * remaining * t * new Vector2(34f, -95f)
                + 3f * remaining * t * t * new Vector2(81f, -57f)
                + t * t * t * new Vector2(68f, -96f);
            PlaceStroke(thread[i], previous, point, 2f);
            previous = point;
        }
        PlaceStroke(needleShadow, tip, tip + eye, 5.3f);
        PlaceStroke(needle, tip, tip + eye, 3.2f);
    }

    private static Vector2 Seam(float fraction) =>
        new(68f + 346f * fraction, 150f + 45f * fraction - 44f * fraction * fraction);

    // Match the preview canvas translation, scale and inverted Y axis.
    private static Vector2 ArtPoint(Vector2 point) =>
        new(198f + 0.46f * point.x - EmblemSize.x / 2f, EmblemSize.y / 2f - 40f - 0.57f * point.y);

    private static RawImage Stroke(RectTransform parent, string name) =>
        AddArtwork(parent, name, Texture2D.whiteTexture, Vector2.zero, Vector2.one);

    private static void PlaceStroke(RawImage image, Vector2 from, Vector2 to, float width)
    {
        Vector2 start = ArtPoint(from);
        Vector2 end = ArtPoint(to);
        Vector2 direction = end - start;
        var rect = image.rectTransform;
        rect.anchoredPosition = (start + end) * 0.5f;
        rect.sizeDelta = new Vector2(direction.magnitude + width * 0.5f, width);
        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
    }

    private static RectTransform Child(Transform parent, string name, Vector2 position, Vector2 size)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static RawImage AddArtwork(Transform parent, string name, Texture2D texture, Vector2 position, Vector2 size)
    {
        var image = Child(parent, name, position, size).gameObject.AddComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
        return image;
    }
}
