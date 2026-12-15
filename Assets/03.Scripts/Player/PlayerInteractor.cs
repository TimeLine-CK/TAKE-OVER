using UnityEngine;

public sealed class PlayerInteractor : MonoBehaviour
{
    [SerializeField] private float interactionRange = 2f; // 장치를 조작할 수 있는 거리
    [SerializeField] private LayerMask interactionMask = ~0; // 상호작용 대상을 탐색할 레이어
    [SerializeField] private TMPro.TMP_Text promptLabel;

    public Interactable CurrentTarget { get; private set; }
    public bool IsControllingCarrier => controlledCarrier != null && isActiveAndEnabled
        && controlledCarrier.CanControl(this);

    private PlayerInputReader inputReader;
    private TimeShiftController timeShift;
    private Health health;
    private RollingCarrier controlledCarrier;
    private Interactable heldTarget;
    private InteractionFeedback feedback;
    private readonly Collider2D[] nearbyColliders = new Collider2D[64];
    private ContactFilter2D interactionFilter;
    private Interactable lastPromptTarget;
    private TimeFlag lastPromptFlag;
    private bool lastPromptActive;

    private void Awake()
    {
        inputReader = GetComponent<PlayerInputReader>();
        timeShift = GetComponent<TimeShiftController>();
        health = GetComponent<Health>();
        InteractionFeedback prefab = Resources.Load<InteractionFeedback>("InteractionFeedback");
        if (prefab != null)
        {
            feedback = Instantiate(prefab);
            feedback.Initialize(this);
        }
    }

    private void Update()
    {
        if (Time.timeScale <= 0f)
        {
            feedback?.Show(null, GetCurrentFlag());
            return;
        }

        if (controlledCarrier != null && !controlledCarrier.CanControl(this))
        {
            StopInteraction();
        }

        if (!CanUseInteraction() && !IsControllingCarrier)
        {
            StopInteraction();
        }

        CurrentTarget = controlledCarrier;
        if (CurrentTarget == null)
        {
            CurrentTarget = FindNearestTarget();
        }

        UpdatePrompt();
        if (inputReader != null && inputReader.ConsumeInteractPressed())
        {
            TryInteract();
        }

        UpdateHeldInteraction();
        Interactable shown = null;
        if (CanUseInteraction() && CurrentTarget != null && CurrentTarget.CanInteractWith(this, GetCurrentFlag()))
        {
            shown = CurrentTarget;
        }

        feedback?.Show(shown, GetCurrentFlag());
    }

    public bool TryInteract()
    {
        if (!CanUseInteraction())
        {
            return false;
        }

        if (controlledCarrier != null)
        {
            StopInteraction();
            return true;
        }

        if (CurrentTarget == null)
        {
            CurrentTarget = FindNearestTarget();
        }

        if (CurrentTarget == null)
        {
            return false;
        }

        TimeFlag flag = GetCurrentFlag();
        if (!CurrentTarget.CanInteractWith(this, flag))
        {
            if (CurrentTarget.AllowedEra == Interactable.InteractionEra.Present && flag == TimeFlag.Past)
            {
                FindFirstObjectByType<SystemDirector>()?.ShowMessage("현재에서 상호작용할 수 있습니다.");
            }
            else if (CurrentTarget.AllowedEra == Interactable.InteractionEra.Past && flag == TimeFlag.Present)
            {
                FindFirstObjectByType<SystemDirector>()?.ShowMessage("과거에서 상호작용할 수 있습니다.");
            }

            return false;
        }

        CurrentTarget.Interact(this);
        return true;
    }

    public bool BeginCarrierControl(RollingCarrier carrier)
    {
        if (!CanUseInteraction() || carrier == null || !carrier.BeginControl(this))
        {
            return false;
        }

        controlledCarrier = carrier;
        GameSfx.PlayAt(GameSfx.Cue.CT001_Grab, carrier.transform.position);
        return true;
    }

