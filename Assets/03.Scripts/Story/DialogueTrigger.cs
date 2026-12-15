using UnityEngine;
using UnityEngine.Events;

public sealed class DialogueTrigger : Interactable
{
    public TextAsset Table;
    [Min(1)] public int FirstIndex = 1;
    [Min(0), Tooltip("0이면 표의 마지막 대사까지 재생합니다.")] public int LastIndex;
    public bool PlayOnEnter = true;
    public bool PlayOnce = true;
    public string ProgressId;
    public UnityEvent OnCompleted = new();

    private string ProgressKey => "Dialogue/" + gameObject.scene.path + "/" + ProgressId;

    private void Awake()
    {
        if (string.IsNullOrWhiteSpace(ProgressId))
        {
            ProgressId = name + "/" + transform.GetSiblingIndex();
        }
    }

    public override bool CanInteract(TimeFlag flag)
    {
        return Table != null && !DialogueController.IsOpen
            && (!PlayOnce || !StageProgress.Switches.ContainsKey(ProgressKey)) && base.CanInteract(flag);
    }

    public override string GetPrompt(TimeFlag flag)
    {
        return "F - 대화";
    }

    public override void Interact(PlayerInteractor player)
    {
        if (player == null)
        {
            return;
        }

        TimeShiftController shift = player.GetComponent<TimeShiftController>();
        TimeFlag flag = TimeFlag.Present;
        if (shift != null)
        {
            flag = shift.CurrentFlag;
        }

        if (!CanInteract(flag))
        {
            return;
        }

        DialogueController.Play(Table, FirstIndex, LastIndex, Complete);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (PlayOnEnter && other.attachedRigidbody != null
            && other.attachedRigidbody.TryGetComponent(out PlayerInteractor player))
        {
            Interact(player);
        }
    }

    private void Complete()
    {
        if (PlayOnce)
        {
            StageProgress.Switches[ProgressKey] = true;
        }

        OnCompleted.Invoke();
    }
}
