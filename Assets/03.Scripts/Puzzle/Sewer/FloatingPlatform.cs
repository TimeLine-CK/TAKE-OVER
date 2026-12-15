using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
public sealed class FloatingPlatform : MonoBehaviour
{
    public SewerWaterArea WaterArea;
    [Min(0f)] public float MoveSpeed = 2f;
    [Min(0f)] public float SurfaceOffset;
    public LayerMask ObstacleMask = (1 << 9) | (1 << 10);

    private Rigidbody2D body;
    private BoxCollider2D surface;
    private float restHeight;
    private Vector2 previousVelocity;
    private readonly RaycastHit2D[] obstacles = new RaycastHit2D[16];
    private readonly Collider2D[] riders = new Collider2D[16];

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        surface = GetComponent<BoxCollider2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.useFullKinematicContacts = true;
        restHeight = body.position.y;
    }

    /// <summary>
    /// 수면까지 발판을 옮기되 위쪽 지형과 탑승자의 위치를 함께 처리한다.
    /// </summary>
    private void FixedUpdate()
    {
        if (WaterArea == null)
        {
            return;
        }

        float target = Mathf.Max(restHeight,
            WaterArea.SurfaceY + surface.bounds.extents.y + SurfaceOffset
            - (surface.bounds.center.y - body.position.y));
        float next = Mathf.MoveTowards(body.position.y, target, Mathf.Max(0f, MoveSpeed) * Time.fixedDeltaTime);
        Vector2 movement = new Vector2(0f, next - body.position.y);
        if (movement.y > 0f)
        {
            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(ObstacleMask);
            filter.useTriggers = false;
            int count = surface.Cast(Vector2.up, filter, obstacles, movement.y + 0.02f);
            for (int i = 0; i < count; i++)
            {
                if (obstacles[i].normal.y < -0.01f)
                {
                    movement.y = Mathf.Min(movement.y, Mathf.Max(0f, obstacles[i].distance - 0.02f));
                }
            }

            if (movement.y > 0f)
            {
                movement.y = LimitRiseForRiders(movement.y, filter);
            }

            if (movement.y <= 0.0001f)
            {
                movement.y = 0f;
            }
        }

        if (movement.sqrMagnitude > 0f)
        {
            MovingPlatform.MoveRiders(surface, body, movement, previousVelocity, riders);
            body.MovePosition(body.position + movement);
        }
        else
        {
            body.linearVelocity = Vector2.zero;
        }

        previousVelocity = movement / Time.fixedDeltaTime;
    }

    private float LimitRiseForRiders(float rise, ContactFilter2D obstacleFilter)
    {
        // 탑승자를 옮기기 전에 이동 판정과 같은 영역에서 머리 위 여유를 검사한다.
        Bounds bounds = surface.bounds;
        ContactFilter2D nonTriggerFilter = ContactFilter2D.noFilter;
        nonTriggerFilter.useTriggers = false;
        Vector2 center = new(bounds.center.x, bounds.max.y + 0.07f + rise * 0.5f);
        Vector2 size = new(Mathf.Max(0.01f, bounds.size.x - 0.04f), 0.18f + rise);
        int riderCount = Physics2D.OverlapBox(center, size, 0f, nonTriggerFilter, riders);
        for (int i = 0; i < riderCount; i++)
        {
            Collider2D riderCollider = riders[i];
            Rigidbody2D rider = riderCollider.attachedRigidbody;
            if (rider == null || rider == body || rider.bodyType != RigidbodyType2D.Dynamic
                || rider.transform.IsChildOf(body.transform)
                || riderCollider.bounds.min.y < bounds.max.y - 0.08f
                || rider.TryGetComponent<MovingPlatform>(out _)
                || rider.TryGetComponent<FloatingPlatform>(out _))
            {
                continue;
            }

            int hitCount = riderCollider.Cast(Vector2.up, obstacleFilter, obstacles, rise + 0.04f);
            for (int j = 0; j < hitCount; j++)
            {
                RaycastHit2D hit = obstacles[j];
                Collider2D obstacle = hit.collider;
                if (obstacle == surface || obstacle.transform.IsChildOf(body.transform) || hit.rigidbody == rider)
                {
                    continue;
                }

                if (hit.normal.y < -0.01f)
                {
                    rise = Mathf.Min(rise, Mathf.Max(0f, hit.distance - 0.04f));
                    if (rise <= 0.0001f)
                    {
                        return 0f;
                    }
                }
            }
        }

        return rise;
    }

    private void OnDisable()
    {
        previousVelocity = Vector2.zero;
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
        }
    }
}
