namespace CsvPlugin.Csv;

/// <summary>
/// One row of a 6x5 move range grid as five characters: X = in range, . = not in range.
/// Rows and columns match the editor's Move Range page (the attacker is Row4, middle column).
/// '.' is used rather than '-' because spreadsheets treat a leading '-' as the start of a formula.
/// </summary>
public sealed class MoveRangeRowCodec : CsvValueCodec
{
    public static readonly MoveRangeRowCodec Instance = new();
    public const int Width = 5;
    public override string Expected => "5 characters, X for in range and . for not";

    public override string Format(object? value)
    {
        var cells = (bool[])value!;
        return new string(cells.Select(c => c ? 'X' : '.').ToArray());
    }

    public override object Parse(string text)
    {
        var t = text.Trim();
        if (t.Length != Width)
        {
            throw new CsvValueException($"'{t}' is not {Expected}");
        }
        var result = new bool[Width];
        for (int i = 0; i < Width; i++)
        {
            result[i] = t[i] switch
            {
                'X' or 'x' or 'O' or 'o' or '1' or '#' => true,
                '.' or '0' or '_' or ' ' => false,
                _ => throw new CsvValueException($"'{t}' is not {Expected}")
            };
        }
        return result;
    }
}
