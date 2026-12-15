using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Bus = GameSfx.Bus;
using Cue = GameSfx.Cue;

public static class GameSfxBundleBinder
{
    private const string PrefabPath = "Assets/Resources/GameSfx.prefab";
    private const string BundleFolder = "Assets/06.Audio/SFX/SFX Bundle";
    private const int ExpectedClips = 61;

    private readonly struct Binding
    {
        public readonly Cue Cue;
        public readonly string Key;
        public readonly int ClipCount;
        public readonly float Volume;
        public readonly Vector2 Pitch;
        public readonly float Cooldown;
        public readonly Bus Bus;
        public readonly float MinDistance;
        public readonly float MaxDistance;
        public readonly int Group;
        public readonly int MaxLoopVoices;

        public Binding(Cue cue, string key, float volume, float pitchSpread = 0f, float cooldown = 0f,
            float min = 0f, float max = 0f, int clips = 1, Bus bus = Bus.Sfx, int group = 0, int voices = 1)
        {
            Cue = cue;
            Key = key;
            ClipCount = clips;
            Volume = volume;
            Pitch = new Vector2(1f - pitchSpread, 1f + pitchSpread);
            Cooldown = cooldown;
            Bus = bus;
            MinDistance = min;
            MaxDistance = max;
            Group = group;
            MaxLoopVoices = voices;
        }
    }

    private static readonly Binding[] Bindings =
    {
        new(Cue.LS003_ReceiverChargeTick, "LS-003_ReceiverChargeTick", 0.85f, 0.02f, 0.08f, 6f, 22f),
        new(Cue.CB013_TurretFire, "CB-013_TurretFire", 0.55f, 0.05f, 0.06f, 3f, 14f),
        new(Cue.EN014_FloorLeverDown, "EN-014_FloorLeverDown", 0.42f, 0.03f, 0.15f, 2f, 12f),
        new(Cue.CB009_EnemyAttack, "CB-009_EnemyAttack", 0.60f, 0.05f, 0.10f, 3f, 14f),
        new(Cue.PL001_StepFloor, "PL-001_StepFloor_", 0.32f, 0.05f, 0.12f, clips: 4),
        new(Cue.TM001_ShiftToPast, "TM-001_ShiftToPast", 0.64f, cooldown: 0.30f),
        new(Cue.AM002_GridRoom, "AM-002_GridRoom_loop", 0.23f, bus: Bus.Ambience),
        new(Cue.AM003_FacilityPresent, "AM-003_FacilityPresent_loop", 0.24f, bus: Bus.Ambience),
        new(Cue.AM004_FacilityPast, "AM-004_FacilityPast_loop", 0.23f, bus: Bus.Ambience),
        new(Cue.AM008_ZoneClose, "AM-008_ZoneTransition_Close", 0.60f, cooldown: 0.05f, bus: Bus.Ui),
        new(Cue.AM008_ZoneOpen, "AM-008_ZoneTransition_Open", 0.60f, cooldown: 0.05f, bus: Bus.Ui),
        new(Cue.CB001_AttackStart, "CB-001_AttackStart", 0.56f, 0.05f, 0.05f),
        new(Cue.CB002_AttackHit, "CB-002_AttackHit", 0.64f, 0.05f, 0.05f),
        new(Cue.CB002_RobotHit, "CB-002_RobotHit", 0.64f, 0.05f, 0.05f, 2f, 12f),
        new(Cue.CB005_EnvHit, "CB-005_EnvHit", 0.58f, 0.05f, 0.05f),
        new(Cue.CB006_EnemyAlert, "CB-006_EnemyAlert", 0.55f, 0.05f, 0.30f, 3f, 14f),
        new(Cue.CB007_EnemyStep, "CB-007_EnemyStep_", 0.31f, 0.05f, 0.10f, 3f, 12f, clips: 4),
        new(Cue.CB009_EnemyAttackHit, "CB-009_EnemyAttackHit", 0.60f, 0.03f, 0.10f, group: 1),
        new(Cue.CB011_EnemyDown, "CB-011_EnemyDown", 0.64f, 0.05f, 0.10f, 3f, 14f),
        new(Cue.CT001_Grab, "CT-001_Grab", 0.43f, 0.03f, 0.15f, 2f, 12f),
        new(Cue.CT002_Push, "CT-002_Push_loop", 0.30f, min: 2f, max: 10f, voices: 2),
        new(Cue.CT003_PushStop, "CT-003_PushStop", 0.42f, 0.03f, 0.15f, 2f, 12f),
        new(Cue.CT010_ZoneHold, "CT-010_ZoneHold_loop", 0.30f, min: 1.5f, max: 9f, voices: 2),
        new(Cue.CT012_LoadedCartLand, "CT-012_LoadedCartLand", 0.48f, 0.03f, 0.15f, 2f, 12f),
        new(Cue.EN001_ElevatorCall, "EN-001_ElevatorCall", 0.55f, 0.03f, 0.15f, 2f, 12f),
        new(Cue.EN008_PlatformMove, "EN-008_PlatformMove_loop", 0.32f, min: 1.5f, max: 9f, voices: 2),
        new(Cue.EN012_CoreDevice, "EN-012_CoreDevice_loop", 0.32f, min: 1.5f, max: 9f, voices: 2),
        new(Cue.EN013_PinkPylonLightOn, "EN-013_PinkPylonLightOn", 0.55f, 0.03f, 0.15f, 2f, 12f),
        new(Cue.EN015_DoorRise, "EN-015_DoorRise_4s", 0.55f, 0.03f, 0.15f, 2f, 12f),
        new(Cue.LS001_PastFactoryBeam, "LS-001_PastFactoryBeam_loop", 0.29f, min: 1.5f, max: 9f, voices: 2),
        new(Cue.LS002_MirrorRotate, "LS-002_MirrorRotate", 0.43f, 0.03f, 0.15f, 2f, 12f),
        new(Cue.PL002_StepPlatform, "PL-002_StepPlatform_", 0.34f, 0.05f, 0.12f, clips: 4),
        new(Cue.PL003_StepCart, "PL-003_StepCart_", 0.36f, 0.05f, 0.12f, clips: 3),
        new(Cue.PL009_Land, "PL-009_Land", 0.45f, 0.03f, 0.15f),
        new(Cue.PL011_LandCart, "PL-011_LandCart", 0.45f, 0.03f, 0.15f),
        new(Cue.PL014_Hurt, "PL-014_Hurt", 0.64f, 0.03f, 0.10f, group: 1),
        new(Cue.PL015_Death, "PL-015_Death", 0.70f, cooldown: 0.50f),
        new(Cue.PL016_Respawn, "PL-016_Respawn", 0.60f, cooldown: 0.50f, bus: Bus.Ui),
        new(Cue.PL017_TurretBulletHit, "PL-017_TurretBulletHit", 0.64f, 0.03f, 0.10f, group: 1),
        new(Cue.TM002_ShiftToPresent, "TM-002_ShiftToPresent", 0.64f, cooldown: 0.30f),
        new(Cue.TM008_TPDrainTick, "TM-008_TPDrainTick", 0.39f, cooldown: 0.25f),
        new(Cue.UI002_Confirm, "UI-002_Confirm", 0.60f, cooldown: 0.05f, bus: Bus.Ui),
        new(Cue.UI007_PopupOpen, "UI-007_PopupOpen", 0.60f, cooldown: 0.05f, bus: Bus.Ui),
        new(Cue.UI008_DestinationMove, "UI-008_DestinationMove", 0.60f, cooldown: 0.05f, bus: Bus.Ui),
        new(Cue.UI011_Notify, "UI-011_Notify", 0.60f, cooldown: 0.05f, bus: Bus.Ui),
        new(Cue.SW_Air, "SW_AIR_loop", 0.23f, bus: Bus.Ambience),
        new(Cue.SW_Water, "SW_WATER_loop", 0.25f, bus: Bus.Ambience),
        new(Cue.SW_Vent, "SW_VENT_loop", 0.32f, min: 1f, max: 7f, voices: 3),
        new(Cue.SW_Splash, "SW_SPLASH", 0.46f, 0.03f, 0.15f, 2f, 12f),
        new(Cue.UI012_NewMission, "UI-012_NewMission", 0.60f, cooldown: 0.05f, bus: Bus.Ui),
    };

