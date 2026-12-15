using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public static class DialogueCsvParser
{
    public static List<DialogueLine> Parse(string csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
        {
            throw new FormatException("스토리 CSV가 비어 있습니다.");
        }

        List<DialogueLine> lines = new();
        int indexColumn = -1;
        int sceneColumn = -1;
        int characterColumn = -1;
        int textColumn = -1;
        int rowNumber = 0;
        bool headerRead = false;
        foreach (string[] row in ReadRows(csv.TrimStart('\uFEFF')))
        {
            rowNumber++;
            bool empty = true;
            foreach (string field in row)
            {
                if (!string.IsNullOrWhiteSpace(field))
                {
                    empty = false;
                }
            }

            if (empty)
            {
                continue;
            }

            if (!headerRead)
            {
                for (int i = 0; i < row.Length; i++)
                {
                    string column = row[i].Trim();
                    if (column.Equals("index", StringComparison.OrdinalIgnoreCase))
                    {
                        SetColumn(ref indexColumn, i);
                    }
                    else if (column.Equals("scene", StringComparison.OrdinalIgnoreCase))
                    {
                        SetColumn(ref sceneColumn, i);
                    }
                    else if (column.Equals("character", StringComparison.OrdinalIgnoreCase))
                    {
                        SetColumn(ref characterColumn, i);
                    }
                    else if (column.Equals("text", StringComparison.OrdinalIgnoreCase))
                    {
                        SetColumn(ref textColumn, i);
                    }
                    else if (column.Length > 0)
                    {
                        throw new FormatException("알 수 없는 스토리 열: " + column);
                    }
                }

                if (indexColumn < 0 || characterColumn < 0 || textColumn < 0)
                {
                    throw new FormatException("스토리 CSV에는 index, character, text 헤더가 필요합니다.");
                }

                headerRead = true;
                continue;
            }

            int lastColumn = Math.Max(Math.Max(indexColumn, sceneColumn), Math.Max(characterColumn, textColumn));
            if (row.Length <= lastColumn)
            {
                throw new FormatException($"스토리 CSV {rowNumber}행의 열 수가 부족합니다.");
            }

            if (!int.TryParse(row[indexColumn].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                            || index <= 0 || (lines.Count > 0 && index <= lines[lines.Count - 1].Index))
            {
                throw new FormatException($"스토리 CSV {rowNumber}행의 index는 중복 없이 증가하는 양수여야 합니다.");
            }

            if (string.IsNullOrWhiteSpace(row[textColumn]))
            {
                throw new FormatException($"스토리 CSV {rowNumber}행의 text가 비어 있습니다.");
            }

            for (int i = lastColumn + 1; i < row.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(row[i]))
                {
                    throw new FormatException($"스토리 CSV {rowNumber}행에 헤더 없는 데이터가 있습니다.");
                }
            }

            string scene = sceneColumn >= 0 ? row[sceneColumn].Trim() : string.Empty;
            lines.Add(new DialogueLine(index, row[characterColumn].Trim(), row[textColumn], scene));
        }

        if (!headerRead || lines.Count == 0)
        {
            throw new FormatException("스토리 CSV에 재생할 대사가 없습니다.");
        }

        return lines;
    }

    private static void SetColumn(ref int column, int value)
    {
        if (column >= 0)
        {
            throw new FormatException("스토리 CSV에 중복된 헤더가 있습니다.");
        }

        column = value;
    }

    /// <summary>
    /// 따옴표 안의 쉼표, 줄바꿈과 겹친 따옴표를 하나의 필드로 읽는다.
    /// </summary>
    private static IEnumerable<string[]> ReadRows(string csv)
    {
        List<string> row = new();
        StringBuilder field = new();
        bool quoted = false;
        bool closed = false;
        for (int i = 0; i < csv.Length; i++)
        {
            char c = csv[i];
            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                }
                else if (i + 1 < csv.Length && csv[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                    closed = true;
                }

                continue;
            }

            if (c == ',' || c == '\r' || c == '\n')
            {
                row.Add(field.ToString());
                field.Clear();
                closed = false;
                if (c == ',')
                {
                    continue;
                }

                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n')
                {
                    i++;
                }

                yield return row.ToArray();
                row.Clear();
            }
            else if (closed)
            {
                if (c != ' ' && c != '\t')
                {
                    throw new FormatException("스토리 CSV의 닫는 따옴표 뒤에 잘못된 문자가 있습니다.");
                }
            }
            else if (c == '"')
            {
                if (field.Length != 0)
                {
                    throw new FormatException("스토리 CSV의 필드 중간에 잘못된 따옴표가 있습니다.");
                }

                quoted = true;
            }
            else
            {
                field.Append(c);
            }
        }

        if (quoted)
        {
            throw new FormatException("스토리 CSV의 따옴표가 닫히지 않았습니다.");
        }

        if (row.Count > 0 || field.Length > 0 || closed)
        {
            row.Add(field.ToString());
            yield return row.ToArray();
        }
    }
}
