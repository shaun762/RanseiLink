using System.Globalization;

namespace CsvPlugin.Csv;

/// <summary>
/// Thrown when a cell in an imported CSV cannot be understood.
/// </summary>
public class CsvValueException(string message) : Exception(message);

/// <summary>
/// Converts a value of one type to and from the text shown in a spreadsheet cell.
/// </summary>
public abstract class CsvValueCodec
{
    public abstract string Format(object? value);
    public abstract object Parse(string text);

    /// <summary>A short hint shown in error messages, e.g. "a whole number".</summary>
    public abstract string Expected { get; }

    public static CsvValueCodec? ForType(Type type)
    {
        if (type == typeof(int)) return IntCodec.Instance;
        if (type == typeof(byte)) return ByteCodec.Instance;
        if (type == typeof(bool)) return BoolCodec.Instance;
        if (type == typeof(string)) return StringCodec.Instance;
        if (type.IsEnum) return new EnumCodec(type);
        return null;
    }
}

public sealed class IntCodec : CsvValueCodec
{
    public static readonly IntCodec Instance = new();
    public override string Expected => "a whole number";
    public override string Format(object? value) => Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
    public override object Parse(string text)
    {
        text = text.Trim();
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
        {
            return result;
        }
        // Spreadsheets sometimes save whole numbers as "80.0"
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal d) && d == decimal.Truncate(d)
            && d >= int.MinValue && d <= int.MaxValue)
        {
            return (int)d;
        }
        throw new CsvValueException($"'{text}' is not {Expected}");
    }
}

public sealed class ByteCodec : CsvValueCodec
{
    public static readonly ByteCodec Instance = new();
    public override string Expected => "a whole number from 0 to 255";
    public override string Format(object? value) => Convert.ToByte(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
    public override object Parse(string text)
    {
        var i = (int)IntCodec.Instance.Parse(text);
        if (i < byte.MinValue || i > byte.MaxValue)
        {
            throw new CsvValueException($"'{text.Trim()}' is not {Expected}");
        }
        return (byte)i;
    }
}

public sealed class BoolCodec : CsvValueCodec
{
    public static readonly BoolCodec Instance = new();
    public override string Expected => "TRUE or FALSE";
    // Excel and Google Sheets both show TRUE/FALSE and keep them as booleans.
    public override string Format(object? value) => (bool)value! ? "TRUE" : "FALSE";
    public override object Parse(string text)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "true": case "1": case "yes": case "y": case "x":
                return true;
            case "false": case "0": case "no": case "n": case "-":
                return false;
            default:
                throw new CsvValueException($"'{text.Trim()}' is not {Expected}");
        }
    }
}

public sealed class StringCodec : CsvValueCodec
{
    public static readonly StringCodec Instance = new();
    public override string Expected => "text";
    public override string Format(object? value) => (string?)value ?? string.Empty;
    public override object Parse(string text) => text;
}

/// <summary>
/// Enums are written by name (e.g. "Electric") so the sheet is readable and filterable.
/// On import either the name (any case) or the raw number is accepted.
/// Values with no name (e.g. ids added by an expansion) are written as the number.
/// </summary>
public sealed class EnumCodec(Type enumType) : CsvValueCodec
{
    public Type EnumType { get; } = enumType;
    public override string Expected => $"a {EnumType.Name} name or number";

    public override string Format(object? value)
    {
        if (value == null)
        {
            return string.Empty;
        }
        var name = Enum.GetName(EnumType, value);
        if (name != null)
        {
            return name;
        }
        var s = value.ToString()!;
        // Flags combos format as "A, B"; undefined values format as the number.
        return s;
    }

    public override object Parse(string text)
    {
        var t = text.Trim();
        if (long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number))
        {
            return Enum.ToObject(EnumType, number);
        }
        if (Enum.TryParse(EnumType, t, ignoreCase: true, out var result) && result != null)
        {
            return result;
        }
        throw new CsvValueException($"'{t}' is not {Expected}");
    }
}

/// <summary>
/// A list of enum values in one cell, separated by '|', e.g. "Pikachu|Raichu".
/// </summary>
public sealed class EnumListCodec<TEnum> : CsvValueCodec where TEnum : struct, Enum
{
    private readonly EnumCodec _item = new(typeof(TEnum));
    public override string Expected => $"{typeof(TEnum).Name} names separated by |";

    public override string Format(object? value)
    {
        var list = (IEnumerable<TEnum>?)value ?? [];
        return string.Join("|", list.Select(i => _item.Format(i)));
    }

    public override object Parse(string text)
    {
        var parts = text.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var result = new List<TEnum>();
        foreach (var p in parts)
        {
            try
            {
                result.Add((TEnum)_item.Parse(p));
            }
            catch (CsvValueException)
            {
                throw new CsvValueException($"'{p}' in '{text.Trim()}' is not a {typeof(TEnum).Name} name or number");
            }
        }
        return result;
    }
}
