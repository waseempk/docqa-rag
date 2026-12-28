using System.Globalization;
using System.Security;
using System.Text;

namespace DocQa.Worker;

public record ChartSeries(string Name, IReadOnlyDictionary<uint, double> Values);

public record ChartData(string Title, IReadOnlyList<string> Labels, IReadOnlyList<ChartSeries> Series, bool Lines)
{
    public const int MaxSeries = 8, MaxPoints = 60;

    public string Describe()
    {
        var text = new StringBuilder($"{(Lines ? "Line" : "Bar")} chart{(Title.Length > 0 ? $": {Title}" : "")}.");
        foreach (var s in Series)
            text.Append($" {s.Name}: ").AppendJoin(", ", s.Values.Where(v => v.Key < Labels.Count).OrderBy(v => v.Key)
                .Select(v => $"{Labels[(int)v.Key]} {v.Value.ToString("0.##", CultureInfo.InvariantCulture)}")).Append('.');
        return text.Length > 2000 ? text.ToString(0, 2000) : text.ToString();
    }
}

/// <summary>A plain bar or line chart. SVG, so the browser's fonts are used and the server needs none.</summary>
public static class ChartSvg
{
    private const int Width = 560, Height = 360, Left = 64, Right = 16, Top = 78, Bottom = 40;
    private static readonly string[] Colors = ["#1f5f8b", "#d9822b", "#4c9f70", "#a23b52", "#6c5b9e", "#7a7a52", "#2f9aa0", "#8c6239"];

    public static byte[] Draw(ChartData chart)
    {
        var all = chart.Series.SelectMany(s => s.Values.Values).ToList();
        double min = Math.Min(0, all.Min()), max = Math.Max(0, all.Max());
        if (max - min < 1e-9) max = min + 1;

        // Round steps on the axis: 1, 2 or 5 times a power of ten.
        var power = Math.Pow(10, Math.Floor(Math.Log10((max - min) / 4)));
        var step = new[] { 1, 2, 5, 10 }.Select(f => f * power).First(s => (max - min) / s <= 5);
        (min, max) = (Math.Floor(min / step) * step, Math.Ceiling(max / step) * step);

        const double plotWidth = Width - Left - Right, plotHeight = Height - Top - Bottom;
        var slot = plotWidth / chart.Labels.Count;
        double Y(double v) => Top + plotHeight * (max - v) / (max - min);
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static string Text(string s, int limit) => SecurityElement.Escape(s.Length > limit ? s[..(limit - 1)] + "…" : s);

        var svg = new StringBuilder($"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {Width} {Height}" width="{Width}" height="{Height}" font-family="system-ui, sans-serif" font-size="15" fill="#333">
            <rect width="100%" height="100%" fill="#fff"/><text x="{Left}" y="26" font-size="18" font-weight="600">{Text(chart.Title, 50)}</text>
            """);

        for (var i = 0; i <= Math.Round((max - min) / step); i++)
        {
            var v = min + step * i;
            svg.Append($"""<line x1="{Left}" x2="{Width - Right}" y1="{N(Y(v))}" y2="{N(Y(v))}" stroke="#ddd"/><text x="{Left - 8}" y="{N(Y(v) + 5)}" text-anchor="end">{v.ToString("0.####", CultureInfo.InvariantCulture)}</text>""");
        }

        var every = (int)Math.Ceiling(chart.Labels.Count / 8.0);   // more labels than this would overlap
        for (var i = 0; i < chart.Labels.Count; i += every)
            svg.Append($"""<text x="{N(Left + slot * (i + 0.5))}" y="{Height - Bottom + 20}" text-anchor="middle">{Text(chart.Labels[i], 10)}</text>""");

        for (var s = 0; s < chart.Series.Count; s++)
        {
            var color = Colors[s % Colors.Length];
            var points = chart.Series[s].Values.Where(v => v.Key < chart.Labels.Count).OrderBy(v => v.Key).ToList();
            svg.Append($"""<rect x="{Left + s % 4 * 122}" y="{38 + s / 4 * 17}" width="10" height="10" fill="{color}"/><text x="{Left + 15 + s % 4 * 122}" y="{48 + s / 4 * 17}">{Text(chart.Series[s].Name, 13)}</text>""");

            if (chart.Lines)
                svg.Append($"""<polyline fill="none" stroke="{color}" stroke-width="2.5" points="{string.Join(' ', points.Select(p => $"{N(Left + slot * (p.Key + 0.5))},{N(Y(p.Value))}"))}"/>""");
            else
                foreach (var (i, value) in points)
                {
                    var bar = slot * 0.8 / chart.Series.Count;
                    svg.Append($"""<rect x="{N(Left + slot * (i + 0.1) + bar * s)}" y="{N(Math.Min(Y(value), Y(0)))}" width="{N(bar)}" height="{N(Math.Abs(Y(value) - Y(0)))}" fill="{color}"/>""");
                }
        }

        return Encoding.UTF8.GetBytes(svg.Append("</svg>").ToString());
    }
}
