using System.Security.Cryptography;
using DocQa.Application.Chats;
using PDFtoImage;
using SkiaSharp;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace DocQa.Worker;

/// <summary>
/// Finds the figures on a PDF page. Photos are stored as images, but most charts are only lines and shapes. So this
/// looks for places where images or many shapes sit close together, renders the page and cuts those places out.
/// </summary>
public class PdfFigures(byte[] content)
{
    private const int Cell = 8;             // points; shapes closer than this belong together
    private const int MinWidth = 90, MinHeight = 60;
    private const int MinShapes = 8;        // fewer is a line or a box around text, not a chart
    private const int Margin = 24;          // axis labels and captions sit just outside the shapes

    private readonly HashSet<string> _seen = [];   // a logo on every page is not a new figure each time

    public IEnumerable<Figure> On(Page page)
    {
        var areas = Areas(page);
        if (areas.Count == 0)
            return [];

        var dpi = (int)Math.Min(150, 2000 * 72 / Math.Max(page.Width, page.Height));
        using var bitmap = Conversion.ToImage(content, new Index(page.Number - 1), options: new RenderOptions(Dpi: Math.Max(dpi, 1)));

        // Points to pixels. PDF counts from the bottom of the page, pictures from the top.
        double x = bitmap.Width / page.Width, y = bitmap.Height / page.Height;
        if (Math.Abs(x / y - 1) > 0.05)
            return [];   // the page is turned in a way the two libraries see differently

        return areas.Select(a => new Figure(page.Number, "image/jpeg", Pictures.ToJpeg(bitmap, SKRectI.Intersect(
            new SKRectI(0, 0, bitmap.Width, bitmap.Height),
            new SKRectI((int)((a.Left - Margin) * x), (int)((page.Height - a.Top - Margin) * y),
                (int)((a.Right + Margin) * x), (int)((page.Height - a.Bottom + Margin) * y)))))).ToList();
    }

    private List<PdfRectangle> Areas(Page page)
    {
        int columns = (int)(page.Width / Cell) + 1, rows = (int)(page.Height / Cell) + 1;
        if (columns * (long)rows > 1_000_000)
            return [];
        var weight = new int[columns, rows];   // how much each square of the page has on it

        void Add(PdfRectangle r, int value)
        {
            int left = Math.Clamp((int)(r.Left / Cell), 0, columns - 1), right = Math.Clamp((int)(r.Right / Cell), 0, columns - 1);
            int bottom = Math.Clamp((int)(r.Bottom / Cell), 0, rows - 1), top = Math.Clamp((int)(r.Top / Cell), 0, rows - 1);
            for (var c = left; c <= right; c++)
                for (var w = bottom; w <= top; w++)
                    weight[c, w] = Math.Max(weight[c, w], 1);
            weight[left, bottom] += value;   // counted once, however large it is
        }

        bool WholePage(PdfRectangle r) => r.Width * r.Height > 0.9 * page.Width * page.Height;

        foreach (var image in page.GetImages())
        {
            if (image.BoundingBox.Width < 24 || image.BoundingBox.Height < 24)
                continue;
            if (!_seen.Add(Convert.ToHexString(SHA256.HashData(image.RawMemory.Span))))
                continue;
            if (WholePage(image.BoundingBox) && page.Text.Length > 200)
                continue;   // a background behind the text
            Add(image.BoundingBox, MinShapes);
        }
        foreach (var path in page.Paths)
            if (!path.IsClipping && (path.IsFilled || path.IsStroked) && path.GetBoundingRectangle() is { } r && !WholePage(r))
                Add(r, 1);

        // Collect squares that touch each other.
        var found = new List<PdfRectangle>();
        var todo = new Stack<(int C, int R)>();
        for (var c0 = 0; c0 < columns; c0++)
            for (var r0 = 0; r0 < rows; r0++)
            {
                if (weight[c0, r0] == 0)
                    continue;
                int left = c0, right = c0, bottom = r0, top = r0, shapes = 0;
                todo.Push((c0, r0));
                while (todo.TryPop(out var square))
                {
                    var (c, r) = square;
                    if (c < 0 || r < 0 || c >= columns || r >= rows || weight[c, r] == 0)
                        continue;
                    shapes += weight[c, r] - 1;
                    weight[c, r] = 0;
                    (left, right, bottom, top) = (Math.Min(left, c), Math.Max(right, c), Math.Min(bottom, r), Math.Max(top, r));
                    for (var dc = -1; dc <= 1; dc++)
                        for (var dr = -1; dr <= 1; dr++)
                            todo.Push((c + dc, r + dr));
                }

                var area = new PdfRectangle(left * Cell, bottom * Cell, (right + 1) * Cell, (top + 1) * Cell);
                if (shapes >= MinShapes - 1 && area.Width >= MinWidth && area.Height >= MinHeight)
                    found.Add(area);
            }

        return found.OrderByDescending(a => a.Top).ToList();   // reading order
    }
}
