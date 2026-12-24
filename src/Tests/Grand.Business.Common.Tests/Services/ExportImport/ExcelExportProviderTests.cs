using Grand.Business.Common.Services.ExportImport;
using Grand.Business.Core.Utilities.ExportImport;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NPOI.XSSF.UserModel;

namespace Grand.Business.Common.Tests.Services.ExportImport;

[TestClass]
public class ExcelExportProviderTests
{
    private readonly ExcelExportProvider _provider = new();

    [TestMethod]
    public void ExportToByte_WritesCaptionAndEveryRow()
    {
        var properties = new[] {
            new PropertyByName<Row>("Id", x => x.Id),
            new PropertyByName<Row>("Name", x => x.Name)
        };
        var rows = Enumerable.Range(1, 250).Select(i => new Row(i, $"<żółć & {i}>\nline"));

        using var workbook = Open(_provider.ExportToByte(properties, rows));

        var sheet = workbook.GetSheet(nameof(Row));
        Assert.AreEqual(250, sheet.LastRowNum);
        Assert.AreEqual("Id", sheet.GetRow(0).GetCell(0).StringCellValue);
        Assert.AreEqual("Name", sheet.GetRow(0).GetCell(1).StringCellValue);
        for (var i = 1; i <= 250; i++)
        {
            Assert.AreEqual(i.ToString(), sheet.GetRow(i).GetCell(0).StringCellValue);
            Assert.AreEqual($"<żółć & {i}>\nline", sheet.GetRow(i).GetCell(1).StringCellValue);
        }
    }

    [TestMethod]
    public void ExportToByte_NoRows_WritesCaptionOnly()
    {
        using var workbook = Open(_provider.ExportToByte([new PropertyByName<Row>("Id", x => x.Id)], []));

        var sheet = workbook.GetSheet(nameof(Row));
        Assert.AreEqual(0, sheet.LastRowNum);
        Assert.AreEqual("Id", sheet.GetRow(0).GetCell(0).StringCellValue);
    }

    [TestMethod]
    public void ExportToByte_NullAndTooLongValues_WritesBlankAndTruncatedCells()
    {
        var properties = new[] { new PropertyByName<Row>("Name", x => x.Name) };

        using var workbook = Open(_provider.ExportToByte(properties,
            [new Row(1, null), new Row(2, new string('x', 40000))]));

        var sheet = workbook.GetSheet(nameof(Row));
        Assert.AreEqual("", sheet.GetRow(1).GetCell(0).StringCellValue);
        Assert.AreEqual(32767, sheet.GetRow(2).GetCell(0).StringCellValue.Length);
    }

    [TestMethod]
    [DoNotParallelize]
    public void ExportToByte_DoesNotKeepWrittenRowsInMemory()
    {
        const int rowCount = 5000;
        var properties = Enumerable.Range(0, 20)
            .Select(c => new PropertyByName<Row>($"Column{c}", x => x.Name)).ToArray();
        long start = 0, end = 0;

        IEnumerable<Row> Rows()
        {
            start = GC.GetTotalMemory(true);
            for (var i = 0; i < rowCount; i++) yield return new Row(i, "value");
            end = GC.GetTotalMemory(true);
        }

        _provider.ExportToByte(properties, Rows());

        //100 000 cells kept as objects take over 30 MB
        Assert.IsLessThan(10 * 1024 * 1024, end - start);
    }

    private static XSSFWorkbook Open(byte[] bytes)
    {
        return new XSSFWorkbook(new MemoryStream(bytes));
    }

    private record Row(int Id, string? Name);
}
