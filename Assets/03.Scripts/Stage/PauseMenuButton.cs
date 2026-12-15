using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class PauseMenuButton : Button
{
    public bool HoverEffect; // 하단 버튼의 마우스 호버 효과
    public GameObject StraightLine;
    public ElectricLine SelectionLine;

    protected override void OnEnable()
    {
        base.OnEnable();
        ShowSelection(false);
    }

    public override void OnPointerEnter(PointerEventData eventData)
    {
        base.OnPointerEnter(eventData);
        if (HoverEffect && IsInteractable())
        {
            ShowSelection(true);
        }
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        base.OnPointerExit(eventData);
        if (HoverEffect)
        {
            ShowSelection(false);
        }
    }

    public void ShowSelection(bool selected)
    {
        if (StraightLine != null)
        {
            StraightLine.SetActive(!selected);
        }

        if (SelectionLine != null)
        {
            SelectionLine.gameObject.SetActive(selected);
        }
    }
}
