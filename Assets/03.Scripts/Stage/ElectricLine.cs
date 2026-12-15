using UnityEngine;
using UnityEngine.UI;

[System.Serializable]
public class ElectricPhase
{
    public Vector2Int Segments;
    public Vector2 Amplitude;
    public Vector2 Thickness;
    public Vector2 XJitter;
    public Vector2 RefreshRate;
}

[RequireComponent(typeof(CanvasRenderer))]
public class ElectricLine : MaskableGraphic
{
    public enum MidMode
    {
        Off,
        Between,
        Subtle
    }

    public bool BigFirst = true;
    public float CycleTime = 20f; // 약한 진동과 강한 진동을 반복하는 주기
    public float FirstEnd = 0.1f;
    public float SecondStart = 0.2f;
    public float IntroStraight = 0.5f;
    public float IntroRamp = 0.3f;
    public ElectricPhase Small = new ElectricPhase
    {
        Segments = new Vector2Int(2, 4),
        Amplitude = new Vector2(3f, 7f),
        Thickness = new Vector2(1.5f, 2.5f),
        XJitter = new Vector2(0.1f, 0.3f),
        RefreshRate = new Vector2(8f, 12f)
    };
    public ElectricPhase Big = new ElectricPhase
    {
        Segments = new Vector2Int(7, 11),
        Amplitude = new Vector2(8f, 15f),
        Thickness = new Vector2(2.5f, 4f),
        XJitter = new Vector2(0.2f, 0.45f),
        RefreshRate = new Vector2(5f, 9f)
    };
    public MidMode MiddleMode = MidMode.Between;
    [Range(0f, 1f)]
    public float MiddleBlend = 0.5f;
    [Range(0f, 1f)]
    public float SubtleAmount = 0.15f;
    public float EndThickness = 3f; // 위치가 고정된 양 끝의 선 굵기
    public bool RoundCaps = true;
    [Range(3, 16)]
    public int CapSegments = 8;
    [Range(1f, 6f)]
    public float MiterLimit = 4f;
    private const int maximumPointCount = 64;
    private class Shape
    {
        public readonly Vector2[] Points = new Vector2[maximumPointCount];
        public int Count;
    }

    private readonly Shape outputShape = new Shape();
    private Shape firstShape = new Shape();
    private Shape secondShape = new Shape();
    private Shape visibleShape;
    private readonly Vector2[] directions = new Vector2[maximumPointCount];
    private float[] capCos, capSin;
    private float elapsed, nextUpdate, halfWidth;
    private bool keysValid;
    private bool showMiddle;

    private static float RandomFloat(Vector2 v)
    {
        return Random.Range(Mathf.Min(v.x, v.y), Mathf.Max(v.x, v.y));
    }

    private static int RandomCount(Vector2Int v)
    {
        return Random.Range(Mathf.Clamp(Mathf.Min(v.x, v.y), 2, maximumPointCount - 1), Mathf.Clamp(Mathf.Max(v.x, v.y), 2, maximumPointCount - 1) + 1);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        raycastTarget = false;
        BuildCapTable();
        Restart();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        if (isActiveAndEnabled && outputShape != null)
        {
            Restart();
        }
    }

    /// <summary>
    /// 선택 시 직선부터 시작해 약한 진동과 강한 진동을 반복한다.
    /// </summary>
    public void Restart()
    {
        elapsed = 0;
        nextUpdate = 0;
        keysValid = false;
        showMiddle = false;
        halfWidth = RandomFloat(Small.Thickness) * 0.5f;
        Rebuild(0f, 0f);
    }

    private void Update()
    {
        elapsed += Time.unscaledDeltaTime;
        if (elapsed < nextUpdate)
        {
            return;
        }

        if (canvasRenderer.cull)
        {
            nextUpdate = elapsed + 0.1f;
            return;
        }

        float envelope = 1f;
        if (IntroStraight > 0f)
        {
            envelope = Mathf.Clamp01((elapsed - IntroStraight) / Mathf.Max(0.01f, IntroRamp));
        }

        float cyclePosition = Mathf.Max(0f, elapsed - IntroStraight) % Mathf.Max(0.1f, CycleTime);
        float transition = 0f;
        if (SecondStart > FirstEnd)
        {
            transition = Mathf.Clamp01((cyclePosition - FirstEnd) / (SecondStart - FirstEnd));
        }
        else if (cyclePosition >= SecondStart)
        {
            transition = 1f;
        }

        float strength = transition;
        if (BigFirst)
        {
            strength = 1f - transition;
        }

        float refreshRate = Mathf.Max(1f, Mathf.Lerp(RandomFloat(Small.RefreshRate), RandomFloat(Big.RefreshRate), strength));
        nextUpdate = elapsed + 1f / refreshRate;
        Rebuild(strength, envelope);
    }

