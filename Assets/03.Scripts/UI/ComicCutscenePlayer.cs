using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class ComicCutscenePlayer : MonoBehaviour
{
    [Serializable]
    private sealed class Panel
    {
        public UnityEngine.UI.Image frame;
        public UnityEngine.UI.Image artwork;
        public CanvasGroup visibility;
        public UnityEngine.UI.Image progress;
        public Vector2 slideOffset;

        public RectTransform Root => frame.rectTransform;
    }

    [Serializable]
    private struct Credit
    {
        public string role;
        public string memberName;

        public Credit(string role, string memberName)
        {
            this.role = role;
            this.memberName = memberName;
        }
    }

    [SerializeField] private RectTransform pageRoot;
    [SerializeField] private Panel[] panels;
    [SerializeField] private UnityEngine.UI.Button skipButton;
    [SerializeField] private UnityEngine.UI.Image fadeOverlay;
    [SerializeField] private string nextSceneName = "Title";

    [SerializeField, Min(0f)] private float fadeInSeconds = 0.4f;
    [SerializeField, Min(0f)] private float revealSeconds = 0.55f;
    [SerializeField, Min(0f)] private float holdSeconds = 3.2f;
    [SerializeField, Min(0f)] private float zoomOutSeconds = 0.7f;
    [SerializeField, Min(0f)] private float finaleSeconds = 1.8f;
    [SerializeField, Min(0f)] private float fadeOutSeconds = 0.4f;
    [SerializeField, Range(1.28f, 1.35f)] private float focusZoom = 1.32f;

    [SerializeField] private Color activeFrame = new(0.72f, 0.96f, 1f);
    [SerializeField] private Color completeFrame = new(0.87f, 0.93f, 0.97f);
    [SerializeField] private Color earlierFrame = new(0.37f, 0.48f, 0.55f);
    [SerializeField] private Color earlierArtwork = new(0.65f, 0.69f, 0.73f);

    [SerializeField] private GameObject comicProgress;
    [SerializeField] private TMP_FontAsset creditsFont;
    [SerializeField] private AudioSource bgmSource;
    [SerializeField] private AudioClip creditsBgm;
    [SerializeField, Range(0f, 1f)] private float creditsBgmVolume = 0.45f;
    [SerializeField] private Credit[] credits =
    {
        new("Producer / System Design", "최승익"),
        new("Team Leader / Content Design", "남아름"),
        new("Project Manager / Programming", "이재원"),
        new("Art Director / Illustration", "오윤빈"),
        new("2D Animation", "박정훈"),
        new("Background Art", "이재아"),
        new("Prop Art", "차수현"),
        new("UI / UX Design", "이경서"),
        new("Concept Art / 2D Graphic", "나규희")
    };
    [SerializeField] private Credit[] specialThanks =
    {
        new("Academic Advisor", "김정선")
    };

    private const float CreditsScrollSpeed = 78f;
    private const float CreditsFastMultiplier = 2.75f;
    private static readonly Color CreditsGold = new(0.76f, 0.69f, 0.55f);

    private RectTransform viewport;
    private Coroutine playback;
    private Vector2 pageOffset;
    private float pageZoom = 1f;
    private bool advanceRequested;
    private bool showingCredits;
    private bool exiting;

    private void Start()
    {
        viewport = (RectTransform)pageRoot.parent;
        skipButton.onClick.AddListener(Skip);
        SetFade(1f);
        foreach (Panel panel in panels)
        {
            panel.visibility.alpha = 0f;
        }

        playback = StartCoroutine(Play());
    }

    private void Update()
    {
        if (exiting)
        {
            return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            Skip();
            return;
        }

        if (showingCredits || SceneTransition.IsTransitioning)
        {
            return;
        }

        Mouse mouse = Mouse.current;
        bool pageClicked = mouse != null && mouse.leftButton.wasPressedThisFrame
            && !RectTransformUtility.RectangleContainsScreenPoint(
                (RectTransform)skipButton.transform, mouse.position.ReadValue());
        bool nextKeyPressed = keyboard != null && (keyboard.spaceKey.wasPressedThisFrame
            || keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame
            || keyboard.fKey.wasPressedThisFrame);
        advanceRequested |= pageClicked || nextKeyPressed;
    }

    private void LateUpdate()
    {
        if (showingCredits && !viewport.gameObject.activeSelf)
        {
            return;
        }

        float fit = Mathf.Max(0f, Mathf.Min(viewport.rect.width / 1920f, viewport.rect.height / 900f));
        pageRoot.localScale = Vector3.one * (fit * pageZoom);
        pageRoot.anchoredPosition = pageOffset * fit;
    }

    private IEnumerator Play()
    {
        while (SceneTransition.IsTransitioning)
        {
            yield return null;
        }

        yield return Animate(fadeInSeconds, t => SetFade(1f - t));

        for (int i = 0; i < panels.Length; i++)
        {
            Panel panel = panels[i];
            Panel previous = i > 0 ? panels[i - 1] : null;
            Vector2 center = panel.Root.anchoredPosition;
            Vector2 startOffset = pageOffset;
            Vector2 focusOffset = -center * (focusZoom - 0.5f);
            float startZoom = pageZoom;
            panel.Root.SetAsLastSibling();
            panel.progress.color = activeFrame;
            advanceRequested = false;

            yield return Animate(revealSeconds, t =>
            {
                float eased = EaseOutCubic(t);
                pageOffset = Vector2.Lerp(startOffset, focusOffset, eased);
                pageZoom = Mathf.Lerp(startZoom, focusZoom, eased);
                panel.Root.anchoredPosition = center + panel.slideOffset * (1f - eased);
                panel.Root.localScale = Vector3.one * Mathf.Lerp(0.94f, 1.035f, eased);
                panel.visibility.alpha = eased;
                panel.frame.color = activeFrame;

                if (previous != null)
                {
                    previous.frame.color = Color.Lerp(activeFrame, earlierFrame, eased);
                    previous.artwork.color = Color.Lerp(Color.white, earlierArtwork, eased);
                    previous.Root.localScale = Vector3.one * Mathf.Lerp(1.035f, 1f, eased);
                    previous.progress.color = completeFrame;
                }
            }, true);

            yield return Animate(holdSeconds, t =>
            {
                panel.artwork.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.05f, t);
            }, true);
        }

        Vector2 finaleOffset = pageOffset;
        float finaleZoom = pageZoom;
        yield return Animate(zoomOutSeconds, t =>
        {
            float eased = Mathf.SmoothStep(0f, 1f, t);
            pageOffset = Vector2.Lerp(finaleOffset, Vector2.zero, eased);
            pageZoom = Mathf.Lerp(finaleZoom, 1f, eased);

            for (int i = 0; i < panels.Length; i++)
            {
                Panel panel = panels[i];
                bool last = i == panels.Length - 1;
                panel.Root.localScale = Vector3.one * Mathf.Lerp(last ? 1.035f : 1f, 1f, eased);
                panel.frame.color = Color.Lerp(last ? activeFrame : earlierFrame, completeFrame, eased);
                panel.artwork.color = Color.Lerp(last ? Color.white : earlierArtwork, Color.white, eased);
                panel.artwork.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.05f, 1f, eased);
                panel.progress.color = completeFrame;
            }
        }, true);

        yield return Animate(finaleSeconds, _ =>
        {
        }, true);

        if (creditsFont != null)
        {
            yield return PlayCredits();
        }

        playback = null;
        Exit(false);
    }

    private IEnumerator PlayCredits()
    {
        showingCredits = true;
        yield return Animate(0.7f, t => SetFade(Mathf.SmoothStep(0f, 1f, t)));
        StartCreditsBgm();

        RectTransform canvas = (RectTransform)transform;
        GameObject background = new("Credits Background", typeof(UnityEngine.UI.Image));
        RectTransform backgroundRect = (RectTransform)background.transform;
        backgroundRect.SetParent(canvas, false);
        backgroundRect.SetSiblingIndex(viewport.GetSiblingIndex());
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;
        UnityEngine.UI.Image black = background.GetComponent<UnityEngine.UI.Image>();
        black.color = Color.black;
        black.raycastTarget = false;
        viewport.gameObject.SetActive(false);
        if (comicProgress != null)
        {
            comicProgress.SetActive(false);
        }

        RectTransform roll = CreateCreditElement("Credits Roll", backgroundRect, 0f, 0f, 0f);
        AddCreditText(roll, "TAKE-OVER", 0f, 94f, Color.white, 13f, FontStyles.Bold);
        AddCreditText(roll, "END CREDITS", 106f, 28f, CreditsGold, 9f);
        AddCreditRule(roll, 170f);

        float row = 280f;
        foreach (Credit credit in credits)
        {
            AddCreditText(roll, credit.role, row, 33f, CreditsGold, 1.2f);
            AddCreditText(roll, credit.memberName, row + 54f, 51f, Color.white, 3f);
            row += 151f;
        }

        if (specialThanks != null && specialThanks.Length > 0)
        {
            AddCreditRule(roll, row + 12f);
            AddCreditText(roll, "SPECIAL THANKS", row + 72f, 28f, CreditsGold, 9f);
            row += 156f;
            foreach (Credit thanks in specialThanks)
            {
                AddCreditText(roll, thanks.role, row, 33f, CreditsGold, 1.2f);
                AddCreditText(roll, thanks.memberName, row + 54f, 51f, Color.white, 3f);
                row += 151f;
            }
        }

        float finale = row + 66f;
        AddCreditRule(roll, finale - 87f);
        AddCreditText(roll, "THANK YOU FOR PLAYING", finale, 61f, Color.white, 6f, FontStyles.Bold);

        SetFade(0f);
        float distance = 0f;
        float speed = CreditsScrollSpeed;
        const float brakingDistance = 80f;
        while (true)
        {
            float scale = Mathf.Min(1f, canvas.rect.width / 1320f);
            float start = canvas.rect.height * 0.5f / scale + 72f;
            float travel = start + finale;
            roll.localScale = Vector3.one * scale;
            if (distance >= travel)
            {
                roll.anchoredPosition = Vector2.up * (finale * scale);
                break;
            }

            roll.anchoredPosition = Vector2.up * ((distance - start) * scale);
            bool fast = Keyboard.current?.spaceKey.isPressed == true || Mouse.current?.leftButton.isPressed == true;
            float targetSpeed = CreditsScrollSpeed * (fast ? CreditsFastMultiplier : 1f);
            speed = Mathf.MoveTowards(speed, targetSpeed, CreditsScrollSpeed * 9f * Time.unscaledDeltaTime);
            float brake = Mathf.Sqrt(Mathf.Clamp01((travel - distance) / brakingDistance));
            distance = Mathf.Min(travel, distance + speed * brake * Time.unscaledDeltaTime);
            yield return null;
        }

        yield return new WaitForSecondsRealtime(2f);
    }

    private void StartCreditsBgm()
    {
        if (creditsBgm == null)
        {
            return;
        }

        if (bgmSource == null)
        {
            bgmSource = FindFirstObjectByType<AudioSource>();
        }

        if (bgmSource == null)
        {
            return;
        }

        bgmSource.Stop();
        bgmSource.clip = creditsBgm;
        bgmSource.volume = creditsBgmVolume;
        bgmSource.loop = true;
        bgmSource.Play();
    }

    private void AddCreditText(RectTransform roll, string content, float offset, float size, Color color,
        float spacing, FontStyles style = FontStyles.Normal)
    {
        RectTransform element = CreateCreditElement(content, roll, offset, 1280f, size * 1.5f);
        TextMeshProUGUI label = element.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = creditsFont;
        label.text = content;
        label.fontSize = size;
        label.color = color;
        label.fontStyle = style;
        label.characterSpacing = spacing;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.richText = false;
        label.raycastTarget = false;
    }

    private static void AddCreditRule(RectTransform roll, float offset)
    {
        RectTransform element = CreateCreditElement("Divider", roll, offset, 156f, 2f);
        UnityEngine.UI.Image rule = element.gameObject.AddComponent<UnityEngine.UI.Image>();
        rule.color = CreditsGold * new Color(0.58f, 0.58f, 0.58f, 1f);
        rule.raycastTarget = false;
    }

    private static RectTransform CreateCreditElement(string objectName, RectTransform parent, float offset,
        float width, float height)
    {
        RectTransform element = (RectTransform)new GameObject(objectName, typeof(RectTransform)).transform;
        element.SetParent(parent, false);
        element.anchorMin = element.anchorMax = new Vector2(0.5f, 0.5f);
        element.sizeDelta = new Vector2(width, height);
        element.anchoredPosition = Vector2.down * offset;
        return element;
    }

    private IEnumerator Animate(float seconds, Action<float> apply, bool allowAdvance = false)
    {
        for (float elapsed = 0f; elapsed < seconds; elapsed += Time.unscaledDeltaTime)
        {
            if (allowAdvance && advanceRequested)
            {
                break;
            }

            apply(elapsed / seconds);
            yield return null;
        }

        advanceRequested = false;
        apply(1f);
    }

    private static float EaseOutCubic(float t)
    {
        float remaining = 1f - t;
        return 1f - remaining * remaining * remaining;
    }

    private void Skip()
    {
        Exit(true);
    }

    private void Exit(bool immediate)
    {
        if (exiting)
        {
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(nextSceneName))
        {
            Debug.LogError($"컷씬의 다음 씬을 빌드 목록에서 찾을 수 없습니다. ({nextSceneName})", this);
            return;
        }

        exiting = true;
        skipButton.interactable = false;
        fadeOverlay.raycastTarget = true;
        if (playback != null)
        {
            StopCoroutine(playback);
        }

        StartCoroutine(FadeOutAndLoad(immediate));
    }

    private IEnumerator FadeOutAndLoad(bool immediate)
    {
        if (immediate)
        {
            SetFade(1f);
        }
        else
        {
            float startAlpha = fadeOverlay.color.a;
            yield return Animate(fadeOutSeconds, t => SetFade(Mathf.Lerp(startAlpha, 1f, Mathf.SmoothStep(0f, 1f, t))));
        }

        while (SceneTransition.IsTransitioning)
        {
            yield return null;
        }

        if (!immediate && Resources.Load<SceneTransition>("SceneTransition") != null)
        {
            SceneTransition.Load(nextSceneName);
        }
        else
        {
            yield return SceneManager.LoadSceneAsync(nextSceneName);
        }
    }

    private void SetFade(float alpha)
    {
        fadeOverlay.color = new Color(0f, 0f, 0f, alpha);
    }

    private void OnDestroy()
    {
        skipButton.onClick.RemoveListener(Skip);
    }
}
