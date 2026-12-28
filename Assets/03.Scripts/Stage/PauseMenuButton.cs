using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class PauseMenuButton : Button
{
    public bool HoverEffect; // 확인창 버튼의 마우스·키보드 선택 표시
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
            if (!eventData.IsPointerMoving())
            {
                return;
            }

            EventSystem.current?.SetSelectedGameObject(gameObject);
            ShowSelection(true);
        }
    }

    public override void OnSelect(BaseEventData eventData)
    {
        base.OnSelect(eventData);
        if (HoverEffect)
        {
            ShowSelection(true);
        }
    }

    public override void OnDeselect(BaseEventData eventData)
    {
        base.OnDeselect(eventData);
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
