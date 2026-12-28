using System.Text.Json;
using DocQa.Application.Chats;
using DocQa.Infrastructure.Chats;

namespace DocQa.Worker;

public record ExtractResult(IReadOnlyList<PageText> Pages, string? Error = null);

/// <summary>The child process: a file arrives on standard input, its text leaves on standard output.</summary>
public static class ExtractCommand
{
    public static int Run(string extension)
    {
        using var input = new MemoryStream();
        using (var stdin = Console.OpenStandardInput())
            stdin.CopyTo(input);

        ExtractResult result;
        try
        {
            result = new ExtractResult(new TextExtractor().Extract("file" + extension, input.ToArray()));
        }
        catch (InvalidDataException e)   // our own messages, safe to show
        {
            result = new ExtractResult([], e.Message);
        }

        using var stdout = Console.OpenStandardOutput();
        JsonSerializer.Serialize(stdout, result);
        return 0;
    }
}
