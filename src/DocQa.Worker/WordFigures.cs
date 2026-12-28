using System.Globalization;
using DocQa.Application.Chats;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Drawing;
using DocumentFormat.OpenXml.Drawing.Charts;
using DocumentFormat.OpenXml.Packaging;

namespace DocQa.Worker;

/// <summary>
/// Pictures and charts in a Word file. A Word chart is stored as numbers, not as a picture, so it is drawn again from
/// those numbers. That also gives an exact description without asking a model to read it.
/// </summary>
public static class WordFigures
{
    private const int MaxImageBytes = 20 * 1024 * 1024;

    public static IEnumerable<Figure> In(OpenXmlElement paragraph, MainDocumentPart main)
    {
        foreach (var blip in paragraph.Descendants<Blip>())
            if (blip.Embed?.Value is { } id && main.TryGetPartById(id, out var part) && part is ImagePart image
                && ReadLimited(image) is { } bytes && Pictures.Redraw(bytes, minWidth: 150, minHeight: 100) is { } jpeg)
                yield return new Figure(null, "image/jpeg", jpeg);

        foreach (var reference in paragraph.Descendants<ChartReference>())
            if (reference.Id?.Value is { } id && main.TryGetPartById(id, out var part) && part is ChartPart chart
                && Read(chart) is { } data)
                yield return new Figure(null, "image/svg+xml", ChartSvg.Draw(data), data.Describe());
    }

    private static byte[]? ReadLimited(ImagePart image)
    {
        using var stream = image.GetStream();
        var buffer = new MemoryStream();
        var block = new byte[81920];
        for (int n; (n = stream.Read(block)) > 0;)
        {
            buffer.Write(block, 0, n);
            if (buffer.Length > MaxImageBytes)
                return null;
        }
        return buffer.ToArray();
    }

    private static ChartData? Read(ChartPart part)
    {
        // Bars, lines, pies and so on are different types, but every one holds "ser" elements built the same way.
        var elements = part.ChartSpace?.Descendants().Where(e => e.LocalName == "ser").Take(ChartData.MaxSeries).ToList();
        if (elements is not { Count: > 0 })
            return null;

        static Dictionary<uint, string> Points(OpenXmlElement series, params string[] names) => series.Elements()
            .Where(e => names.Contains(e.LocalName)).SelectMany(e => e.Descendants())
            .Where(p => p.LocalName == "pt").Take(ChartData.MaxPoints)
            .GroupBy(p => uint.TryParse(p.GetAttributes().FirstOrDefault(a => a.LocalName == "idx").Value, out var i) ? i : 0)
            .ToDictionary(g => g.Key, g => g.First().InnerText);

        var labels = Points(elements[0], "cat", "xVal");
        var series = elements.Select((e, i) =>
        {
            var name = e.Elements().FirstOrDefault(x => x.LocalName == "tx")?.Descendants().LastOrDefault(x => x.LocalName == "v")?.InnerText;
            var values = Points(e, "val", "yVal")
                .Where(p => double.TryParse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v))
                .ToDictionary(p => p.Key, p => double.Parse(p.Value, NumberStyles.Float, CultureInfo.InvariantCulture));
            return new ChartSeries(name ?? $"Series {i + 1}", values);
        }).Where(s => s.Values.Count > 0).ToList();
        if (series.Count == 0)
            return null;

        var count = Math.Min(series.Max(s => s.Values.Keys.Max()) + 1, ChartData.MaxPoints);
        var title = string.Concat(part.ChartSpace!.Descendants<DocumentFormat.OpenXml.Drawing.Charts.Chart>().FirstOrDefault()?
            .Elements<Title>().FirstOrDefault()?.Descendants<Text>().Select(t => t.Text) ?? []);
        var kind = elements[0].Parent!.LocalName;

        return new ChartData(title,
            Enumerable.Range(0, (int)count).Select(i => labels.GetValueOrDefault((uint)i, (i + 1).ToString())).ToList(),
            series,
            Lines: kind.StartsWith("line") || kind.StartsWith("area") || kind.StartsWith("scatter"));
    }
}
