using UnityEngine;
using UnityEngine.UI;

public sealed class ValveProgressGraphic : MaskableGraphic
{
    private float progress;

    public float Progress
    {
        get => progress;
        set
        {
            float next = Mathf.Clamp01(value);
            if (Mathf.Approximately(progress, next))
            {
                return;
            }

            progress = next;
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper vertices)
    {
        vertices.Clear();
        DrawArc(vertices, 1f, new Color(0.04f, 0.07f, 0.1f, 0.85f));
        DrawArc(vertices, progress, color);
    }

    private void DrawArc(VertexHelper vertices, float amount, Color tint)
    {
        if (amount <= 0f)
        {
            return;
        }

        const int segments = 40;
        Rect rect = rectTransform.rect;
        float outer = Mathf.Min(rect.width * 0.5f, rect.height);
        float inner = outer * 0.76f;
        Vector2 center = new(rect.center.x, rect.yMin);
        int start = vertices.currentVertCount;
        for (int i = 0; i <= segments; i++)
        {
            float angle = Mathf.PI * (1f - amount * i / segments);
            Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
            vertices.AddVert(center + direction * inner, tint, Vector2.zero);
            vertices.AddVert(center + direction * outer, tint, Vector2.zero);
            if (i == 0)
            {
                continue;
            }

            int index = start + i * 2;
            vertices.AddTriangle(index - 2, index - 1, index);
            vertices.AddTriangle(index, index - 1, index + 1);
        }
    }
}
