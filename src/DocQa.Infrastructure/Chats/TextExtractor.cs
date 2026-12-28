using System.Text;
using DocQa.Application.Chats;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace DocQa.Infrastructure.Chats;

public class TextExtractor : ITextExtractor
{
    // A small file can expand into a huge amount of text, and every character costs money to embed.
    public const int MaxCharacters = 500_000;

    private static readonly string[] Extensions = [".txt", ".md", ".pdf", ".docx"];

    public bool Supports(string fileName) =>
        Extensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<PageText> Extract(string fileName, byte[] content)
    {
        var pages = new List<PageText>();
        var text = new StringBuilder();
        var total = 0;

        void Append(string part)
        {
            total += part.Length;
            if (total > MaxCharacters)
                throw new InvalidDataException("The document has too much text.");
            text.AppendLine(part);
        }

        // Ends the current piece. PostgreSQL text can't hold the zero character.
        void Flush(int? page)
        {
            var piece = text.ToString().Replace("\0", "").Trim();
            if (piece.Length > 0)
                pages.Add(new PageText(page, piece));
            text.Clear();
        }

        switch (Path.GetExtension(fileName).ToLowerInvariant())
        {
            case ".pdf":
                using (var pdf = PdfDocument.Open(content))
                    foreach (var page in pdf.GetPages())
                    {
                        Append(ContentOrderTextExtractor.GetText(page));
                        Flush(page.Number);
                    }
                break;

            case ".docx":
                using (var word = WordprocessingDocument.Open(new MemoryStream(content), isEditable: false))
                using (var reader = OpenXmlReader.Create(word.MainDocumentPart!))   // streams, so size is checked as we go
                {
                    while (reader.Read())
                        if (reader.ElementType == typeof(Paragraph) && reader.IsStartElement)
                            Append(((Paragraph)reader.LoadCurrentElement()!).InnerText);
                }
                break;

            default:
                Append(new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content).TrimStart('\uFEFF'));
                break;
        }

        Flush(null);   // formats without pages arrive here in one piece
        return pages;
    }
}
