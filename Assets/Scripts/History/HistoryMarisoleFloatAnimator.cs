using UnityEngine;

[DisallowMultipleComponent]
public sealed class HistoryMarisoleFloatAnimator : MonoBehaviour
{
    [SerializeField] private Transform visualRoot;
    [SerializeField, Min(0f)] private float amplitude = 0.035f;
    [SerializeField, Min(0.1f)] private float frequency = 1.8f;
    [SerializeField, Min(0f)] private float rotationAmplitude = 1.5f;

    private Transform[] visualParts;
    private Vector3[] baseLocalPositions;    private Quaternion[] baseLocalRotations;

    private float phase;

    private void Awake()
    {
        visualParts = new Transform[visualRoot != null ? 1 : transform.childCount];
        baseLocalPositions = new Vector3[transform.childCount];        baseLocalRotations = new Quaternion[transform.childCount];


        for (int i = 0; i < transform.childCount; i++)
        {
            visualParts[i] = visualRoot != null ? visualRoot : transform.GetChild(i);
            baseLocalPositions[i] = visualParts[i].localPosition;            baseLocalRotations[i] = visualParts[i].localRotation;

        }

        phase = Random.Range(0f, Mathf.PI * 2f);
    }

    private void LateUpdate()
    {
        float wave = Mathf.Sin((Time.unscaledTime * frequency * Mathf.PI * 2f) + phase);
        float offset = wave * amplitude;
        float tilt = wave * rotationAmplitude;

        for (int i = 0; i < visualParts.Length; i++)
        {
            Transform part = visualParts[i];
            if (part == null)
                continue;

            part.localPosition = baseLocalPositions[i] + Vector3.up * offset;
                        part.localRotation = Quaternion.Euler(tilt, 0f, 0f) * baseLocalRotations[i];
        }
    }
}
