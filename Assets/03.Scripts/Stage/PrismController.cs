using UnityEngine;
using UnityEngine.Events;
public sealed class PrismController : Interactable
{
    public string[] RequiredBatteryIds;
    public UnityEvent OnUnlocked = new();

    [SerializeField] private string insufficientBatteryMessage = "배터리가 부족합니다.";
    [SerializeField] private string unlockedMessage = "하수도가 개방되었습니다.";
    [SerializeField] private float hintCooldown = 2f;

    private SystemDirector director;
    private float nextHintTime;

    public bool AreAllBatteriesCharged => StageProgress.AllCharged(RequiredBatteryIds);
    public int RequiredBatteryCount => RequiredBatteryIds != null ? RequiredBatteryIds.Length : 0;

    public int ChargedBatteryCount
    {
        get
        {
            int count = 0;
            if (RequiredBatteryIds != null)
            {
                foreach (string id in RequiredBatteryIds)
                {
                    if (id != null && StageProgress.Charges.TryGetValue(id, out float charge) && charge >= 100f)
                    {
                        count++;
                    }
                }
            }

            return count;
        }
    }

    public override bool CanInteract(TimeFlag flag)
    {
        return base.CanInteract(flag) && !StageProgress.SewerUnlocked;
    }

    public override string GetPrompt(TimeFlag currentFlag)
    {
        if (StageProgress.SewerUnlocked)
        {
            return "하수도 개방 완료";
        }

        if (!base.CanInteract(currentFlag))
        {
            return base.GetPrompt(currentFlag);
        }

        if (!AreAllBatteriesCharged)
        {
            return $"배터리 부족 ({ChargedBatteryCount}/{RequiredBatteryCount})";
        }

        return "F - " + Prompt;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        GameObject playerObject = other.attachedRigidbody != null
            ? other.attachedRigidbody.gameObject
            : other.gameObject;
        if (!playerObject.CompareTag("Player"))
        {
            return;
        }

        TimeFlag flag = playerObject.TryGetComponent(out TimeShiftController shift)
            ? shift.CurrentFlag
            : TimeFlag.Present;
        if (CanInteract(flag) && !AreAllBatteriesCharged && Time.unscaledTime >= nextHintTime)
        {
            ShowInsufficientBatteryMessage();
            nextHintTime = Time.unscaledTime + hintCooldown;
        }
    }

    public override void Interact(PlayerInteractor player)
    {
        TimeFlag flag = player != null && player.TryGetComponent(out TimeShiftController shift)
            ? shift.CurrentFlag
            : TimeFlag.Present;
        if (!CanInteract(flag))
        {
            return;
        }

        if (!AreAllBatteriesCharged)
        {
            ShowInsufficientBatteryMessage();
            nextHintTime = Time.unscaledTime + hintCooldown;
            return;
        }

        StageProgress.UnlockSewer();
        ResolveDirector()?.ShowMessage(unlockedMessage);
        OnUnlocked.Invoke();
        base.Interact(player);
    }

    private void ShowInsufficientBatteryMessage()
    {
        int requiredCount = RequiredBatteryCount;
        string message = requiredCount > 0
            ? $"{insufficientBatteryMessage} ({ChargedBatteryCount}/{requiredCount})"
            : insufficientBatteryMessage;
        ResolveDirector()?.ShowMessage(message);
    }

    private SystemDirector ResolveDirector()
    {
        if (director == null)
        {
            director = FindFirstObjectByType<SystemDirector>();
        }

        return director;
    }
}
