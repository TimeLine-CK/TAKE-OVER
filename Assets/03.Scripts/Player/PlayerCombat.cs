using UnityEngine;
using UnityEngine.Serialization;

public sealed class PlayerCombat : MonoBehaviour
{
    private const float DefaultSlashEffectScale = 0.62f;

    [SerializeField] private Vector2 collideBoxSize = new(1.5f, 1f); // 공격 판정 크기
    [SerializeField] private LayerMask targetMask; // 공격할 대상 레이어
    [FormerlySerializedAs("attackDamage")]
    public int AttackDamage = 10; // 기본 공격 피해량
    [SerializeField] private PlayerAnimator animator; // 공격 애니메이션을 실행할 컴포넌트
    [SerializeField] private GameObject slashEffectPrefab; // 생성할 베기 이펙트 프리팹
    [SerializeField] private Vector2 slashEffectOffset = new(0.4f, 0.05f); // 공격 주체 기준 이펙트 위치
    [SerializeField, Range(0.1f, 2f)] private float slashEffectScale = DefaultSlashEffectScale;
    [SerializeField, Range(1, 8)] private int slashEffectPoolSize = 4; // 미리 생성할 베기 이펙트 수

    private PlayerInputReader inputReader; // 공격 입력을 제공하는 컴포넌트
    private Health health;
    private PlayerMotor motor; // 현재 바라보는 방향을 제공하는 컴포넌트
    private TimeShiftController timeShift; // 시간 전환 준비 중 공격을 제한할 컴포넌트
    private Rigidbody2D body; // 공격 판정 기준이 되는 물리 위치
    private Camera mainCamera; // 마우스 좌표를 월드 좌표로 변환할 카메라
    private SpriteRenderer playerRenderer; // 이펙트 정렬 기준이 되는 렌더러
    private CombatVfxFeedback vfxFeedback; // 공격 화면 충격을 처리하는 컴포넌트
    private float attackDebugRemaining; // 공격 범위를 표시할 남은 시간
    private Vector2 attackAimDirection = Vector2.right; // 현재 일반 공격 조준 방향
    private SlashEffect[] slashEffects; // 재사용할 베기 이펙트 목록
    private int consecutiveHits;
    private bool slashArmed;
    private float attackStartedAt;
    private bool queuedAttack;
    private Vector2 queuedAttackDirection;

    /// <summary>
    /// 공격 처리에 필요한 플레이어 컴포넌트를 초기화한다.
    /// </summary>
    private void Awake()
    {
        inputReader = GetComponent<PlayerInputReader>();
        health = GetComponent<Health>();
        motor = GetComponent<PlayerMotor>();
        timeShift = GetComponent<TimeShiftController>();
        body = GetComponent<Rigidbody2D>();
        mainCamera = Camera.main;
        playerRenderer = GetComponentInChildren<SpriteRenderer>();
        vfxFeedback = FindFirstObjectByType<CombatVfxFeedback>();

        if (animator == null)
        {
            animator = GetComponentInChildren<PlayerAnimator>();
        }

        Debug.Assert(animator != null, "PlayerCombat의 PlayerAnimator를 찾지 못했습니다.", this);
        CreateSlashEffectPool();
    }

    private void OnEnable()
    {
        if (health != null)
        {
            health.Damaged += OnDamaged;
        }
    }

    private void OnDamaged(DamageSource source)
    {
        // 피격 애니메이션으로 전환되지 않아도 이전 공격의 판정을 남기지 않는다.
        slashArmed = false;
        queuedAttack = false;
    }

    private bool CanAttack()
    {
        return isActiveAndEnabled && inputReader.isActiveAndEnabled && motor.isActiveAndEnabled
            && animator != null && animator.isActiveAndEnabled && (health == null || !health.IsDead)
            && !DialogueController.IsOpen && !SceneTransition.IsTransitioning
            && (timeShift == null || !timeShift.IsPreparing);
    }

    /// <summary>
    /// 공격 입력을 소비하고 공격 범위 표시 시간을 갱신한다.
    /// </summary>
    private void Update()
    {
        if (HitStopController.IsActive)
        {
            return;
        }

        if (Time.timeScale <= 0f)
        {
            queuedAttack = false;
            return;
        }

        bool pressed = inputReader.ConsumeAttackPressed();
        if (!CanAttack())
        {
            slashArmed = false;
            queuedAttack = false;
            return;
        }

        bool playingAttack = animator.IsPlayingAttack;
        if (slashArmed && !playingAttack && Time.time - attackStartedAt > 0.05f)
        {
            slashArmed = false;
        }

        if (pressed)
        {
            // 연타는 한 번만 예약하고 현재 휘두르는 방향은 그대로 유지한다.
            queuedAttack = true;
            queuedAttackDirection = GetPointerAimDirection();
        }

        if (queuedAttack && !slashArmed && !playingAttack)
        {
            queuedAttack = false;
            Attack(queuedAttackDirection);
        }

        if (attackDebugRemaining > 0f)
        {
            attackDebugRemaining -= Time.deltaTime;
            DrawAttackBox(GetAttackCenter(), GetAttackAngle());
        }
    }

