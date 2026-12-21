namespace DocQa.Application.Rag;

public static class Chunker
{
    public static IEnumerable<string> Split(string text, int size, int overlap)
    {
        for (int start = 0; start < text.Length; start += size - overlap)
        {
            var length = Math.Min(size, text.Length - start);
            yield return text.Substring(start, length);
            if (start + length >= text.Length) yield break;
        }
    }
}
