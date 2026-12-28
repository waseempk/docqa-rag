using System.Text;
using DocQa.Application.Chats;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace DocQa.Worker;

/// <summary>Reads the text and the figures of a file. Runs only in the isolated child process.</summary>
public static class FileReader
{
    // A small file can expand into a huge amount of text, and every character costs money to embed.
    public const int MaxCharacters = 500_000;
    public const int MaxFigures = 40;   // a safety stop; the worker describes fewer, see FigureOptions

    private const int ContextLength = 1500;
    private static string First(string text) => text[..Math.Min(text.Length, ContextLength)];
    private static string Last(StringBuilder text) =>
        text.ToString(Math.Max(0, text.Length - ContextLength), Math.Min(text.Length, ContextLength));

    public static FileContent Read(string extension, byte[] content)
    {
        var pages = new List<PageText>();
        var figures = new List<Figure>();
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

        switch (extension.ToLowerInvariant())
        {
            case ".pdf":
                using (var pdf = PdfDocument.Open(content))
                {
                    var finder = new PdfFigures(content);
                    foreach (var page in pdf.GetPages())
                    {
                        var pageText = ContentOrderTextExtractor.GetText(page);
                        Append(pageText);
                        Flush(page.Number);
                        if (figures.Count < MaxFigures)
                            figures.AddRange(finder.On(page).Select(f => f with { Context = First(pageText) }));
                    }
                }
                break;

            case ".docx":
                using (var word = WordprocessingDocument.Open(new MemoryStream(content), isEditable: false))
                using (var reader = OpenXmlReader.Create(word.MainDocumentPart!))   // streams, so size is checked as we go
                {
                    while (reader.Read())
                        if (reader.ElementType == typeof(Paragraph) && reader.IsStartElement)
                        {
                            var paragraph = (Paragraph)reader.LoadCurrentElement()!;
                            Append(paragraph.InnerText);
                            if (figures.Count < MaxFigures)
                                figures.AddRange(WordFigures.In(paragraph, word.MainDocumentPart!).Select(f => f with { Context = Last(text) }));
                        }
                }
                break;

            default:
                Append(new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content).TrimStart('\uFEFF'));
                break;
        }

        Flush(null);   // formats without pages arrive here in one piece
        return new FileContent(pages, figures.Take(MaxFigures).ToList());
    }
}