    public void StopInteraction()
    {
        if (heldTarget != null)
        {
            heldTarget.EndHoldInteract(this);
        }

        heldTarget = null;
        if (controlledCarrier != null)
        {
            if (isActiveAndEnabled && controlledCarrier.isActiveAndEnabled && (health == null || !health.IsDead))
            {
                GameSfx.PlayAt(GameSfx.Cue.CT003_PushStop, controlledCarrier.transform.position);
            }

            controlledCarrier.EndControl(this);
        }

        controlledCarrier = null;
    }

    private void UpdateHeldInteraction()
    {
        Interactable next = null;
        if (inputReader != null && inputReader.IsInteractHeld && CanUseInteraction()
            && controlledCarrier == null && CurrentTarget != null
            && CurrentTarget.CanInteractWith(this, GetCurrentFlag()))
        {
            next = CurrentTarget;
        }

        if (heldTarget != next)
        {
            if (heldTarget != null)
            {
                heldTarget.EndHoldInteract(this);
            }

            heldTarget = next;
        }

        if (heldTarget != null)
        {
            heldTarget.HoldInteract(this, Time.deltaTime);
        }
    }

    private bool CanUseInteraction()
    {
        return isActiveAndEnabled && (health == null || !health.IsDead)
            && (timeShift == null || (timeShift.IsReady && !timeShift.IsPreparing));
    }

    /// <summary>
    /// 시대와 플레이어의 위치를 확인해 실제 F 입력으로 사용할 장치를 우선 선택한다.
    /// </summary>
    private Interactable FindNearestTarget()
    {
        if (!CanUseInteraction())
        {
            return null;
        }

        interactionFilter.SetLayerMask(interactionMask);
        interactionFilter.useTriggers = true;
        Vector2 position = transform.position;
        int count = Physics2D.OverlapCircle(position, Mathf.Max(0f, interactionRange), interactionFilter, nearbyColliders);
        float nearestDistance = float.PositiveInfinity;
        Interactable nearest = null;
        bool nearestCanInteract = false;
        TimeFlag flag = GetCurrentFlag();
        for (int i = 0; i < count; i++)
        {
            Collider2D collider = nearbyColliders[i];
            Interactable candidate = collider.GetComponentInParent<Interactable>();
            if (candidate == null || !candidate.isActiveAndEnabled)
            {
                continue;
            }

            if (candidate is MirrorReflector2D mirror && mirror.IsFixed)
            {
                continue;
            }

            bool canInteract = candidate.CanInteractWith(this, flag);
            float distance = (collider.ClosestPoint(position) - position).sqrMagnitude;
            if (nearestCanInteract && !canInteract)
            {
                continue;
            }

            if (canInteract == nearestCanInteract && distance >= nearestDistance)
            {
                continue;
            }

            nearest = candidate;
            nearestDistance = distance;
            nearestCanInteract = canInteract;
        }

        return nearest;
    }

    private TimeFlag GetCurrentFlag()
    {
        if (timeShift != null)
        {
            return timeShift.CurrentFlag;
        }

        return TimeFlag.Present;
    }

    private void UpdatePrompt()
    {
        if (promptLabel == null)
        {
            return;
        }

        bool active = CurrentTarget != null && CanUseInteraction();
        promptLabel.gameObject.SetActive(active);
        if (CurrentTarget == null)
        {
            lastPromptTarget = null;
            return;
        }

        TimeFlag flag = GetCurrentFlag();
        if (CurrentTarget == lastPromptTarget && flag == lastPromptFlag && active == lastPromptActive)
        {
            return;
        }

        promptLabel.text = CurrentTarget.GetPrompt(flag);
        lastPromptTarget = CurrentTarget;
        lastPromptFlag = flag;
        lastPromptActive = active;
    }

    private void OnDisable()
    {
        CurrentTarget = null;
        lastPromptTarget = null;
        StopInteraction();
        feedback?.Show(null, GetCurrentFlag());
        if (promptLabel != null)
        {
            promptLabel.gameObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (feedback != null)
        {
            Destroy(feedback.gameObject);
        }
    }
}
