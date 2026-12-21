namespace DocQa.Application.Rag;

public record Chunk(string Source, int Index, string Text, ReadOnlyMemory<float> Vector);
