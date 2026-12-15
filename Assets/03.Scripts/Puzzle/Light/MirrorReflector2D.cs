using UnityEngine;

public sealed class MirrorReflector2D : Interactable
{
    [SerializeField] private string mirrorId = "Mirror01"; // 과거와 현재 거울을 연결할 이름
    [SerializeField, Tooltip("거울 이미지와 반사면 콜라이더를 함께 자식으로 둔 회전축")]
    private Transform rotationPivot;
    [SerializeField, InspectorName("고정형 거울"), Tooltip("체크하면 배치 각도를 유지합니다. 해제하면 네 방향 중 무작위 각도로 시작하고 F를 누를 때마다 90도 회전합니다.")]
    private bool isFixed;

    public string MirrorId => mirrorId;
    public bool IsFixed => isFixed;
    public float Angle { get; private set; }

    private MirrorPuzzleController controller;
    public Transform VisualRoot => rotationPivot;

    public override bool CanInteract(TimeFlag currentFlag)
    {
        return !isFixed && controller != null && controller.isActiveAndEnabled && controller.IsReady
            && rotationPivot != null && base.CanInteract(currentFlag);
    }

    public override bool CanInteractWith(PlayerInteractor player, TimeFlag currentFlag)
    {
        if (!base.CanInteractWith(player, currentFlag))
        {
            return false;
        }

        RollingCarrier cart = GetComponentInParent<RollingCarrier>();
        return cart == null || cart.IsStanding(player);
    }

    public override string GetPrompt(TimeFlag currentFlag)
    {
        return "F - 거울 90° 회전";
    }

    public override void Interact(PlayerInteractor player)
    {
        TimeShiftController shift = player.GetComponent<TimeShiftController>();
        TimeFlag flag = TimeFlag.Present;
        if (shift != null)
        {
            flag = shift.CurrentFlag;
        }

        if (CanInteractWith(player, flag))
        {
            controller.RotateMirror(this, 90f);
        }
    }

    internal void Bind(MirrorPuzzleController source, float angle)
    {
        controller = source;
        if (isFixed)
        {
            if (rotationPivot != null)
            {
                Angle = rotationPivot.localEulerAngles.z;
            }

            return;
        }

        ApplyAngle(angle);
    }

    internal void ApplyAngle(float angle)
    {
        Angle = Mathf.Repeat(angle, 360f);
        if (rotationPivot != null)
        {
            rotationPivot.localRotation = Quaternion.Euler(0f, 0f, Angle);
        }
    }
}
