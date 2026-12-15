using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(1000)]
public sealed class GameSfx : MonoBehaviour
{
    public enum Cue
    {
        LS003_ReceiverChargeTick = 0,
        CB013_TurretFire = 1,
        EN014_FloorLeverDown = 2,
        CB009_EnemyAttack = 3,
        PL001_StepFloor = 4,
        TM001_ShiftToPast = 5,
        UIButton = 6,
        Valve = 7,
        WaterUp = 8,
        AM002_GridRoom = 9,
        AM003_FacilityPresent = 10,
        AM004_FacilityPast = 11,
        AM008_ZoneClose = 12,
        AM008_ZoneOpen = 13,
        CB001_AttackStart = 14,
        CB002_AttackHit = 15,
        CB002_RobotHit = 16,
        CB005_EnvHit = 17,
        CB006_EnemyAlert = 18,
        CB007_EnemyStep = 19,
        CB009_EnemyAttackHit = 20,
        CB011_EnemyDown = 21,
        CT001_Grab = 22,
        CT002_Push = 23,
        CT003_PushStop = 24,
        CT010_ZoneHold = 25,
        CT012_LoadedCartLand = 26,
        EN001_ElevatorCall = 27,
        EN008_PlatformMove = 28,
        EN012_CoreDevice = 29,
        EN013_PinkPylonLightOn = 30,
        EN015_DoorRise = 31,
        LS001_PastFactoryBeam = 32,
        LS002_MirrorRotate = 33,
        PL002_StepPlatform = 34,
        PL003_StepCart = 35,
        PL009_Land = 36,
        PL011_LandCart = 37,
        PL014_Hurt = 38,
        PL015_Death = 39,
        PL016_Respawn = 40,
        PL017_TurretBulletHit = 41,
        TM002_ShiftToPresent = 42,
        TM008_TPDrainTick = 43,
        UI002_Confirm = 44,
        UI007_PopupOpen = 45,
        UI008_DestinationMove = 46,
        UI011_Notify = 47,
        SW_Air = 48,
        SW_Water = 49,
        SW_Vent = 50,
        SW_Splash = 51,
        UI012_NewMission = 52
    }

    public const int CueCount = 53;

    public enum Bus
    {
        Sfx,
        Ui,
        Ambience
    }

    [Serializable]
    private struct Sound
    {
        public AudioClip Clip;
        [Range(0f, 1f)] public float Volume;
        public AudioClip[] Clips;
        public Vector2 Pitch;
        [Min(0f)] public float Cooldown;
        public Bus Bus;
        [Min(0f)] public float MinDistance;
        [Min(0f)] public float MaxDistance;
        public int Group;
        [Min(1)] public int MaxLoopVoices;
    }

    [Serializable]
    private struct AmbienceRule
    {
        public string ScenePrefix;
        public Cue Present;
        public Cue Past;
    }

    private struct LoopVoice
    {
        public UnityEngine.Object Owner;
        public Cue Cue;
        public AudioSource Source;
        public float Target;
        public float Gain;
        public float Pitch;
        public int LastFrame;
        public Vector2 Position;
    }

    private struct AmbienceVoice
    {
        public Cue Cue;
        public AudioSource Source;
        public bool Active;
        public bool IsLayer;
        public float Weight;
        public float Target;
        public float FadeSeconds;
        public int LayerFrame;
    }

    [SerializeField] private Sound[] sounds;
    [SerializeField] private AmbienceRule[] ambienceRules;

    [Header("Master Mix")]
    [SerializeField, Range(0f, 1f)] private float masterVolume = 0.7f;
    [SerializeField, Range(0f, 1f)] private float ambienceVolume = 0.45f;
    [SerializeField, Range(0f, 1f)] private float loopVolume = 0.55f;
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.75f;
    [SerializeField, Range(0f, 1f)] private float uiVolume = 0.7f;

    private static GameSfx instance;
    private static int silentDepth;
    private static readonly HashSet<Button> excludedButtons = new();

    private readonly AudioSource[] oneShots = new AudioSource[16];
    private readonly long[] oneShotOrder = new long[16];
    private readonly LoopVoice[] loops = new LoopVoice[12];
    private readonly AmbienceVoice[] ambience = new AmbienceVoice[4];
    private readonly float[] nextAllowed = new float[CueCount];
    private readonly int[] lastVariation = new int[CueCount];
    private readonly float[] groupNextAllowed = new float[4];
    private AudioSource uiSource;
    private int nextOneShot;
    private long playOrder;
    private Camera listenerCamera;
    private TimeShiftController timeShift;
    private int ambienceRule = -1;
    private bool fadingOutScene;

