using System.Reflection;

namespace CsvPlugin.Csv;

/// <summary>
/// One column of a category's sheet: how to read a cell from a model and how to write it back.
/// </summary>
public sealed class CsvColumn
{
    private readonly Func<object, object?> _get;
    private readonly Action<object, object>? _set;

    public CsvColumn(string header, CsvValueCodec codec, Func<object, object?> get, Action<object, object>? set)
    {
        Header = header;
        Codec = codec;
        _get = get;
        _set = set;
    }

    public string Header { get; }
    public CsvValueCodec Codec { get; }

    /// <summary>
    /// Read-only columns are exported for reference (e.g. a label, or values the editor recalculates on save)
    /// and ignored on import.
    /// </summary>
    public bool IsReadOnly => _set == null;

    public string Read(object model) => Codec.Format(_get(model));

    /// <summary>Parse then re-format, so "electric", "12" and "Electric" all compare equal.</summary>
    public string Normalize(string text) => Codec.Format(Codec.Parse(text));

    public void Write(object model, string text)
    {
        if (_set == null)
        {
            throw new InvalidOperationException($"Column '{Header}' is read-only");
        }
        _set(model, Codec.Parse(text));
    }

    public static CsvColumn ReadOnly<TModel, TValue>(string header, CsvValueCodec codec, Func<TModel, TValue> get)
    {
        return new CsvColumn(header, codec, m => get((TModel)m), null);
    }

    public static CsvColumn Create<TModel, TValue>(string header, CsvValueCodec codec, Func<TModel, TValue> get, Action<TModel, TValue> set)
    {
        return new CsvColumn(header, codec, m => get((TModel)m), (m, v) => set((TModel)m, (TValue)v));
    }

    /// <summary>
    /// One column per public read/write property of a supported type (whole numbers, TRUE/FALSE, text, enums),
    /// in declaration order. This is the same set of fields the editor shows, so new fields added to the
    /// generated models appear in the CSV automatically.
    /// </summary>
    public static List<CsvColumn> FromProperties(Type modelType, ISet<string>? readOnly = null, ISet<string>? exclude = null)
    {
        var result = new List<CsvColumn>();
        foreach (var prop in modelType.GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.MetadataToken))
        {
            if (exclude != null && exclude.Contains(prop.Name))
            {
                continue;
            }
            if (!prop.CanRead || prop.GetIndexParameters().Length > 0)
            {
                continue;
            }
            var codec = CsvValueCodec.ForType(prop.PropertyType);
            if (codec == null)
            {
                continue;
            }
            var setter = prop.SetMethod;
            bool canWrite = setter != null && setter.IsPublic && !(readOnly?.Contains(prop.Name) ?? false);
            if (!canWrite && prop.Name.EndsWith("_MaxLength"))
            {
                continue;
            }
            result.Add(new CsvColumn(
                prop.Name,
                codec,
                m => prop.GetValue(m),
                canWrite ? (m, v) => prop.SetValue(m, v) : null));
        }
        return result;
    }
}
