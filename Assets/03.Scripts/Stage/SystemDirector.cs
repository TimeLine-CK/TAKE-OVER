using UnityEngine;
using UnityEngine.SceneManagement;

public class SystemDirector : MonoBehaviour
{
    public bool isDie; // 사망 처리 테스트
    public Checkpoint CurrentCheckpoint => currentCheckpoint; // 마지막으로 밟은 체크포인트
    public bool IsStopped => isStopped;
    [SerializeField] private GameObject deathPanel; // 사망 후 재시작 화면
    [SerializeField] private GameObject clearPanel; // 튜토리얼 완료 화면
    [SerializeField] private TMPro.TMP_Text messageLabel; // 저장과 출구 안내

    private GameObject playerObj;
    private Checkpoint currentCheckpoint;
    private Health playerHealth;
    private Rigidbody2D playerBody; // 플레이어의 물리 이동 객체
    private PlayerMotor playerMotor; // 부활 시 이동 상태를 초기화할 컴포넌트
    private Vector3 startPosition; // 체크포인트가 없을 때 돌아갈 시작 위치
    private bool isRespawning; // 부활 처리 중 중복 사망 방지
    private bool isStopped;
    private float previousTimeScale = 1f;
    private float messageUntil;
    private string fallbackMessage;
    private GameObject checkpointNotice;
    private float checkpointNoticeUntil;
    private GameObject checkBoxObj;
    private GameObject checkIconObj;
    private TMPro.TMP_Text noticeText;
    private RectTransform noticeTextRect;
    private Vector2 checkpointMessageAnchoredPos;

    /// <summary>
    /// 플레이어가 마지막으로 들어간 체크포인트를 저장한다.
    /// </summary>
    public void SetCheckpoint(Checkpoint checkpoint)
    {
        if (checkpoint == null || isStopped || isRespawning)
        {
            return;
        }

        bool checkpointChanged = checkpoint != currentCheckpoint;

        if (currentCheckpoint != null)
        {
            currentCheckpoint.SetActivated(false);
        }

        currentCheckpoint = checkpoint;
        currentCheckpoint.SetActivated(true);
        if (checkpointChanged)
        {
            GameSfx.Play(GameSfx.Cue.UI011_Notify);
        }

        ShowCheckNotice("체크포인트 설정");
    }

    public void ShowCheckNotice(string message)
    {
        if (!ShowNotice(message, true))
        {
            ShowMessage(message);
        }
    }

    /// <summary>
    /// 플레이어와 체력 컴포넌트를 찾는다.
    /// </summary>
    private void Awake()
    {
        FindHelth();

        if (playerObj != null)
        {
            startPosition = playerObj.transform.position;
            playerBody = playerObj.GetComponent<Rigidbody2D>();
            playerMotor = playerObj.GetComponent<PlayerMotor>();
        }
    }

    /// <summary>
    /// 플레이어의 사망 이벤트에 사망 처리를 연결한다.
    /// </summary>
    private void OnEnable()
    {
        if (playerHealth != null)
        {
            playerHealth.Died += HelthCheck;
        }
    }