    /// <summary>
    /// 공격 방향을 확정하고 애니메이션의 유효 프레임을 기다린다.
    /// </summary>
    private void Attack(Vector2 direction)
    {
        GameSfx.Play(GameSfx.Cue.CB001_AttackStart);
        if (Mathf.Abs(direction.x) < 0.0001f)
        {
            direction = Vector2.right * motor.FacingDirection;
        }

        attackAimDirection = Vector2.right * Mathf.Sign(direction.x);
        motor.ApplyFacing(attackAimDirection.x);

        slashArmed = true;
        attackStartedAt = Time.time;
        animator.PlayAttack();
    }

    /// <summary>
    /// 마우스가 플레이어의 어느 쪽에 있는지 확인해 좌우 공격 방향을 정한다.
    /// </summary>
    private Vector2 GetPointerAimDirection()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }

        if (mainCamera == null)
        {
            return Vector2.right * motor.FacingDirection;
        }

        Vector2 pointerWorld = mainCamera.ScreenToWorldPoint(inputReader.PointerPosition);
        float horizontalOffset = pointerWorld.x - body.position.x;
        if (Mathf.Abs(horizontalOffset) > 0.0001f)
        {
            return Vector2.right * Mathf.Sign(horizontalOffset);
        }

        return Vector2.right * motor.FacingDirection;
    }

    /// <summary>
    /// 지정한 공격 범위에서 처음 발견한 대상에게 피해를 적용한다.
    /// </summary>
    private void ApplyDamage(Vector2 center, Vector2 size, float angle)
    {
        Collider2D hit = Physics2D.OverlapBox(
            center,
            size,
            angle,
            targetMask
        );

        if (hit == null)
        {
            consecutiveHits = 0;
            return;
        }

        RollingCarrier carrier = hit.GetComponentInParent<RollingCarrier>();
        if (carrier != null)
        {
            consecutiveHits = 0;
            float frameVelocityX = 0f;
            Collider2D ground = motor.GroundCollider;
            Rigidbody2D support = ground != null ? ground.attachedRigidbody : null;
            if (support != null && support.TryGetComponent(out MovingPlatform platform))
            {
                frameVelocityX = platform.Velocity.x;
            }

            carrier.Hit(attackAimDirection, frameVelocityX, support);
            GameSfx.Play(GameSfx.Cue.CB005_EnvHit);
            return;
        }

        Health target = hit.GetComponentInParent<Health>();
        if (target == null || target.IsDead)
        {
            return;
        }

        consecutiveHits++;
        HitStopType hitType = HitStopType.Normal;
        if (consecutiveHits >= 3)
        {
            hitType = HitStopType.Strong;
            consecutiveHits = 0;
        }

        GameSfx.Cue hitCue = GameSfx.Cue.CB002_AttackHit;
        if (target.TryGetComponent<RobotEnemy>(out _))
        {
            hitCue = GameSfx.Cue.CB002_RobotHit;
        }
        else if (target.TryGetComponent<TurretController>(out _))
        {
            hitCue = GameSfx.Cue.CB005_EnvHit;
        }

        GameSfx.Play(hitCue);
        target.TakeDamage(AttackDamage, DamageSource.Player, hitType);
    }

    public void ClearEffects()
    {
        slashArmed = false;
        queuedAttack = false;
        if (slashEffects != null)
        {
            foreach (SlashEffect effect in slashEffects)
            {
                if (effect != null && effect.IsPlaying)
                {
                    effect.Clear();
                }
            }
        }

        vfxFeedback?.Clear();
        attackDebugRemaining = 0f;
    }

    private void OnDisable()
    {
        if (health != null)
        {
            health.Damaged -= OnDamaged;
        }

        consecutiveHits = 0;
        ClearEffects();
    }

    /// <summary>
    /// 히트스톱이 시작되기 전에 같은 프레임의 궤적과 화면 효과를 먼저 표시한다.
    /// </summary>
    public void PlayAttackSwing()
    {
        if (!slashArmed)
        {
            return;
        }

        slashArmed = false;
        if (!CanAttack() || Time.timeScale <= 0f)
        {
            queuedAttack = false;
            return;
        }

        PlaySlashEffect();
        vfxFeedback?.Pulse(attackAimDirection, 0.55f);
        attackDebugRemaining = 0.15f;
        ApplyDamage(GetAttackCenter(), collideBoxSize, GetAttackAngle());
    }

    private void PlaySlashEffect()
    {
        if (slashEffects == null)
        {
            return;
        }

        SlashEffect effect = GetAvailableSlashEffect();
        if (effect == null)
        {
            return;
        }

        Vector2 offset = new(
            slashEffectOffset.x * Mathf.Abs(transform.lossyScale.x) * attackAimDirection.x,
            slashEffectOffset.y * Mathf.Abs(transform.lossyScale.y)
        );
        Vector2 scale = collideBoxSize * (slashEffectScale / DefaultSlashEffectScale);

        int sortingLayer = 0;
        int sortingOrder = 0;
        if (playerRenderer != null)
        {
            sortingLayer = playerRenderer.sortingLayerID;
            sortingOrder = playerRenderer.sortingOrder - 1;
        }

        effect.Play(
            transform,
            offset,
            scale,
            attackAimDirection,
            sortingLayer,
            sortingOrder
        );
    }

    /// <summary>
    /// 공격 시 재사용할 베기 이펙트를 미리 생성한다.
    /// </summary>
    private void CreateSlashEffectPool()
    {
        if (slashEffectPrefab == null)
        {
            return;
        }

        SlashEffect prefabEffect = slashEffectPrefab.GetComponent<SlashEffect>();
        if (prefabEffect == null)
        {
            Debug.LogError("SlashEffect 프리팹에 SlashEffect가 없습니다.", this);
            return;
        }

        slashEffects = new SlashEffect[slashEffectPoolSize];

        for (int index = 0; index < slashEffects.Length; index++)
        {
            SlashEffect effect = Instantiate(prefabEffect);
            effect.name = $"SlashEffect_{index}";
            effect.Clear();
            slashEffects[index] = effect;
        }
    }

    private SlashEffect GetAvailableSlashEffect()
    {
        for (int index = 0; index < slashEffects.Length; index++)
        {
            if (!slashEffects[index].IsPlaying)
            {
                return slashEffects[index];
            }
        }

        // 풀이 모두 사용 중이어도 이번 판정의 궤적은 처음부터 다시 표시한다.
        return slashEffects.Length > 0 ? slashEffects[0] : null;
    }

    /// <summary>
    /// 공격 주체가 제거될 때 생성한 베기 이펙트 풀을 정리한다.
    /// </summary>
    private void OnDestroy()
    {
        if (slashEffects == null)
        {
            return;
        }

        for (int index = 0; index < slashEffects.Length; index++)
        {
            if (slashEffects[index] != null)
            {
                Destroy(slashEffects[index].gameObject);
            }
        }
    }

    private Vector2 GetAttackCenter()
    {
        Vector2 position = transform.position;
        if (body != null)
        {
            position = body.position;
        }

        return position + attackAimDirection * collideBoxSize.x * 0.5f;
    }

    private float GetAttackAngle()
    {
        return Mathf.Atan2(attackAimDirection.y, attackAimDirection.x) * Mathf.Rad2Deg;
    }

    /// <summary>
    /// 지정한 공격 판정 범위를 디버그 선으로 표시한다.
    /// </summary>
    private void DrawAttackBox(Vector2 center, float angle)
    {
        Vector2 halfSize = collideBoxSize * 0.5f;
        Quaternion rotation = Quaternion.Euler(0f, 0f, angle);
        Vector2 bottomLeft = center + (Vector2)(rotation * new Vector2(-halfSize.x, -halfSize.y));
        Vector2 bottomRight = center + (Vector2)(rotation * new Vector2(halfSize.x, -halfSize.y));
        Vector2 topLeft = center + (Vector2)(rotation * new Vector2(-halfSize.x, halfSize.y));
        Vector2 topRight = center + (Vector2)(rotation * new Vector2(halfSize.x, halfSize.y));

        Debug.DrawLine(bottomLeft, bottomRight, Color.red);
        Debug.DrawLine(bottomRight, topRight, Color.red);
        Debug.DrawLine(topRight, topLeft, Color.red);
        Debug.DrawLine(topLeft, bottomLeft, Color.red);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        PlayerMotor currentMotor = GetComponent<PlayerMotor>();
        int direction = 1;
        if (currentMotor != null)
        {
            direction = currentMotor.FacingDirection;
        }

        Vector2 attackCenter = (Vector2)transform.position
            + Vector2.right * direction * collideBoxSize.x * 0.5f;

        Gizmos.color = Color.red;
        Gizmos.DrawWireCube(attackCenter, collideBoxSize);
    }
#endif
}
