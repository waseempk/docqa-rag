namespace DocQa.Application.Chats;

/// <summary>A piece of a file. Page is null for formats without fixed pages.</summary>
public record PageText(int? Page, string Text);

/// <summary>
/// A picture or chart found in a file, always redrawn by us and never the original bytes.
/// Description is set when the file itself says what it shows, as Word charts do. Otherwise a model describes it.
/// Context is the text around it, which often says what a picture is about.
/// </summary>
public record Figure(int? Page, string MediaType, byte[] Content, string? Description = null, string Context = "");

public record FileContent(IReadOnlyList<PageText> Pages, IReadOnlyList<Figure> Figures);

public static class SupportedFiles
{
    private static readonly string[] Extensions = [".txt", ".md", ".pdf", ".docx"];

    public static bool Contains(string fileName) =>
        Extensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);
}