    private static bool WorldStopped => Time.timeScale <= 0f && !HitStopController.IsActive;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        silentDepth = 0;
        excludedButtons.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        EnsureInstance();
    }

    private static void EnsureInstance()
    {
        if (instance != null || !Application.isPlaying)
        {
            return;
        }

        GameSfx prefab = Resources.Load<GameSfx>("GameSfx");
        if (prefab != null)
        {
            instance = Instantiate(prefab);
            DontDestroyOnLoad(instance.gameObject);
        }
    }

    private void Awake()
    {
        Array.Fill(lastVariation, -1);
        for (int i = 0; i < oneShots.Length; i++)
        {
            oneShots[i] = CreateSource(false, false);
        }

        uiSource = CreateSource(false, true);
        for (int i = 0; i < loops.Length; i++)
        {
            loops[i].Source = CreateSource(true, false);
        }

        for (int i = 0; i < ambience.Length; i++)
        {
            ambience[i].Source = CreateSource(true, true);
        }
    }

    private AudioSource CreateSource(bool loop, bool ignorePause)
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.loop = loop;
        source.ignoreListenerPause = ignorePause;
        return source;
    }

    private void Start()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
        SelectSceneAmbience(SceneManager.GetActiveScene());
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            BindButtons(SceneManager.GetSceneAt(i));
        }
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        if (timeShift != null)
        {
            timeShift.WorldChanged -= OnWorldChanged;
        }

        if (instance == this)
        {
            instance = null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        BindButtons(scene);
        if (mode == LoadSceneMode.Single)
        {
            SelectSceneAmbience(scene);
        }
    }

    private void OnSceneUnloaded(Scene scene)
    {
        // 다른 씬의 활성 버튼은 Additive 씬이 내려가도 제외 상태를 유지한다.
        excludedButtons.RemoveWhere(button => button == null || button.gameObject.scene == scene);
    }

    private static void BindButtons(Scene scene)
    {
        if (!scene.isLoaded)
        {
            return;
        }

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Button button in root.GetComponentsInChildren<Button>(true))
            {
                button.onClick.RemoveListener(PlayButton);
                if (!excludedButtons.Contains(button))
                {
                    button.onClick.AddListener(PlayButton);
                }
            }
        }
    }

    public static void ExcludeButton(Button button)
    {
        if (button != null)
        {
            excludedButtons.Add(button);
            button.onClick.RemoveListener(PlayButton);
        }
    }

    private static void PlayButton()
    {
        Play(Cue.UIButton);
    }

    public static void BeginSilent()
    {
        silentDepth++;
    }

    public static void EndSilent()
    {
        silentDepth = Mathf.Max(0, silentDepth - 1);
    }

    public static bool TryGetListener(out Vector2 position)
    {
        EnsureInstance();
        position = default;
        if (instance == null)
        {
            return false;
        }

        if (instance.listenerCamera == null || !instance.listenerCamera.isActiveAndEnabled)
        {
            instance.listenerCamera = Camera.main;
        }

        if (instance.listenerCamera == null)
        {
            return false;
        }

        position = instance.listenerCamera.transform.position;
        return true;
    }

    private static bool TryGetSound(Cue cue, out Sound sound)
    {
        EnsureInstance();
        sound = default;
        if (instance == null || instance.sounds == null || (uint)cue >= instance.sounds.Length)
        {
            return false;
        }

        sound = instance.sounds[(int)cue];
        return sound.Clip != null || sound.Clips?.Length > 0;
    }

    public static void Play(Cue cue, float volumeScale = 1f)
    {
        PlaySound(cue, null, volumeScale);
    }

    public static void PlayAt(Cue cue, Vector2 position, float volumeScale = 1f)
    {
        PlaySound(cue, position, volumeScale);
    }

    private static void PlaySound(Cue cue, Vector2? position, float volumeScale)
    {
        if (!TryGetSound(cue, out Sound sound) || sound.Bus == Bus.Ambience)
        {
            return;
        }

        bool ui = sound.Bus == Bus.Ui || cue == Cue.UIButton;
        if (silentDepth > 0 && !ui)
        {
            return;
        }

        int index = (int)cue;
        float now = Time.unscaledTime;
        int group = sound.Group;
        bool grouped = group > 0 && group < instance.groupNextAllowed.Length;
        if (now < instance.nextAllowed[index] || (grouped && now < instance.groupNextAllowed[group]))
        {
            return;
        }

        float pan = 0f;
        float gain = position.HasValue ? GetSpatialGain(sound, position.Value, out pan) : 1f;
        if (gain < 0.01f || volumeScale <= 0f || sound.Volume <= 0f)
        {
            return;
        }

        AudioClip clip = instance.ChooseClip(cue, sound);
        if (clip == null)
        {
            return;
        }

        instance.nextAllowed[index] = now + sound.Cooldown;
        if (grouped)
        {
            instance.groupNextAllowed[group] = now + 0.12f;
        }

        float categoryVolume = ui ? instance.uiVolume : instance.sfxVolume;
        float volume = instance.masterVolume * categoryVolume * sound.Volume * gain * volumeScale;
        float pitch = sound.Pitch == Vector2.zero ? 1f : UnityEngine.Random.Range(sound.Pitch.x, sound.Pitch.y);
        if (ui)
        {
            // 확인음 직후 전환음이 시작돼도 두 UI 클립을 끝까지 재생한다.
            instance.uiSource.pitch = pitch;
            instance.uiSource.PlayOneShot(clip, volume);
            return;
        }

        AudioSource source = instance.GetOneShot();
        source.Stop();
        source.clip = clip;
        source.volume = volume;
        source.pitch = pitch;
        source.panStereo = pan;
        source.Play();
    }

    private AudioClip ChooseClip(Cue cue, Sound sound)
    {
        int count = sound.Clips?.Length ?? 0;
        if (count == 0)
        {
            return sound.Clip;
        }

        int previous = lastVariation[(int)cue];
        int index = UnityEngine.Random.Range(0, previous >= 0 && count > 1 ? count - 1 : count);
        if (count > 1 && previous >= 0 && index >= previous)
        {
            index++;
        }

        lastVariation[(int)cue] = index;
        return sound.Clips[index] != null ? sound.Clips[index] : sound.Clip;
    }

    private AudioSource GetOneShot()
    {
        int oldest = nextOneShot;
        for (int offset = 0; offset < oneShots.Length; offset++)
        {
            int index = (nextOneShot + offset) % oneShots.Length;
            if (!oneShots[index].isPlaying)
            {
                oldest = index;
                break;
            }

            if (oneShotOrder[index] < oneShotOrder[oldest])
            {
                oldest = index;
            }
        }

        nextOneShot = (oldest + 1) % oneShots.Length;
        oneShotOrder[oldest] = ++playOrder;
        return oneShots[oldest];
    }

    private static float GetSpatialGain(Sound sound, Vector2 position, out float pan)
    {
        pan = 0f;
        if (sound.MaxDistance <= 0f || !TryGetListener(out Vector2 listener))
        {
            return 1f;
        }

        Vector2 offset = position - listener;
        pan = Mathf.Clamp(offset.x / sound.MaxDistance, -1f, 1f) * 0.5f;
        float t = Mathf.InverseLerp(sound.MinDistance, sound.MaxDistance, offset.magnitude);
        return 1f - t * t * (3f - 2f * t);
    }

    public static void Loop(UnityEngine.Object owner, Cue cue, Vector2 position, float gain = 1f, float pitch = 1f)
    {
        if (owner == null || !TryGetSound(cue, out Sound sound))
        {
            return;
        }

        float target = Mathf.Clamp01(gain) * GetSpatialGain(sound, position, out _);
        instance.ReportLoop(owner, cue, sound, position, target >= 0.01f ? target : 0f, pitch);
    }

    private void ReportLoop(UnityEngine.Object owner, Cue cue, Sound sound, Vector2 position, float target, float pitch)
    {
        int empty = -1;
        int sameCueCount = 0;
        int quietest = -1;
        int quietestSameCue = -1;
        float lowest = float.PositiveInfinity;
        float lowestSameCue = float.PositiveInfinity;

        for (int i = 0; i < loops.Length; i++)
        {
            ref LoopVoice voice = ref loops[i];
            if (voice.Owner == owner && voice.Cue == cue)
            {
                voice.Target = target;
                voice.Position = position;
                voice.Pitch = pitch;
                voice.LastFrame = Time.frameCount;
                return;
            }

            if (voice.Owner == null)
            {
                if (empty < 0)
                {
                    empty = i;
                }

                continue;
            }

            float loudness = sounds[(int)voice.Cue].Volume
                * (voice.LastFrame < Time.frameCount - 1 ? voice.Gain : voice.Target);
            if (loudness < lowest)
            {
                quietest = i;
                lowest = loudness;
            }

            if (voice.Cue == cue)
            {
                sameCueCount++;
                if (loudness < lowestSameCue)
                {
                    quietestSameCue = i;
                    lowestSameCue = loudness;
                }
            }
        }

        if (target == 0f || WorldStopped || silentDepth > 0)
        {
            return;
        }

        int slot = empty;
        float newLoudness = sound.Volume * target;
        if (sameCueCount >= Mathf.Max(1, sound.MaxLoopVoices))
        {
            slot = newLoudness > lowestSameCue ? quietestSameCue : -1;
        }
        else if (slot < 0 && newLoudness > lowest)
        {
            slot = quietest;
        }

        if (slot < 0)
        {
            return;
        }

        AudioClip clip = ChooseClip(cue, sound);
        if (clip == null)
        {
            return;
        }

        AudioSource source = loops[slot].Source;
        source.Stop();
        source.clip = clip;
        source.volume = 0f;
        source.pitch = pitch;
        source.time = UnityEngine.Random.value * clip.length;
        source.Play();
        loops[slot] = new LoopVoice
        {
            Owner = owner,
            Cue = cue,
            Source = source,
            Target = target,
            Pitch = pitch,
            LastFrame = Time.frameCount,
            Position = position
        };
    }

    private void SelectSceneAmbience(Scene scene)
    {
        if (timeShift != null)
        {
            timeShift.WorldChanged -= OnWorldChanged;
        }

        timeShift = FindFirstObjectByType<TimeShiftController>();
        if (timeShift != null)
        {
            timeShift.WorldChanged += OnWorldChanged;
        }

        listenerCamera = Camera.main;
        fadingOutScene = false;
        ambienceRule = -1;
        for (int i = 0; ambienceRules != null && i < ambienceRules.Length; i++)
        {
            string prefix = ambienceRules[i].ScenePrefix;
            if (!string.IsNullOrEmpty(prefix) && scene.name.StartsWith(prefix, StringComparison.Ordinal))
            {
                ambienceRule = i;
                break;
            }
        }

        ApplySceneAmbience(timeShift != null ? timeShift.CurrentFlag : TimeFlag.Present, 1.5f);
    }

    private void OnWorldChanged(TimeFlag flag)
    {
        if (!fadingOutScene)
        {
            ApplySceneAmbience(flag, 1.2f);
        }
    }

    private void ApplySceneAmbience(TimeFlag flag, float seconds)
    {
        Cue? nextCue = null;
        if (ambienceRule >= 0)
        {
            AmbienceRule rule = ambienceRules[ambienceRule];
            nextCue = flag == TimeFlag.Past ? rule.Past : rule.Present;
        }

        for (int i = 0; i < ambience.Length; i++)
        {
            ref AmbienceVoice voice = ref ambience[i];
            if (voice.Active && !voice.IsLayer && voice.Cue != nextCue)
            {
                SetAmbienceTarget(ref voice, 0f, seconds);
            }
        }

        if (nextCue.HasValue)
        {
            int slot = GetAmbienceSlot(nextCue.Value, false);
            if (slot >= 0)
            {
                SetAmbienceTarget(ref ambience[slot], 1f, seconds);
            }
        }
    }

    public static void FadeOutAmbience(float seconds)
    {
        if (instance == null)
        {
            return;
        }

        instance.fadingOutScene = true;
        for (int i = 0; i < instance.ambience.Length; i++)
        {
            ref AmbienceVoice voice = ref instance.ambience[i];
            if (voice.Active)
            {
                voice.Target = 0f;
                voice.FadeSeconds = seconds;
            }
        }
    }

    internal static void ResumeSceneAmbience()
    {
        if (instance != null)
        {
            instance.SelectSceneAmbience(SceneManager.GetActiveScene());
        }
    }

    public static void SetAmbienceLayer(Cue cue, float weight)
    {
        EnsureInstance();
        if (instance == null || instance.fadingOutScene || weight <= 0f)
        {
            return;
        }

        int slot = instance.GetAmbienceSlot(cue, true);
        if (slot < 0)
        {
            return;
        }

        ref AmbienceVoice voice = ref instance.ambience[slot];
        float target = Mathf.Clamp01(weight);
        if (voice.LayerFrame == Time.frameCount)
        {
            target = Mathf.Max(target, voice.Target);
        }

        voice.LayerFrame = Time.frameCount;
        SetAmbienceTarget(ref voice, target, 1.2f);
    }

    private int GetAmbienceSlot(Cue cue, bool layer)
    {
        int empty = -1;
        int quietest = -1;
        float lowest = float.PositiveInfinity;
        for (int i = 0; i < ambience.Length; i++)
        {
            ref AmbienceVoice voice = ref ambience[i];
            if (voice.Active && voice.Cue == cue && voice.IsLayer == layer)
            {
                return i;
            }

            if (!voice.Active)
            {
                empty = i;
            }
            else if (voice.Target == 0f && voice.Weight < lowest)
            {
                lowest = voice.Weight;
                quietest = i;
            }
        }

        int slot = empty >= 0 ? empty : quietest;
        if (slot < 0 || !TryGetSound(cue, out Sound sound))
        {
            return -1;
        }

        AudioClip clip = ChooseClip(cue, sound);
        if (clip == null)
        {
            return -1;
        }

        AudioSource source = ambience[slot].Source;
        source.Stop();
        source.clip = clip;
        source.volume = 0f;
        source.Play();
        ambience[slot] = new AmbienceVoice
        {
            Active = true,
            Cue = cue,
            Source = source,
            IsLayer = layer,
            LayerFrame = -1
        };
        return slot;
    }

    private static void SetAmbienceTarget(ref AmbienceVoice voice, float target, float seconds)
    {
        if (voice.Target != target || seconds <= 0f)
        {
            voice.Target = target;
            voice.FadeSeconds = seconds;
        }
    }

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        bool stopped = WorldStopped;
        for (int i = 0; i < loops.Length; i++)
        {
            ref LoopVoice voice = ref loops[i];
            if (ReferenceEquals(voice.Owner, null))
            {
                continue;
            }

            Sound sound = sounds[(int)voice.Cue];
            bool stale = voice.Owner == null || voice.LastFrame < Time.frameCount - 1;
            float target = stale || stopped ? 0f : voice.Target;
            voice.Gain = Mathf.MoveTowards(voice.Gain, target, dt / (target > voice.Gain ? 0.15f : 0.25f));
            voice.Source.volume = masterVolume * loopVolume * sound.Volume * voice.Gain;
            voice.Source.pitch = voice.Pitch;
            GetSpatialGain(sound, voice.Position, out float pan);
            voice.Source.panStereo = pan;
            if (voice.Gain == 0f && target == 0f)
            {
                voice.Source.Stop();
                voice.Owner = null;
            }
        }

        float duck = AudioListener.pause ? 0.4f : 1f;
        for (int i = 0; i < ambience.Length; i++)
        {
            ref AmbienceVoice voice = ref ambience[i];
            if (!voice.Active)
            {
                continue;
            }

            if (voice.IsLayer && voice.LayerFrame < Time.frameCount - 1 && !fadingOutScene)
            {
                SetAmbienceTarget(ref voice, 0f, 1.2f);
            }

            voice.Weight = voice.FadeSeconds > 0f
                ? Mathf.MoveTowards(voice.Weight, voice.Target, dt / voice.FadeSeconds)
                : voice.Target;
            voice.Source.volume = masterVolume * ambienceVolume * sounds[(int)voice.Cue].Volume
                * Mathf.Sin(voice.Weight * Mathf.PI * 0.5f) * duck;
            if (voice.Weight == 0f && voice.Target == 0f)
            {
                voice.Source.Stop();
                voice.Active = false;
            }
        }
    }

    public static void SetLoop(GameObject owner, ref AudioSource loop, Cue cue, bool playing)
    {
        if (!playing)
        {
            if (loop != null)
            {
                loop.Stop();
            }

            return;
        }

        if (!TryGetSound(cue, out Sound sound) || sound.Clip == null)
        {
            return;
        }

        if (loop == null)
        {
            loop = owner.AddComponent<AudioSource>();
            loop.playOnAwake = false;
            loop.loop = true;
            loop.clip = sound.Clip;
        }

        loop.volume = instance.masterVolume * instance.loopVolume * sound.Volume;
        if (!loop.isPlaying && !AudioListener.pause)
        {
            loop.Play();
        }
    }
}
