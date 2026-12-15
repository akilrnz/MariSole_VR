using UnityEngine;

public class TracePoint : MonoBehaviour
{
    private bool traced;
    private bool canBeTraced;

    private PatternCompletionManager manager;
    private AudioSource audioSource;

    private void Awake()
    {
        manager = GetComponentInParent<PatternCompletionManager>();
        audioSource = GetComponent<AudioSource>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (traced || !canBeTraced)
            return;

        if (!other.CompareTag("ChalkTip"))
            return;

        if (manager == null || !manager.TryCompletePoint(this))
            return;

        traced = true;
        canBeTraced = false;

        AudioClip authoredClip = audioSource != null ? audioSource.clip : null;
        // The legacy ChalkTick asset is a sharp UI-like click. Replace that
        // specific clip with a short granular scratch; preserve any future
        // deliberately-authored chalk drawing recording.
        AudioClip traceClip = authoredClip != null &&
                              authoredClip.name.IndexOf("tick", System.StringComparison.OrdinalIgnoreCase) < 0
            ? authoredClip
            : WorkshopProceduralSfx.ChalkTick;
        WorkshopSettingsMenu.PlayEffect(traceClip, transform.position, 0.28f);

        gameObject.SetActive(false);
    }

    public void ResetPoint(bool canTraceImmediately)
    {
        traced = false;
        canBeTraced = canTraceImmediately;
        gameObject.SetActive(true);
    }

    public void UnlockForTracing()
    {
        if (!traced)
        {
            canBeTraced = true;
        }
    }

    public void LockForTracing()
    {
        canBeTraced = false;
    }
}

/// <summary>Small generated fallback sounds so workflow feedback survives missing scene audio references.</summary>
public static class WorkshopProceduralSfx
{
    private const int Rate = 22050;
    private static AudioClip chalkTick, leatherStretch, clockTick, completion, nailPull, leatherPull;

    public static AudioClip ChalkTick => chalkTick ??= CreateChalkScratch();
    public static AudioClip LeatherStretch => leatherStretch ??= CreateSweep("Leather Stretch", 0.22f, 185f, 82f, 0.3f);
    public static AudioClip ClockTick => clockTick ??= CreateClockTick();
    public static AudioClip Completion => completion ??= CreateDryingBell();
    public static AudioClip NailPull => nailPull ??= CreateNoiseClick("Nail Pull", 0.16f, 0.5f, 760f);
    public static AudioClip LeatherPull => leatherPull ??= CreateSweep("Shoe Pull", 0.35f, 150f, 68f, 0.34f);

    private static AudioClip CreateNoiseClick(string name, float duration, float volume, float tone)
    {
        int count = Mathf.CeilToInt(duration * Rate);
        float[] samples = new float[count];
        System.Random random = new(name.GetHashCode());
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)Rate;
            float envelope = Mathf.Exp(-t * 38f);
            float noise = (float)(random.NextDouble() * 2d - 1d);
            samples[i] = (noise * 0.68f + Mathf.Sin(2f * Mathf.PI * tone * t) * 0.32f) * envelope * volume;
        }
        return MakeClip(name, samples);
    }

    private static AudioClip CreateChalkScratch()
    {
        const float duration = 0.18f;
        int count = Mathf.CeilToInt(duration * Rate);
        float[] samples = new float[count];
        System.Random random = new(84173);
        float filteredNoise = 0f;
        for (int i = 0; i < count; i++)
        {
            float normalized = i / (float)Mathf.Max(1, count - 1);
            float rawNoise = (float)(random.NextDouble() * 2d - 1d);
            filteredNoise = Mathf.Lerp(filteredNoise, rawNoise, 0.34f);
            float grain = Mathf.Sin(2f * Mathf.PI * 920f * i / Rate) * 0.10f;
            float fade = Mathf.Sin(Mathf.PI * normalized);
            samples[i] = (filteredNoise * 0.90f + grain) * fade * 0.19f;
        }
        return MakeClip("Chalk Drawing Scratch", samples);
    }

    private static AudioClip CreateSweep(string name, float duration, float startHz, float endHz, float volume)
    {
        int count = Mathf.CeilToInt(duration * Rate);
        float[] samples = new float[count];
        float phase = 0f;
        for (int i = 0; i < count; i++)
        {
            float normalized = i / (float)Mathf.Max(1, count - 1);
            float hz = Mathf.Lerp(startHz, endHz, normalized);
            phase += 2f * Mathf.PI * hz / Rate;
            float envelope = Mathf.Sin(Mathf.PI * normalized) * (1f - normalized * 0.35f);
            samples[i] = Mathf.Sin(phase) * envelope * volume;
        }
        return MakeClip(name, samples);
    }

    private static AudioClip CreateClockTick()
    {
        float[] samples = new float[Rate];
        System.Random random = new(314159);
        for (int i = 0; i < 950; i++)
        {
            float envelope = Mathf.Exp(-i / 130f);
            samples[i] = ((float)(random.NextDouble() * 2d - 1d) * 0.45f +
                          Mathf.Sin(2f * Mathf.PI * 1150f * i / Rate) * 0.55f) * envelope * 0.25f;
        }
        return MakeClip("Drying Clock Tick", samples);
    }

    private static AudioClip CreateDryingBell()
    {
        float[] samples = new float[Mathf.CeilToInt(0.72f * Rate)];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)Rate;
            float attack = Mathf.Min(1f, t / 0.002f);
            samples[i] = attack * (
                0.54f * Mathf.Sin(2f * Mathf.PI * 1130f * t) * Mathf.Exp(-7.5f * t) +
                0.24f * Mathf.Sin(2f * Mathf.PI * 2219f * t) * Mathf.Exp(-16f * t) +
                0.11f * Mathf.Sin(2f * Mathf.PI * 3029f * t) * Mathf.Exp(-24f * t));
        }
        return MakeClip("Drying Toaster Ding", samples);
    }

    private static AudioClip MakeClip(string name, float[] samples)
    {
        AudioClip clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
