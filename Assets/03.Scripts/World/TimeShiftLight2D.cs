using UnityEngine;
using UnityEngine.Rendering.Universal;

[DisallowMultipleComponent]
[RequireComponent(typeof(Light2D))]
public sealed class TimeShiftLight2D : MonoBehaviour
{
    [SerializeField, Min(0f)] private float presentIntensity = 0.35f;
    [SerializeField, Min(0f)] private float pastIntensity = 0.46f;
    [SerializeField] private bool disableWhenZero = true;

    private Light2D target;
    private TimeShiftController timeShift;

    private void OnEnable()
    {
        target = GetComponent<Light2D>();
        timeShift = GetComponentInParent<TimeShiftController>(true);
        if (timeShift == null)
        {
            timeShift = FindFirstObjectByType<TimeShiftController>(FindObjectsInactive.Include);
        }

        if (timeShift != null)
        {
            timeShift.WorldChanged += Apply;
        }

        Apply(timeShift != null ? timeShift.CurrentFlag : TimeFlag.Present);
    }

    private void OnDisable()
    {
        if (timeShift != null)
        {
            timeShift.WorldChanged -= Apply;
        }
    }

    private void Apply(TimeFlag flag)
    {
        float intensity = flag == TimeFlag.Past ? pastIntensity : presentIntensity;
        target.intensity = intensity;
        target.enabled = !disableWhenZero || intensity > 0.0001f;
    }
}
