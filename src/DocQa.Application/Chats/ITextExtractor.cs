namespace DocQa.Application.Chats;

/// <summary>Turns an uploaded file into plain text.</summary>
public interface ITextExtractor
{
    bool Supports(string fileName);
    string Extract(string fileName, byte[] content);
}
