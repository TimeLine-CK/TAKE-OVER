using UnityEngine;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
[DefaultExecutionOrder(100)]
public sealed class RollingCarrier : Interactable
{
    private const float StepHeight = 0.08f;
    private const float StepClearance = 0.02f;
    private const float SeamProbeOffset = 0.05f;
    private const float PlatformSupportPenetration = 0.2f;
    private const int SupportSamples = 32;
    private const float SupportHeightTolerance = 0.04f;

    [SerializeField] private float hitSpeed = 2.5f; // 검에 맞았을 때의 이동 속도
    [SerializeField] private float deceleration = 0.8f; // 초당 감속량
    [SerializeField, Min(0f)] private float pushSpeed = 1.5f; // 몸으로 밀 때의 이동 속도
    [SerializeField] private LayerMask obstacleMask; // 운반대를 멈추는 지형과 전용 턱
    [Min(0f)] public float LaunchThreshold = 1.5f;
    [Min(0)] public int CollisionDamage = 18;
    public Vector2 LaunchSpeedRange = new(16f, 22f);
    public float LaunchVerticalSpeed = 9f;
    [Min(0f)] public float ControlReach = 0.5f; // 옆에서 손잡이를 잡을 수 있는 거리
    private Rigidbody2D body;
    private BoxCollider2D bodyCollider;
    private PlayerInputReader playerInput;
    private Collider2D playerCollider;
    private Health playerHealth;
    private PlayerInteractor controller;
    private float speed;
    private bool isFreeRolling;
    private float supportVelocityX;
    private Rigidbody2D lastSupportBody;
    private double lastSupportStep = double.NegativeInfinity;
    private double scheduledMoveTime = -1d;
    private float scheduledMoveX;
    private float rollSpeed;
    private bool wasFreeRolling;
    private Vector2 spawnPosition;
    private float spawnRotation;
    private readonly Collider2D[] platformRiders = new Collider2D[16];

    internal void MoveWithPlatform(Vector2 movement, Rigidbody2D platform)
    {
        if (!platform.TryGetComponent(out Collider2D surface)
            || !HasSupportWidth(surface, 0f, surface.bounds.max.y))
        {
            return;
        }

        if (Mathf.Abs(movement.y) < 0.001f && HasStaticSupport(platform))
        {
            return;
        }

        platformMoved = true;
        lastSupportBody = platform;
        lastSupportStep = Time.fixedTimeAsDouble;
        supportVelocityX = Time.fixedDeltaTime > 0f ? movement.x / Time.fixedDeltaTime : 0f;
        if (controller == null && isFreeRolling)
        {
            // 타격 후 수평 이동은 월드 속도로 계산하므로 발판은 높이만 맞춘다.
            movement.x = 0f;
        }

        movement = LimitFallAgainstCharacters(movement);
        MovingPlatform.MoveRiders(bodyCollider, body, movement, Vector2.zero, platformRiders);
        body.position += movement;
        verticalSpeed = 0f;
    }

    private float verticalSpeed;
    private bool platformMoved;
    private readonly RaycastHit2D[] hits = new RaycastHit2D[16];
    private readonly RaycastHit2D[] supportHits = new RaycastHit2D[16];
    private readonly Collider2D[] supportSurfaces = new Collider2D[32];
    private readonly Collider2D[] riders = new Collider2D[16];
    private readonly HashSet<RobotEnemy> struckRobots = new();
    private readonly List<Collider2D> ignoredRobotColliders = new();

    internal MovingPlatform FindStartPlatform(Rigidbody2D cartBody)
    {
        Bounds bounds = GetComponent<BoxCollider2D>().bounds;
        ContactFilter2D filter = new();
        filter.SetLayerMask(obstacleMask);
        filter.useTriggers = false;
        Vector2 origin = new(bounds.center.x, bounds.min.y + PlatformSupportPenetration);
        int count = Physics2D.Raycast(origin, Vector2.down, filter, hits, PlatformSupportPenetration + 0.06f);
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = hits[i];
            if (hit.rigidbody == cartBody || hit.normal.y <= 0.5f || hit.fraction == 0f)
            {
                continue;
            }

            return hit.rigidbody != null ? hit.rigidbody.GetComponent<MovingPlatform>() : null;
        }

