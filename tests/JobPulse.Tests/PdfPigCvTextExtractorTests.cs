using System.Text;
using JobPulse.Api.Services;

namespace JobPulse.Tests;

public class PdfPigCvTextExtractorTests
{
    private readonly PdfPigCvTextExtractor _extractor = new();

    [Fact]
    public void ExtractTextFromPdf_EmptyStream_ThrowsInvalidOperationException()
    {
        using var emptyStream = new MemoryStream();

        Assert.Throws<InvalidOperationException>(() => _extractor.ExtractTextFromPdf(emptyStream));
    }

    [Fact]
    public void ExtractTextFromPdf_NonPdfBytes_ThrowsInvalidOperationException()
    {
        using var textStream = new MemoryStream(Encoding.UTF8.GetBytes("This is plain text, not a PDF."));

        var ex = Assert.Throws<InvalidOperationException>(() => _extractor.ExtractTextFromPdf(textStream));
        Assert.Contains("valid PDF", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExtractTextFromPdf_CorruptPdfHeader_ThrowsInvalidOperationException()
    {
        using var corruptStream = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7\ncorrupted body bytes"));

        Assert.Throws<InvalidOperationException>(() => _extractor.ExtractTextFromPdf(corruptStream));
    }
}
