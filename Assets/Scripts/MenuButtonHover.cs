using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button), typeof(Image))]
public sealed class MenuButtonHover : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    ISelectHandler,
    IDeselectHandler
{
    [Header("Hover Asset Slot")]
    [Tooltip("Optional sprite shown while the mouse or XR pointer is hovering over this button.")]
    [SerializeField] private Sprite hoverSprite;

    [Header("Fallback Hover Colors")]
    [SerializeField] private Color hoverBackground = new Color32(0x4B, 0x36, 0x1B, 0xFF);
    [SerializeField] private Color hoverText = Color.yellow;


    private Image background;
    private TMP_Text label;
    private Color normalBackground;
    private Sprite normalSprite;

    private Color normalText;
    private bool isPointerOver;
    private bool isSelected;

    public void SetThemeColors(Color normalBg, Color hoverBg, Color normalLabel, Color hoverLabel)
    {
        normalBackground = normalBg;
        hoverBackground = hoverBg;
        normalText = normalLabel;
        hoverText = hoverLabel;
        if (isPointerOver || isSelected) ApplyHover();
        else ApplyNormal();
    }

    private void Awake()
    {
        CacheVisuals();
    }

    private void OnEnable()
    {
        CacheVisuals();
        ApplyNormal();
    }

    private void OnDisable()
    {
        ApplyNormal();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isPointerOver = true;
        ApplyHover();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isPointerOver = false;
        if (!isSelected)
            ApplyNormal();
    }

    public void OnSelect(BaseEventData eventData)
    {
        isSelected = true;
        ApplyHover();
    }

    public void OnDeselect(BaseEventData eventData)
    {
        isSelected = false;
        if (!isPointerOver)
            ApplyNormal();
    }

    private void CacheVisuals()
    {
        background = GetComponent<Image>();
        label = GetComponentInChildren<TMP_Text>(true);

        if (background != null)
        {
            normalBackground = background.color;
            normalSprite = background.sprite;
        }

        if (label != null)
            normalText = label.color;
    }

private void ApplyHover()
    {
        if (background != null)
        {
            if (hoverSprite != null)
            {
                background.sprite = hoverSprite;
                background.color = Color.white;
            }
            else
            {
                background.color = hoverBackground;
            }
        }

        if (label != null)
            label.color = hoverText;
    }

private void ApplyNormal()
    {
        if (background != null)
        {
            background.sprite = normalSprite;
            background.color = normalBackground;
        }

        if (label != null)
            label.color = normalText;
    }
}
