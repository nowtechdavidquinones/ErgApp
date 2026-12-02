using System.Text;

using ErgApp.Application.Export;

namespace ErgApp.Application.Tests.Export;

public sealed class CsvTableTests
{
    [Fact]
    public void ATable_GoesOutLineByLine_QuotingOnlyTheCellsThatNeedIt()
    {
        string csv = CsvTable.Write(["Atleta", "Entreno", "Metros"], [["Ana", "2 x 500; suave", "1.000"], ["Luis \"el rápido\"", null, "800"]]);

        Assert.Equal("Atleta;Entreno;Metros\r\nAna;\"2 x 500; suave\";1.000\r\n\"Luis \"\"el rápido\"\"\";;800\r\n", csv);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")", "\"'=HYPERLINK(\"\"http://x\"\")\"")]
    [InlineData("+34 600", "'+34 600")]
    [InlineData("-5", "'-5")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("Remo 2k", "Remo 2k")]
    public void ACellThatLooksLikeAFormula_StaysText(string value, string written)
        => Assert.Equal(written, CsvTable.Cell(value));

    [Fact]
    public void TheFile_StartsWithTheUtf8Mark_SoAccentsOpenRight()
    {
        byte[] file = CsvTable.ToFile(["Año"], []);

        Assert.Equal(Encoding.UTF8.GetPreamble(), file[..3]);
        Assert.Equal("Año\r\n", Encoding.UTF8.GetString(file[3..]));
    }
}
