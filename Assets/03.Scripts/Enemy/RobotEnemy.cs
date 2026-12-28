using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(Health), typeof(Rigidbody2D), typeof(EnemyAwareness))]
public class RobotEnemy : MonoBehaviour
{
    public enum RobotState
    {
        Idle,
        Alert,
        Move,
        Attack,
        Recover,
        Hit,
        Die,
        Flying
    }

    private static readonly int idleStateHash = Animator.StringToHash("ProtoRobotIdle");
    private static readonly int runStateHash = Animator.StringToHash("ProtoRobotRun");
    private static readonly int attackStateHash = Animator.StringToHash("ProtoRobotAttack");
    private static readonly int hitStateHash = Animator.StringToHash("ProtoRobotHit");
    private static readonly int dieStateHash = Animator.StringToHash("ProtoRobotDie");

    // 전기봉의 스윙 잔상이 보이는 3~4번 스프라이트 구간.
    private const float attackHitStartNormalized = 2f / 7f;
    private const float attackHitEndNormalized = 0.57142f;

    [Header("Detection")]
    [FormerlySerializedAs("detectionRange"), Min(0f)] public float DetectionRange = 12f;
    [FormerlySerializedAs("attackRange"), Min(0f)] public float AttackRange = 2f;
    public LayerMask SightObstacleMask = (1 << 9) | (1 << 10);
    public bool RestrictDetectionToPatrolArea;

    [Header("Movement")]
    [FormerlySerializedAs("moveSpeed"), Min(0f)] public float MoveSpeed = 3f;
    [Min(0f)] public float StopDistance = 1f;
    public Collider2D MovementArea; // 추적할 수 있는 구역
    [Min(0f)] public float BoundaryMargin = 1f;

    [Header("Combat")]
    [FormerlySerializedAs("attackDamage")] public int AttackDamage = 25;
    [FormerlySerializedAs("AttackWindup"), FormerlySerializedAs("attackWindup"), Min(0f)]
    public float AttackDuration = 0.60f;
    [FormerlySerializedAs("AttackInterval"), FormerlySerializedAs("attackInterval"), Min(0f)]
    public float RecoverDuration = 1f;
    [Min(0f)] public float HitDuration = 1f;
    [Min(0f)] public float HitKnockbackSpeed = 3f; // 검에 맞았을 때 밀려나는 속도
    [Min(0f)] public float HitKnockbackDeceleration = 24f; // 넉백 감속량
    [Min(0f)] public float ReturnAttackDelay = 1f;
    [FormerlySerializedAs("deathDuration"), Min(0f)] public float DeathDuration = 0.8f;

    [Header("Carrier")]
    public float FlightGravity = 39.24f;
    public float FlightDuration = 3f;
    public float FallKillDistance = 4f;
    public float FlightAttackDelay = 1f;

    public RobotState State => state;
    public bool IsFlying => state == RobotState.Flying;

    private Rigidbody2D body;
    private SpriteRenderer spriteRenderer;
    private Animator animator;
    private Health health;
    private Transform player;
    private Health playerHealth;
    private EnemyAwareness awareness;
    private RobotState state = (RobotState)(-1);
    private float remaining;
    private float attackDelay;
    private float attackDirection;
    private bool hasHit;
    private bool attackSwingPlayed;
    private float hitKnockbackVelocity;
    private bool wasEnabled;
    private Vector2 savedVelocity;
    private Vector2 launchVelocity;
    private Vector2 startPosition;
    private float originalGravity;
    private LayerMask originalExcludeLayers;
    private bool pendingExcludeRestore;
    private float excludeRestoreTimer;
    private readonly List<Collider2D> flightOverlaps = new(8);
    private readonly ContactPoint2D[] flightContacts = new ContactPoint2D[8];
    private Collider2D[] childColliders;
    private float attackClipLength;
    private float deathClipLength;
    private float launchFloor;
    private float flightRemaining;
    private bool flightPending;
    private float stepTimer;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        originalExcludeLayers = body.excludeLayers;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        animator = GetComponentInChildren<Animator>();
        health = GetComponent<Health>();
        awareness = GetComponent<EnemyAwareness>();
        childColliders = GetComponentsInChildren<Collider2D>(true);
        CacheAnimationClipLengths();
        awareness.ResetDetection();
        originalGravity = body.gravityScale;
        startPosition = body.position;
        health.Damaged += OnDamaged;
        health.Died += Die;
        health.Restored += RestoreState;
        if (animator != null)
        {
            animator.keepAnimatorStateOnDisable = true;
        }

