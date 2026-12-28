namespace DocQa.Application.Chats;

/// <summary>A piece of a file. Page is null for formats without fixed pages.</summary>
public record PageText(int? Page, string Text);

/// <summary>Turns an uploaded file into plain text.</summary>
public interface ITextExtractor
{
    bool Supports(string fileName);
    IReadOnlyList<PageText> Extract(string fileName, byte[] content);
}
