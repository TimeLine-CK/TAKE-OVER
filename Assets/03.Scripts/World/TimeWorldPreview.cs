using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class TimeWorldPreview
{
    private static readonly int colorId = Shader.PropertyToID("_Color");
    private static readonly int warningCenterId = Shader.PropertyToID("_WarningCenter");
    private static Material warningMaterial;
    private readonly GameObject previewObject;
    private readonly Transform worldRoot;
    private readonly Collider2D[] colliders;
    private readonly Matrix4x4[] previousMatrices;
    private readonly Mesh mesh;
    private readonly float lineWidth;
    private readonly float dashLength;
    private readonly float gapLength;
    private readonly List<Vector3> vertices = new();
    private readonly List<int> triangles = new();
    private bool isDisposed;
    private readonly List<Vector2> pathPoints = new();
    private readonly Vector2[] boxPoints = new Vector2[4];
    private readonly MaterialPropertyBlock warningProperties = new();
    private readonly SpriteRenderer warningSource;
    private readonly SpriteRenderer warningFill;

    /// <summary>
    /// 지형 레이어의 콜라이더를 모으고 미리보기 전용 렌더러를 생성한다.
    /// </summary>
    public TimeWorldPreview(Transform root, LayerMask terrainMask, Material material, float width, float dash, float gap, Collider2D onlyCollider = null, Color? color = null)
    {
        worldRoot = root;
        lineWidth = Mathf.Max(0.005f, width);
        dashLength = Mathf.Max(0.02f, dash);
        gapLength = Mathf.Max(0.01f, gap);
        List<Collider2D> terrain = new List<Collider2D>();

        foreach (Collider2D collider in root.GetComponentsInChildren<Collider2D>(true))
        {
            if (onlyCollider != null && collider != onlyCollider)
            {
                continue;
            }

            if (collider.isTrigger || !collider.enabled || (terrainMask.value & (1 << collider.gameObject.layer)) == 0)
            {
                continue;
            }

            if (collider.compositeOperation != Collider2D.CompositeOperation.None)
            {
                continue;
            }

            terrain.Add(collider);
        }

        colliders = terrain.ToArray();
        previousMatrices = new Matrix4x4[colliders.Length];
        previewObject = new GameObject(root.name + " Terrain Preview");
        mesh = new Mesh
        {
            name = root.name + " Dashed Outline",
            indexFormat = IndexFormat.UInt32
        };
        previewObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = previewObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        if (color.HasValue)
        {
            var properties = new MaterialPropertyBlock();
            properties.SetColor(colorId, color.Value);
            renderer.SetPropertyBlock(properties);
        }

        renderer.sortingLayerName = "Foreground";
        renderer.sortingOrder = 100;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (onlyCollider != null)
        {
            warningSource = onlyCollider.GetComponent<SpriteRenderer>();
            if (warningSource == null)
            {
                warningSource = onlyCollider.GetComponentInChildren<SpriteRenderer>();
            }

            if (warningMaterial == null)
            {
                warningMaterial = Resources.Load<Material>("TimePlatformWarning");
            }

            if (warningSource != null && warningMaterial != null)
            {
                GameObject fill = new("PlatformWarningFill", typeof(SpriteRenderer));
                fill.transform.SetParent(previewObject.transform, false);
                warningFill = fill.GetComponent<SpriteRenderer>();
                warningFill.sharedMaterial = warningMaterial;
                warningFill.sortingLayerName = "Foreground";
                warningFill.sortingOrder = 99;
                MaterialPropertyBlock properties = new();
                if (color.HasValue)
                {
                    properties.SetColor(colorId, color.Value);
                }

                warningFill.SetPropertyBlock(properties);
            }
        }

        Rebuild();
        previewObject.SetActive(false);
    }

    public void SetVisible(bool visible)
    {
        if (!isDisposed && previewObject != null)
        {
            previewObject.SetActive(visible);
        }
    }

    /// <summary>
    /// 지형 위치가 바뀌었을 때 외곽 메시를 다시 생성한다.
    /// </summary>
    public void Refresh()
    {
        if (isDisposed || previewObject == null || mesh == null || !previewObject.activeSelf || worldRoot == null)
        {
            return;
        }

        for (int index = 0; index < colliders.Length; index++)
        {
            if (colliders[index] != null && previousMatrices[index] != colliders[index].transform.localToWorldMatrix)
            {
                Rebuild();
                return;
            }
        }
    }

    /// <summary>
    /// 콜라이더의 실제 외곽 경로를 점선으로 변환한다.
    /// </summary>
    private void Rebuild()
    {
        vertices.Clear();
        triangles.Clear();

        for (int index = 0; index < colliders.Length; index++)
        {
            Collider2D collider = colliders[index];
            if (collider == null)
            {
                continue;
            }

            previousMatrices[index] = collider.transform.localToWorldMatrix;

            if (collider is PolygonCollider2D polygon)
            {
                for (int path = 0; path < polygon.pathCount; path++)
                {
                    polygon.GetPath(path, pathPoints);
                    AddPath(collider, pathPoints, true);
                }
            }
            else if (collider is CompositeCollider2D composite)
            {
                for (int path = 0; path < composite.pathCount; path++)
                {
                    composite.GetPath(path, pathPoints);
                    AddPath(collider, pathPoints, true);
                }
            }
            else if (collider is EdgeCollider2D edge)
            {
                edge.GetPoints(pathPoints);
                AddPath(collider, pathPoints, false);
            }
            else if (collider is BoxCollider2D box)
            {
                Vector2 half = box.size * 0.5f;
                boxPoints[0] = new Vector2(-half.x, -half.y);
                boxPoints[1] = new Vector2(half.x, -half.y);
                boxPoints[2] = new Vector2(half.x, half.y);
                boxPoints[3] = new Vector2(-half.x, half.y);
                AddPath(collider, boxPoints, true);
            }
            else
            {
                Debug.LogWarning("점선 미리보기를 지원하지 않는 지형 콜라이더입니다: " + collider.GetType().Name, collider);
            }
        }

        if (warningSource != null && warningFill != null)
        {
            warningFill.sprite = warningSource.sprite;
            warningFill.flipX = warningSource.flipX;
            warningFill.flipY = warningSource.flipY;
            warningFill.drawMode = warningSource.drawMode;
            warningFill.size = warningSource.size;
            warningFill.transform.SetPositionAndRotation(warningSource.transform.position, warningSource.transform.rotation);
            warningFill.transform.localScale = warningSource.transform.lossyScale;
            Bounds bounds = warningSource.bounds;
            Vector3 center = new(bounds.center.x, bounds.center.y, 0f);
            warningFill.GetPropertyBlock(warningProperties);
            warningProperties.SetVector(warningCenterId, new Vector4(center.x, center.y, 0f, 0f));
            warningFill.SetPropertyBlock(warningProperties);
            Vector3 top = center + Vector3.up * 0.24f;
            Vector3 left = center + new Vector3(-0.25f, -0.2f);
            Vector3 right = center + new Vector3(0.25f, -0.2f);
            AddDash(top, left);
            AddDash(left, right);
            AddDash(right, top);
            AddDash(center + Vector3.up * 0.1f, center - Vector3.up * 0.04f);
            AddDash(center + new Vector3(-0.015f, -0.12f), center + new Vector3(0.015f, -0.12f));
        }

        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
    }

    /// <summary>
    /// 경로를 따라 일정한 길이의 선과 빈 간격을 이어 붙인다.
    /// </summary>
    private void AddPath(Collider2D collider, IReadOnlyList<Vector2> points, bool closed)
    {
        if (points.Count < 2)
        {
            return;
        }

        int segmentCount = points.Count - 1;
        if (closed)
        {
            segmentCount++;
        }

        float travelled = 0f;
        float period = dashLength + gapLength;

        for (int index = 0; index < segmentCount; index++)
        {
            Vector3 start = collider.transform.TransformPoint(points[index] + collider.offset);
            Vector3 end = collider.transform.TransformPoint(points[(index + 1) % points.Count] + collider.offset);
            Vector3 difference = end - start;
            float length = difference.magnitude;
            if (length <= 0.0001f)
            {
                continue;
            }

            Vector3 direction = difference / length;
            float distance = 0f;

            while (distance < length)
            {
                float phase = Mathf.Repeat(travelled + distance, period);
                bool draw = phase < dashLength;
                float remaining = period - phase;
                if (draw)
                {
                    remaining = dashLength - phase;
                }

                float step = Mathf.Min(length - distance, Mathf.Max(0.0001f, remaining));
                if (draw)
                {
                    AddDash(start + direction * distance, start + direction * (distance + step));
                }

                distance += step;
            }

            travelled += length;
        }
    }

    /// <summary>
    /// 점선 한 조각을 얇은 사각형 메시로 추가한다.
    /// </summary>
    private void AddDash(Vector3 start, Vector3 end)
    {
        Vector3 direction = (end - start).normalized;
        Vector3 normal = new Vector3(-direction.y, direction.x, 0f) * lineWidth * 0.5f;
        int index = vertices.Count;
        vertices.Add(start - normal);
        vertices.Add(start + normal);
        vertices.Add(end + normal);
        vertices.Add(end - normal);
        triangles.Add(index);
        triangles.Add(index + 1);
        triangles.Add(index + 2);
        triangles.Add(index);
        triangles.Add(index + 2);
        triangles.Add(index + 3);
    }

    public void Dispose()
    {
        if (isDisposed)
        {
            return;
        }

        isDisposed = true;

        if (previewObject != null)
        {
            Object.Destroy(previewObject);
        }

        if (mesh != null)
        {
            Object.Destroy(mesh);
        }
    }
}
