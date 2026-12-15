using System;
using System.Collections.Generic;
using UnityEngine;

public enum MissionDisplay
{
    Count, Percent, Check, Status
}

public sealed class MissionRow
{
    public string MapCode, ObjectiveId, Key, Title, Label, ValueText;
    public int Target;
    public MissionDisplay Display;
    public string[] StatusValues;
}

public static class MissionTable
{
    private static readonly Dictionary<string, Dictionary<string, List<MissionRow>>> Maps = new();
    private static TextAsset loadedFrom;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache()
    {
        Maps.Clear();
        loadedFrom = null;
    }

    public static void Load(TextAsset csv)
    {
        if (csv == loadedFrom)
        {
            return;
        }

        ResetCache();
        loadedFrom = csv;
        if (csv == null)
        {
            return;
        }

        string[] lines = csv.text.TrimStart('\uFEFF').Split('\n');
        string[] header = lines[0].TrimEnd('\r').Split(',');
        int map = Array.IndexOf(header, "mapCode");
        int objective = Array.IndexOf(header, "objectiveId");
        int key = Array.IndexOf(header, "progressKey");
        int title = Array.IndexOf(header, "title");
        int label = Array.IndexOf(header, "label");
        int target = Array.IndexOf(header, "targetCount");
        int display = Array.IndexOf(header, "displayType");
        int value = Array.IndexOf(header, "valueText");
        if (map < 0 || objective < 0 || key < 0 || title < 0 || label < 0 || target < 0 || display < 0)
        {
            Debug.LogWarning("목표 CSV의 필수 열이 누락되었습니다.", csv);
            return;
        }

        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }

            string[] fields = lines[i].TrimEnd('\r').Split(',');
            if (fields.Length != header.Length || string.IsNullOrWhiteSpace(fields[map]) ||
                string.IsNullOrWhiteSpace(fields[objective]) || string.IsNullOrWhiteSpace(fields[key]) ||
                !int.TryParse(fields[target], out int count) || count < 0 ||
                !Enum.TryParse(fields[display], out MissionDisplay type) || !Enum.IsDefined(typeof(MissionDisplay), type))
            {
                Debug.LogWarning($"목표 CSV {i + 1}행의 형식이 올바르지 않습니다.", csv);
                continue;
            }

            var row = new MissionRow
            {
                MapCode = fields[map],
                ObjectiveId = fields[objective],
                Key = fields[key],
                Title = fields[title],
                Label = fields[label],
                Target = count,
                Display = type,
                ValueText = value >= 0 ? fields[value] : string.Empty
            };
            if (type == MissionDisplay.Status && row.ValueText.Contains("|"))
            {
                row.StatusValues = row.ValueText.Split('|');
            }

            if (!Maps.TryGetValue(row.MapCode, out var objectives))
            {
                Maps.Add(row.MapCode, objectives = new());
            }

            if (!objectives.TryGetValue(row.ObjectiveId, out var rows))
            {
                objectives.Add(row.ObjectiveId, rows = new());
            }

            rows.Add(row);
        }
    }

    public static IReadOnlyList<MissionRow> Get(string map, string objectiveId)
    {
        if (Maps.TryGetValue(map, out var objectives) && objectives.TryGetValue(objectiveId, out var rows))
        {
            return rows;
        }

        return Array.Empty<MissionRow>();
    }

    public static bool HasMap(string map) => Maps.ContainsKey(map);
}
