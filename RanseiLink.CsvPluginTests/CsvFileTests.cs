using CsvPlugin.Csv;
using FluentAssertions;
using System.Text;
using Xunit;

namespace RanseiLink.CsvPluginTests;

public class CsvFileTests
{
    [Fact]
    public void RoundTripsQuotesCommasAndNewlines()
    {
        var rows = new List<IReadOnlyList<string>>
        {
            new[] { "Id", "Name", "Flags" },
            new[] { "1", "He said \"hi\"", "A, B" },
            new[] { "2", "line1\nline2", " padded " },
            new[] { "3", "", "-X-" },
        };
        var text = CsvFile.WriteToString(rows);
        var back = CsvFile.ReadFromString(text);
        back.Should().HaveCount(4);
        for (int i = 0; i < rows.Count; i++)
        {
            back[i].Should().Equal(rows[i]);
        }
    }

    [Fact]
    public void ReadsSemicolonDelimitedExcelOutput()
    {
        var rows = CsvFile.ReadFromString("Id;Name;Power\r\n5;Thunder;110\r\n");
        rows[0].Should().Equal("Id", "Name", "Power");
        rows[1].Should().Equal("5", "Thunder", "110");
    }

    [Fact]
    public void ReadsBomAndLatin1()
    {
        var utf8 = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("Name\r\nPokémon\r\n")).ToArray();
        CsvFile.ReadFromString(CsvFile.DecodeBytes(utf8))[1][0].Should().Be("Pokémon");

        var latin1 = Encoding.Latin1.GetBytes("Name\r\nPokémon\r\n");
        CsvFile.ReadFromString(CsvFile.DecodeBytes(latin1))[1][0].Should().Be("Pokémon");
    }
}
