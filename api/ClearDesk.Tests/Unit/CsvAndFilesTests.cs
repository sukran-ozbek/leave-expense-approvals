using ClearDesk.Api.Data;
using ClearDesk.Api.Features.Expenses;
using ClearDesk.Api.Infrastructure;

namespace ClearDesk.Tests.Unit;

public class CsvAndFilesTests
{
    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")", "\"'=HYPERLINK(\"\"http://x\"\")\"")]
    [InlineData("+1 555", "'+1 555")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("-cmd", "'-cmd")]
    [InlineData("-12.50", "-12.50")]
    [InlineData("Client visit, Vienna", "\"Client visit, Vienna\"")]
    [InlineData("plain", "plain")]
    public void Escapes_formulas_and_quotes(string input, string expected)
    {
        Assert.Equal(expected, Csv.Escape(input));
    }

    [Fact]
    public void Writes_header_and_rows_with_crlf()
    {
        var csv = Csv.Write(["A", "B"], [[1.5m, new DateOnly(2026, 12, 1)], [null, "x"]]);
        Assert.Equal("A,B\r\n1.5,2026-12-01\r\n,x\r\n", csv);
    }

    [Fact]
    public void Detects_receipt_types_from_the_bytes()
    {
        Assert.Equal("application/pdf", ReceiptFiles.DetectContentType("%PDF-1.7"u8));
        Assert.Equal("image/png", ReceiptFiles.DetectContentType(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }));
        Assert.Equal("image/jpeg", ReceiptFiles.DetectContentType(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }));
        Assert.Null(ReceiptFiles.DetectContentType("<html><script>"u8));
        Assert.Null(ReceiptFiles.DetectContentType([]));
    }

    [Theory]
    [InlineData("../../etc/passwd", "application/pdf", "passwd.pdf")]
    [InlineData("Hotel <Munich>.jpeg", "image/jpeg", "Hotel Munich.jpg")]
    [InlineData("", "image/png", "receipt.png")]
    [InlineData("invoice.html", "application/pdf", "invoice.pdf")]
    public void File_names_are_cleaned_and_get_the_real_extension(string name, string type, string expected)
    {
        Assert.Equal(expected, ReceiptFiles.SafeFileName(name, type));
    }

    [Fact]
    public void Demo_receipts_are_valid_pdfs()
    {
        var pdf = DemoDataSeeder.MinimalPdf("Receipt (test)");
        var text = System.Text.Encoding.ASCII.GetString(pdf);
        Assert.StartsWith("%PDF-1.4", text);
        Assert.Contains("Receipt \\(test\\)", text);
        Assert.EndsWith("%%EOF\n", text);
    }
}
