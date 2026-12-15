using System.Collections.Generic;
using UnityEngine;

public sealed class UltravioletLight : MonoBehaviour
{
    public Collider2D LightArea;
    public Renderer BeamRenderer;
    public float RespawnBelowY = -20f;

    private static int lastSyncFrame = -1;

    private TimeShiftController timeShift;
    private TimeFlagWolrdRoot worldRoot;
    private RollingCarrier carrier;
    private Rigidbody2D cartBody;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private Collider2D[] hits = new Collider2D[32];
    private readonly HashSet<UltravioletCode> codes = new();
    private readonly HashSet<UltravioletCode> previousCodes = new();
    private readonly Dictionary<Collider2D, UltravioletCode> codeCache = new();

    private void Awake()
    {
        timeShift = FindFirstObjectByType<TimeShiftController>();
        worldRoot = GetComponentInParent<TimeFlagWolrdRoot>(true);
        carrier = GetComponentInParent<RollingCarrier>();
        if (carrier != null)
        {
            cartBody = carrier.GetComponent<Rigidbody2D>();
            startPosition = carrier.transform.position;
            startRotation = carrier.transform.rotation;
        }

        if (LightArea == null)
        {
            Debug.LogError("UltravioletLight의 Light Area를 설정해 주세요.", this);
            enabled = false;
        }
    }

    private void Update()
    {
        if (carrier != null && carrier.transform.position.y < RespawnBelowY)
        {
            RespawnCart();
        }

        bool active = false;
        if (timeShift != null)
        {
            active = timeShift.IsReady && timeShift.CurrentFlag == TimeFlag.Past;
        }
        else if (worldRoot != null)
        {
            active = worldRoot.TimeFlag == TimeFlag.Past;
        }

        if (BeamRenderer != null && BeamRenderer.enabled != active)
        {
            BeamRenderer.enabled = active;
        }

        if (!active || LightArea == null || !LightArea.enabled || !LightArea.gameObject.activeInHierarchy)
        {
            if (previousCodes.Count > 0)
            {
                ClearExposure();
            }

            return;
        }

        if (lastSyncFrame != Time.frameCount)
        {
            Physics2D.SyncTransforms();
            lastSyncFrame = Time.frameCount;
        }

        if (GameSfx.TryGetListener(out Vector2 listener))
        {
            GameSfx.Loop(this, GameSfx.Cue.CT010_ZoneHold, LightArea.ClosestPoint(listener));
        }

        int count = LightArea.Overlap(ContactFilter2D.noFilter, hits);
        while (count == hits.Length)
        {
            System.Array.Resize(ref hits, hits.Length * 2);
            count = LightArea.Overlap(ContactFilter2D.noFilter, hits);
        }

        codes.Clear();
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = hits[i];
            if (!codeCache.TryGetValue(hit, out UltravioletCode code))
            {
                code = hit.GetComponentInParent<UltravioletCode>();
                codeCache[hit] = code;
            }

            if (code != null && code.isActiveAndEnabled)
            {
                codes.Add(code);
            }
        }

        foreach (UltravioletCode code in previousCodes)
        {
            if (code != null && !codes.Contains(code))
            {
                code.SetIlluminated(this, false);
            }
        }

        previousCodes.Clear();

        foreach (UltravioletCode code in codes)
        {
            code.SetIlluminated(this, true);
            previousCodes.Add(code);
        }
    }

    public void RespawnCart()
    {
        if (carrier == null)
        {
            return;
        }

        ClearExposure();
        carrier.transform.SetPositionAndRotation(startPosition, startRotation);
        if (cartBody != null)
        {
            cartBody.position = startPosition;
            cartBody.rotation = startRotation.eulerAngles.z;
            cartBody.linearVelocity = Vector2.zero;
            cartBody.angularVelocity = 0f;
        }

        carrier.RestoreState();
        Physics2D.SyncTransforms();
    }

    private void ClearExposure()
    {
        foreach (UltravioletCode code in previousCodes)
        {
            if (code != null)
            {
                code.SetIlluminated(this, false);
            }
        }

        previousCodes.Clear();
    }

    private void OnDisable()
    {
        ClearExposure();
        if (BeamRenderer != null)
        {
            BeamRenderer.enabled = false;
        }
    }
}
