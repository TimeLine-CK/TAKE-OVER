using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class MissionHud : MonoBehaviour
{
    [Serializable]
    private struct RowRefs
    {
        public GameObject Root;
        public UnityEngine.UI.Image Box;
        public UnityEngine.UI.Image Check;
        public TMP_Text Label;
        public TMP_Text Value;
        public CanvasGroup Fade;
    }

    private struct RowState
    {
        public MissionRow Row;
        public int Number, Target, Variant;
        public bool Complete;
    }

    [SerializeField] private TextAsset missionCsv;
    [SerializeField] private TMP_Text title;
    [SerializeField] private RowRefs[] rows = new RowRefs[4];

    private const float ScrambleDuration = 0.35f;
    private const float FadeDuration = 0.25f;
    private const string Noise = "#$%&*+=<>/\\?!01ABCDEFGHJKLMNPRSTUVXYZ";
    private static readonly string[] IrIds =
    { "G_Pr_2/InfraredBattery01", "G_Pr_2/InfraredBattery02" };
    private static readonly string[] UvIds =
    { "G_Pr_3/UVBattery1", "G_Pr_3/UVBattery2" };
    private static readonly Color PendingColor = new(0.85f, 0.82f, 0.70f);
    private static readonly Color CompleteColor = new(0.55f, 0.95f, 0.60f);

    private readonly StringBuilder scrambledTitle = new();
    private readonly System.Random noiseRandom = new();
    private readonly HashSet<TimeFlag> erasCleared = new();
    private readonly RowState[] rowStates = new RowState[4];
    private string mapCode, targetTitle, lastVisibleTitle;
    private Transform player;
    private TimeShiftController shift;
    private TimeFlag era;
    private Health[] presentEnemies, pastEnemies, allEnemies, cartEnemies;
    private BatteryCharge[] batteries;
    private float[] uvCharges, uvLastIncrease;
    private bool supported, ready, dirty, shiftedOnce, cartArmed, cartDone, exitReached;
    private float pollTimer, scrambleTime = -1f, fadeTime;
    private int fadingRow = -1;

    private void Awake()
    {
        mapCode = gameObject.scene.name;
        MissionTable.Load(missionCsv);
        supported = MissionTable.HasMap(mapCode);
        if (!supported)
        {
            gameObject.SetActive(false);
            return;
        }

        PlayerMotor motor = FindFirstObjectByType<PlayerMotor>(FindObjectsInactive.Include);
        if (motor != null)
        {
            player = motor.transform;
            shift = motor.GetComponent<TimeShiftController>();
        }

        title.SetText(string.Empty);
        foreach (RowRefs row in rows)
        {
            row.Root.SetActive(false);
        }
    }

    private void OnEnable()
    {
        if (!supported)
        {
            return;
        }

        StageProgress.Changed += MarkDirty;
        StageExit.Leaving += OnLeaving;
        if (shift != null)
        {
            OnWorldChanged(shift.CurrentFlag);
            shift.WorldChanged += OnWorldChanged;
        }

        if (mapCode == "S_Pr_1")
        {
            MissionStageHooks.ZoneEntered += OnCartZoneEntered;
        }

        SetEnemySubscriptions(true);
        MarkDirty();
    }

    private void OnDisable()
    {
        StageProgress.Changed -= MarkDirty;
        StageExit.Leaving -= OnLeaving;
        MissionStageHooks.ZoneEntered -= OnCartZoneEntered;
        if (shift != null)
        {
            shift.WorldChanged -= OnWorldChanged;
        }

        SetEnemySubscriptions(false);
    }

    private IEnumerator Start()
    {
        while (shift != null && !shift.IsReady)
        {
            yield return null;
        }

        switch (mapCode)
        {
            case "S_Pr_1":
                CollectEnemies();
                if (isActiveAndEnabled)
                {
                    SetEnemySubscriptions(true);
                }

                break;
            case "G_Pr_1":
                PrismController prism = InScene<PrismController>(gameObject.scene).FirstOrDefault();
                if (prism != null && (prism.RequiredBatteryIds == null ||
                    !new HashSet<string>(IrIds.Concat(UvIds)).SetEquals(prism.RequiredBatteryIds)))
                {
                    Debug.LogWarning("목표 HUD와 프리즘의 필수 배터리 ID가 다릅니다.", prism);
                }

                break;
            case "G_Pr_2":
                batteries = InScene<SolarBattery>(gameObject.scene).ToArray();
                break;
            case "G_Pr_3":
                batteries = InScene<UVBattery>(gameObject.scene).ToArray();
                uvCharges = batteries.Select(battery => battery.Charge).ToArray();
                uvLastIncrease = Enumerable.Repeat(float.NegativeInfinity, batteries.Length).ToArray();
                break;
        }

        ready = true;
        Evaluate();
    }

    private static IEnumerable<T> InScene<T>(Scene scene) where T : Component =>
        FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(component => component.gameObject.scene == scene);

    private void CollectEnemies()
    {
        Scene scene = gameObject.scene;
        TimeFlagWolrdRoot present = shift != null ? shift.GetWorld(TimeFlag.Present) : null;
        TimeFlagWolrdRoot past = shift != null ? shift.GetWorld(TimeFlag.Past) : null;
        var shared = FindObjectsByType<Health>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(enemy => (enemy.gameObject.scene == scene || (past != null && enemy.gameObject.scene == past.gameObject.scene)) &&
                enemy.GetComponentInParent<TimeFlagWolrdRoot>(true) == null && IsEnemy(enemy)).ToArray();
        presentEnemies = EnemiesIn(present).Concat(shared).ToArray();
        pastEnemies = EnemiesIn(past).Concat(shared).ToArray();
        allEnemies = presentEnemies.Union(pastEnemies).ToArray();
        MissionStageHooks hooks = InScene<MissionStageHooks>(scene).FirstOrDefault();
        cartEnemies = hooks != null && hooks.CartTargets != null ? hooks.CartTargets : Array.Empty<Health>();
        ValidateCount("TU01", "present_enemy_kills", presentEnemies.Length);
        ValidateCount("TU01", "past_enemy_kills", pastEnemies.Length);
        ValidateCount("TU03", "cart_kills", cartEnemies.Length);
    }

    private static IEnumerable<Health> EnemiesIn(TimeFlagWolrdRoot world) =>
        world != null ? world.GetComponentsInChildren<Health>(true).Where(IsEnemy) : Array.Empty<Health>();

    private static bool IsEnemy(Health health) =>
        health.GetComponent<RobotEnemy>() != null || health.GetComponent<TurretController>() != null;

    private void ValidateCount(string objective, string key, int actual)
    {
        MissionRow row = MissionTable.Get(mapCode, objective).FirstOrDefault(item => item.Key == key);
        if (row != null && row.Target != actual)
        {
            Debug.LogWarning($"목표 HUD {key} 적 수가 CSV({row.Target})와 씬({actual})에서 다릅니다.", this);
        }
    }

    private void SetEnemySubscriptions(bool subscribe)
    {
        if (allEnemies == null)
        {
            return;
        }

        foreach (Health enemy in allEnemies)
        {
            if (enemy == null)
            {
                continue;
            }

            if (subscribe)
            {
                enemy.Died += MarkDirty;
                enemy.Restored += MarkDirty;
            }
            else
            {
                enemy.Died -= MarkDirty;
                enemy.Restored -= MarkDirty;
            }
        }
    }

    private void MarkDirty() => dirty = true;

    private void OnWorldChanged(TimeFlag next)
    {
        shiftedOnce |= mapCode == "S_Pr_1" && next != era;
        era = next;
        MarkDirty();
    }

    private void OnLeaving(StageExit exit)
    {
        if (exit.gameObject.scene != gameObject.scene)
        {
            return;
        }

        exitReached = true;
        if (ready)
        {
            Evaluate();
        }
    }

    private void OnCartZoneEntered(MissionStageHooks hook)
    {
        if (hook.gameObject.scene != gameObject.scene || cartDone ||
            hook.CartTargets == null || CountDead(hook.CartTargets) == hook.CartTargets.Length)
        {
            return;
        }

        cartArmed = true;
        MarkDirty();
    }

    private void Update()
    {
        if (!ready)
        {
            return;
        }

        float delta = Time.unscaledDeltaTime;
        pollTimer += delta;
        if (dirty || pollTimer >= 0.1f)
        {
            Evaluate();
        }

        UpdateScramble(delta);
        if (fadingRow >= 0)
        {
            fadeTime += delta;
            rows[fadingRow].Fade.alpha = Mathf.Clamp01(fadeTime / FadeDuration);
            if (fadeTime >= FadeDuration)
            {
                fadingRow = -1;
            }
        }
    }

    private void Evaluate()
    {
        dirty = false;
        pollTimer = 0f;
        int shown = 0;
        string objective;
        int presentDead = 0, pastDead = 0, cartDead = 0;
        bool eraClear = false, otherEraAlive = false;
        int nearest = -1, charged = 0, branches = 0;
        float now = Time.unscaledTime;
        bool past = era == TimeFlag.Past;

        switch (mapCode)
        {
            case "S_Pr_1":
                presentDead = CountDead(presentEnemies);
                pastDead = CountDead(pastEnemies);
                cartDead = CountDead(cartEnemies);
                bool presentClear = presentDead == presentEnemies.Length;
                bool pastClear = pastDead == pastEnemies.Length;
                eraClear = past ? pastClear : presentClear;
                otherEraAlive = past ? !presentClear : !pastClear;
                if (cartArmed && cartDead == cartEnemies.Length)
                {
                    cartDone = true;
                }

                if (allEnemies.Length > 0 && presentClear && pastClear)
                {
                    objective = "TU04";
                }
                else if (cartArmed && !cartDone)
                {
                    objective = "TU03";
                }
                else
                {
                    objective = shiftedOnce ? "TU02" : "TU01";
                }

                break;
            case "G_Pr_1":
                branches = CountBranches();
                objective = branches == 2 ? "GL02" : "GL01";
                break;
            case "G_Pr_2":
            case "G_Pr_3":
                branches = CountBranches();
                SampleBatteries(now, out nearest, out charged);
                objective = mapCode == "G_Pr_2"
                    ? (charged == IrIds.Length ? "IR02" : "IR01")
                    : (charged == UvIds.Length ? "UV02" : "UV01");
                break;
            case "D_Pr_1":
                objective = "SE01";
                break;
            default:
                return;
        }

        IReadOnlyList<MissionRow> objectiveRows = MissionTable.Get(mapCode, objective);
        if (objectiveRows.Count == 0)
        {
            return;
        }

        SetTitle(objectiveRows[0].Title);
        for (int i = 0; i < objectiveRows.Count && shown < rows.Length; i++)
        {
            MissionRow row = objectiveRows[i];
            var state = new RowState
            { Row = row, Target = row.Target };
            bool fade = false;
            switch (row.Key)
            {
                case "present_enemy_kills":
                    state.Number = presentDead;
                    state.Target = presentEnemies.Length;
                    break;
                case "past_enemy_kills":
                    state.Number = pastDead;
                    state.Target = pastEnemies.Length;
                    break;
                case "cart_kills":
                    state.Number = cartDead;
                    state.Target = cartEnemies.Length;
                    break;
                case "era_clear":
                    if (!eraClear)
                    {
                        continue;
                    }

                    fade = erasCleared.Add(era);
                    state.Complete = true;
                    state.Variant = past ? 1 : 0;
                    break;
                case "other_era_hint":
                    if (!eraClear || !otherEraAlive)
                    {
                        continue;
                    }

                    state.Variant = past ? 1 : 0;
                    break;
                case "all_clear":
                    state.Complete = true;
                    break;
                case "return_terminal":
                case "exit":
                    state.Complete = exitReached;
                    break;
                case "prism_branches":
                    state.Number = branches;
                    break;
                case "prism_interact":
                    state.Complete = StageProgress.SewerUnlocked;
                    break;
                case "ir_batteries":
                case "uv_batteries":
                    state.Number = charged;
                    break;
                case "ir_charge_pct":
                    state.Number = nearest < 0 ? 0 : Mathf.FloorToInt(batteries[nearest].Charge);
                    break;
                case "uv_status":
                    if (nearest < 0 || batteries[nearest].IsFullyCharged)
                    {
                        continue;
                    }

                    state.Variant = now - uvLastIncrease[nearest] < 0.25f ? 0 : 1;
                    break;
            }

            if (row.Display == MissionDisplay.Count || row.Display == MissionDisplay.Percent)
            {
                state.Complete = state.Target > 0 && state.Number >= state.Target;
            }

            RenderRow(shown++, state, fade);
        }

        for (int i = shown; i < rows.Length; i++)
        {
            if (!rows[i].Root.activeSelf)
            {
                continue;
            }

            StopFade(i);
            rows[i].Root.SetActive(false);
            rowStates[i] = default;
        }
    }

    private static int CountDead(Health[] enemies)
    {
        int dead = 0;
        foreach (Health enemy in enemies)
        {
            if (enemy == null || enemy.IsDead)
            {
                dead++;
            }
        }

        return dead;
    }

    private static int CountBranches() =>
        (StageProgress.AllCharged(IrIds) ? 1 : 0) + (StageProgress.AllCharged(UvIds) ? 1 : 0);

    private void SampleBatteries(float now, out int nearest, out int charged)
    {
        nearest = -1;
        charged = 0;
        float closest = float.PositiveInfinity;
        for (int i = 0; i < batteries.Length; i++)
        {
            BatteryCharge battery = batteries[i];
            if (battery == null)
            {
                continue;
            }

            if (battery.IsFullyCharged)
            {
                charged++;
            }

            if (uvCharges != null && battery.Charge != uvCharges[i])
            {
                uvLastIncrease[i] = battery.Charge > uvCharges[i] ? now : float.NegativeInfinity;
                uvCharges[i] = battery.Charge;
            }

            if (!battery.isActiveAndEnabled)
            {
                continue;
            }

            float distance = player != null ? (battery.transform.position - player.position).sqrMagnitude : 0f;
            if (distance < closest)
            {
                closest = distance;
                nearest = i;
            }
        }
    }

    private void RenderRow(int index, RowState state, bool fade)
    {
        RowState previous = rowStates[index];
        if (previous.Row == state.Row && previous.Number == state.Number && previous.Target == state.Target &&
            previous.Complete == state.Complete && previous.Variant == state.Variant)
        {
            return;
        }

        RowRefs refs = rows[index];
        if (previous.Row != state.Row || previous.Variant != state.Variant)
        {
            StopFade(index);
        }

        MissionRow row = state.Row;
        string value = row.Display switch
        {
            MissionDisplay.Count => $"{state.Number}/{state.Target}",
            MissionDisplay.Percent => $"{state.Number}%",
            MissionDisplay.Check => state.Complete ? row.ValueText : string.Empty,
            _ => row.StatusValues != null && state.Variant < row.StatusValues.Length
                ? row.StatusValues[state.Variant]
                : SubstituteEra(row.ValueText, state.Variant)
        };
        string label = SubstituteEra(row.Label, state.Variant);
        if (refs.Label.text != label)
        {
            refs.Label.SetText(label);
        }

        if (refs.Value.text != value)
        {
            refs.Value.SetText(value);
        }

        if (previous.Row == null || (refs.Label.rectTransform.offsetMax.x == 0f) != (value.Length == 0))
        {
            refs.Label.rectTransform.offsetMax = new Vector2(value.Length == 0 ? 0f : -72f, 0f);
        }

        if (refs.Check.gameObject.activeSelf != state.Complete)
        {
            refs.Check.gameObject.SetActive(state.Complete);
        }

        if (previous.Row == null || previous.Complete != state.Complete)
        {
            refs.Value.color = state.Complete ? CompleteColor : PendingColor;
        }

        if (fade)
        {
            StopFade(fadingRow);
            fadingRow = index;
            fadeTime = 0f;
            refs.Fade.alpha = 0f;
        }

        if (!refs.Root.activeSelf)
        {
            refs.Root.SetActive(true);
        }

        rowStates[index] = state;
    }

    private void StopFade(int index)
    {
        if (index < 0 || index != fadingRow)
        {
            return;
        }

        rows[index].Fade.alpha = 1f;
        fadingRow = -1;
    }

    private static string SubstituteEra(string text, int variant)
    {
        if (!text.Contains("{"))
        {
            return text;
        }

        return text.Replace("{era}", variant == 1 ? "과거" : "현재")
                    .Replace("{otherEra}", variant == 1 ? "현재" : "과거");
    }

    private void SetTitle(string next)
    {
        if (string.IsNullOrWhiteSpace(next))
        {
            next = string.Empty;
        }

        if (next == targetTitle)
        {
            return;
        }

        targetTitle = next;
        scrambleTime = 0f;
        UpdateScramble(0f);
        if (next.Length == 0)
        {
            return;
        }

        if (lastVisibleTitle != null && lastVisibleTitle != next)
        {
            GameSfx.Play(GameSfx.Cue.UI012_NewMission);
            FindFirstObjectByType<SystemDirector>()?.ShowCheckNotice("목표 갱신됨");
        }

        lastVisibleTitle = next;
    }

    private void UpdateScramble(float delta)
    {
        if (scrambleTime < 0f)
        {
            return;
        }

        scrambleTime += delta;
        if (scrambleTime >= ScrambleDuration)
        {
            title.SetText(targetTitle);
            scrambleTime = -1f;
            return;
        }

        int revealed = Mathf.FloorToInt(targetTitle.Length * scrambleTime / ScrambleDuration);
        scrambledTitle.Clear();
        for (int i = 0; i < targetTitle.Length; i++)
        {
            char letter = targetTitle[i];
            scrambledTitle.Append(i < revealed || char.IsWhiteSpace(letter) ? letter : Noise[noiseRandom.Next(Noise.Length)]);
        }

        title.SetText(scrambledTitle);
    }
}
