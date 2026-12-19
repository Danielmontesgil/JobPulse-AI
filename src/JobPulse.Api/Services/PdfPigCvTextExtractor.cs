using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Exceptions;

namespace JobPulse.Api.Services;

public class PdfPigCvTextExtractor : ICvTextExtractor
{
    private const int MaxPages = 20;
    private const int MaxExtractedChars = 20_000;
    private static readonly byte[] PdfMagicBytes = "%PDF-"u8.ToArray();

    public string ExtractTextFromPdf(Stream pdfStream)
    {
        ArgumentNullException.ThrowIfNull(pdfStream);

        MemoryStream? ownedBuffer = null;
        MemoryStream buffer;
        if (pdfStream is MemoryStream existing && existing.TryGetBuffer(out _))
        {
            buffer = existing;
            buffer.Position = 0;
        }
        else
        {
            ownedBuffer = new MemoryStream();
            pdfStream.CopyTo(ownedBuffer);
            buffer = ownedBuffer;
        }

        using (ownedBuffer)
        {
            if (buffer.Length < PdfMagicBytes.Length)
            {
                throw new InvalidOperationException("Uploaded file is not a valid PDF.");
            }

            if (!buffer.TryGetBuffer(out var segment) ||
                !segment.AsSpan(0, PdfMagicBytes.Length).SequenceEqual(PdfMagicBytes))
            {
                throw new InvalidOperationException("Uploaded file does not have a valid PDF header.");
            }

            buffer.Position = 0;
            var sb = new StringBuilder();
            try
            {
                using var document = PdfDocument.Open(buffer);

                var pageCount = 0;
                foreach (var page in document.GetPages())
                {
                    if (++pageCount > MaxPages || sb.Length >= MaxExtractedChars)
                    {
                        break;
                    }

                    if (!string.IsNullOrWhiteSpace(page.Text))
                    {
                        sb.Append(page.Text).Append('\n');
                    }
                }
            }
            catch (Exception ex) when (ex is PdfDocumentFormatException or PdfDocumentEncryptedException or EndOfStreamException)
            {
                throw new InvalidOperationException("Uploaded PDF is corrupted, unsupported, or password-protected.", ex);
            }

            var extracted = sb.ToString().Trim();
            if (extracted.Length > MaxExtractedChars)
            {
                extracted = extracted[..MaxExtractedChars];
            }

            if (string.IsNullOrWhiteSpace(extracted))
            {
                throw new InvalidOperationException("No readable text could be extracted from the PDF.");
            }

            return extracted;
        }
    }
}
