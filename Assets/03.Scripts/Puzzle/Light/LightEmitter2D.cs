using UnityEngine;

[RequireComponent(typeof(LineRenderer))]
public sealed class LightEmitter2D : MonoBehaviour
{
    public Transform LightStartPoint; // 빛이 시작될 위치
    [SerializeField] private LayerMask obstacleMask = ~0; // 빛을 막거나 반사하는 레이어
    [SerializeField, Min(0.1f)] private float maximumDistance = 50f; // 빛이 이동할 전체 거리
    [SerializeField, Range(0, 64)] private int maximumReflections = 16; // 반사 횟수 제한

    private const float SurfaceOffset = 0.005f;
    private const float ReflectionAxisEpsilon = 0.000001f;
    private static int lastSyncFrame = -1;
    private LineRenderer lineRenderer;
    private TimeFlagWolrdRoot worldRoot;
    private TimeShiftController timeShift;
    private Vector3[] points;
    private ContactFilter2D raycastFilter;
    private readonly RaycastHit2D[] hits = new RaycastHit2D[32];
    private readonly System.Collections.Generic.Dictionary<Collider2D, SolarBattery> batteryCache = new();
    private readonly System.Collections.Generic.Dictionary<Collider2D, MirrorReflector2D> mirrorCache = new();

    private void Awake()
    {
        lineRenderer = GetComponent<LineRenderer>();
        lineRenderer.useWorldSpace = true;
        lineRenderer.numCapVertices = 0;
        lineRenderer.numCornerVertices = 0;
        lineRenderer.textureMode = LineTextureMode.Stretch;
        SpriteRenderer sourceRenderer = GetComponent<SpriteRenderer>();
        if (sourceRenderer != null)
        {
            lineRenderer.sortingLayerID = sourceRenderer.sortingLayerID;
            lineRenderer.sortingOrder = sourceRenderer.sortingOrder - 1;
        }

        raycastFilter = new ContactFilter2D();
        raycastFilter.SetLayerMask(obstacleMask);
        raycastFilter.useTriggers = true;
        worldRoot = GetComponentInParent<TimeFlagWolrdRoot>(true);
        timeShift = FindFirstObjectByType<TimeShiftController>();
    }

    private void LateUpdate()
    {
        RefreshBeam(false);
        int pointCount = lineRenderer.positionCount;
        if (pointCount < 2 || !GameSfx.TryGetListener(out Vector2 listener))
        {
            return;
        }

        Vector2 closest = points[0];
        float closestDistance = (closest - listener).sqrMagnitude;
        for (int i = 1; i < pointCount; i++)
        {
            Vector2 start = points[i - 1];
            Vector2 segment = (Vector2)points[i] - start;
            float lengthSquared = segment.sqrMagnitude;
            if (lengthSquared == 0f)
            {
                continue;
            }

            float t = Mathf.Clamp01(Vector2.Dot(listener - start, segment) / lengthSquared);
            Vector2 point = start + segment * t;
            float distance = (point - listener).sqrMagnitude;
            if (distance < closestDistance)
            {
                closest = point;
                closestDistance = distance;
            }
        }

        GameSfx.Loop(this, GameSfx.Cue.LS001_PastFactoryBeam, closest);
    }

    /// <summary>
    /// 벽과 거울 뒷면에서는 멈추고 거울 앞면에서만 다음 광선을 계산한다.
    /// </summary>
    public void RefreshBeam()
    {
        RefreshBeam(true);
    }

