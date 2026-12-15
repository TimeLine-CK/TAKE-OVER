using System.Collections.Generic;
using UnityEngine;

public sealed class SlashEffect : MonoBehaviour
{
    [SerializeField, Range(0.08f, 0.2f)] private float duration = 0.12f;
    [SerializeField, Range(4, 12)] private int segmentCount = 12;
    [SerializeField, Range(0.5f, 3f)] private float visualScale = 1.55f;
    [SerializeField] private float emission = 2.5f;
    [SerializeField, ColorUsage(true, true)] private Color bodyColor = new(0.0392f, 0.3608f, 1f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color bladeColor = new(0.2196f, 0.9098f, 1f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color edgeColor = Color.white;

    private static readonly int progressId = Shader.PropertyToID("_Progress");
    private static readonly int emissionId = Shader.PropertyToID("_Emission");
    private static readonly int bodyColorId = Shader.PropertyToID("_BodyColor");
    private static readonly int bladeColorId = Shader.PropertyToID("_BladeColor");
    private static readonly int edgeColorId = Shader.PropertyToID("_EdgeColor");

    public bool IsPlaying { get; private set; }

    private Mesh mesh;
    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock properties;
    private Transform target;
    private Vector2 offset;
    private float startedAt;

    private void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        properties = new MaterialPropertyBlock();

        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var layers = new List<Vector3>();
        var triangles = new List<int>();

        // 판정 박스에 비례하는 좌표. 단검이 전방으로 뻗은 뒤 위쪽으로 회수된다.
        for (int layer = 1; layer >= 0; layer--)
        {
            int firstVertex = vertices.Count;
            for (int index = 0; index <= segmentCount; index++)
            {
                float t = index / (float)segmentCount;
                float angle = Mathf.Lerp(-114f, 59f, t) * Mathf.Deg2Rad;
                Vector2 radial = new(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 outer = new(0.12f + 0.48f * radial.x, 0.37f * radial.y);
                float taper = Mathf.Sin(Mathf.PI * t) * Mathf.Lerp(0.38f, 1.55f, t);
                float width = 0.17f * taper;
                if (layer == 1)
                {
                    outer -= new Vector2(radial.x * 0.105f, radial.y * 0.115f);
                    outer += new Vector2(-0.055f, 0.075f);
                    width *= 0.19f;
                }

                vertices.Add(outer - radial * width);
                vertices.Add(outer);
                uvs.Add(new Vector2(t, 0f));
                uvs.Add(new Vector2(t, 1f));
                layers.Add(new Vector3(layer, 0f, 0f));
                layers.Add(new Vector3(layer, 0f, 0f));

                if (index > 0)
                {
                    AddQuad(triangles, firstVertex + (index - 1) * 2);
                }
            }
        }

        // 한 메시 안의 네 가닥을 셰이더에서 이동시켜 풀의 오브젝트 수를 유지한다.
        for (int index = 0; index < 4; index++)
        {
            Vector2 center = new(0.54f - 0.025f * index, -0.055f + 0.075f * index);
            Vector2 tip = new(0.035f + 0.014f * (index % 3), 0.012f + 0.008f * index);
            Vector2 halfWidth = new(-0.0015f, 0.005f - 0.0006f * index);
            int firstVertex = vertices.Count;

            vertices.Add(center - tip);
            vertices.Add(center - halfWidth);
            vertices.Add(center + halfWidth);
            vertices.Add(center + tip);
            uvs.Add(new Vector2(0f, 0.5f));
            uvs.Add(new Vector2(0.5f, 0f));
            uvs.Add(new Vector2(0.5f, 1f));
            uvs.Add(new Vector2(1f, 0.5f));
            for (int corner = 0; corner < 4; corner++)
            {
                layers.Add(new Vector3(2f, 0.21f + 0.028f * index, -0.11f + 0.085f * index));
            }

            AddQuad(triangles, firstVertex);
        }

        mesh = new Mesh
        {
            name = "Slash Effect Mesh"
        };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetUVs(1, layers);
        mesh.SetTriangles(triangles, 0);
        Bounds bounds = mesh.bounds;
        bounds.Expand(new Vector3(0.5f, 0.4f, 0.02f));
        mesh.bounds = bounds;
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    private static void AddQuad(List<int> triangles, int firstVertex)
    {
        triangles.Add(firstVertex);
        triangles.Add(firstVertex + 2);
        triangles.Add(firstVertex + 1);
        triangles.Add(firstVertex + 1);
        triangles.Add(firstVertex + 2);
        triangles.Add(firstVertex + 3);
    }

    public void Play(
        Transform followTarget,
        Vector2 worldOffset,
        Vector2 worldScale,
        Vector2 direction,
        int sortingLayer,
        int sortingOrder
    )
    {
        gameObject.SetActive(true);
        target = followTarget;
        offset = worldOffset;
        startedAt = Time.time;

        // 수평 반사만 적용해야 왼쪽 공격에서도 호의 높이와 스윕 순서가 같다.
        float side = direction.x < 0f ? -1f : 1f;
        float angle = Mathf.Atan2(direction.y * side, direction.x * side) * Mathf.Rad2Deg;
        transform.SetPositionAndRotation(
            target.position + (Vector3)offset,
            Quaternion.Euler(0f, 0f, angle)
        );
        float scale = Mathf.Max(0.1f, visualScale);
        transform.localScale = new Vector3(Mathf.Abs(worldScale.x) * scale * side, Mathf.Abs(worldScale.y) * scale, 1f);

        meshRenderer.sortingLayerID = sortingLayer;
        meshRenderer.sortingOrder = sortingOrder;
        properties.SetFloat(emissionId, emission);
        properties.SetColor(bodyColorId, bodyColor);
        properties.SetColor(bladeColorId, bladeColor);
        properties.SetColor(edgeColorId, edgeColor);
        properties.SetFloat(progressId, 0f);
        meshRenderer.SetPropertyBlock(properties);
        IsPlaying = true;
    }

    private void LateUpdate()
    {
        float progress = (Time.time - startedAt) / duration;
        if (!IsPlaying || target == null || progress >= 1f)
        {
            Clear();
            return;
        }

        transform.position = target.position + (Vector3)offset;
        properties.SetFloat(progressId, progress);
        meshRenderer.SetPropertyBlock(properties);
    }

    public void Clear()
    {
        IsPlaying = false;
        target = null;
        if (meshRenderer != null)
        {
            meshRenderer.SetPropertyBlock(null);
        }

        gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (mesh != null)
        {
            Destroy(mesh);
        }
    }
}
