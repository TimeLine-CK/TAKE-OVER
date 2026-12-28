using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public sealed class MovingPlatform : MonoBehaviour
{
    public Transform StartPoint; // 이동을 시작할 지점
    public Transform EndPoint; // 반대쪽 끝 지점
    public Health PlayerHealth; // 이동 여부를 확인할 플레이어 체력
    [Min(0f)] public float MoveSpeed = 3f; // 초당 이동 거리

    private Rigidbody2D body;
    public bool MovingToEnd => movingToEnd;
    public Vector2 Velocity => previousVelocity;

    private Collider2D bodyCollider;
    private Collider2D playerCollider;
    private TimeShiftController timeShift;
    private Vector2 startPosition;
    private Vector2 endPosition;
    private Vector2 previousVelocity;
    private bool movingToEnd = true;
    private bool isMoving;
    private readonly Collider2D[] riders = new Collider2D[16];

    private struct RiderComponents
    {
        public Rigidbody2D Body;
        public MovingPlatform Platform;
        public FloatingPlatform Floating;
        public PlayerMotor Motor;
        public RollingCarrier Cart;
        public RobotEnemy Robot;
    }

    private static RiderComponents cachedRider;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.useFullKinematicContacts = true;
    }

    private void Start()
    {
        if (PlayerHealth == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                PlayerHealth = player.GetComponent<Health>();
            }
        }

        if (StartPoint == null || EndPoint == null || PlayerHealth == null
            || bodyCollider == null || bodyCollider.isTrigger)
        {
            Debug.LogError("MovingPlatform의 시작점, 종료점, 플레이어 체력과 일반 콜라이더를 확인하세요.", this);
            enabled = false;
            return;
        }

        // 지점이 플랫폼의 자식이어도 이동 범위가 따라 움직이지 않게 좌표를 보관한다.
        startPosition = StartPoint.position;
        endPosition = EndPoint.position;
        timeShift = PlayerHealth.GetComponent<TimeShiftController>();
        playerCollider = PlayerHealth.GetComponent<Collider2D>();
        body.position = startPosition;
    }

    public void RestoreState(bool wasMovingToEnd)
    {
        movingToEnd = wasMovingToEnd;
        isMoving = false;
        previousVelocity = Vector2.zero;
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
        }
    }

    private void FixedUpdate()
    {
        isMoving = false;
        if (PlayerHealth == null || PlayerHealth.IsDead || !PlayerHealth.gameObject.activeInHierarchy
            || Time.timeScale <= 0f
            || (timeShift != null && (!timeShift.IsReady || timeShift.CurrentFlag != TimeFlag.Past)))
        {
            previousVelocity = Vector2.zero;
            body.linearVelocity = Vector2.zero;
            return;
        }

        Vector2 target = startPosition;
        if (movingToEnd)
        {
            target = endPosition;
        }

        Vector2 next = Vector2.MoveTowards(body.position, target, Mathf.Max(0f, MoveSpeed) * Time.fixedDeltaTime);
        Vector2 movement = next - body.position;
        if (movement.y < 0f && BlocksPlayerBelow(movement))
        {
            movingToEnd = !movingToEnd;
            previousVelocity = Vector2.zero;
            body.linearVelocity = Vector2.zero;
            return;
        }

        isMoving = movement.sqrMagnitude > 0f;
        if (isMoving)
        {
            MoveRiders(bodyCollider, body, movement, previousVelocity, riders);
            body.MovePosition(next);
        }
        else
        {
            body.linearVelocity = Vector2.zero;
        }

        previousVelocity = movement / Time.fixedDeltaTime;
        if ((next - target).sqrMagnitude < 0.000001f)
        {
            movingToEnd = !movingToEnd;
        }
    }

    private void LateUpdate()
    {
        if (isMoving)
        {
            GameSfx.Loop(this, GameSfx.Cue.EN008_PlatformMove, body.position);
        }
    }

    /// <summary>
    /// 플랫폼 위에 서 있는 물리 객체를 옮기며 점프해 올라가는 대상은 제외한다.
    /// </summary>
    public static void MoveRiders(Collider2D bodyCollider, Rigidbody2D body, Vector2 movement,
        Vector2 previousVelocity, Collider2D[] riders)
    {
        Bounds bounds = bodyCollider.bounds;
        ContactFilter2D filter = ContactFilter2D.noFilter;
        filter.useTriggers = false;
        float rise = Mathf.Max(0f, movement.y);
        Vector2 center = new(bounds.center.x, bounds.max.y + 0.07f + rise * 0.5f);
        Vector2 size = new(Mathf.Max(0.01f, bounds.size.x - 0.04f), 0.18f + rise);
        int count = Physics2D.OverlapBox(center, size, 0f, filter, riders);
        for (int index = 0; index < count; index++)
        {
            Rigidbody2D rider = riders[index].attachedRigidbody;
            if (rider == null || rider == body || rider.transform.IsChildOf(body.transform))
            {
                continue;
            }

            if (cachedRider.Body != rider)
            {
                cachedRider = new RiderComponents
                {
                    Body = rider
                };
            }
            // 없는 컴포넌트는 다시 조회하여 런타임 추가와 제거를 반영한다.
            if (cachedRider.Platform == null)
            {
                cachedRider.Platform = rider.GetComponent<MovingPlatform>();
            }

            if (cachedRider.Platform != null)
            {
                continue;
            }

            if (cachedRider.Floating == null)
            {
                cachedRider.Floating = rider.GetComponent<FloatingPlatform>();
            }

            if (cachedRider.Floating != null)
            {
                continue;
            }

            if (riders[index].bounds.min.y < bounds.max.y - 0.08f)
            {
                continue;
            }

            if (cachedRider.Motor == null)
            {
                cachedRider.Motor = rider.GetComponent<PlayerMotor>();
            }

            PlayerMotor motor = cachedRider.Motor;
            if (motor != null)
            {
                if (!motor.IsGrounded && rider.linearVelocity.y > 0.5f)
                {
                    continue;
                }
            }
            else
            {
                if (cachedRider.Cart == null)
                {
                    cachedRider.Cart = rider.GetComponent<RollingCarrier>();
                }

                if (cachedRider.Cart == null
                    && rider.linearVelocity.y - Mathf.Max(0f, previousVelocity.y) > 0.5f)
                {
                    continue;
                }
            }

            if (cachedRider.Robot == null)
            {
                cachedRider.Robot = rider.GetComponent<RobotEnemy>();
            }

            RobotEnemy robot = cachedRider.Robot;
            if (robot != null && robot.IsFlying)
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

            if (duplicate)
            {
                continue;
            }

            if (cachedRider.Cart == null)
            {
                cachedRider.Cart = rider.GetComponent<RollingCarrier>();
            }

            RollingCarrier cart = cachedRider.Cart;
            if (cart != null)
            {
                if (body.GetComponent<RollingCarrier>() == null)
                {
                    cart.MoveWithPlatform(movement, body);
                }
            }
            else
            {
                rider.position += movement;
            }
        }
    }

    private bool BlocksPlayerBelow(Vector2 movement)
    {
        if (playerCollider == null)
        {
            playerCollider = PlayerHealth.GetComponent<Collider2D>();
        }

        if (playerCollider == null || !playerCollider.enabled)
        {
            return false;
        }

        Bounds platform = bodyCollider.bounds;
        Bounds player = playerCollider.bounds;
        return player.center.y < platform.center.y
            && player.max.y >= platform.min.y + movement.y
            && player.min.y < platform.min.y
            && player.max.x > platform.min.x + movement.x
            && player.min.x < platform.max.x + movement.x;
    }

    private void OnDisable()
    {
        isMoving = false;
        previousVelocity = Vector2.zero;
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
        }
    }
}
