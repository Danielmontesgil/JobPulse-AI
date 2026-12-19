namespace JobPulse.Api.Services;

public interface ICvTextExtractor
{
    string ExtractTextFromPdf(Stream pdfStream);
}
