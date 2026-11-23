using UnityEngine;

/// <summary>
/// Gives a destination arrow a gentle, VR-friendly vertical bob.
/// </summary>
[DisallowMultipleComponent]
public sealed class FloatingArrowAnimation : MonoBehaviour
{
    [Tooltip("Maximum distance above and below the arrow's starting position.")]
    [SerializeField, Min(0f)] private float bobAmplitude = 0.2f;
    [SerializeField, Min(0.1f)] private float cycleSeconds = 1.8f;
    [SerializeField] private bool useUnscaledTime = true;
    [SerializeField] private bool rotate;
    [SerializeField] private float rotationDegreesPerSecond = 20f;

    private Vector3 startingWorldPosition;

    public void Configure(float amplitudeMeters, float secondsPerCycle)
    {
        bobAmplitude = Mathf.Max(0f, amplitudeMeters);
        cycleSeconds = Mathf.Max(0.1f, secondsPerCycle);
        rotate = false;
        if (isActiveAndEnabled)
            startingWorldPosition = transform.position;
    }

    private void OnEnable() => startingWorldPosition = transform.position;

    private void LateUpdate()
    {
        float time = useUnscaledTime ? Time.unscaledTime : Time.time;
        float angle = time * Mathf.PI * 2f / cycleSeconds;
        // Animate in world metres. Several workshop arrows are children of
        // imported models with very small or non-uniform scales, which made a
        // local-space bob visually disappear.
        transform.position = startingWorldPosition +
                             Vector3.up * (Mathf.Sin(angle) * bobAmplitude);

        if (rotate)
        {
            float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            transform.Rotate(Vector3.up, rotationDegreesPerSecond * deltaTime, Space.Self);
        }
    }

    private void OnDisable() => transform.position = startingWorldPosition;
}
