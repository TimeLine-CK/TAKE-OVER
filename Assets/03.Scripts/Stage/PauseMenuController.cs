using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;

public sealed class PauseMenuController : MonoBehaviour
{
    public GameObject Panel;
    public GameObject MainMenu;
    public RectTransform ConfirmationPanel;
    public PauseMenuButton ContinueButton;
    [SerializeField] private PauseMenuButton settingsButton;
    public PauseMenuButton EscapeButton;
    public PauseMenuButton ExitButton;
    public TMP_Text QuestionLabel;
    public TMP_Text ConfirmLabel;
    public TMP_Text CancelLabel;
    public AudioSource ButtonSound;
    public Texture2D DefaultCursor;
    [FormerlySerializedAs("MenuCursor")] public Texture2D HoverCursor;
    public Texture2D ReticleCursor;

    public bool IsPaused => isPaused;

    private enum MenuAction
    {
        None,
        Continue,
        Restart,
        Exit
    }

    private static PauseMenuController instance;
    private static int escapeConsumedFrame = -1;
    private bool isPaused;
    private bool isTitleScene;
    private MenuAction pendingAction;
    private Vector2 confirmationPosition;
    private Vector2 settingsPosition;
    private Vector2 escapePosition;
    private Vector2 exitPosition;
    private CameraFollow2D followCamera;
    private PlayerInputReader inputReader;
    private SystemDirector director;
    private float previousTimeScale;
    private bool previousAudioPause;
    private GameObject previousSelection;
    private GameObject temporaryEventSystem;
    private readonly List<RaycastResult> cursorHits = new();
    private PointerEventData cursorPointer;
    private Texture2D currentCursor;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInstance()
    {
        instance = null;
        escapeConsumedFrame = -1;
    }

    public static void ConsumeEscapeThisFrame() => escapeConsumedFrame = Time.frameCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        if (instance != null)
        {
            return;
        }

