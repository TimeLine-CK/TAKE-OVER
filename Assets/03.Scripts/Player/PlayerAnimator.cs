using UnityEngine;

public class PlayerAnimator : MonoBehaviour
{
    [SerializeField] private PlayerMotor motor; // 이동 및 접지 상태를 제공하는 컴포넌트
    [SerializeField] private PlayerInputReader inputReader; // 이동 입력을 제공하는 컴포넌트
    private PlayerInteractor interactor;
    private PlayerCombat combat;
    private Animator animator; // 캐릭터 애니메이션을 제어하는 Animator

    private readonly int isGroundedHash = Animator.StringToHash("IsGrounded"); // 접지 파라미터 해시
    private readonly int speedHash = Animator.StringToHash("Speed"); // 이동 속도 파라미터 해시
    private readonly int verticalVelocityHash = Animator.StringToHash("VerticalVelocity"); // 수직 속도 파라미터 해시
    private readonly int attackHash = Animator.StringToHash("Attack"); // 공격 트리거 해시
    private static readonly int attackStateHash = Animator.StringToHash("ProtoPlayerAttack");
    private float idleTimer; // 대기 애니메이션 전환까지 남은 시간
    private const float IdleGraceTime = 0.05f; // 0.05초 동안은 달리기 상태 유지

    public bool IsPlayingAttack => animator != null && animator.isInitialized
        && animator.GetCurrentAnimatorStateInfo(0).shortNameHash == attackStateHash;

    private void Awake()
    {
        animator = GetComponent<Animator>();

        if (motor == null)
        {
            motor = GetComponentInParent<PlayerMotor>();
        }

        if (inputReader == null)
        {
            inputReader = GetComponentInParent<PlayerInputReader>();
        }

        interactor = motor.GetComponent<PlayerInteractor>();
        combat = motor.GetComponent<PlayerCombat>();
    }

    /// <summary>
    /// 이동, 접지, 수직 속도를 Animator 파라미터에 반영.
    /// </summary>
    private void Update()
    {
        float currentSpeed = Mathf.Abs(motor.Velocity.x);
        float inputX = Mathf.Abs(inputReader.Move.x);

        bool isControllingCarrier = interactor != null && interactor.IsControllingCarrier;
        if (isControllingCarrier)
        {
            idleTimer = 0f;
        }
        else if (inputX > 0.1f || currentSpeed > 0.1f)
        {
            idleTimer = IdleGraceTime;
        }
        else
        {
            float deltaTime = Time.deltaTime;
            if (animator.updateMode == AnimatorUpdateMode.UnscaledTime)
            {
                deltaTime = Time.unscaledDeltaTime;
            }

            idleTimer -= deltaTime;
        }

        animator.SetFloat(speedHash, idleTimer > 0f ? 1f : 0f);
        animator.SetBool(isGroundedHash, isControllingCarrier || motor.IsGrounded);
        animator.SetFloat(verticalVelocityHash, motor.Velocity.y);
    }

    public void PlayAttack()
    {
        animator.ResetTrigger(attackHash);
        animator.SetTrigger(attackHash);
    }

    // ProtoPlayerAttack의 6번 스프라이트가 시작될 때 호출된다.
    public void OnAttackSwing()
    {
        combat?.PlayAttackSwing();
    }
}
