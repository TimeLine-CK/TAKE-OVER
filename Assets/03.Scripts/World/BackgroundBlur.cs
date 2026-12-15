using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class BackgroundBlur : MonoBehaviour
{
    [Tooltip("0이면 원본을 표시하고 값이 커질수록 뒤쪽 배경이 흐려집니다.")]
    [Range(0f, 12f)] public float BlurRadius = 2f; // FHD 화면 기준 블러 강도
    [Tooltip("1은 원본 해상도, 2는 절반, 4는 1/4 해상도로 캡처합니다.")]
    [Range(1, 4)] public int ResolutionDivisor = 2; // 캡처 해상도를 줄이는 배수

    private sealed class Source
    {
        public SpriteRenderer Original;
        public SpriteRenderer Copy;
        public bool WasHidden;
        public readonly MaterialPropertyBlock Properties = new();
    }

    private sealed class LightState
    {
        public Light2D Light;
        public Renderer Renderer;
        public int Layer;
        public bool Hidden;
        public bool Changed;
    }

    private LightState[] lights;
    private static readonly List<BackgroundBlur> instances = new();
    private static readonly int blurRadiusId = Shader.PropertyToID("_BlurRadius");
    private readonly List<Source> sources = new();
    private readonly Plane[] planes = new Plane[6];
    private readonly Vector3[] vertices = new Vector3[4];
    private readonly Vector2[] uvs =
    { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };

    private SpriteRenderer boundary;
    private Camera mainCamera;
    private Camera captureCamera;
    private GameObject output;
    private Mesh mesh;
    private MeshRenderer outputRenderer;
    private Material material;
    private RenderTexture texture;
    private int captureLayer;
    private bool hasMeshState;
    private Matrix4x4 previousCameraMatrix;
    private Matrix4x4 previousProjectionMatrix;
    private Matrix4x4 previousOutputMatrix;
    private float previousOrthographicSize;
    private float previousAspect;

    internal Material BlurMaterial => material;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInstances()
    {
        RenderPipelineManager.beginCameraRendering -= PrepareCamera;
        RenderPipelineManager.endCameraRendering -= FinishCamera;
        instances.Clear();
    }

    private void OnEnable()
    {
        if (captureCamera != null)
        {
            Register();
            return;
        }

        boundary = GetComponent<SpriteRenderer>();
        captureLayer = LayerMask.NameToLayer("BackgroundBlur");
        if (boundary.sprite == null || transform.parent == null || captureLayer < 0)
        {
            Debug.LogWarning("배경 레이어의 SpriteRenderer와 BackgroundBlur 레이어 설정을 확인하세요.", this);
            enabled = false;
            return;
        }

        foreach (BackgroundBlur other in instances)
        {
            if (other.transform.parent == transform.parent)
            {
                Debug.LogWarning("같은 배경 묶음에는 블러 경계를 하나만 지정하세요.", this);
                enabled = false;
                return;
            }
        }

        Material template = Resources.Load<Material>("BackgroundBlur");
        if (template == null)
        {
            Debug.LogWarning("BackgroundBlur 머티리얼이 없습니다.", this);
            enabled = false;
            return;
        }

        Light2D[] sceneLights = FindObjectsByType<Light2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        lights = new LightState[sceneLights.Length];
        for (int i = 0; i < sceneLights.Length; i++)
        {
            lights[i] = new LightState
            {
                Light = sceneLights[i],
                Renderer = sceneLights[i].GetComponent<Renderer>()
            };
        }

        material = new Material(template);
        material.hideFlags = HideFlags.HideAndDontSave;

        foreach (Transform child in transform.parent)
        {
            SpriteRenderer renderer = child.GetComponent<SpriteRenderer>();
            if (renderer == null || renderer == boundary || !IsBehind(renderer, boundary))
            {
                continue;
            }

            GameObject copy = new("BlurSource", typeof(SpriteRenderer));
            copy.hideFlags = HideFlags.HideAndDontSave;
            copy.layer = captureLayer;
            copy.transform.SetParent(renderer.transform, false);
            SpriteRenderer copyRenderer = copy.GetComponent<SpriteRenderer>();
            copyRenderer.forceRenderingOff = true;
            sources.Add(new Source
            {
                Original = renderer,
                Copy = copyRenderer,
                WasHidden = renderer.forceRenderingOff
            });
        }

        if (sources.Count == 0)
        {
            Debug.LogWarning("지정한 경계 뒤에 배경 레이어가 없습니다.", this);
            enabled = false;
            return;
        }

        output = new GameObject("BlurComposite", typeof(MeshFilter), typeof(MeshRenderer));
        output.hideFlags = HideFlags.HideAndDontSave;
        output.layer = gameObject.layer;
        output.transform.SetParent(transform, false);
        outputRenderer = output.GetComponent<MeshRenderer>();
        outputRenderer.sharedMaterial = material;
        outputRenderer.shadowCastingMode = ShadowCastingMode.Off;
        outputRenderer.receiveShadows = false;
        outputRenderer.enabled = false;

        mesh = new Mesh
        {
            name = "BackgroundBlur",
            hideFlags = HideFlags.HideAndDontSave
        };
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = new[]
        { 0, 1, 2, 0, 2, 3 };
        output.GetComponent<MeshFilter>().sharedMesh = mesh;

        GameObject cameraObject = new("BlurCapture", typeof(Camera), typeof(UniversalAdditionalCameraData));
        cameraObject.hideFlags = HideFlags.HideAndDontSave;
        cameraObject.transform.SetParent(transform, false);
        captureCamera = cameraObject.GetComponent<Camera>();
        captureCamera.enabled = false;
        UniversalAdditionalCameraData data = cameraObject.GetComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        data.volumeLayerMask = 0;
        data.SetRenderer(0);

        Register();
    }

    private void Register()
    {
        if (instances.Count == 0)
        {
            RenderPipelineManager.beginCameraRendering += PrepareCamera;
            RenderPipelineManager.endCameraRendering += FinishCamera;
        }

        instances.Add(this);
    }

    private static bool IsBehind(SpriteRenderer renderer, SpriteRenderer target)
    {
        int layer = SortingLayer.GetLayerValueFromID(renderer.sortingLayerID);
        int targetLayer = SortingLayer.GetLayerValueFromID(target.sortingLayerID);
        if (layer != targetLayer)
        {
            return layer < targetLayer;
        }

        return renderer.sortingOrder < target.sortingOrder;
    }

    /// <summary>
    /// 원본의 조명과 움직임을 유지하며 화면에 보이는 배경만 낮은 해상도로 캡처한다.
    /// </summary>
    private void LateUpdate()
    {
        if (captureCamera == null)
        {
            return;
        }

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }

        bool visible = false;
        if (mainCamera != null && mainCamera.isActiveAndEnabled && BlurRadius > 0f
            && mainCamera.pixelWidth > 0 && mainCamera.pixelHeight > 0
            && TryUpdateMesh())
        {
            Bounds bounds = boundary.bounds;
            foreach (Source source in sources)
            {
                if (source.Original != null)
                {
                    bounds.Encapsulate(source.Original.bounds);
                }
            }

            GeometryUtility.CalculateFrustumPlanes(mainCamera, planes);
            visible = GeometryUtility.TestPlanesAABB(planes, bounds);
        }

        captureCamera.enabled = visible;
        outputRenderer.enabled = visible;
        foreach (Source source in sources)
        {
            if (source.Original == null)
            {
                source.Copy.enabled = false;
                continue;
            }

            source.Original.forceRenderingOff = source.WasHidden || visible;
            if (!visible)
            {
                continue;
            }

            SpriteRenderer copy = source.Copy;
            SpriteRenderer original = source.Original;
            copy.enabled = original.enabled && original.gameObject.activeInHierarchy && !source.WasHidden;
            copy.sprite = original.sprite;
            copy.sharedMaterial = original.sharedMaterial;
            copy.color = original.color;
            copy.flipX = original.flipX;
            copy.flipY = original.flipY;
            copy.drawMode = original.drawMode;
            copy.size = original.size;
            copy.sortingLayerID = original.sortingLayerID;
            copy.sortingOrder = original.sortingOrder;
            original.GetPropertyBlock(source.Properties);
            copy.SetPropertyBlock(source.Properties);
        }

        if (!visible)
        {
            return;
        }

        int divisor = Mathf.Clamp(ResolutionDivisor, 1, 4);
        int width = Mathf.Max(1, mainCamera.pixelWidth / divisor);
        int height = Mathf.Max(1, mainCamera.pixelHeight / divisor);
        if (texture == null || texture.width != width || texture.height != height)
        {
            ReleaseTexture();
            texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBHalf)
            {
                name = "BackgroundBlur",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.Create();
            material.mainTexture = texture;
        }

        captureCamera.CopyFrom(mainCamera);
        captureCamera.transform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
        captureCamera.rect = new Rect(0f, 0f, 1f, 1f);
        captureCamera.cullingMask = 1 << captureLayer;
        captureCamera.clearFlags = CameraClearFlags.SolidColor;
        captureCamera.backgroundColor = Color.clear;
        captureCamera.allowHDR = true;
        captureCamera.allowMSAA = false;
        captureCamera.allowDynamicResolution = false;
        captureCamera.depth = mainCamera.depth - 100f;
        captureCamera.targetTexture = texture;
        captureCamera.enabled = true;
        material.SetFloat(blurRadiusId, Mathf.Max(0f, BlurRadius) / divisor);
        outputRenderer.sortingLayerID = boundary.sortingLayerID;
        outputRenderer.sortingOrder = boundary.sortingOrder;
    }

    private bool TryUpdateMesh()
    {
        float aspect = mainCamera.aspect;
        bool orthographic = mainCamera.orthographic;
        float halfHeight = mainCamera.orthographicSize;
        Transform cameraTransform = mainCamera.transform;
        float distance = Vector3.Dot(transform.position - cameraTransform.position, cameraTransform.forward);
        if (!float.IsFinite(aspect) || aspect <= 0f || !float.IsFinite(distance))
        {
            return false;
        }

        if (orthographic && (!float.IsFinite(halfHeight) || halfHeight <= 0f))
        {
            return false;
        }

        if (!orthographic && !(distance > 0f && distance >= mainCamera.nearClipPlane && distance <= mainCamera.farClipPlane))
        {
            return false;
        }

        Matrix4x4 cameraMatrix = orthographic ? cameraTransform.localToWorldMatrix : mainCamera.cameraToWorldMatrix;
        Matrix4x4 projectionMatrix = mainCamera.projectionMatrix;
        Matrix4x4 outputMatrix = output.transform.localToWorldMatrix;
        if (hasMeshState && previousCameraMatrix.Equals(cameraMatrix)
            && previousProjectionMatrix.Equals(projectionMatrix) && previousOutputMatrix.Equals(outputMatrix)
            && previousOrthographicSize == halfHeight && previousAspect == aspect)
        {
            return true;
        }

        float determinant = projectionMatrix.determinant;
        if (!float.IsFinite(determinant) || determinant == 0f)
        {
            return false;
        }

        Matrix4x4 worldToOutput = output.transform.worldToLocalMatrix;
        if (orthographic)
        {
            Vector3 center = cameraTransform.position + cameraTransform.forward * distance;
            Vector3 right = cameraTransform.right * (halfHeight * aspect);
            Vector3 up = cameraTransform.up * halfHeight;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector2 uv = uvs[i];
                Vector3 point = center + right * (2f * uv.x - 1f) + up * (2f * uv.y - 1f);
                vertices[i] = worldToOutput.MultiplyPoint3x4(point);
            }
        }
        else
        {
            Matrix4x4 inverseProjection = projectionMatrix.inverse;
            Vector4 clipDepth = inverseProjection.GetColumn(2);
            float depthScale = clipDepth.z + distance * clipDepth.w;
            if (!float.IsFinite(depthScale) || depthScale == 0f)
            {
                return false;
            }

            Matrix4x4 cameraToOutput = worldToOutput * cameraMatrix;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector2 uv = uvs[i];
                Vector4 point = inverseProjection * new Vector4(2f * uv.x - 1f, 2f * uv.y - 1f, 0f, 1f);
                // 동차 좌표에서 카메라 기준 z = -distance 평면과 만나는 점을 구한다.
                point -= clipDepth * ((point.z + distance * point.w) / depthScale);
                if (!float.IsFinite(point.w) || point.w <= 0f)
                {
                    return false;
                }

                vertices[i] = cameraToOutput.MultiplyPoint3x4((Vector3)point / point.w);
            }
        }

        foreach (Vector3 vertex in vertices)
        {
            if (!float.IsFinite(vertex.x) || !float.IsFinite(vertex.y) || !float.IsFinite(vertex.z))
            {
                return false;
            }
        }

        mesh.vertices = vertices;
        mesh.RecalculateBounds();
        previousCameraMatrix = cameraMatrix;
        previousProjectionMatrix = projectionMatrix;
        previousOutputMatrix = outputMatrix;
        previousOrthographicSize = halfHeight;
        previousAspect = aspect;
        hasMeshState = true;
        return true;
    }

    internal static bool TryGet(Camera camera, out BackgroundBlur blur)
    {
        foreach (BackgroundBlur instance in instances)
        {
            if (instance.captureCamera == camera && camera.enabled && instance.BlurRadius > 0f)
            {
                blur = instance;
                return true;
            }
        }

        blur = null;
        return false;
    }

    private static void PrepareCamera(ScriptableRenderContext context, Camera camera)
    {
        foreach (BackgroundBlur instance in instances)
        {
            if (instance.captureCamera == camera)
            {
                foreach (LightState state in instance.lights)
                {
                    if (state.Light == null)
                    {
                        continue;
                    }

                    state.Layer = state.Light.gameObject.layer;
                    state.Light.gameObject.layer = instance.captureLayer;
                    state.Changed = true;
                    if (state.Renderer != null)
                    {
                        state.Hidden = state.Renderer.forceRenderingOff;
                        state.Renderer.forceRenderingOff = true;
                    }
                }
            }

            foreach (Source source in instance.sources)
            {
                if (source.Copy != null)
                {
                    source.Copy.forceRenderingOff = instance.captureCamera != camera;
                }
            }
        }
    }

    private static void FinishCamera(ScriptableRenderContext context, Camera camera)
    {
        foreach (BackgroundBlur instance in instances)
        {
            if (instance.captureCamera != camera)
            {
                continue;
            }

            instance.RestoreLightLayers();
            foreach (Source source in instance.sources)
            {
                if (source.Copy != null)
                {
                    source.Copy.forceRenderingOff = true;
                }
            }
        }
    }

    private void RestoreLightLayers()
    {
        if (lights == null)
        {
            return;
        }

        foreach (LightState state in lights)
        {
            if (!state.Changed)
            {
                continue;
            }

            if (state.Light != null)
            {
                state.Light.gameObject.layer = state.Layer;
            }

            if (state.Renderer != null)
            {
                state.Renderer.forceRenderingOff = state.Hidden;
            }

            state.Changed = false;
        }
    }

    private void ReleaseTexture()
    {
        if (captureCamera != null)
        {
            captureCamera.targetTexture = null;
        }

        if (texture == null)
        {
            return;
        }

        texture.Release();
        ReleaseObject(texture);
        texture = null;
    }

    private static void ReleaseObject(Object value)
    {
        if (value == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(value);
        }
        else
        {
            DestroyImmediate(value);
        }
    }

    /// <summary>
    /// 다른 시대로 전환할 때 원본 표시를 복원하고 캡처 자원은 재사용한다.
    /// </summary>
    private void OnDisable()
    {
        RestoreLightLayers();
        instances.Remove(this);
        if (instances.Count == 0)
        {
            RenderPipelineManager.beginCameraRendering -= PrepareCamera;
            RenderPipelineManager.endCameraRendering -= FinishCamera;
        }

        foreach (Source source in sources)
        {
            if (source.Original != null)
            {
                source.Original.forceRenderingOff = source.WasHidden;
            }

            if (source.Copy != null)
            {
                source.Copy.forceRenderingOff = true;
            }
        }

        if (captureCamera != null)
        {
            captureCamera.enabled = false;
        }
        else
        {
            ReleaseResources();
        }

        if (outputRenderer != null)
        {
            outputRenderer.enabled = false;
        }
    }

    private void OnDestroy()
    {
        ReleaseResources();
    }

    private void ReleaseResources()
    {
        hasMeshState = false;
        RestoreLightLayers();
        instances.Remove(this);
        if (instances.Count == 0)
        {
            RenderPipelineManager.beginCameraRendering -= PrepareCamera;
            RenderPipelineManager.endCameraRendering -= FinishCamera;
        }

        foreach (Source source in sources)
        {
            if (source.Original != null)
            {
                source.Original.forceRenderingOff = source.WasHidden;
            }

            if (source.Copy != null)
            {
                source.Copy.gameObject.SetActive(false);
                ReleaseObject(source.Copy.gameObject);
            }
        }

        sources.Clear();
        if (captureCamera != null)
        {
            captureCamera.enabled = false;
            ReleaseObject(captureCamera.gameObject);
        }

        if (output != null)
        {
            output.SetActive(false);
            ReleaseObject(output);
        }

        ReleaseTexture();
        ReleaseObject(mesh);
        ReleaseObject(material);
    }
}