        return null;
    }

    private bool HasStaticSupport(Rigidbody2D platform)
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(obstacleMask);
        filter.useTriggers = false;
        float bottom = bodyCollider.bounds.min.y;
        int count = bodyCollider.Cast(Vector2.down, filter, hits, 0.06f);
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = hits[i];
            if (hit.normal.y > 0.5f && hit.rigidbody != platform
                && (hit.rigidbody == null || hit.rigidbody.bodyType == RigidbodyType2D.Static)
                && SampleSupport(filter, 0f, bottom - hit.distance, null, true, out _, out _) >= SupportSamples / 2)
            {
                return true;
            }
        }

        return false;
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<BoxCollider2D>();
        spawnPosition = body.position;
        spawnRotation = body.rotation;
        body.bodyType = RigidbodyType2D.Kinematic;
        body.useFullKinematicContacts = true;
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            playerInput = player.GetComponent<PlayerInputReader>();
            playerCollider = player.GetComponent<Collider2D>();
            playerHealth = player.GetComponent<Health>();
        }
    }

    /// <summary>
    /// 공격자와 카트가 같은 이동 발판 위에 있을 때만 발판 속도를 더한다.
    /// </summary>
    public void Hit(Vector2 direction, float frameVelocityX = 0f, Rigidbody2D hitterSupport = null)
    {
        if (Mathf.Abs(direction.x) < 0.01f || IsStanding())
        {
            return;
        }

        if (controller != null)
        {
            controller.StopInteraction();
        }

        bool sameMovingPlatform = hitterSupport != null && hitterSupport == lastSupportBody
            && Time.fixedTimeAsDouble - lastSupportStep <= Time.fixedDeltaTime * 1.5;
        float nextSpeed = Mathf.Sign(direction.x) * Mathf.Max(0f, hitSpeed)
            + (sameMovingPlatform ? frameVelocityX : 0f);
        if (!isFreeRolling || Mathf.Abs(speed) < 0.001f || Mathf.Sign(speed) != Mathf.Sign(nextSpeed))
        {
            struckRobots.Clear();
        }

        speed = nextSpeed;
        isFreeRolling = true;
    }

    private void StopRolling()
    {
        speed = 0f;
        isFreeRolling = false;
        supportVelocityX = 0f;
    }

    private void ResetRollingState()
    {
        StopRolling();
        wasFreeRolling = false;
        lastSupportBody = null;
        lastSupportStep = double.NegativeInfinity;
    }

    public override bool CanInteractWith(PlayerInteractor player, TimeFlag flag)
    {
        return base.CanInteractWith(player, flag) && CanControl(player);
    }

    public override string GetPrompt(TimeFlag flag)
    {
        return "F - 카트 조작 / 점프·F - 놓기";
    }

    public override void Interact(PlayerInteractor player)
    {
        player.BeginCarrierControl(this);
    }

    public bool IsStanding(PlayerInteractor player)
    {
        return player != null && IsStanding() && player.gameObject == playerCollider.gameObject;
    }

    private bool IsStanding()
    {
        if (playerCollider == null || !playerCollider.isActiveAndEnabled)
        {
            return false;
        }

        Bounds cart = bodyCollider.bounds;
        Bounds actor = playerCollider.bounds;
        float gap = actor.min.y - cart.max.y;
        return gap >= -0.08f && gap <= 0.15f
            && actor.max.x > cart.min.x + 0.02f && actor.min.x < cart.max.x - 0.02f;
    }

    public bool CanControl(PlayerInteractor player)
    {
        if (!isActiveAndEnabled || player == null || playerInput == null
            || player.gameObject != playerInput.gameObject || !playerInput.isActiveAndEnabled
            || playerCollider == null || !playerCollider.enabled
            || (playerHealth != null && playerHealth.IsDead) || IsStanding(player))
        {
            return false;
        }

        Rigidbody2D actorBody = playerCollider.attachedRigidbody;
        PlayerMotor motor = player.GetComponent<PlayerMotor>();
        if (actorBody == null || actorBody.linearVelocity.y > 0.5f || (motor != null && !motor.IsGrounded))
        {
            return false;
        }

        Bounds cart = bodyCollider.bounds;
        Bounds actor = playerCollider.bounds;
        float verticalOverlap = Mathf.Min(cart.max.y, actor.max.y) - Mathf.Max(cart.min.y, actor.min.y);
        float gap = cart.min.x - actor.max.x;
        if (actor.center.x > cart.center.x)
        {
            gap = actor.min.x - cart.max.x;
        }

        return verticalOverlap > 0.1f && gap >= -0.08f && gap <= Mathf.Max(0f, ControlReach);
    }

    public bool BeginControl(PlayerInteractor player)
    {
        if (!CanControl(player))
        {
            return false;
        }

        controller = player;
        ResetRollingState();
        return true;
    }

    public void EndControl(PlayerInteractor player)
    {
        if (controller != player)
        {
            return;
        }

        controller = null;
        StopRolling();
    }

    private void OnDisable()
    {
        ResetRollingState();
        scheduledMoveTime = -1d;
        platformMoved = false;
        rollSpeed = 0f;
        if (controller != null)
        {
            controller.StopInteraction();
        }

        RestoreRobotContacts(true);
    }

    public void RestoreState()
    {
        if (controller != null)
        {
            controller.StopInteraction();
        }

        ResetRollingState();
        scheduledMoveTime = -1d;
        verticalSpeed = 0f;
        rollSpeed = 0f;
        platformMoved = false;
        struckRobots.Clear();
        RestoreRobotContacts(true);
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
        }
    }

    /// <summary>
    /// 지형에 맞춰 이동과 낙하를 처리하고 접촉한 적과 탑승자를 이동한다.
    /// </summary>
    private void FixedUpdate()
    {
        RestoreRobotContacts(false);
        if (controller != null && !controller.IsControllingCarrier)
        {
            controller.StopInteraction();
        }

        if (body.position.y < spawnPosition.y - 40f)
        {
            RestoreState();
            body.position = spawnPosition;
            body.rotation = spawnRotation;
            return;
        }

        if (!platformMoved)
        {
            supportVelocityX = 0f;
        }

        float impactSpeed = speed;
        float movementSpeed = speed;
        if (controller != null)
        {
            StopRolling();
            impactSpeed = 0f;
            movementSpeed = Mathf.Clamp(playerInput.Move.x, -1f, 1f) * Mathf.Max(0f, pushSpeed);
        }
        else if (!isFreeRolling)
        {
            movementSpeed = GetPushSpeed();
        }

        float distance = movementSpeed * Time.fixedDeltaTime;
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(obstacleMask);
        filter.useTriggers = false;
        distance = LimitHorizontalDistance(distance, filter, out float stepLift);

        if (controller != null)
        {
            distance = LimitControlledDistance(distance, filter);
        }

        verticalSpeed += Physics2D.gravity.y * body.gravityScale * Time.fixedDeltaTime;
        float fallDistance = verticalSpeed * Time.fixedDeltaTime;
        int count;
        if (stepLift > 0f && distance != 0f)
        {
            fallDistance = stepLift;
            verticalSpeed = 0f;
        }
        else
        {
            if (ResolveFall(filter, ref distance, ref fallDistance))
            {
                if (verticalSpeed < -4f && IsStanding())
                {
                    GameSfx.PlayAt(GameSfx.Cue.CT012_LoadedCartLand, body.position);
                }

                verticalSpeed = 0f;
            }

            if (RecoverPlatformSupport(filter, distance, ref fallDistance))
            {
                verticalSpeed = 0f;
            }
        }

        Vector2 movement = LimitFallAgainstCharacters(new Vector2(distance, fallDistance));

        Bounds bounds = bodyCollider.bounds;
        filter = ContactFilter2D.noFilter;
        filter.useTriggers = false;
        Vector2 riderCenter = new Vector2(bounds.center.x, bounds.max.y + 0.07f);
        count = Physics2D.OverlapBox(riderCenter, new Vector2(bounds.size.x - 0.04f, 0.18f), 0f, filter, riders);
        for (int index = 0; index < count; index++)
        {
            Rigidbody2D rider = riders[index].attachedRigidbody;
            if (rider == null || rider == body || rider.linearVelocity.y > 0.5f
                || rider.GetComponent<MovingPlatform>() != null)
            {
                continue;
            }

            if (riders[index].bounds.min.y < bounds.max.y - 0.08f)
            {
                continue;
            }

            RobotEnemy ridingRobot = rider.GetComponent<RobotEnemy>();
            if (ridingRobot != null && ridingRobot.IsFlying)
            {
                continue;
            }

            bool duplicate = false;
            for (int prior = 0; prior < index; prior++)
            {
                if (riders[prior].attachedRigidbody == rider)
                {
                    duplicate = true;
                }
            }

            if (!duplicate)
            {
                rider.position += movement;
            }
        }

        Vector2 frontCenter = new Vector2(bounds.center.x + Mathf.Sign(impactSpeed)
            * (bounds.extents.x + Mathf.Abs(distance) * 0.5f + 0.1f), bounds.center.y);
        count = Physics2D.OverlapBox(frontCenter, new Vector2(0.35f + Mathf.Abs(distance), bounds.size.y), 0f, filter, riders);
        for (int index = 0; index < count; index++)
        {
            RobotEnemy robot = riders[index].GetComponentInParent<RobotEnemy>();
            if (robot == null || Mathf.Abs(impactSpeed) < LaunchThreshold || distance == 0f)
            {
                continue;
            }

            StrikeRobot(robot, impactSpeed, riders[index].bounds.min.y);
        }

        if (controller != null && playerCollider.attachedRigidbody != null)
        {
            playerCollider.attachedRigidbody.position += new Vector2(movement.x, 0f);
        }

        scheduledMoveTime = Time.fixedTimeAsDouble;
        scheduledMoveX = movement.x;
        body.MovePosition(body.position + movement);
        bool resumedPlatformCarry = false;
        if (isFreeRolling)
        {
            float targetSpeed = platformMoved ? supportVelocityX : 0f;
            speed = Mathf.MoveTowards(speed, targetSpeed, Mathf.Max(0f, deceleration) * Time.fixedDeltaTime);
            if (Mathf.Abs(speed - targetSpeed) <= 0.001f)
            {
                resumedPlatformCarry = platformMoved && Mathf.Abs(supportVelocityX) > 0.05f;
                StopRolling();
            }
        }

        rollSpeed = Mathf.Abs(movement.x) / Time.fixedDeltaTime;
        if (controller == null && Mathf.Abs(impactSpeed) > 0.3f && rollSpeed > 0.05f)
        {
            wasFreeRolling = true;
        }

        if (wasFreeRolling && !isFreeRolling)
        {
            if (!resumedPlatformCarry)
            {
                GameSfx.PlayAt(GameSfx.Cue.CT003_PushStop, body.position);
            }

            wasFreeRolling = false;
        }

        if (!platformMoved && !isFreeRolling && fallDistance == 0f && movement == Vector2.zero)
        {
            struckRobots.Clear();
        }

        platformMoved = false;
    }

    private void LateUpdate()
    {
        if (rollSpeed > 0.05f)
        {
            float intensity = Mathf.Clamp01(rollSpeed / Mathf.Max(0.05f, Mathf.Max(hitSpeed, pushSpeed)));
            GameSfx.Loop(this, GameSfx.Cue.CT002_Push, body.position,
                Mathf.Lerp(0.25f, 1f, intensity), Mathf.Lerp(0.9f, 1.1f, intensity));
        }
    }

    private bool StrikeRobot(RobotEnemy robot, float impactSpeed, float floor)
    {
        Health health = robot.GetComponent<Health>();
        if (health == null || health.IsDead || !struckRobots.Add(robot))
        {
            return false;
        }

        GameSfx.PlayAt(GameSfx.Cue.CB002_RobotHit, robot.transform.position);
        health.TakeDamage(Mathf.Min(Mathf.Max(0, CollisionDamage), health.CurrentHealth - 1), DamageSource.Environment);
        float horizontalSpeed = Mathf.Sign(impactSpeed) * Mathf.Clamp(Mathf.Abs(impactSpeed),
            Mathf.Min(LaunchSpeedRange.x, LaunchSpeedRange.y), Mathf.Max(LaunchSpeedRange.x, LaunchSpeedRange.y));
        robot.Launch(new Vector2(horizontalSpeed, LaunchVerticalSpeed), floor);
        HitStopController.Request(HitStopType.Strong);
        return true;
    }

    private void IgnoreRobotContacts(RobotEnemy robot)
    {
        foreach (Collider2D collider in robot.GetComponentsInChildren<Collider2D>())
        {
            if (!collider.isActiveAndEnabled || collider.isTrigger || Physics2D.GetIgnoreCollision(bodyCollider, collider))
            {
                continue;
            }

            Physics2D.IgnoreCollision(bodyCollider, collider);
            ignoredRobotColliders.Add(collider);
        }
    }

    private void RestoreRobotContacts(bool force)
    {
        if (ignoredRobotColliders.Count == 0)
        {
            return;
        }

        Bounds cart = bodyCollider.bounds;
        cart.Expand(2f * (StepClearance + Physics2D.defaultContactOffset));
        for (int i = ignoredRobotColliders.Count - 1; i >= 0; i--)
        {
            Collider2D collider = ignoredRobotColliders[i];
            if (collider != null && collider.isActiveAndEnabled && bodyCollider.isActiveAndEnabled)
            {
                if (!force && cart.Intersects(collider.bounds))
                {
                    continue;
                }

                Physics2D.IgnoreCollision(bodyCollider, collider, false);
            }

            ignoredRobotColliders.RemoveAt(i);
        }
    }

    private float LimitHorizontalDistance(float distance, ContactFilter2D filter, out float lift)
    {
        lift = 0f;
        if (distance == 0f)
        {
            return 0f;
        }

        float direction = Mathf.Sign(distance);
        float requested = Mathf.Abs(distance);
        float wallLimit = requested;
        float stepLimit = requested;
        float stepLift = 0f;
        float bottom = bodyCollider.bounds.min.y;
        int stopperLayer = LayerMask.NameToLayer("CarrierStop");
        int count = bodyCollider.Cast(Vector2.right * direction, filter, hits, requested + StepClearance);
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = hits[i];
            if (hit.normal.y >= 0.5f || hit.normal.x * direction >= 0f)
            {
                continue;
            }

            float allowed = Mathf.Max(0f, hit.distance - StepClearance);
            if (allowed >= requested)
            {
                continue;
            }

            float rise = hit.collider.bounds.max.y - bottom;
            if (rise >= 0f && rise <= StepHeight && hit.collider.gameObject.layer != stopperLayer)
            {
                stepLimit = Mathf.Min(stepLimit, allowed);
                stepLift = Mathf.Max(stepLift, rise + StepClearance);
            }
            else
            {
                wallLimit = Mathf.Min(wallLimit, allowed);
            }
        }

        // 다른 카트는 턱이나 발판으로 쓰지 않고 수평 이동만 막는다.
        wallLimit = LimitDistanceToCarriers(direction, wallLimit);
        float limit = Mathf.Min(wallLimit, stepLimit);
        if (wallLimit > stepLimit && HasStepClearance(direction, wallLimit, stepLift, filter))
        {
            limit = wallLimit;
            lift = stepLift;
        }

        if (limit < requested)
        {
            StopRolling();
        }

        return direction * limit;
    }

    private float LimitDistanceToCarriers(float direction, float wallLimit)
    {
        ContactFilter2D filter = new();
        filter.SetLayerMask(1 << gameObject.layer);
        filter.useTriggers = false;
        // MovePosition은 물리 계산 때 반영되므로 이번 스텝에 마주 오는 카트까지 검사한다.
        float probeDistance = wallLimit + StepClearance + Physics2D.maxTranslationSpeed * Time.fixedDeltaTime;
        int count = bodyCollider.Cast(Vector2.right * direction, filter, hits, probeDistance);
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = hits[i];
            if (hit.normal.y >= 0.5f || hit.rigidbody == null || hit.rigidbody == body
                || !hit.rigidbody.TryGetComponent(out RollingCarrier other))
            {
                continue;
            }

            // 이미 겹쳤다면 상대 중심에서 멀어지는 방향으로는 빠져나갈 수 있다.
            if (hit.distance <= 0.0001f
                && (hit.collider.bounds.center.x - bodyCollider.bounds.center.x) * direction <= 0f)
            {
                continue;
            }

            float gap = hit.distance;
            if (other.scheduledMoveTime == Time.fixedTimeAsDouble)
            {
                gap += Mathf.Min(0f, other.scheduledMoveX * direction);
            }

            wallLimit = Mathf.Min(wallLimit, Mathf.Max(0f, gap - StepClearance));
        }

        return wallLimit;
    }

    private bool HasStepClearance(float direction, float distance, float lift, ContactFilter2D filter)
    {
        Bounds bounds = bodyCollider.bounds;
        Vector2 overhead = new(bounds.center.x, bounds.max.y + lift * 0.5f);
        int count = Physics2D.OverlapBox(overhead, new Vector2(bounds.size.x, lift), 0f, filter, supportSurfaces);
        for (int i = 0; i < count; i++)
        {
            if (supportSurfaces[i].attachedRigidbody != body)
            {
                return false;
            }
        }

        Vector2 raisedCenter = (Vector2)bounds.center + Vector2.up * lift;
        count = Physics2D.BoxCast(raisedCenter, bounds.size, 0f, Vector2.right * direction, filter, hits, distance);
        for (int i = 0; i < count; i++)
        {
            if (hits[i].rigidbody != body)
            {
                return false;
            }
        }

        return true;
    }

    private bool HasSupportWidth(Collider2D surface, float horizontalOffset, float top)
    {
        ContactFilter2D filter = new();
        filter.SetLayerMask(obstacleMask);
        filter.useTriggers = false;
        return SampleSupport(filter, horizontalOffset, top, surface, false, out _, out _) >= SupportSamples / 2;
    }

    private int SampleSupport(ContactFilter2D filter, float horizontalOffset, float top,
        Collider2D surface, bool staticOnly, out Vector2 span, out float balance)
    {
        Bounds cart = bodyCollider.bounds;
        float center = cart.center.x + horizontalOffset;
        float width = cart.size.x / SupportSamples;
        span = new Vector2(float.PositiveInfinity, float.NegativeInfinity);
        balance = 0f;
        int supported = 0;

        // shortcut: 폭을 32등분해 측정한다. 한 구간보다 좁은 지형을 판별해야 하면 샘플 수를 늘린다.
        for (int i = 0; i < SupportSamples; i++)
        {
            float x = cart.min.x + horizontalOffset + (i + 0.5f) * width;
            Vector2 origin = new(x, top + SupportHeightTolerance);
            int count = Physics2D.Raycast(origin, Vector2.down, filter, supportHits, 2f * SupportHeightTolerance);
            for (int j = 0; j < count; j++)
            {
                RaycastHit2D hit = supportHits[j];
                if (hit.rigidbody == body || hit.fraction == 0f || hit.normal.y <= 0.5f
                    || (surface != null && hit.collider != surface)
                    || (staticOnly && hit.rigidbody != null && hit.rigidbody.bodyType != RigidbodyType2D.Static)
                    || IsBelowPlatformTop(hit.collider, cart.min.y))
                {
                    continue;
                }

                supported++;
                span.x = Mathf.Min(span.x, x);
                span.y = x;
                balance += x - center;
                break;
            }
        }

        return supported;
    }

    private bool ResolveFall(ContactFilter2D filter, ref float distance, ref float fallDistance)
    {
        if (fallDistance >= 0f)
        {
            return false;
        }

        Bounds cart = bodyCollider.bounds;
        Vector2 origin = (Vector2)cart.center + new Vector2(distance, StepHeight);
        int count = Physics2D.BoxCast(origin, cart.size, 0f, Vector2.down, filter, hits,
            StepHeight - fallDistance + StepClearance);
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = hits[i];
            if (hit.rigidbody == body || hit.fraction == 0f || hit.normal.y <= 0.5f
                || IsBelowPlatformTop(hit.collider, cart.min.y))
            {
                continue;
            }

            float top = cart.min.y + StepHeight - hit.distance;
            int supported = SampleSupport(filter, distance, top, null, false, out Vector2 span, out float balance);
            if (supported >= SupportSamples / 2)
            {
                fallDistance = Mathf.Min(0f, top + StepClearance - cart.min.y);
                return true;
            }

            if (supported > 0)
            {
                ResolveUnsupportedEdge(filter, hit.collider, cart, top, span, balance, ref distance, ref fallDistance);
                return true;
            }
        }

        return false;
    }

    private void ResolveUnsupportedEdge(ContactFilter2D filter, Collider2D edge, Bounds cart, float top,
        Vector2 span, float balance, ref float distance, ref float fallDistance)
    {
        float sampleRadius = cart.extents.x / SupportSamples;
        float exit = balance > 0f || (balance == 0f && distance < 0f)
            ? span.x - cart.max.x - sampleRadius
            : span.y - cart.min.x + sampleRadius;

        float exitBottom = top + StepClearance;
        fallDistance = exitBottom - cart.min.y;
        Vector2 exitCenter = (Vector2)cart.center + new Vector2(exit, fallDistance);
        int blocked = Physics2D.OverlapBox(exitCenter, cart.size - Vector3.one * StepClearance,
            0f, filter, supportSurfaces);
        for (int i = 0; i < blocked; i++)
        {
            if (supportSurfaces[i].attachedRigidbody != body && !IsBelowPlatformTop(supportSurfaces[i], exitBottom))
            {
                return;
            }
        }

        int collisions = bodyCollider.Cast(Vector2.right * Mathf.Sign(exit), filter, hits, Mathf.Abs(exit));
        for (int i = 0; i < collisions; i++)
        {
            if (hits[i].collider != edge && hits[i].normal.x * exit < -0.01f && hits[i].normal.y < 0.5f
                && !IsBelowPlatformTop(hits[i].collider, exitBottom))
            {
                return;
            }
        }

        // 가장자리에서 밀려나는 방향과 거리는 앞서 검사한 입력 이동량과 다를 수 있다.
        float direction = Mathf.Sign(exit);
        float requested = Mathf.Min(Mathf.Abs(exit), Mathf.Max(1.5f, pushSpeed) * Time.fixedDeltaTime);
        float limit = LimitDistanceToCarriers(direction, requested);
        if (limit < requested)
        {
            StopRolling();
        }

        distance = direction * limit;
    }

    private bool RecoverPlatformSupport(ContactFilter2D filter, float distance, ref float fallDistance)
    {
        Bounds bounds = bodyCollider.bounds;
        float width = Mathf.Max(0.01f, bounds.size.x - 0.04f);
        Vector2 center = new(bounds.center.x, bounds.center.y - 0.01f);
        int count = Physics2D.OverlapBox(center, new Vector2(width, bounds.size.y + 0.02f), 0f, filter, riders);
        for (int i = 0; i < count; i++)
        {
            Collider2D surface = riders[i];
            if (surface == bodyCollider || surface.attachedRigidbody == null
                || !surface.attachedRigidbody.TryGetComponent<MovingPlatform>(out _))
            {
                continue;
            }

            float top = surface.bounds.max.y;
            float gap = bounds.min.y - top;
            if (gap < -PlatformSupportPenetration || gap > 0.02f || !HasSupportWidth(surface, distance, top))
            {
                continue;
            }

            fallDistance = Mathf.Max(fallDistance, 0.02f - gap);
            return true;
        }

        return false;
    }

    private static bool IsBelowPlatformTop(Collider2D surface, float bottom)
    {
        return bottom - surface.bounds.max.y < -PlatformSupportPenetration
            && surface.attachedRigidbody != null && surface.attachedRigidbody.TryGetComponent<MovingPlatform>(out _);
    }

    /// <summary>
    /// 낙하 경로의 캐릭터 앞에서 멈춰 바닥이나 발판 안으로 밀어 넣지 않는다.
    /// </summary>
    private Vector2 LimitFallAgainstCharacters(Vector2 movement)
    {
        if (movement.y >= 0f)
        {
            return movement;
        }

        const float clearance = 0.02f;
        float distance = movement.magnitude;
        float allowed = distance;
        Vector2 direction = movement / distance;
        ContactFilter2D filter = ContactFilter2D.noFilter;
        filter.useTriggers = false;
        Bounds bounds = bodyCollider.bounds;
        Vector2 size = (Vector2)bounds.size + Vector2.one * (clearance * 2f);
        int count = Physics2D.BoxCast(bounds.center, size, 0f, direction, filter, hits, distance);
        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = hits[i];
            Rigidbody2D target = hit.rigidbody;
            if (target != null && target.CompareTag("Player") && hit.normal.y > 0f
                && hit.collider.bounds.center.y < bounds.center.y)
            {
                allowed = Mathf.Min(allowed, hit.distance);
            }
        }

        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = hits[i];
            if (hit.distance > allowed || hit.rigidbody == null || hit.normal.y <= 0f
                || !hit.rigidbody.TryGetComponent(out RobotEnemy robot))
            {
                continue;
            }

            Bounds robotBounds = hit.collider.bounds;
            if (robotBounds.center.y >= bounds.center.y)
            {
                continue;
            }

            float cartCenterX = bounds.center.x + direction.x * hit.distance;
            float launchDirection = robotBounds.center.x >= cartCenterX ? 1f : -1f;
            if (StrikeRobot(robot, launchDirection * -movement.y / Time.fixedDeltaTime, robotBounds.min.y))
            {
                // 로봇을 밀어낸 직후에는 카트가 바닥에 자연스럽게 착지하도록 잠시 충돌을 무시한다.
                IgnoreRobotContacts(robot);
            }
        }

        if (allowed < distance)
        {
            movement *= allowed / distance;
            verticalSpeed = 0f;
        }

        return movement;
    }

    /// <summary>
    /// 조작 중에는 플레이어와 카트 양쪽의 벽과 발판 끝을 확인한다.
    /// </summary>
    private float LimitControlledDistance(float distance, ContactFilter2D filter)
    {
        if (Mathf.Abs(distance) < 0.0001f)
        {
            return 0f;
        }

        float direction = Mathf.Sign(distance);
        int count = playerCollider.Cast(Vector2.right * direction, filter, hits, Mathf.Abs(distance) + 0.02f);
        for (int i = 0; i < count; i++)
        {
            if (hits[i].rigidbody == body || hits[i].normal.x * direction >= -0.01f || hits[i].normal.y >= 0.5f)
            {
                continue;
            }

            distance = direction * Mathf.Min(Mathf.Abs(distance), Mathf.Max(0f, hits[i].distance - 0.02f));
        }

        if (!HasGroundAhead(bodyCollider, distance, filter) || !HasGroundAhead(playerCollider, distance, filter))
        {
            return 0f;
        }

        return distance;
    }

    private bool HasGroundAhead(Collider2D collider, float distance, ContactFilter2D filter)
    {
        Bounds bounds = collider.bounds;
        float x = distance < 0f ? bounds.min.x + SeamProbeOffset : bounds.max.x - SeamProbeOffset;
        Vector2 origin = new(x + distance, bounds.min.y + StepHeight);
        return HasGroundAt(origin, filter)
            || (HasGroundAt(origin - Vector2.right * SeamProbeOffset, filter)
                && HasGroundAt(origin + Vector2.right * SeamProbeOffset, filter));
    }

    private bool HasGroundAt(Vector2 origin, ContactFilter2D filter)
    {
        int count = Physics2D.Raycast(origin, Vector2.down, filter, hits, 0.22f);
        for (int i = 0; i < count; i++)
        {
            if (hits[i].rigidbody != body && hits[i].normal.y > 0.5f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 플레이어가 카트 옆면에 붙어 카트 쪽으로 입력할 때만 미는 속도를 반환한다.
    /// </summary>
    private float GetPushSpeed()
    {
        if (playerInput == null || !playerInput.isActiveAndEnabled
            || playerCollider == null || !playerCollider.enabled || !playerCollider.gameObject.activeInHierarchy
            || (playerHealth != null && playerHealth.IsDead))
        {
            return 0f;
        }

        float input = Mathf.Clamp(playerInput.Move.x, -1f, 1f);
        if (Mathf.Abs(input) <= 0.01f)
        {
            return 0f;
        }

        Bounds cartBounds = bodyCollider.bounds;
        Bounds playerBounds = playerCollider.bounds;
        float verticalOverlap = Mathf.Min(cartBounds.max.y, playerBounds.max.y)
            - Mathf.Max(cartBounds.min.y, playerBounds.min.y);
        if (verticalOverlap <= 0.05f || (cartBounds.center.x - playerBounds.center.x) * input <= 0f)
        {
            return 0f;
        }

        float gap = cartBounds.min.x - playerBounds.max.x;
        if (input < 0f)
        {
            gap = playerBounds.min.x - cartBounds.max.x;
        }

        if (gap < -0.08f || gap > 0.08f)
        {
            return 0f;
        }

        return input * Mathf.Max(0f, pushSpeed);
    }
}