    /// <summary>
    /// 테스트 값이 켜졌을 때 사망 처리를 실행한다.
    /// </summary>
    private void Update()
    {
        if (isDie)
        {
            HelthCheck();
        }

        if (checkpointNotice != null && checkpointNotice.activeSelf && Time.unscaledTime >= checkpointNoticeUntil)
        {
            checkpointNotice.SetActive(false);
        }

        if (messageLabel != null && Time.unscaledTime >= messageUntil)
        {
            messageLabel.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 실제 사망 또는 테스트 요청을 확인하고 플레이어를 체크포인트로 복귀시킨다.
    /// </summary>
    public void HelthCheck()
    {
        if (playerObj == null || playerHealth == null)
        {
            return;
        }

        if (isRespawning || isStopped)
        {
            return;
        }

        if (!isDie && !playerHealth.IsDead)
        {
            return;
        }

        isDie = false;

        if (!playerObj.activeSelf)
        {
            return;
        }

        DialogueController.Cancel();
        HitStopController.Cancel();
        playerObj.SetActive(false);
        isStopped = true;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        if (deathPanel != null)
        {
            deathPanel.SetActive(true);
        }
        else
        {
            Restart();
        }
    }

    /// <summary>
    /// 월드 진행을 되돌리지 않고 플레이어를 부활시킨다.
    /// </summary>
    public void Restart()
    {
        if (!isStopped || playerObj == null || isRespawning)
        {
            return;
        }

        isRespawning = true;
        if (deathPanel != null)
        {
            deathPanel.SetActive(false);
        }

        Time.timeScale = previousTimeScale;
        Respawn();
        isStopped = false;
        isRespawning = false;
    }

    /// <summary>
    /// 사망 연출 없이 마지막 체크포인트로 복귀하고 체력과 이동 상태를 복원한다.
    /// </summary>
    public void RestartFromCheckpoint()
    {
        if (isStopped || isRespawning || playerObj == null || playerHealth == null)
        {
            return;
        }

        isRespawning = true;
        DialogueController.Cancel();
        HitStopController.Cancel();
        playerObj.SetActive(false);
        Respawn();
        isRespawning = false;
    }

    /// <summary>
    /// 저장된 위치로 이동하고 체력과 이동 상태를 복원한다.
    /// </summary>
    private void Respawn()
    {
        GameSfx.BeginSilent();
        try
        {
            Vector3 respawnPosition = startPosition;
            if (currentCheckpoint != null)
            {
                TimeFlagWolrdRoot checkpointWorld = currentCheckpoint.GetComponentInParent<TimeFlagWolrdRoot>(true);
                if (checkpointWorld != null && playerObj.TryGetComponent(out TimeShiftController shift)
                    && shift.CurrentFlag != checkpointWorld.TimeFlag)
                {
                    shift.RestoreWorld(checkpointWorld.TimeFlag);
                }

                Vector2 checkpointPosition = currentCheckpoint.Position;
                respawnPosition.x = checkpointPosition.x;
                respawnPosition.y = checkpointPosition.y;
            }

            playerObj.transform.position = respawnPosition;

            if (playerBody != null)
            {
                playerBody.position = respawnPosition;
                playerBody.linearVelocity = Vector2.zero;
                playerBody.angularVelocity = 0f;
            }

            if (playerMotor != null)
            {
                playerMotor.ResetMovement();
            }

            playerHealth.RestoreHealth();
            playerObj.SetActive(true);
            Physics2D.SyncTransforms();
        }
        finally
        {
            GameSfx.EndSilent();
        }

        GameSfx.Play(GameSfx.Cue.PL016_Respawn);
    }

    /// <summary>
    /// 플레이어 객체에서 사망 이벤트를 제공하는 체력 컴포넌트를 가져온다.
    /// </summary>
    private void FindHelth()
    {
        if (playerObj == null)
        {
            playerObj = GameObject.FindGameObjectWithTag("Player");
        }

        if (playerObj != null)
        {
            playerHealth = playerObj.GetComponent<Health>();
        }
    }

    /// <summary>
    /// 비활성화될 때 사망 이벤트 연결을 해제한다.
    /// </summary>
    private void OnDisable()
    {
        if (playerHealth != null)
        {
            playerHealth.Died -= HelthCheck;
        }

        if (isStopped)
        {
            Time.timeScale = previousTimeScale;
        }
    }

    /// <summary>
    /// 공용 알림 프리팹을 불러올 수 없을 때 임시 안내를 표시한다.
    /// </summary>
    private void OnGUI()
    {
        if (messageLabel == null && Time.unscaledTime < messageUntil && !string.IsNullOrEmpty(fallbackMessage))
        {
            GUI.Box(new Rect((Screen.width - 360f) / 2f, 24f, 360f, 32f), fallbackMessage);
        }
    }

    private void EnsureNoticeUi()
    {
        if (checkpointNotice != null)
        {
            return;
        }

        GameObject prefab = Resources.Load<GameObject>("CheckpointNotice");
        if (prefab == null)
        {
            return;
        }

        checkpointNotice = Instantiate(prefab, transform);
        Transform noticeRoot = checkpointNotice.transform;
        checkBoxObj = noticeRoot.Find("HUD Frame/Check Box")?.gameObject;
        checkIconObj = noticeRoot.Find("HUD Frame/Check")?.gameObject;
        noticeText = noticeRoot.Find("HUD Frame/Message")?.GetComponent<TMPro.TMP_Text>();
        if (noticeText == null)
        {
            noticeText = checkpointNotice.GetComponentInChildren<TMPro.TMP_Text>(true);
        }

        noticeTextRect = noticeText != null ? noticeText.rectTransform : null;
        if (noticeTextRect != null)
        {
            checkpointMessageAnchoredPos = noticeTextRect.anchoredPosition;
        }
    }

    private bool ShowNotice(string message, bool showCheckIcon)
    {
        EnsureNoticeUi();
        if (checkpointNotice == null)
        {
            return false;
        }

        checkBoxObj?.SetActive(showCheckIcon);
        checkIconObj?.SetActive(showCheckIcon);
        if (noticeText != null)
        {
            noticeText.text = message;
        }

        if (noticeTextRect != null)
        {
            noticeTextRect.anchoredPosition = showCheckIcon
                ? checkpointMessageAnchoredPos
                : new Vector2(0f, checkpointMessageAnchoredPos.y);
        }

        checkpointNoticeUntil = Time.unscaledTime + 2f;
        checkpointNotice.SetActive(true);
        return true;
    }

    public void ShowMessage(string message)
    {
        if (messageLabel == null)
        {
            if (ShowNotice(message, false))
            {
                fallbackMessage = null;
                return;
            }

            fallbackMessage = message;
            messageUntil = Time.unscaledTime + 2f;
            return;
        }

        messageLabel.text = message;
        messageUntil = Time.unscaledTime + 2f;
        messageLabel.gameObject.SetActive(true);
    }

    /// <summary>
    /// 마지막 구간의 출구에서 완료 화면을 표시한다.
    /// </summary>
    public void CompleteTutorial()
    {
        if (isStopped || playerObj == null)
        {
            return;
        }

        DialogueController.Cancel();
        HitStopController.Cancel();
        playerObj.SetActive(false);
        isStopped = true;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        if (clearPanel != null)
        {
            clearPanel.SetActive(true);
        }
    }

    public void RestartTutorial()
    {
        Time.timeScale = 1f;
        SceneTransition.Load("UR-1-A");
    }
}
