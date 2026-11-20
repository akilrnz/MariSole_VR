using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ShoeSelectionCardHover : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerDownHandler,
    IPointerUpHandler
{
    [SerializeField] private float hoverScale = 1.045f;
    [SerializeField] private float pressedScale = 0.985f;
    [SerializeField] private float transitionSpeed = 12f;
    [SerializeField] private Outline cardOutline;
    [SerializeField] private Color normalOutline = new(0.73f, 0.48f, 0.20f, 0.8f);
    [SerializeField] private Color hoverOutline = new(1f, 0.76f, 0.30f, 1f);

    private Vector3 baseScale;
    private Vector3 targetScale;

    private void Awake()
    {
        baseScale = transform.localScale;
        targetScale = baseScale;
        cardOutline ??= GetComponent<Outline>();
    }

    private void OnEnable()
    {
        if (baseScale == Vector3.zero)
            baseScale = transform.localScale;
        targetScale = baseScale;
    }

    private void Update()
    {
        transform.localScale = Vector3.Lerp(
            transform.localScale,
            targetScale,
            1f - Mathf.Exp(-transitionSpeed * Time.unscaledDeltaTime)
        );
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        targetScale = baseScale * hoverScale;
        SetOutline(hoverOutline);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        targetScale = baseScale;
        SetOutline(normalOutline);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        targetScale = baseScale * pressedScale;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        targetScale = baseScale * hoverScale;
    }

    private void SetOutline(Color color)
    {
        if (cardOutline != null)
            cardOutline.effectColor = color;
    }
}