        GameObject target = GameObject.FindGameObjectWithTag("Player");
        if (target != null)
        {
            player = target.transform;
            playerHealth = target.GetComponent<Health>();
        }

        EnterState(RobotState.Idle);
    }

    private void CacheAnimationClipLengths()
    {
        attackClipLength = 0f;
        deathClipLength = 0f;
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            return;
        }

        AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
        for (int i = 0; i < clips.Length; i++)
        {
            AnimationClip clip = clips[i];
            if (clip == null)
            {
                continue;
            }

            if (clip.name == "ProtoRobotAttack")
            {
                attackClipLength = clip.length;
            }
            else if (clip.name == "ProtoRobotDie")
            {
                deathClipLength = clip.length;
            }
        }
    }

    private void OnEnable()
    {
        if (wasEnabled)
        {
            attackDelay = Mathf.Max(attackDelay, ReturnAttackDelay);
            body.linearVelocity = savedVelocity;
            if (IsFlying)
            {
                // 시대 전환으로 중단됐던 비행을 이어간다.
                ExcludeRobotContacts();
            }
        }

        wasEnabled = true;
    }

    private void OnDisable()
    {
        if (body != null)
        {
            savedVelocity = body.linearVelocity;
        }

        RestoreExcludedLayers();
    }

    private bool CanDetectPlayer()
    {
        if (player == null || !player.gameObject.activeInHierarchy || playerHealth == null || playerHealth.IsDead)
        {
            return false;
        }

        Vector2 offset = (Vector2)player.position - body.position;
        if (Mathf.Abs(offset.y) >= 3f || offset.sqrMagnitude > DetectionRange * DetectionRange)
        {
            return false;
        }

        if (RestrictDetectionToPatrolArea)
        {
            if (MovementArea != null)
            {
                Bounds platform = MovementArea.bounds;
                if (player.position.x < platform.min.x || player.position.x > platform.max.x)
                {
                    return false;
                }
            }
            else
            {
                GetPatrolLimits(out float minimum, out float maximum);
                if (player.position.x < minimum || player.position.x > maximum)
                {
                    return false;
                }
            }
        }

        return awareness.HasLineOfSight(body.position, player.position, SightObstacleMask);
    }

    private void Update()
    {
        if (Time.deltaTime <= 0f || HitStopController.IsActive || Time.timeScale <= 0f)
        {
            return;
        }

        stepTimer = Mathf.Max(0f, stepTimer - Time.deltaTime);
        if (state == RobotState.Die)
        {
            remaining -= Time.deltaTime;
            if (remaining <= 0f)
            {
                gameObject.SetActive(false);
            }

            return;
        }

        attackDelay = Mathf.Max(0f, attackDelay - Time.deltaTime);
        if (state == RobotState.Flying)
        {
            UpdateFlight();
            return;
        }

        bool detected = CanDetectPlayer();
        bool waiting = state == RobotState.Hit || state == RobotState.Recover;
        bool ready = awareness.Observe(detected, !waiting);
        if (waiting)
        {
            if (state != RobotState.Hit)
            {
                StopMoving();
            }

            remaining -= Time.deltaTime;
            if (remaining <= 0f)
            {
                if (state == RobotState.Hit)
                {
                    EnterState(RobotState.Recover);
                }
                else
                {
                    ResumeTracking(detected, ready);
                }
            }

            return;
        }

        if (state == RobotState.Attack)
        {
            StopMoving();
            if (animator != null)
            {
                AnimatorStateInfo attackState = animator.GetCurrentAnimatorStateInfo(0);
                float progress = attackState.normalizedTime;
                if (attackState.shortNameHash == attackStateHash && progress >= attackHitStartNormalized)
                {
                    if (!attackSwingPlayed)
                    {
                        GameSfx.PlayAt(GameSfx.Cue.CB009_EnemyAttack, body.position);
                        attackSwingPlayed = true;
                    }

                    if (progress <= attackHitEndNormalized && detected)
                    {
                        TryHitPlayer();
                    }
                }
            }

            if (Time.timeScale <= 0f || state != RobotState.Attack)
            {
                return;
            }

            remaining -= Time.deltaTime;
            if (remaining <= 0f)
            {
                EnterState(RobotState.Recover);
            }

            return;
        }

        if (!detected)
        {
            EnterState(RobotState.Idle);
            StopMoving();
            return;
        }

        float offset = player.position.x - body.position.x;
        float distance = Vector2.Distance(body.position, player.position);
        SetFacingDirection(offset);
        if (ready && distance <= AttackRange && attackDelay <= 0f)
        {
            attackDirection = Mathf.Sign(offset);
            if (attackDirection == 0f)
            {
                attackDirection = 1f;
            }

            EnterState(RobotState.Attack);
            StopMoving();
            return;
        }

        EnterState(RobotState.Move);
        float velocity = 0f;
        if (Mathf.Abs(offset) > StopDistance)
        {
            velocity = Mathf.Sign(offset) * Mathf.Max(0f, MoveSpeed);
        }

        body.linearVelocity = new Vector2(velocity, body.linearVelocity.y);
        if (Mathf.Abs(body.linearVelocity.x) > 0.1f && stepTimer <= 0f)
        {
            GameSfx.PlayAt(GameSfx.Cue.CB007_EnemyStep, body.position);
            stepTimer = 0.32f;
        }
    }

    private void FixedUpdate()
    {
        if (pendingExcludeRestore)
        {
            excludeRestoreTimer += Time.fixedDeltaTime;
            TryRestoreRobotContacts();
        }

        if (HitStopController.IsActive)
        {
            return;
        }

        if (!health.IsDead && body.position.y < startPosition.y - 40f)
        {
            health.TakeDamage(health.CurrentHealth, DamageSource.Environment);
            return;
        }

        if (state == RobotState.Hit)
        {
            body.linearVelocity = new Vector2(hitKnockbackVelocity, body.linearVelocity.y);
            hitKnockbackVelocity = Mathf.MoveTowards(hitKnockbackVelocity, 0f,
                Mathf.Max(0f, HitKnockbackDeceleration) * Time.fixedDeltaTime);
        }

        if (state == RobotState.Die || state == RobotState.Flying || body.linearVelocity.x == 0f)
        {
            return;
        }

        GetPatrolLimits(out float minimum, out float maximum);
        float velocity = body.linearVelocity.x;
        float distance = maximum - body.position.x;
        if (velocity < 0f)
        {
            distance = body.position.x - minimum;
        }

        float allowedSpeed = Mathf.Max(0f, distance) / Time.fixedDeltaTime;
        velocity = Mathf.Sign(velocity) * Mathf.Min(Mathf.Abs(velocity), allowedSpeed);
        body.linearVelocity = new Vector2(velocity, body.linearVelocity.y);
    }

    private void GetPatrolLimits(out float minimum, out float maximum)
    {
        minimum = startPosition.x - DetectionRange;
        maximum = startPosition.x + DetectionRange;
        if (MovementArea != null)
        {
            minimum = MovementArea.bounds.min.x;
            maximum = MovementArea.bounds.max.x;
        }

        float margin = Mathf.Min(Mathf.Max(0f, BoundaryMargin), (maximum - minimum) * 0.5f);
        minimum += margin;
        maximum -= margin;
    }

    private void ResumeTracking(bool detected, bool ready)
    {
        if (!detected)
        {
            EnterState(RobotState.Idle);
        }
        else if (!ready)
        {
            EnterState(RobotState.Alert);
        }
        else
        {
            EnterState(RobotState.Move);
        }
    }

    /// <summary>
    /// 휘두르기를 시작한 방향의 살아 있는 플레이어에게 한 번만 피해를 준다.
    /// </summary>
    private void TryHitPlayer()
    {
        if (hasHit)
        {
            return;
        }

        Vector2 offset = (Vector2)player.position - body.position;
        if (offset.magnitude > AttackRange || offset.x * attackDirection < 0f)
        {
            return;
        }

        hasHit = true;
        GameSfx.Play(GameSfx.Cue.CB009_EnemyAttackHit);
        playerHealth.TakeDamage(AttackDamage, DamageSource.Enemy, knockbackDirection: attackDirection);
    }

    private void OnDamaged(DamageSource source)
    {
        if (health.IsDead)
        {
            return;
        }

        if (state != RobotState.Flying)
        {
            StopMoving();
            EnterState(RobotState.Hit);
            if (source == DamageSource.Player && player != null)
            {
                float direction = body.position.x - player.position.x;
                if (Mathf.Abs(direction) < 0.01f)
                {
                    direction = 1f;
                    if (spriteRenderer != null && spriteRenderer.flipX)
                    {
                        direction = -1f;
                    }
                }

                hitKnockbackVelocity = Mathf.Sign(direction) * Mathf.Max(0f, HitKnockbackSpeed);
            }
        }
    }

    /// <summary>
    /// 운반대 충돌 직후에는 위치를 유지하고 히트스탑이 끝나면 비행을 시작한다.
    /// </summary>
    public void Launch(Vector2 velocity, float floorHeight)
    {
        if (health.IsDead)
        {
            return;
        }

        launchVelocity = velocity;
        launchFloor = floorHeight;
        flightRemaining = Mathf.Max(0f, FlightDuration);
        flightPending = true;
        ExcludeRobotContacts();
        body.gravityScale = 0f;
        body.linearVelocity = Vector2.zero;
        EnterState(RobotState.Flying);
    }

    private void UpdateFlight()
    {
        if (flightPending)
        {
            flightPending = false;
            body.gravityScale = Mathf.Max(0f, FlightGravity) / Mathf.Max(0.001f, Mathf.Abs(Physics2D.gravity.y));
            body.linearVelocity = launchVelocity;
        }

        flightRemaining -= Time.deltaTime;
        if (body.position.y < launchFloor - Mathf.Max(0f, FallKillDistance))
        {
            health.TakeDamage(health.CurrentHealth, DamageSource.Environment);
            return;
        }

        if (flightRemaining <= 0f && HasLanded())
        {
            GameSfx.PlayAt(GameSfx.Cue.CB011_EnemyDown, body.position, 0.6f);
            body.gravityScale = originalGravity;
            excludeRestoreTimer = 0f;
            TryRestoreRobotContacts();
            StopMoving();
            attackDelay = Mathf.Max(attackDelay, FlightAttackDelay);
            ResumeTracking(CanDetectPlayer(), awareness.IsReady);
        }
    }

    private void ExcludeRobotContacts()
    {
        pendingExcludeRestore = false;
        excludeRestoreTimer = 0f;
        body.excludeLayers = originalExcludeLayers | (1 << gameObject.layer);
    }

    private void TryRestoreRobotContacts()
    {
        if (excludeRestoreTimer >= 1f || Mathf.Approximately(excludeRestoreTimer, 1f))
        {
            RestoreExcludedLayers();
            return;
        }

        // 착지한 몸체가 다른 로봇 안에 있으면 물리 엔진이 강제로 밀어내지 않도록 기다린다.
        ContactFilter2D filter = new();
        filter.SetLayerMask(1 << gameObject.layer);
        filter.useTriggers = false;
        foreach (Collider2D part in childColliders)
        {
            if (part == null || !part.isActiveAndEnabled || part.isTrigger || part.attachedRigidbody != body)
            {
                continue;
            }

            int count = part.Overlap(filter, flightOverlaps);
            for (int i = 0; i < count; i++)
            {
                Rigidbody2D other = flightOverlaps[i].attachedRigidbody;
                if (other != null && other != body && other.TryGetComponent(out RobotEnemy robot)
                    && !robot.health.IsDead)
                {
                    pendingExcludeRestore = true;
                    return;
                }
            }
        }

        RestoreExcludedLayers();
    }

    private void RestoreExcludedLayers()
    {
        pendingExcludeRestore = false;
        excludeRestoreTimer = 0f;
        if (body != null)
        {
            body.excludeLayers = originalExcludeLayers;
        }
    }

    private bool HasLanded()
    {
        if (body.linearVelocity.y > 0.1f)
        {
            return false;
        }

        int count = body.GetContacts(flightContacts);
        for (int i = 0; i < count; i++)
        {
            if (flightContacts[i].normal.y > 0.5f)
            {
                return true;
            }
        }

        return false;
    }

    private void Die()
    {
        GameSfx.PlayAt(GameSfx.Cue.CB011_EnemyDown, body.position);
        body.linearVelocity = Vector2.zero;
        body.simulated = false;
        RestoreExcludedLayers();
        if (childColliders != null)
        {
            for (int i = 0; i < childColliders.Length; i++)
            {
                if (childColliders[i] != null)
                {
                    childColliders[i].enabled = false;
                }
            }
        }

        awareness.ResetDetection();
        EnterState(RobotState.Die);
    }

    private void RestoreState()
    {
        RestoreExcludedLayers();
        flightPending = false;
        flightRemaining = 0f;
        attackDelay = 0f;
        wasEnabled = gameObject.activeInHierarchy;
        savedVelocity = Vector2.zero;
        body.gravityScale = originalGravity;
        body.simulated = !health.IsDead;
        body.linearVelocity = Vector2.zero;
        if (childColliders != null)
        {
            for (int i = 0; i < childColliders.Length; i++)
            {
                if (childColliders[i] != null)
                {
                    childColliders[i].enabled = !health.IsDead;
                }
            }
        }

        awareness.ResetDetection();
        if (health.IsDead)
        {
            gameObject.SetActive(false);
        }
        else
        {
            state = (RobotState)(-1);
            EnterState(RobotState.Idle);
        }
    }

    private void StopMoving()
    {
        hitKnockbackVelocity = 0f;
        body.linearVelocity = new Vector2(0f, body.linearVelocity.y);
    }

    private void EnterState(RobotState next)
    {
        if (state == next && next != RobotState.Hit)
        {
            return;
        }

        state = next;
        if (next != RobotState.Hit)
        {
            hitKnockbackVelocity = 0f;
        }

        int animation = idleStateHash;
        if (next == RobotState.Move)
        {
            animation = runStateHash;
        }
        else if (next == RobotState.Attack)
        {
            remaining = Mathf.Max(0f, AttackDuration);
            hasHit = false;
            attackSwingPlayed = false;
            animation = attackStateHash;
        }
        else if (next == RobotState.Hit)
        {
            remaining = Mathf.Max(0f, HitDuration);
            animation = hitStateHash;
        }
        else if (next == RobotState.Recover)
        {
            remaining = Mathf.Max(0f, RecoverDuration);
            StopMoving();
        }
        else if (next == RobotState.Die)
        {
            remaining = GetDeathDuration();
            animation = dieStateHash;
        }
        else if (next == RobotState.Flying)
        {
            animation = hitStateHash;
        }

        if (animator != null)
        {
            animator.speed = 1f;
            if (next == RobotState.Attack && AttackDuration > 0f && attackClipLength > 0f)
            {
                animator.speed = attackClipLength / AttackDuration;
            }

            if (!animator.HasState(0, animation))
            {
                animation = idleStateHash;
            }

            animator.Play(animation, 0, 0f);
        }
    }

    private float GetDeathDuration()
    {
        if (deathClipLength > 0f)
        {
            return deathClipLength;
        }

        return Mathf.Max(0.01f, DeathDuration);
    }

    private void SetFacingDirection(float direction)
    {
        if (spriteRenderer != null && Mathf.Abs(direction) > 0.01f)
        {
            spriteRenderer.flipX = direction > 0f;
        }
    }

    private void OnDestroy()
    {
        if (health == null)
        {
            return;
        }

        health.Damaged -= OnDamaged;
        health.Died -= Die;
        health.Restored -= RestoreState;
    }
}
