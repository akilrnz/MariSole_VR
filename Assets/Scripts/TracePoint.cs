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

        AudioClip traceClip = audioSource != null && audioSource.clip != null
            ? audioSource.clip
            : WorkshopProceduralSfx.ChalkTick;
        AudioSource.PlayClipAtPoint(traceClip, transform.position, 0.28f);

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

    public static AudioClip ChalkTick => chalkTick ??= CreateNoiseClick("Chalk Trace", 0.075f, 0.42f, 1700f);
    public static AudioClip LeatherStretch => leatherStretch ??= CreateSweep("Leather Stretch", 0.22f, 185f, 82f, 0.3f);
    public static AudioClip ClockTick => clockTick ??= CreateClockTick();
    public static AudioClip Completion => completion ??= CreateSweep("Drying Complete", 0.32f, 520f, 880f, 0.22f);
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

    private static AudioClip MakeClip(string name, float[] samples)
    {
        AudioClip clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
