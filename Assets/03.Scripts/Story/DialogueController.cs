using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class DialogueController : MonoBehaviour
{
    [SerializeField] private TextAsset storyTable;
    [SerializeField] private RectTransform panel;
    [SerializeField] private UnityEngine.UI.Button nextButton;
    [SerializeField] private RectTransform speechBubble;
    [SerializeField] private RectTransform speechTail;
    [SerializeField] private TMP_Text speechText;
    [SerializeField] private RectTransform chatWindow;
    [SerializeField] private UnityEngine.UI.RectMask2D chatMask;
    [SerializeField] private TMP_Text speakerText;
    [SerializeField] private TMP_Text chatText;
    [SerializeField] private GameObject nextIcon;
    [Min(0f)] public float CharactersPerSecond = 40f;

    private const float ScreenMargin = 24f;
    private const float FooterClearance = 55f;
    private const float HeadGap = 8f;
    private const float SpeechHorizontalPadding = 96f;
    private const float MinSpeechWidth = 260f;
    private const float MaxSpeechWidth = 760f;

    public static bool IsOpen => instance != null && instance.isPlaying;
    public int CurrentIndex => lines[position].Index;

    private static DialogueController instance;
    private List<DialogueLine> lines;
    private int position;
    private bool isPlaying;
    private float visibleCharacters;
    private float previousTimeScale;
    private bool previousAudioPause;
    private PlayerInputReader input;
    private bool inputWasEnabled;
    private Action completed;
    private int openedFrame;
    private int lastAdvanceFrame;
    private Transform player;
    private Collider2D playerBody;
    private SpriteRenderer playerSprite;
    private TMP_Text activeText;
    private float preferredSpeechWidth;
    private readonly Dictionary<string, List<DialogueLine>> sceneIntros = new(StringComparer.Ordinal);
    private TimeShiftController timeShift;
    private PlayerInputReader stageInput;
    private Scene pendingIntro;
    private Scene playingIntro;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInstance()
    {
        instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeFirstScene()
    {
        Bootstrap();
        if (instance != null)
        {
            instance.OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }
    }

    private static void Bootstrap()
    {
        if (instance != null)
        {
            return;
        }

        DialogueController prefab = Resources.Load<DialogueController>("DialogueUI");
        if (prefab == null)
        {
            Debug.LogError("DialogueUI 프리팹이 없습니다.");
        }
        else
        {
            Instantiate(prefab);
        }
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        panel.gameObject.SetActive(false);
        nextButton.onClick.AddListener(OnNextButtonClicked);
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;

        if (storyTable == null)
        {
            return;
        }

        try
        {
            foreach (DialogueLine line in DialogueCsvParser.Parse(storyTable.text))
            {
                if (string.IsNullOrEmpty(line.Scene))
                {
                    continue;
                }

                if (!sceneIntros.TryGetValue(line.Scene, out List<DialogueLine> intro))
                {
                    intro = new List<DialogueLine>();
                    sceneIntros.Add(line.Scene, intro);
                }

                intro.Add(line);
            }
        }
        catch (FormatException exception)
        {
            Debug.LogError(storyTable.name + ": " + exception.Message, storyTable);
        }
    }

    /// <summary>
    /// 지정한 번호 범위를 검증한 뒤 대화창을 열고 게임을 일시 정지한다.
    /// </summary>
    public static bool Play(TextAsset table, int firstIndex, int lastIndex, Action onCompleted = null)
    {
        if (IsOpen || table == null || Time.timeScale <= 0f
            || SceneTransition.IsTransitioning)
        {
            return false;
        }

        TimeShiftController shift = FindFirstObjectByType<TimeShiftController>();
        if (shift != null && (!shift.IsReady || shift.IsPreparing))
        {
            return false;
        }

        Bootstrap();
        if (instance == null)
        {
            return false;
        }

        Scene scene = SceneManager.GetActiveScene();
        if (table == instance.storyTable && shift != null)
        {
            TimeFlagWolrdRoot world = shift.GetWorld(shift.CurrentFlag);
            if (world != null)
            {
                scene = world.gameObject.scene;
            }
        }

        List<DialogueLine> selected = new();
        try
        {
            List<DialogueLine> parsed = DialogueCsvParser.Parse(table.text);
            bool firstFound = false;
            bool lastFound = lastIndex == 0;
            foreach (DialogueLine line in parsed)
            {
                if (line.Index == firstIndex)
                {
                    firstFound = true;
                }

                if (line.Index == lastIndex)
                {
                    lastFound = true;
                }

                if (line.Index >= firstIndex && (lastIndex == 0 || line.Index <= lastIndex)
                                    && (table != instance.storyTable || line.Scene == scene.name))
                {
                    selected.Add(line);
                }
            }

            if (!firstFound || !lastFound)
            {
                throw new FormatException("스토리 표에서 지정한 시작·끝 번호를 찾을 수 없습니다.");
            }
        }
        catch (FormatException exception)
        {
            Debug.LogError(table.name + ": " + exception.Message, table);
            return false;
        }

        if (selected.Count == 0)
        {
            return false;
        }

        instance.Begin(selected, onCompleted, FindFirstObjectByType<PlayerInputReader>());
        return true;
    }

    public static void Cancel()
    {
        if (instance != null)
        {
            instance.Close(false);
        }
    }

    private void Begin(List<DialogueLine> selected, Action onCompleted, PlayerInputReader playerInput)
    {
        HitStopController.Cancel();
        input = playerInput;
        GameObject playerObject = input != null ? input.gameObject : GameObject.FindWithTag("Player");
        if (playerObject == null)
        {
            playerObject = FindFirstObjectByType<PlayerMotor>()?.gameObject;
        }

        if (playerObject == null)
        {
            playerObject = GameObject.Find("Player");
        }

        player = playerObject != null ? playerObject.transform : null;
        playerBody = playerObject != null ? playerObject.GetComponentInChildren<Collider2D>() : null;
        playerSprite = playerObject != null ? playerObject.GetComponentInChildren<SpriteRenderer>() : null;
        inputWasEnabled = input != null && input.enabled;
        if (inputWasEnabled)
        {
            input.GetComponent<PlayerInteractor>()?.StopInteraction();
            input.enabled = false;
        }

        previousTimeScale = Time.timeScale;
        previousAudioPause = AudioListener.pause;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        lines = selected;
        position = 0;
        completed = onCompleted;
        isPlaying = true;
        openedFrame = Time.frameCount;
        panel.gameObject.SetActive(true);
        UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        ShowLine();
    }

    private void Update()
    {
        if (!isPlaying || activeText.maxVisibleCharacters == int.MaxValue)
        {
            return;
        }

        visibleCharacters += CharactersPerSecond * Time.unscaledDeltaTime;
        if (CharactersPerSecond <= 0f || visibleCharacters >= activeText.textInfo.characterCount)
        {
            FinishTyping();
        }
        else
        {
            activeText.maxVisibleCharacters = Mathf.FloorToInt(visibleCharacters);
        }
    }

    private void FinishTyping()
    {
        activeText.maxVisibleCharacters = int.MaxValue;
        nextIcon.SetActive(activeText == chatText);
    }

    private void OnNextButtonClicked()
    {
        // 마우스 클릭은 누른 프레임에 처리하므로 버튼의 뗌 이벤트는 건너뛴다.
        if (Mouse.current?.leftButton.wasReleasedThisFrame != true)
        {
            Advance();
        }
    }

    public void Advance()
    {
        int frame = Time.frameCount;
        if (!isPlaying || frame <= openedFrame || frame == lastAdvanceFrame)
        {
            return;
        }

        lastAdvanceFrame = frame;
        if (activeText.maxVisibleCharacters < activeText.textInfo.characterCount)
        {
            FinishTyping();
            return;
        }

        if (position + 1 < lines.Count)
        {
            position++;
            ShowLine();
        }
        else
        {
            Close(true);
        }
    }

    private void ShowLine()
    {
        DialogueLine line = lines[position];

        string speaker = line.Character.Trim();
        bool isPlayer = speaker is "서진" or "주인공"
            || speaker.Equals("Seojin", StringComparison.OrdinalIgnoreCase)
            || speaker.Equals("Player", StringComparison.OrdinalIgnoreCase);
        speechBubble.gameObject.SetActive(isPlayer);
        chatWindow.gameObject.SetActive(!isPlayer);
        if (!isPlayer)
        {
            speakerText.text = speaker switch
            {
                "나리에이션" => "내레이션",
                "Mystery" => "미스터리",
                _ => speaker
            };
            speakerText.gameObject.SetActive(speaker.Length > 0);
            // 화자 탭이 배경 이미지에 포함되어 있어 빈 화자일 때 위쪽 33px을 가린다.
            chatMask.padding = speaker.Length > 0 ? Vector4.zero : new Vector4(0f, 0f, 0f, 33f);
        }

        activeText = isPlayer ? speechText : chatText;
        if (isPlayer)
        {
            speechText.maxVisibleLines = 2;
            preferredSpeechWidth = speechText.GetPreferredValues(line.Text).x + SpeechHorizontalPadding;
            ResizeSpeechBubble(panel.rect.width);
        }

        activeText.text = line.Text;
        activeText.maxVisibleCharacters = int.MaxValue;
        activeText.ForceMeshUpdate();
        visibleCharacters = 0f;
        if (CharactersPerSecond > 0f && activeText.textInfo.characterCount > 0)
        {
            activeText.maxVisibleCharacters = 0;
            nextIcon.SetActive(false);
        }
        else
        {
            FinishTyping();
        }
    }

    private void ResizeSpeechBubble(float panelWidth)
    {
        float availableWidth = Mathf.Clamp(panelWidth - 2f * ScreenMargin, MinSpeechWidth, MaxSpeechWidth);
        float width = Mathf.Clamp(Mathf.Ceil(preferredSpeechWidth), MinSpeechWidth, availableWidth);
        Vector2 size = speechBubble.sizeDelta;
        if (size.x == width)
        {
            return;
        }

        speechBubble.sizeDelta = new Vector2(width, size.y);
        Vector2 tailTip = speechTail.anchoredPosition;
        speechBubble.pivot = new Vector2(tailTip.x / width, tailTip.y / size.y);
    }

    /// <summary>
    /// 플레이어 머리 위치를 UI 좌표로 옮기고 말풍선이 화면을 벗어나지 않도록 보정한다.
    /// </summary>
    private void LateUpdate()
    {
        if (isPlaying)
        {
            Keyboard keyboard = Keyboard.current;
            if (Mouse.current?.leftButton.wasPressedThisFrame == true
                || (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame
                    || keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)))
            {
                Advance();
            }
        }

        TryPlaySceneIntro();
        if (!isPlaying)
        {
            return;
        }

        Rect bounds = panel.rect;
        if (activeText == chatText)
        {
            float widthScale = Mathf.Clamp01((bounds.width - 2f * ScreenMargin) / chatWindow.rect.width);
            chatWindow.localScale = Vector3.one * widthScale;
            return;
        }

        ResizeSpeechBubble(bounds.width);
        Rect bubble = speechBubble.rect;
        float scale = Mathf.Clamp01(Mathf.Min((bounds.width - 2f * ScreenMargin) / bubble.width,
            (bounds.height - FooterClearance - ScreenMargin) / bubble.height));
        speechBubble.localScale = Vector3.one * scale;
        Vector2 point = bounds.center - bubble.center * scale;
        Camera worldCamera = Camera.main;
        if (player != null && worldCamera != null)
        {
            Bounds headBounds = playerBody != null && playerBody.enabled ? playerBody.bounds
                : playerSprite != null && playerSprite.enabled ? playerSprite.bounds
                : new Bounds(player.position, Vector3.zero);
            Vector3 head = new(headBounds.center.x, headBounds.max.y, headBounds.center.z);
            Vector3 screen = worldCamera.WorldToScreenPoint(head);
            if (screen.z > 0f
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(panel, screen, null, out Vector2 localHead))
            {
                point = localHead + Vector2.up * HeadGap;
            }
        }

        // 말풍선의 피벗은 원본 이미지의 꼬리 끝이다.
        float x = Mathf.Clamp(point.x, bounds.xMin + ScreenMargin - bubble.xMin * scale,
            bounds.xMax - ScreenMargin - bubble.xMax * scale);
        float y = Mathf.Clamp(point.y, bounds.yMin + FooterClearance - bubble.yMin * scale,
            bounds.yMax - ScreenMargin - bubble.yMax * scale);
        speechBubble.anchoredPosition = new Vector2(x, y) - bounds.center;
    }

    private void Close(bool finished)
    {
        if (!isPlaying)
        {
            return;
        }

        isPlaying = false;
        playingIntro = default;
        panel.gameObject.SetActive(false);
        Time.timeScale = previousTimeScale;
        AudioListener.pause = previousAudioPause;
        if (input != null && inputWasEnabled)
        {
            input.enabled = true;
        }

        input = null;
        Action callback = completed;
        completed = null;
        if (finished)
        {
            callback?.Invoke();
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single)
        {
            return;
        }

        Close(false);
        if (timeShift != null)
        {
            timeShift.WorldChanged -= OnWorldChanged;
        }

        stageInput = FindFirstObjectByType<PlayerInputReader>();
        timeShift = stageInput != null && stageInput.gameObject.scene == scene
            ? stageInput.GetComponent<TimeShiftController>()
            : null;
        if (timeShift != null)
        {
            timeShift.WorldChanged += OnWorldChanged;
        }

        QueueSceneIntro(scene);
    }

    private void OnWorldChanged(TimeFlag flag)
    {
        TimeFlagWolrdRoot world = timeShift.GetWorld(flag);
        QueueSceneIntro(world != null ? world.gameObject.scene : default);
    }

    private void QueueSceneIntro(Scene scene)
    {
        pendingIntro = scene.IsValid() && sceneIntros.ContainsKey(scene.name)
            && !StageProgress.Switches.ContainsKey("SceneIntro/" + scene.name) ? scene : default;
    }

    private void TryPlaySceneIntro()
    {
        if (!pendingIntro.isLoaded || isPlaying || Time.timeScale <= 0f || SceneTransition.IsTransitioning
            || (timeShift != null && (!timeShift.IsReady || timeShift.IsTransitioning))
            || (stageInput != null && !stageInput.isActiveAndEnabled)
            || (timeShift != null && stageInput == null))
        {
            return;
        }

        string sceneName = pendingIntro.name;
        string key = "SceneIntro/" + sceneName;
        if (!StageProgress.Switches.ContainsKey(key))
        {
            playingIntro = pendingIntro;
            Begin(sceneIntros[sceneName], null, stageInput);
            StageProgress.Switches[key] = true;
        }

        pendingIntro = default;
    }

    private void OnSceneUnloaded(Scene scene)
    {
        if (scene == pendingIntro)
        {
            pendingIntro = default;
        }

        if (scene == playingIntro)
        {
            Close(false);
        }
    }

    private void OnDisable()
    {
        Close(false);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        if (timeShift != null)
        {
            timeShift.WorldChanged -= OnWorldChanged;
        }

        Close(false);
        if (instance == this)
        {
            instance = null;
        }
    }
}
