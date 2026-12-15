using UnityEngine;
using UnityEngine.Events;

public class Interactable : MonoBehaviour
{
    public enum InteractionEra
    {
        Both,
        Past,
        Present
    }

    [SerializeField] private InteractionEra allowedEra = InteractionEra.Both; // 조작 가능한 시대
    [SerializeField] private string prompt = "Interact"; // 상호작용 안내 문구
    [SerializeField] private UnityEvent onInteract = new(); // F 입력으로 호출할 장치 동작
    [SerializeField] private Transform feedbackAnchor;

    public string Prompt => prompt;
    public InteractionEra AllowedEra => allowedEra;
    public Transform FeedbackAnchor => feedbackAnchor;

    /// <summary>
    /// 현재 시대에서 사용할 수 있는 조작 안내를 반환한다.
    /// </summary>
    public virtual string GetPrompt(TimeFlag currentFlag)
    {
        if (CanInteract(currentFlag))
        {
            return "F - " + prompt;
        }

        if (allowedEra == InteractionEra.Past)
        {
            return "Past only";
        }

        return "Present only";
    }

    /// <summary>
    /// 활성 상태와 현재 시대를 확인해 조작 가능 여부를 반환한다.
    /// </summary>
    public virtual bool CanInteract(TimeFlag currentFlag)
    {
        if (!isActiveAndEnabled)
        {
            return false;
        }

        if (allowedEra == InteractionEra.Both)
        {
            return true;
        }

        if (allowedEra == InteractionEra.Past)
        {
            return currentFlag == TimeFlag.Past;
        }

        return currentFlag == TimeFlag.Present;
    }

    public virtual bool CanInteractWith(PlayerInteractor player, TimeFlag currentFlag)
    {
        return player != null && CanInteract(currentFlag);
    }

    public virtual void Interact(PlayerInteractor player)
    {
        onInteract.Invoke();
    }

    public virtual void HoldInteract(PlayerInteractor player, float deltaTime)
    {
    }

    public virtual void EndHoldInteract(PlayerInteractor player)
    {
    }
}