        PauseMenuController prefab = Resources.Load<PauseMenuController>("PauseMenu");
        if (prefab != null)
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
        isTitleScene = SceneManager.GetActiveScene().name == "Title";
        DontDestroyOnLoad(gameObject);
        Panel.SetActive(false);
        confirmationPosition = ConfirmationPanel.anchoredPosition;
        escapePosition = ((RectTransform)EscapeButton.transform).anchoredPosition;
        exitPosition = ((RectTransform)ExitButton.transform).anchoredPosition;
        if (settingsButton != null)
        {
            settingsPosition = ((RectTransform)settingsButton.transform).anchoredPosition;
        }

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        RefreshCursor();
    }

    private void Update()
    {
        if (escapeConsumedFrame == Time.frameCount)
        {
            return;
        }

        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            return;
        }

        if (!IsPaused)
        {
            Open();
        }
        else if (pendingAction != MenuAction.None)
        {
            Back();
        }
        else
        {
            Continue();
        }
    }

    /// <summary>
    /// 게임 입력과 시간을 멈추고 기존 화면 위에 메뉴를 연다.
    /// </summary>
    public void Open()
    {
        if (IsPaused || Time.timeScale <= 0f)
        {
            return;
        }

        inputReader = FindFirstObjectByType<PlayerInputReader>();
        director = FindFirstObjectByType<SystemDirector>();
        if (inputReader == null || !inputReader.enabled || director == null || director.IsStopped)
        {
            return;
        }

        TimeShiftController shift = inputReader.GetComponent<TimeShiftController>();
        if (shift != null && (!shift.IsReady || shift.IsPreparing))
        {
            return;
        }

        HitStopController.Cancel();
        previousTimeScale = Time.timeScale;
        previousAudioPause = AudioListener.pause;
        previousSelection = null;
        if (EventSystem.current != null)
        {
            previousSelection = EventSystem.current.currentSelectedGameObject;
        }
        else
        {
            temporaryEventSystem = new GameObject("PauseEventSystem", typeof(EventSystem),
                        typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        }

        followCamera = FindFirstObjectByType<CameraFollow2D>();
        if (followCamera != null && followCamera.enabled)
        {
            followCamera.enabled = false;
        }
        else
        {
            followCamera = null;
        }

        inputReader.enabled = false;
        isPaused = true;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        ApplyMainMenuLayout();
        Panel.SetActive(true);
        ShowMainMenu();
        RefreshCursor();
    }

    private void ApplyMainMenuLayout()
    {
        if (settingsButton == null)
        {
            return;
        }

        // 모든 스테이지 씬에서 설정 버튼을 숨기고, 기존 슬롯 좌표를 사용해 커넥터가 사선에 닿는 위치를 유지한다.
        const bool hideSettings = true;
        settingsButton.gameObject.SetActive(!hideSettings);
        ((RectTransform)EscapeButton.transform).anchoredPosition = hideSettings ? settingsPosition : escapePosition;
        ((RectTransform)ExitButton.transform).anchoredPosition = hideSettings ? escapePosition : exitPosition;

        Navigation continueNavigation = ContinueButton.navigation;
        continueNavigation.selectOnDown =
            continueNavigation.selectOnRight = hideSettings ? EscapeButton : settingsButton;
        ContinueButton.navigation = continueNavigation;

        Navigation escapeNavigation = EscapeButton.navigation;
        escapeNavigation.selectOnUp =
            escapeNavigation.selectOnLeft = hideSettings ? ContinueButton : settingsButton;
        EscapeButton.navigation = escapeNavigation;
    }

    public void Continue()
    {
        PlayButtonSound();
        Close();
    }

    private void Close()
    {
        if (!IsPaused)
        {
            return;
        }

        isPaused = false;
        pendingAction = MenuAction.None;
        if (Panel != null)
        {
            Panel.SetActive(false);
        }

        if (followCamera != null)
        {
            followCamera.enabled = true;
        }

        followCamera = null;
        Time.timeScale = previousTimeScale;
        AudioListener.pause = previousAudioPause;
        if (inputReader != null)
        {
            inputReader.enabled = true;
        }

        inputReader = null;
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(previousSelection);
        }

        if (temporaryEventSystem != null)
        {
            Destroy(temporaryEventSystem);
        }

        RefreshCursor();
    }

    public void OpenContinue()
    {
        ShowConfirmation(MenuAction.Continue, ContinueButton,
            "게임을 계속하시겠습니까?", "예", "아니요", confirmByDefault: true);
    }

    public void OpenRestart()
    {
        ShowConfirmation(MenuAction.Restart, EscapeButton,
            "마지막 체크포인트에서 다시 시작하겠습니까?", "다시시작", "취소", confirmByDefault: false);
    }

    public void OpenExit()
    {
        ShowConfirmation(MenuAction.Exit, ExitButton,
            "타이틀로 돌아가시겠습니까?", "예", "아니요", confirmByDefault: false);
    }

    /// <summary>
    /// 선택한 상단 항목 옆에 확인 메뉴를 열고 해당 항목의 연결선을 켠다.
    /// </summary>
    private void ShowConfirmation(MenuAction action, PauseMenuButton button,
        string question, string confirm, string cancel, bool confirmByDefault)
    {
        if (!IsPaused)
        {
            return;
        }

        PlayButtonSound();
        ShowMainMenu();
        pendingAction = action;
        Vector2 offset = ((RectTransform)button.transform).anchoredPosition - escapePosition;
        ConfirmationPanel.anchoredPosition = confirmationPosition + offset;
        QuestionLabel.text = question;
        ConfirmLabel.text = confirm;
        CancelLabel.text = cancel;
        ConfirmationPanel.gameObject.SetActive(true);
        button.ShowSelection(true);
        if (EventSystem.current != null)
        {
            TMP_Text targetLabel = confirmByDefault ? ConfirmLabel : CancelLabel;
            PauseMenuButton targetButton = targetLabel.GetComponentInParent<PauseMenuButton>();
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(targetButton.gameObject);
        }
    }

    /// <summary>
    /// 확인한 항목에 따라 재개하거나 월드 진행을 유지한 채 복귀한다.
    /// </summary>
    public void Confirm()
    {
        if (!IsPaused)
        {
            return;
        }

        if (pendingAction == MenuAction.Continue)
        {
            Continue();
        }
        else if (pendingAction == MenuAction.Restart)
        {
            PlayButtonSound();
            SystemDirector savedDirector = director;
            Close();
            if (savedDirector != null)
            {
                savedDirector.RestartFromCheckpoint();
            }
        }
        else if (pendingAction == MenuAction.Exit && Application.CanStreamedLevelBeLoaded("Title"))
        {
            PlayButtonSound();
            Close();
            SceneTransition.Load("Title");
        }
    }

    public void Back()
    {
        PlayButtonSound();
        ShowMainMenu();
    }

    private void ShowMainMenu()
    {
        pendingAction = MenuAction.None;
        ConfirmationPanel.gameObject.SetActive(false);
        foreach (PauseMenuButton button in MainMenu.GetComponentsInChildren<PauseMenuButton>())
        {
            button.ShowSelection(false);
        }

        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(ContinueButton.gameObject);
        }
    }

    private void PlayButtonSound()
    {
        if (ButtonSound != null)
        {
            ButtonSound.Play();
        }
    }

    private void LateUpdate()
    {
        RefreshCursor();
    }

    /// <summary>
    /// 플레이 중에는 조준 커서를, 메뉴와 UI 위에서는 기본 및 호버 커서를 표시한다.
    /// </summary>
    private void RefreshCursor()
    {
        Texture2D texture = ReticleCursor;
        if (IsPaused || DialogueController.IsOpen || isTitleScene)
        {
            texture = DefaultCursor;
        }

        EventSystem events = EventSystem.current;
        if (events != null && Mouse.current != null)
        {
            if (cursorPointer == null)
            {
                cursorPointer = new PointerEventData(events);
            }

            cursorPointer.position = Mouse.current.position.ReadValue();
            cursorHits.Clear();
            events.RaycastAll(cursorPointer, cursorHits);
            foreach (RaycastResult hit in cursorHits)
            {
                if (!(hit.module is GraphicRaycaster))
                {
                    continue;
                }

                Selectable control = hit.gameObject.GetComponentInParent<Selectable>();
                if (control != null && control.isActiveAndEnabled && control.IsInteractable())
                {
                    texture = HoverCursor;
                }

                break;
            }
        }

        if (texture == null || texture == currentCursor)
        {
            return;
        }

        Vector2 hotspot = new(1f, 1f);
        if (texture == ReticleCursor)
        {
            hotspot = new Vector2(texture.width * 0.5f, texture.height * 0.5f);
        }
        else if (texture == HoverCursor)
        {
            hotspot.x = texture.width * 0.5f;
        }

        Cursor.SetCursor(texture, hotspot, CursorMode.Auto);
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        currentCursor = texture;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        isTitleScene = SceneManager.GetActiveScene().name == "Title";
        cursorPointer = null;
        Close();
        RefreshCursor();
    }

    private void OnDisable()
    {
        Close();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Close();
        if (instance == this)
        {
            instance = null;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        }
    }
}