    private void Rebuild(float strength, float envelope)
    {
        if (envelope > 0f)
        {
            halfWidth = Mathf.Lerp(RandomFloat(Small.Thickness), RandomFloat(Big.Thickness), strength) * 0.5f;
        }

        Rect r = GetPixelAdjustedRect();
        bool useMid = MiddleMode != MidMode.Off && strength < 0.5f && envelope > 0f;
        if (!useMid)
        {
            keysValid = false;
            showMiddle = false;
            Generate(outputShape, strength, envelope, r);
            visibleShape = outputShape;
        }
        else if (MiddleMode == MidMode.Between)
        {
            if (!keysValid)
            {
                Generate(firstShape, strength, envelope, r);
                Generate(secondShape, strength, envelope, r);
                keysValid = true;
                showMiddle = false;
            }

            if (!showMiddle)
            {
                visibleShape = firstShape;
            }
            else
            {
                Mix(firstShape, secondShape, MiddleBlend, outputShape);
                visibleShape = outputShape;
                var old = firstShape;
                firstShape = secondShape;
                secondShape = old;
                Generate(secondShape, strength, envelope, r);
            }

            showMiddle = !showMiddle;
        }
        else
        {
            if (!showMiddle)
            {
                Generate(firstShape, strength, envelope, r);
                visibleShape = firstShape;
            }
            else
            {
                Subtle(firstShape, outputShape, r);
                visibleShape = outputShape;
            }

            showMiddle = !showMiddle;
        }

        SetVerticesDirty();
    }

    /// <summary>
    /// 양 끝은 고정하고 중간 마디만 흔들어 새 연결선을 만든다.
    /// </summary>
    private void Generate(Shape destination, float strength, float envelope, Rect r)
    {
        ElectricPhase phase = strength < 0.5f ? Small : Big;
        int n = Mathf.Clamp(RandomCount(phase.Segments), 2, maximumPointCount - 1);
        destination.Count = n + 1;
        float amplitude = Mathf.Lerp(RandomFloat(Small.Amplitude), RandomFloat(Big.Amplitude), strength);
        float jitter = Mathf.Clamp(Mathf.Lerp(RandomFloat(Small.XJitter), RandomFloat(Big.XJitter), strength), 0f, 0.45f);
        float centerY = r.center.y;
        float sign = Random.value < 0.5f ? 1f : -1f;
        for (int i = 0; i <= n; i++)
        {
            float x = (float)i / n;
            bool edge = (i == 0 || i == n);
            if (!edge)
            {
                x += Random.Range(-jitter, jitter) / n;
            }

            float y = 0f;
            if (!edge && envelope > 0f)
            {
                sign = -sign;
                y = sign * Random.Range(0.35f, 1f) * amplitude * envelope;
            }

            destination.Points[i] = new Vector2(Mathf.Lerp(r.xMin, r.xMax, x), centerY + y);
        }
    }

    private static void Mix(Shape a, Shape b, float t, Shape destination)
    {
        destination.Count = a.Count;
        for (int i = 0; i < a.Count; i++)
        {
            float x = a.Points[i].x;
            destination.Points[i] = new Vector2(x, Mathf.Lerp(a.Points[i].y, SampleY(b, x), t));
        }
    }

    private static float SampleY(Shape b, float x)
    {
        if (x <= b.Points[0].x)
        {
            return b.Points[0].y;
        }

        for (int i = 0; i < b.Count - 1; i++)
        {
            if (x <= b.Points[i + 1].x)
            {
                float span = b.Points[i + 1].x - b.Points[i].x;
                float u = span > 1e-4f ? (x - b.Points[i].x) / span : 0f;
                return Mathf.Lerp(b.Points[i].y, b.Points[i + 1].y, u);
            }
        }

        return b.Points[b.Count - 1].y;
    }

