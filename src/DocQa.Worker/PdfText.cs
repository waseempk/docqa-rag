using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace DocQa.Worker;

/// <summary>
/// The text of a PDF page. A PDF may store its text in any order: some programs write every heading, and even the
/// name at the top of a CV, after the rest of the page. A passage would then miss the heading it belongs to.
/// </summary>
public static class PdfText
{
    private record Line(string Text, double Y, double Left, double Right);

    public static string Of(Page page)
    {
        var text = ContentOrderTextExtractor.GetText(page);
        return Lines(text, page.Letters) is { } lines ? string.Join('\n', InReadingOrder(lines).Select(l => l.Text)) : text;
    }

    /// <summary>
    /// Moves a line up only when it was stored after text that sits below it in the same column.
    /// Text beside it is left alone, so columns stay in one piece.
    /// </summary>
    private static List<Line> InReadingOrder(List<Line> stored)
    {
        const double sameLine = 4, touching = 5;   // points
        var ordered = new List<Line>(stored.Count);
        foreach (var line in stored)
        {
            var below = ordered.FindIndex(o => o.Y < line.Y - sameLine
                && Math.Min(o.Right, line.Right) - Math.Max(o.Left, line.Left) > touching);
            ordered.Insert(below < 0 ? ordered.Count : below, line);
        }
        return ordered;
    }

    // Finds where each line of the text is on the page, or null if the text and the letters don't match up.
    private static List<Line>? Lines(string text, IReadOnlyList<Letter> letters)
    {
        var lines = new List<Line>();
        var next = 0;
        foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            var left = double.MaxValue;
            var right = double.MinValue;
            double? y = null;
            for (var remaining = line.Count(c => !char.IsWhiteSpace(c)); remaining > 0; next++)
            {
                if (next == letters.Count || letters[next].TextOrientation != TextOrientation.Horizontal)
                    return null;
                var letter = letters[next];
                var visible = letter.Value.Count(c => !char.IsWhiteSpace(c));
                if (visible == 0)
                    continue;
                remaining -= visible;
                y ??= letter.StartBaseLine.Y;
                left = Math.Min(left, letter.StartBaseLine.X);
                right = Math.Max(right, letter.EndBaseLine.X);
                if (remaining < 0)
                    return null;
            }
            lines.Add(new Line(line, y!.Value, left, right));
        }
        return letters.Skip(next).All(l => string.IsNullOrWhiteSpace(l.Value)) ? lines : null;
    }
}
