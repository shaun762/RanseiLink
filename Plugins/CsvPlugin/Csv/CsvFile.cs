using System.Text;

namespace CsvPlugin.Csv;

/// <summary>
/// Minimal RFC 4180 CSV reader/writer. Written to cope with what Excel and Google Sheets produce:
/// quoted fields, embedded commas/quotes/newlines, CRLF or LF line endings, an optional UTF-8 BOM,
/// non-UTF-8 "ANSI" saves, and semicolon or tab delimiters used by some regional Excel settings.
/// </summary>
public static class CsvFile
{
    public static void Write(string path, IEnumerable<IReadOnlyList<string>> rows)
    {
        // UTF-8 with BOM so Excel opens accented names (e.g. "Pokémon") correctly.
        File.WriteAllText(path, WriteToString(rows), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    public static string WriteToString(IEnumerable<IReadOnlyList<string>> rows)
    {
        var sb = new StringBuilder();
        foreach (var row in rows)
        {
            for (int i = 0; i < row.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }
                sb.Append(Escape(row[i]));
            }
            sb.Append("\r\n");
        }
        return sb.ToString();
    }

    private static string Escape(string value)
    {
        value ??= string.Empty;
        bool needsQuotes = value.IndexOfAny([',', '"', '\r', '\n', ';', '\t']) >= 0
            || (value.Length > 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1])));
        if (!needsQuotes)
        {
            return value;
        }
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static List<List<string>> Read(string path)
    {
        return ReadFromString(DecodeBytes(File.ReadAllBytes(path)));
    }

    /// <summary>
    /// Decode as UTF-8 (BOM or not). If the bytes are not valid UTF-8 (e.g. Excel's plain "CSV (Comma delimited)"
    /// save on Windows), fall back to Latin-1 which is close to Windows-1252 for the characters names use.
    /// </summary>
    public static string DecodeBytes(byte[] bytes)
    {
        int start = 0;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            start = 3;
        }
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes, start, bytes.Length - start);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes, start, bytes.Length - start);
        }
    }

    public static char DetectDelimiter(string text)
    {
        // Look at the header line only (outside quotes).
        int commas = 0, semicolons = 0, tabs = 0;
        bool inQuotes = false;
        foreach (char c in text)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (!inQuotes)
            {
                if (c == '\n' || c == '\r') break;
                if (c == ',') commas++;
                else if (c == ';') semicolons++;
                else if (c == '\t') tabs++;
            }
        }
        if (commas >= semicolons && commas >= tabs) return ',';
        return semicolons >= tabs ? ';' : '\t';
    }

    public static List<List<string>> ReadFromString(string text)
    {
        if (text.Length > 0 && text[0] == '﻿')
        {
            text = text[1..];
        }
        char delimiter = DetectDelimiter(text);

        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;
        bool fieldStarted = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
                continue;
            }

            if (c == '"' && field.Length == 0)
            {
                inQuotes = true;
                fieldStarted = true;
            }
            else if (c == delimiter)
            {
                row.Add(field.ToString());
                field.Clear();
                fieldStarted = true;
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = [];
                fieldStarted = false;
            }
            else
            {
                field.Append(c);
                fieldStarted = true;
            }
        }

        if (fieldStarted || field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }
}