    private void Subtle(Shape a, Shape destination, Rect r)
    {
        destination.Count = a.Count;
        float centerY = r.center.y;
        float spacing = r.width / Mathf.Max(1, a.Count - 1);
        for (int i = 0; i < a.Count; i++)
        {
            if (i == 0 || i == a.Count - 1)
            {
                destination.Points[i] = a.Points[i];
                continue;
            }

            float x = a.Points[i].x + Random.Range(-1f, 1f) * SubtleAmount * spacing * 0.25f;
            x = Mathf.Clamp(x, (a.Points[i - 1].x + a.Points[i].x) * 0.5f, (a.Points[i].x + a.Points[i + 1].x) * 0.5f);
            float y = centerY + (a.Points[i].y - centerY) * (1f + Random.Range(-SubtleAmount, SubtleAmount));
            destination.Points[i] = new Vector2(x, y);
        }
    }

    private void BuildCapTable()
    {
        int c = Mathf.Clamp(CapSegments, 3, 16);
        capCos = new float[c + 1];
        capSin = new float[c + 1];
        for (int k = 0; k <= c; k++)
        {
            float th = Mathf.PI * k / c;
            capCos[k] = Mathf.Cos(th);
            capSin[k] = Mathf.Sin(th);
        }
    }

    /// <summary>
    /// 연결선을 두께가 있는 메시로 만들고 꺾인 모서리와 둥근 끝을 이어 붙인다.
    /// </summary>
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (visibleShape == null || visibleShape.Count < 2)
        {
            return;
        }

        if (capCos == null || capCos.Length != Mathf.Clamp(CapSegments, 3, 16) + 1)
        {
            BuildCapTable();
        }

        Vector2[] points = visibleShape.Points;
        int pointCount = visibleShape.Count;
        float endHalf = EndThickness * 0.5f;
        for (int i = 0; i < pointCount - 1; i++)
        {
            directions[i] = (points[i + 1] - points[i]).normalized;
        }

        for (int i = 0; i < pointCount; i++)
        {
            Vector2 p = points[i];
            bool first = (i == 0), last = (i == pointCount - 1);
            Vector2 d0 = first ? directions[0] : directions[i - 1];
            Vector2 d1 = last ? directions[i - 1] : directions[i];
            Vector2 n0 = new Vector2(-d0.y, d0.x);
            Vector2 offset;
            if (first || last)
            {
                offset = n0 * endHalf;
            }
            else
            {
                Vector2 n1 = new Vector2(-d1.y, d1.x);
                Vector2 m = n0 + n1;
                float scale = 1f;
                if (m.sqrMagnitude < 1e-4f)
                {
                    m = n0;
                }
                else
                {
                    m.Normalize();
                    scale = Mathf.Min(1f / Mathf.Max(Vector2.Dot(m, n0), 1e-3f), MiterLimit);
                }

                offset = m * halfWidth * scale;
            }

            vh.AddVert(p + offset, color, Vector2.zero);
            vh.AddVert(p - offset, color, Vector2.zero);
            if (i > 0)
            {
                int a = (i - 1) * 2, b = a + 1, c = i * 2, d = c + 1;
                vh.AddTriangle(a, c, d);
                vh.AddTriangle(a, d, b);
            }
        }

        if (RoundCaps)
        {
            AddCap(vh, points[0], directions[0], -directions[0], 0, 1);
            AddCap(vh, points[pointCount - 1], directions[pointCount - 2], directions[pointCount - 2], 2 * (pointCount - 1), 2 * (pointCount - 1) + 1);
        }
    }

    private void AddCap(VertexHelper vh, Vector2 p, Vector2 d, Vector2 outward, int iL, int iR)
    {
        float rad = EndThickness * 0.5f;
        Vector2 n = new Vector2(-d.y, d.x);
        int segs = capCos.Length - 1;
        int center = vh.currentVertCount;
        vh.AddVert(p, color, Vector2.zero);
        int prev = iL;
        for (int k = 1; k <= segs; k++)
        {
            int cur;
            if (k == segs)
            {
                cur = iR;
            }
            else
            {
                cur = vh.currentVertCount;
                vh.AddVert(p + (n * capCos[k] + outward * capSin[k]) * rad, color, Vector2.zero);
            }

            vh.AddTriangle(center, prev, cur);
            prev = cur;
        }
    }
#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        if (isActiveAndEnabled)
        {
            BuildCapTable();
            Restart();
        }
    }
#endif
}
