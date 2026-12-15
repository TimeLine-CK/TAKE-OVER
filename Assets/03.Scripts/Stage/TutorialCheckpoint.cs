using UnityEngine;

public sealed class TutorialCheckpoint : Checkpoint
{
    [Tooltip("현재 시대의 비활성 체크포인트 스프라이트")]
    [SerializeField] private Sprite presentInactiveSprite;
    [Tooltip("현재 시대의 활성 체크포인트 스프라이트")]
    [SerializeField] private Sprite presentActiveSprite;
    [Tooltip("과거 시대의 비활성 체크포인트 스프라이트")]
    [SerializeField] private Sprite pastInactiveSprite;
    [Tooltip("과거 시대의 활성 체크포인트 스프라이트")]
    [SerializeField] private Sprite pastActiveSprite;

    private TimeShiftController timeShift;
    private bool isActivated;

    protected override void OnEnable()
    {
        TrySubscribe();
        base.OnEnable();
    }

    protected override void OnDisable()
    {
        if (timeShift != null)
        {
            timeShift.WorldChanged -= ApplySprite;
        }

        timeShift = null;
        base.OnDisable();
    }

    private void Update()
    {
        // 컨트롤러가 늦게 생성되면 연결하는 즉시 현재 시대를 반영한다.
        if (timeShift == null && TrySubscribe())
        {
            ApplySprite(timeShift.CurrentFlag);
        }
    }

    private bool TrySubscribe()
    {
        timeShift = FindFirstObjectByType<TimeShiftController>(FindObjectsInactive.Include);
        if (timeShift == null)
        {
            return false;
        }

        timeShift.WorldChanged += ApplySprite;
        return true;
    }

    public override void SetActivated(bool activated)
    {
        isActivated = activated;
        ApplySprite(timeShift != null ? timeShift.CurrentFlag : TimeFlag.Present);
    }

    private void ApplySprite(TimeFlag flag)
    {
        Sprite sprite = isActivated ? presentActiveSprite : presentInactiveSprite;
        if (flag == TimeFlag.Past)
        {
            sprite = isActivated ? pastActiveSprite : pastInactiveSprite;
        }

        if (sprite == null)
        {
            base.SetActivated(isActivated);
            return;
        }

        if (TargetSpriteRenderer != null)
        {
            TargetSpriteRenderer.sprite = sprite;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying)
        {
            return;
        }

        UnityEditor.EditorApplication.delayCall -= UpdateEditorPreview;
        UnityEditor.EditorApplication.delayCall += UpdateEditorPreview;
    }

    private void UpdateEditorPreview()
    {
        if (this == null || UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || presentInactiveSprite == null)
        {
            return;
        }

        SpriteRenderer target = TargetSpriteRenderer;
        if (target == null)
        {
            target = GetComponentInChildren<SpriteRenderer>(true);
        }

        if (target != null && target.sprite != presentInactiveSprite)
        {
            target.sprite = presentInactiveSprite;
        }
    }
#endif
}