    private void RefreshBeam(bool forceSync)
    {
        if (lineRenderer == null)
        {
            return;
        }

        if ((worldRoot != null && worldRoot.TimeFlag != TimeFlag.Past)
                    || (timeShift != null && (!timeShift.IsReady || timeShift.CurrentFlag != TimeFlag.Past)))
        {
            lineRenderer.positionCount = 0;
            return;
        }

        int reflectionLimit = Mathf.Clamp(maximumReflections, 0, 64);
        if (points == null || points.Length != reflectionLimit + 2)
        {
            points = new Vector3[reflectionLimit + 2];
        }

        // 회전이나 플랫폼 이동이 이번 프레임의 광선 검사에 반영되도록 한다.
        if (forceSync || lastSyncFrame != Time.frameCount)
        {
            Physics2D.SyncTransforms();
            lastSyncFrame = Time.frameCount;
        }

        raycastFilter.SetLayerMask(obstacleMask);
        raycastFilter.useTriggers = true;
        Vector2 origin = transform.position;
        if (LightStartPoint != null)
        {
            origin = LightStartPoint.position;
        }

        Vector2 direction = transform.right;
        float remainingDistance = Mathf.Max(0f, maximumDistance);
        int pointCount = 1;
        points[0] = origin;
        Collider2D previousSurface = null;

        for (int reflection = 0; reflection <= reflectionLimit && remainingDistance > 0f; reflection++)
        {
            int count = Physics2D.Raycast(origin, direction, raycastFilter, hits, remainingDistance);
            int nearest = -1;
            float nearestDistance = float.PositiveInfinity;
            for (int index = 0; index < count; index++)
            {
                RaycastHit2D hit = hits[index];
                if (hit.collider.isTrigger)
                {
                    SolarBattery receiver = GetCachedBattery(hit.collider);
                    if (receiver == null || !receiver.IsSolarPanel(hit.collider))
                    {
                        continue;
                    }
                }

                if (hit.collider == previousSurface && hit.distance <= SurfaceOffset * 2f)
                {
                    continue;
                }

                if (hit.distance < nearestDistance)
                {
                    nearest = index;
                    nearestDistance = hit.distance;
                }
            }

            if (nearest < 0)
            {
                points[pointCount++] = origin + direction * remainingDistance;
                break;
            }

            RaycastHit2D surface = hits[nearest];
            points[pointCount++] = surface.point;
            SolarBattery battery = GetCachedBattery(surface.collider);
            if (battery != null)
            {
                battery.ReceiveLight(surface.collider);
            }

            MirrorReflector2D mirror = GetCachedMirror(surface.collider);
            if (mirror == null || !mirror.isActiveAndEnabled || reflection == reflectionLimit)
            {
                break;
            }

            // 반사면의 로컬 +Y가 앞면이며 Raycast의 법선은 입사 방향에 따라 뒤집힌다.
            if (Vector2.Dot(direction, surface.collider.transform.up) >= -0.0001f)
            {
                break;
            }

            remainingDistance -= surface.distance + SurfaceOffset;
            direction = Vector2.Reflect(direction, surface.normal).normalized;
            // 물리 법선의 부동소수점 오차로 생긴 축 정렬 반사의 미세한 기울기를 제거한다.
            if (Mathf.Abs(direction.x) < ReflectionAxisEpsilon)
            {
                direction = new Vector2(0f, Mathf.Sign(direction.y));
            }
            else if (Mathf.Abs(direction.y) < ReflectionAxisEpsilon)
            {
                direction = new Vector2(Mathf.Sign(direction.x), 0f);
            }

            origin = surface.point + direction * SurfaceOffset;
            previousSurface = surface.collider;
        }

        lineRenderer.positionCount = pointCount;
        for (int index = 0; index < pointCount; index++)
        {
            lineRenderer.SetPosition(index, points[index]);
        }
    }

    private SolarBattery GetCachedBattery(Collider2D collider)
    {
        if (collider == null)
        {
            return null;
        }

        if (!batteryCache.TryGetValue(collider, out SolarBattery battery))
        {
            battery = collider.GetComponentInParent<SolarBattery>();
            batteryCache[collider] = battery;
        }

        return battery;
    }

    private MirrorReflector2D GetCachedMirror(Collider2D collider)
    {
        if (collider == null)
        {
            return null;
        }

        if (!mirrorCache.TryGetValue(collider, out MirrorReflector2D mirror))
        {
            mirror = collider.GetComponentInParent<MirrorReflector2D>();
            mirrorCache[collider] = mirror;
        }

        return mirror;
    }

    private void OnDisable()
    {
        if (lineRenderer != null)
        {
            lineRenderer.positionCount = 0;
        }
    }
}