    private static bool IsSupportedAudio(string path)
    {
        string extension = Path.GetExtension(path);
        return string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase);
    }

    [MenuItem("Tools/Audio/Bind SFX Bundle to GameSfx")]
    public static void Bind()
    {
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[]
        { BundleFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!IsSupportedAudio(path))
            {
                continue;
            }

            string key = Path.GetFileNameWithoutExtension(path);
            if (!files.TryAdd(key, path))
            {
                Debug.LogError($"SFX Bundle 오디오 파일 이름이 중복됩니다. {path}");
                return;
            }
        }

        Dictionary<Cue, AudioClip[]> clipsByCue = new();
        HashSet<string> used = new(StringComparer.Ordinal);
        List<string> missing = new();
        foreach (Binding binding in Bindings)
        {
            string[] keys = binding.ClipCount > 1
                ? files.Keys
                    .Where(key => key.StartsWith(binding.Key, StringComparison.Ordinal))
                    .OrderBy(key => key, StringComparer.Ordinal)
                    .ToArray()
                : files.ContainsKey(binding.Key)
                    ? new[]
                    {
                        binding.Key
                    }
                    : Array.Empty<string>();

            AudioClip[] clips = keys.Select(key => AssetDatabase.LoadAssetAtPath<AudioClip>(files[key])).ToArray();
            if (clips.Length != binding.ClipCount || clips.Any(clip => clip == null))
            {
                missing.Add($"{binding.Cue} ({clips.Count(clip => clip != null)}/{binding.ClipCount})");
                continue;
            }

            if (!clipsByCue.TryAdd(binding.Cue, clips) || keys.Any(key => !used.Add(key)))
            {
                Debug.LogError($"SFX Bundle Cue 또는 클립이 중복 바인딩됩니다. {binding.Cue}");
                return;
            }
        }

        string[] unused = files.Keys.Where(key => !used.Contains(key))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();
        string report = $"SFX Bundle {used.Count}/{ExpectedClips} 클립, 누락 {missing.Count}건, 미사용 {unused.Length}건";
        if (files.Count != ExpectedClips || used.Count != ExpectedClips || missing.Count != 0 || unused.Length != 0
            || clipsByCue.Count != GameSfx.CueCount - 3)
        {
            Debug.LogError($"{report}. 발견 {files.Count}개. 누락 [{string.Join(", ", missing)}], 미사용 [{string.Join(", ", unused)}]");
            return;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            SerializedObject data = new(root.GetComponent<GameSfx>());
            SerializedProperty sounds = data.FindProperty("sounds");
            sounds.arraySize = GameSfx.CueCount;

            foreach (Binding binding in Bindings)
            {
                SerializedProperty sound = sounds.GetArrayElementAtIndex((int)binding.Cue);
                AudioClip[] clips = clipsByCue[binding.Cue];
                SerializedProperty variants = sound.FindPropertyRelative("Clips");
                bool firstBinding = variants.arraySize == 0 || variants.GetArrayElementAtIndex(0).objectReferenceValue != clips[0];
                variants.arraySize = clips.Length;
                for (int i = 0; i < clips.Length; i++)
                {
                    variants.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
                }

                sound.FindPropertyRelative("Clip").objectReferenceValue = clips[0];
                sound.FindPropertyRelative("Volume").floatValue = binding.Volume;
                if (firstBinding)
                {
                    SetDefaults(sound, binding);
                }
            }

            sounds.GetArrayElementAtIndex((int)Cue.UIButton).FindPropertyRelative("Volume").floatValue = 0.60f;

            SerializedProperty rules = data.FindProperty("ambienceRules");
            if (rules.arraySize == 0)
            {
                rules.arraySize = 3;
                SetRule(rules.GetArrayElementAtIndex(0), "S_", Cue.AM002_GridRoom, Cue.AM002_GridRoom);
                SetRule(rules.GetArrayElementAtIndex(1), "G_", Cue.AM003_FacilityPresent, Cue.AM004_FacilityPast);
                SetRule(rules.GetArrayElementAtIndex(2), "D_", Cue.SW_Air, Cue.SW_Air);
            }

            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
            if (!saved)
            {
                Debug.LogError($"GameSfx 프리팹을 저장하지 못했습니다. {PrefabPath}");
                return;
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        Debug.Log($"{report}. Cue {clipsByCue.Count}개, 프리팹 저장 완료.");
    }

    private static void SetDefaults(SerializedProperty sound, Binding binding)
    {
        sound.FindPropertyRelative("Pitch").vector2Value = binding.Pitch;
        sound.FindPropertyRelative("Cooldown").floatValue = binding.Cooldown;
        sound.FindPropertyRelative("Bus").intValue = (int)binding.Bus;
        sound.FindPropertyRelative("MinDistance").floatValue = binding.MinDistance;
        sound.FindPropertyRelative("MaxDistance").floatValue = binding.MaxDistance;
        sound.FindPropertyRelative("Group").intValue = binding.Group;
        sound.FindPropertyRelative("MaxLoopVoices").intValue = binding.MaxLoopVoices;
    }

    private static void SetRule(SerializedProperty rule, string prefix, Cue present, Cue past)
    {
        rule.FindPropertyRelative("ScenePrefix").stringValue = prefix;
        rule.FindPropertyRelative("Present").intValue = (int)present;
        rule.FindPropertyRelative("Past").intValue = (int)past;
    }

    [MenuItem("Tools/Audio/Apply SFX Bundle Import Settings")]
    public static void ApplyImportSettings()
    {
        int updated = 0;
        int found = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[]
        { BundleFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!IsSupportedAudio(path)
                || AssetImporter.GetAtPath(path) is not AudioImporter importer)
            {
                continue;
            }

            found++;
            string name = Path.GetFileNameWithoutExtension(path);
            bool streaming = name.StartsWith("AM-", StringComparison.Ordinal)
                || name == "SW_AIR_loop" || name == "SW_WATER_loop";
            bool compressedLoop = !streaming && name.EndsWith("_loop", StringComparison.Ordinal);
            AudioImporterSampleSettings original = importer.defaultSampleSettings;
            AudioImporterSampleSettings settings = original;
            settings.loadType = streaming ? AudioClipLoadType.Streaming
                : compressedLoop
                        ? AudioClipLoadType.CompressedInMemory
                        : AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = streaming || compressedLoop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
            if (streaming)
            {
                settings.quality = 0.6f;
            }

            settings.preloadAudioData = !streaming;

            if (original.Equals(settings) && importer.forceToMono == !streaming && importer.loadInBackground == streaming)
            {
                continue;
            }

            importer.defaultSampleSettings = settings;
            importer.forceToMono = !streaming;
            importer.loadInBackground = streaming;
            importer.SaveAndReimport();
            updated++;
        }

        Debug.Log($"SFX Bundle 임포트 설정 {found}개 확인, {updated}개 갱신.");
    }
}
