using System.Collections.Generic;
using UnityEngine;

public sealed class InteractionFeedback : MonoBehaviour
{
    public GameObject KeyIcon;
    public ValveProgressGraphic ValveGauge;
    public Material OutlineMaterial;
    public Material BoundsMaterial;
    public Color PresentColor = new(0.05f, 0.85f, 1f, 1f);
    public Color PastColor = new(0.9f, 1f, 0.05f, 1f);
    [Min(0.001f)] public float OutlineWidth = 0.025f;

    private static readonly Vector2[] offsets =
    {
        Vector2.left, Vector2.right, Vector2.up, Vector2.down,
        new(-0.707f, -0.707f), new(-0.707f, 0.707f),
        new(0.707f, -0.707f), new(0.707f, 0.707f)
    };
    private readonly List<SpriteRenderer> outlines = new();
    private readonly List<SpriteRenderer> sources = new();
    private readonly List<Renderer> fallbackSources = new();
    private LineRenderer boundsOutline;
    private readonly Vector3[] boundsPoints = new Vector3[5];
    private MaterialPropertyBlock boundsProperties;
    private Interactable target;
    private PlayerInteractor player;
    private Collider2D playerCollider;
    private TimeFlag flag;
    private bool wasVisible;

    public void Initialize(PlayerInteractor owner)
    {
        player = owner;
        playerCollider = player != null ? player.GetComponent<Collider2D>() : null;
        EnsureOutlineCount(16);
        Show(null, TimeFlag.Present);
    }

    public void Show(Interactable next, TimeFlag currentFlag)
    {
        flag = currentFlag;
        if (target == next)
        {
            return;
        }

        target = next;
        sources.Clear();
        fallbackSources.Clear();
        if (target != null)
        {
            Transform visual = target.transform;
            if (target is MirrorReflector2D mirror)
            {
                visual = mirror.VisualRoot;
            }

            if (visual != null)
            {
                visual.GetComponentsInChildren(true, sources);
            }

            if (target is RollingCarrier)
            {
                for (int i = sources.Count - 1; i >= 0; i--)
                {
                    if (sources[i].GetComponentInParent<MirrorReflector2D>() != null)
                    {
                        sources.RemoveAt(i);
                    }
                }
            }

            if (sources.Count == 0)
            {
                target.GetComponentsInChildren(true, fallbackSources);
            }
        }

        if (fallbackSources.Count > 0 && boundsOutline == null)
        {
            GameObject child = new("InteractionBounds", typeof(LineRenderer));
            child.transform.SetParent(transform, false);
            boundsOutline = child.GetComponent<LineRenderer>();
            boundsOutline.sharedMaterial = BoundsMaterial;
            boundsOutline.useWorldSpace = true;
            boundsOutline.positionCount = 5;
            boundsOutline.sortingLayerName = "Foreground";
            boundsOutline.sortingOrder = 300;
        }

        EnsureOutlineCount(sources.Count * offsets.Length);
    }

    private void EnsureOutlineCount(int count)
    {
        while (outlines.Count < count)
        {
            GameObject child = new("InteractionOutline", typeof(SpriteRenderer));
            child.transform.SetParent(transform, false);
            SpriteRenderer renderer = child.GetComponent<SpriteRenderer>();
            renderer.sharedMaterial = OutlineMaterial;
            renderer.enabled = false;
            outlines.Add(renderer);
        }
    }

    private void LateUpdate()
    {
        bool visible = target != null && player != null && player.isActiveAndEnabled
            && Time.timeScale > 0f && target.CanInteractWith(player, flag);
        if (!visible)
        {
            if (KeyIcon.activeSelf)
            {
                KeyIcon.SetActive(false);
            }

            if (ValveGauge.gameObject.activeSelf)
            {
                ValveGauge.gameObject.SetActive(false);
            }

            if (wasVisible)
            {
                foreach (SpriteRenderer outline in outlines)
                {
                    outline.enabled = false;
                }

                if (boundsOutline != null)
                {
                    boundsOutline.enabled = false;
                }
            }

            wasVisible = false;
            return;
        }

        wasVisible = true;
        if (!KeyIcon.activeSelf)
        {
            KeyIcon.SetActive(true);
        }

        Color tint = PresentColor;
        if (flag == TimeFlag.Past)
        {
            tint = PastColor;
        }

        Bounds bounds = new();
        bool hasBounds = false;
        for (int i = 0; i < outlines.Count; i++)
        {
            SpriteRenderer outline = outlines[i];
            int index = i / offsets.Length;
            bool enabled = visible && index < sources.Count && sources[index] != null
                && sources[index].enabled && sources[index].gameObject.activeInHierarchy && sources[index].sprite != null;
            outline.enabled = enabled;
            if (!enabled)
            {
                continue;
            }

            SpriteRenderer source = sources[index];
            outline.sprite = source.sprite;
            outline.flipX = source.flipX;
            outline.flipY = source.flipY;
            outline.drawMode = source.drawMode;
            outline.size = source.size;
            outline.color = tint;
            outline.sortingLayerID = source.sortingLayerID;
            outline.sortingOrder = source.sortingOrder - 1;
            outline.maskInteraction = source.maskInteraction;
            outline.transform.SetPositionAndRotation(source.transform.position + (Vector3)(offsets[i % offsets.Length] * OutlineWidth), source.transform.rotation);
            outline.transform.localScale = source.transform.lossyScale;
            if (i % offsets.Length != 0)
            {
                continue;
            }

            if (!hasBounds)
            {
                bounds = source.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(source.bounds);
            }
        }

        foreach (Renderer source in fallbackSources)
        {
            if (!visible || source == null || !source.enabled || !source.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (!hasBounds)
            {
                bounds = source.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(source.bounds);
            }
        }

        if (boundsOutline != null)
        {
            boundsOutline.enabled = visible && hasBounds && fallbackSources.Count > 0;
            if (boundsOutline.enabled)
            {
                boundsPoints[0] = new Vector3(bounds.min.x, bounds.min.y, 0f);
                boundsPoints[1] = new Vector3(bounds.min.x, bounds.max.y, 0f);
                boundsPoints[2] = new Vector3(bounds.max.x, bounds.max.y, 0f);
                boundsPoints[3] = new Vector3(bounds.max.x, bounds.min.y, 0f);
                boundsPoints[4] = boundsPoints[0];
                boundsOutline.SetPositions(boundsPoints);
                boundsOutline.widthMultiplier = OutlineWidth;
                if (boundsProperties == null)
                {
                    boundsProperties = new MaterialPropertyBlock();
                }

                boundsProperties.SetColor("_BaseColor", tint);
                boundsOutline.SetPropertyBlock(boundsProperties);
            }
        }

        if (visible)
        {
            Vector3 position = target.transform.position;
            if (hasBounds)
            {
                position = new Vector3(bounds.center.x, bounds.max.y, 0f);
            }

            KeyIcon.transform.position = target.FeedbackAnchor != null
                ? target.FeedbackAnchor.position
                : position + Vector3.up * 0.42f;
        }

        SewerValve valve = target as SewerValve;
        bool turning = visible && valve != null && valve.Progress > 0f;
        ValveGauge.gameObject.SetActive(turning);
        if (turning)
        {
            ValveGauge.transform.position = new Vector3(playerCollider.bounds.center.x, playerCollider.bounds.max.y + 0.55f, 0f);
            ValveGauge.Progress = valve.Progress;
            ValveGauge.color = tint;
        }
    }
}
