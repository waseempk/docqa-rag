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

    public string Extract(string fileName, byte[] content)
    {
        var text = new StringBuilder();

        switch (Path.GetExtension(fileName).ToLowerInvariant())
        {
            case ".pdf":
                using (var pdf = PdfDocument.Open(content))
                    foreach (var page in pdf.GetPages())
                        Append(text, ContentOrderTextExtractor.GetText(page));
                break;

            case ".docx":
                using (var word = WordprocessingDocument.Open(new MemoryStream(content), isEditable: false))
                using (var reader = OpenXmlReader.Create(word.MainDocumentPart!))   // streams, so size is checked as we go
                {
                    while (reader.Read())
                        if (reader.ElementType == typeof(Paragraph) && reader.IsStartElement)
                            Append(text, ((Paragraph)reader.LoadCurrentElement()!).InnerText);
                }
                break;

            default:
                Append(text, new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content).TrimStart('\uFEFF'));
                break;
        }

        // PostgreSQL text can't hold the zero character.
        return text.ToString().Replace("\0", "").Trim();
    }

    private static void Append(StringBuilder text, string part)
    {
        if (text.Length + part.Length > MaxCharacters)
            throw new InvalidDataException("The document has too much text.");
        text.AppendLine(part);
    }
}
