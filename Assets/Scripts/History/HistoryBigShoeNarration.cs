using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// History Module narration integration for the Big Shoe Puzzle.
/// VO 06 introduces the Big Shoe activity after Portrait Matching. After the
/// Big Shoe activity completes, VO 07 introduces the reveal, then the asset
/// is activated and VO 08 describes its meaning. Continue after VO 08
/// advances to Tools Sorting.
/// </summary>
[DisallowMultipleComponent]
public sealed class HistoryBigShoeNarration : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject bigShoeRevealRoot;
    [SerializeField] private ParticleSystem smokeReveal;
    [SerializeField, Min(0f)] private float smokeLeadIn = 0.65f;
    [SerializeField, Min(0.1f)] private float shoeFadeDuration = 1.45f;

    private readonly Dictionary<Renderer, Material[]> originalMaterials = new();
    private readonly Dictionary<Material, Material> fadeMaterials = new();

    [Header("VO 06 - Big Shoe Introduction")]
    [SerializeField] private AudioClip vo06IntroductionClip;
    [SerializeField, TextArea(2, 5)]
    private string vo06IntroductionSubtitle =
        "Now let's go to the Big Shoe exhibit.";

    [Header("VO 07 - Before Reveal")]
    [SerializeField] private AudioClip vo07BeforeRevealClip;
    [SerializeField, TextArea(2, 5)]
    private string vo07BeforeRevealSubtitle =
        "Great job! Please step back and watch as we bring the Big Shoe back to life!";

    [Header("VO 08 - During Reveal")]
    [SerializeField] private AudioClip vo08DuringRevealClip;
    [SerializeField, TextArea(2, 5)]
    private string vo08DuringRevealSubtitle =
        "WOW, Look at that! This remarkable Big Shoe represents Marikina's creativity, " +
        "craftsmanship, and pride in shoemaking.";

    private HistoryActivityFlowController activityFlowController;
    private HistoryNarrationController narrationController;    private HistoryMarisoleRouteController routeController;
    private bool waitingForRoute;


    private void OnEnable()
    {
        EnsureReferences();
        routeController ??= FindFirstObjectByType<HistoryMarisoleRouteController>();
        if (routeController != null)
            routeController.DestinationReached += HandleDestinationReached;

        if (activityFlowController != null)
        {
            activityFlowController.ActivityReady += HandleActivityReady;
            activityFlowController.ActivityNarrationStarted += HandleActivityNarrationStarted;
        }

        if (narrationController != null)
            narrationController.NarrationContinued += HandleNarrationContinued;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        RestoreShoeMaterials();

        if (activityFlowController != null)
        {
            activityFlowController.ActivityReady -= HandleActivityReady;
            activityFlowController.ActivityNarrationStarted -= HandleActivityNarrationStarted;
        }

        if (narrationController != null)
            narrationController.NarrationContinued -= HandleNarrationContinued;

        if (routeController != null)
            routeController.DestinationReached -= HandleDestinationReached;
    }

    private void HandleActivityReady(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.BigShoePuzzle)
            return;

        EnsureReferences();
        if (routeController != null && !routeController.IsAtDestination)
        {
            waitingForRoute = true;
            return;
        }

        PlayIntroduction();
    }

    private void HandleDestinationReached(HistoryActivityId activity)
    {
        if (activity != HistoryActivityId.BigShoePuzzle || !waitingForRoute)
            return;

        waitingForRoute = false;
        PlayIntroduction();
    }

    private void PlayIntroduction()
    {
        EnsureReferences();
        narrationController?.PlayNarration(
            "History_BigShoe_VO06",
            vo06IntroductionClip,
            "BIG SHOE PUZZLE",
            vo06IntroductionSubtitle,
            false,
            false);
    }


    private void HandleActivityNarrationStarted(
        HistoryActivityId activity,
        HistoryActivityCompletionReason reason)
    {
        if (activity != HistoryActivityId.BigShoePuzzle)
            return;

        EnsureReferences();
        narrationController?.PlayNarration(
            "History_BigShoe_VO07",
            vo07BeforeRevealClip,
            "BIG SHOE REVEAL",
            vo07BeforeRevealSubtitle,
            false,
            false);
    }

    private void HandleNarrationContinued(string id)
    {
        if (id == "History_BigShoe_VO07")
        {
            StartCoroutine(RevealBigShoe());
            return;
        }

        if (id == "History_BigShoe_VO08")
        {
            EnsureReferences();
            activityFlowController?.ContinueFromNarration();
        }
    }

    private IEnumerator RevealBigShoe()
    {
        EnsureReferences();
        if (smokeReveal != null)
        {
            smokeReveal.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            smokeReveal.Play(true);
            yield return new WaitForSecondsRealtime(smokeLeadIn);
        }

        if (bigShoeRevealRoot != null)
        {
            PrepareShoeFade();
            SetShoeOpacity(0f);
            bigShoeRevealRoot.SetActive(true);
        }

        narrationController?.PlayNarration(
            "History_BigShoe_VO08",
            vo08DuringRevealClip,
            "MARIKINA'S BIG SHOE",
            vo08DuringRevealSubtitle,
            false,
            false);

        if (fadeMaterials.Count == 0)
            yield break;

        float start = Time.unscaledTime;
        while (Time.unscaledTime - start < shoeFadeDuration)
        {
            float progress = (Time.unscaledTime - start) / shoeFadeDuration;
            SetShoeOpacity(Mathf.SmoothStep(0f, 1f, progress));
            yield return null;
        }

        RestoreShoeMaterials();
    }

    private void PrepareShoeFade()
    {
        foreach (Renderer renderer in bigShoeRevealRoot.GetComponentsInChildren<Renderer>(true))
        {
            Material[] authored = renderer.sharedMaterials;
            Material[] temporarilyTransparent = (Material[])authored.Clone();
            bool changed = false;
            for (int i = 0; i < authored.Length; i++)
            {
                Material source = authored[i];
                if (source == null || !source.HasProperty("_Surface") || !source.HasProperty("_BaseColor"))
                    continue;

                if (!fadeMaterials.TryGetValue(source, out Material fade))
                {
                    fade = new Material(source);
                    fade.SetFloat("_Surface", 1f);
                    fade.SetFloat("_Blend", 0f);
                    fade.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    fade.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    fade.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                    fade.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                    fade.SetFloat("_ZWrite", 0f);
                    fade.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    fade.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    fade.SetOverrideTag("RenderType", "Transparent");
                    fade.renderQueue = (int)RenderQueue.Transparent;
                    fade.SetShaderPassEnabled("ShadowCaster", false);
                    fadeMaterials.Add(source, fade);
                }

                temporarilyTransparent[i] = fade;
                changed = true;
            }

            if (!changed)
                continue;

            originalMaterials.Add(renderer, authored);
            renderer.sharedMaterials = temporarilyTransparent;
        }
    }

    private void SetShoeOpacity(float opacity)
    {
        foreach (var pair in fadeMaterials)
        {
            Color color = pair.Key.GetColor("_BaseColor");
            color.a *= opacity;
            pair.Value.SetColor("_BaseColor", color);
        }
    }

    private void RestoreShoeMaterials()
    {
        foreach (var pair in originalMaterials)
            if (pair.Key != null)
                pair.Key.sharedMaterials = pair.Value;
        originalMaterials.Clear();

        foreach (Material fade in fadeMaterials.Values)
            Destroy(fade);
        fadeMaterials.Clear();
    }

    private void EnsureReferences()
    {
        if (activityFlowController == null)
            activityFlowController = FindFirstObjectByType<HistoryActivityFlowController>();

        if (narrationController == null)
            narrationController = FindFirstObjectByType<HistoryNarrationController>();

        if (bigShoeRevealRoot == null)
            bigShoeRevealRoot = GameObject.Find("MARIKINABIGSHOE");
    }
}
