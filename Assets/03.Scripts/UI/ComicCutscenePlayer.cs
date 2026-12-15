using System;
using System.Collections;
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

    [SerializeField] private RectTransform pageRoot;
    [SerializeField] private Panel[] panels;
    [SerializeField] private UnityEngine.UI.Button skipButton;
    [SerializeField] private UnityEngine.UI.Image fadeOverlay;
    [SerializeField] private string nextSceneName = "Title";

    [SerializeField, Min(0f)] private float fadeInSeconds = 0.4f;
    [SerializeField, Min(0f)] private float revealSeconds = 0.55f;
    [SerializeField, Min(0f)] private float holdSeconds = 3.2f;
    [SerializeField, Min(0f)] private float zoomOutSeconds = 0.7f;
    [SerializeField, Min(0f)] private float finaleSeconds = 2.5f;
    [SerializeField, Min(0f)] private float fadeOutSeconds = 0.4f;
    [SerializeField, Range(1.28f, 1.35f)] private float focusZoom = 1.32f;

    [SerializeField] private Color activeFrame = new(0.72f, 0.96f, 1f);
    [SerializeField] private Color completeFrame = new(0.87f, 0.93f, 0.97f);
    [SerializeField] private Color earlierFrame = new(0.37f, 0.48f, 0.55f);
    [SerializeField] private Color earlierArtwork = new(0.65f, 0.69f, 0.73f);

    private RectTransform viewport;
    private Coroutine playback;
    private Vector2 pageOffset;
    private float pageZoom = 1f;
    private bool advanceRequested;
    private bool exiting;

    private void Start()
    {
        viewport = (RectTransform)pageRoot.parent;
        skipButton.onClick.AddListener(Exit);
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
            Exit();
            return;
        }

        if (SceneTransition.IsTransitioning)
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
        playback = null;
        Exit();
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

    private void Exit()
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

        StartCoroutine(FadeOutAndLoad());
    }

    private IEnumerator FadeOutAndLoad()
    {
        float startAlpha = fadeOverlay.color.a;
        yield return Animate(fadeOutSeconds, t => SetFade(Mathf.Lerp(startAlpha, 1f, t)));
        while (SceneTransition.IsTransitioning)
        {
            yield return null;
        }

        if (Resources.Load<SceneTransition>("SceneTransition") != null)
        {
            SceneTransition.Load(nextSceneName);
        }
        else
        {
            SceneManager.LoadScene(nextSceneName);
        }
    }

    private void SetFade(float alpha)
    {
        fadeOverlay.color = new Color(0f, 0f, 0f, alpha);
    }

    private void OnDestroy()
    {
        skipButton.onClick.RemoveListener(Exit);
    }
}
