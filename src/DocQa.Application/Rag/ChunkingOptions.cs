namespace DocQa.Application.Rag;

/// <summary>
/// How documents are cut into chunks. Set under "Rag:Chunking" in appsettings.json.
/// 600 characters is roughly 150 tokens. Overlap keeps a sentence from being cut off from its context.
/// </summary>
public class ChunkingOptions
{
    public const string SectionName = "Rag:Chunking";

    public int Size { get; set; }
    public int Overlap { get; set; }

    public void Validate()
    {
        if (Size <= 0)
            throw new InvalidOperationException($"{SectionName}:Size must be greater than 0.");
        if (Overlap < 0 || Overlap >= Size)
            throw new InvalidOperationException($"{SectionName}:Overlap must be 0 or more and less than Size.");
    }
}
