using System.IO.Compression;
using System.Text;
using DocQa.Application.Chats;
using DocQa.Worker;
using DocumentFormat.OpenXml.Drawing.Wordprocessing;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using A = DocumentFormat.OpenXml.Drawing;
using Pic = DocumentFormat.OpenXml.Drawing.Pictures;

namespace DocQa.Tests.Application;

public class FigureTests
{
    [Fact]
    public void A_chart_drawn_with_shapes_is_cut_out_of_a_pdf_page()
    {
        // Ten bars next to each other, which is how most programs put a chart into a PDF.
        var bars = string.Concat(Enumerable.Range(0, 10).Select(i => $"{100 + i * 20} 300 14 {40 + i * 10} re f\n"));

        var figure = Assert.Single(FileReader.Read(".pdf", OnePagePdf(bars)).Figures);

        Assert.Equal(1, figure.Page);
        Assert.Equal("image/jpeg", figure.MediaType);
        Assert.Equal([0xFF, 0xD8], figure.Content[..2]);   // starts like a JPEG
    }

    [Fact]
    public void Lines_and_boxes_around_text_are_not_figures() =>
        Assert.Empty(FileReader.Read(".pdf", OnePagePdf("50 700 500 1 re f\n50 500 500 1 re f\n60 510 200 100 re S\n")).Figures);

    [Fact]
    public void A_word_chart_is_drawn_from_its_numbers_and_its_text_is_escaped()
    {
        var figure = Assert.Single(FileReader.Read(".docx", WordWithChart("Sales <script>")).Figures);
        var svg = Encoding.UTF8.GetString(figure.Content);

        Assert.Equal("Bar chart: Sales <script>. Revenue: Q1 10, Q2 25.5.", figure.Description);
        Assert.Equal("image/svg+xml", figure.MediaType);
        Assert.Contains("Sales &lt;script&gt;", svg);
        Assert.DoesNotContain("<script", svg);
        System.Xml.Linq.XDocument.Parse(svg);
    }

    [Theory]
    [InlineData(400, 300, 1)]
    [InlineData(48, 48, 0)]   // an icon
    public void A_picture_in_a_word_file_is_read_when_it_is_large_enough(int width, int height, int expected)
    {
        var figures = FileReader.Read(".docx", WordWithPicture(width, height)).Figures;

        Assert.Equal(expected, figures.Count);
        Assert.All(figures, f => Assert.Equal([0xFF, 0xD8], f.Content[..2]));   // a PNG went in, our own JPEG came out
        Assert.All(figures, f => Assert.Contains("Our new office", f.Context));
    }

    [Fact]
    public async Task Logos_are_dropped_known_descriptions_cost_nothing_and_the_limit_holds()
    {
        var model = new Model();
        var describer = new FigureDescriber(model, new FigureOptions { MaxPerDocument = 3 }, NullLogger<FigureDescriber>.Instance);
        Figure Of(byte kind, string? description = null) => new(1, "image/jpeg", [kind], description);

        var kept = await describer.DescribeAsync([Of(0), Of(1), Of(1, "Bar chart."), Of(1)], default);

        Assert.Equal(["A map.", "Bar chart."], kept.Select(f => f.Description));
        Assert.Equal(2, model.Calls);
    }

    // Says SKIP for a picture whose first byte is 0.
    private sealed class Model : IChatClient
    {
        public int Calls;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);
            var picture = messages.SelectMany(m => m.Contents).OfType<DataContent>().Single();
            return Task.FromResult(new ChatResponse(new ChatMessage(Microsoft.Extensions.AI.ChatRole.Assistant, picture.Data.Span[0] == 0 ? "SKIP" : "A map.")));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private static byte[] WordWithPicture(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        var output = new MemoryStream();
        using (var word = WordprocessingDocument.Create(output, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            var main = word.AddMainDocumentPart();
            var part = main.AddImagePart(ImagePartType.Png);
            part.FeedData(new MemoryStream(bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray()));
            main.Document = new Document(new Body(
                new Paragraph(new Run(new Text("Our new office"))),
                new Paragraph(new Run(new Drawing(new Inline(new A.Graphic(new A.GraphicData(new Pic.Picture(
                    new Pic.BlipFill(new A.Blip { Embed = main.GetIdOfPart(part) })))
                    { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" })))))));
        }
        return output.ToArray();
    }

    internal static byte[] OnePagePdf(string drawing)
    {
        drawing = "BT /F1 12 Tf 60 750 Td (Some text) Tj ET\n" + drawing;
        string[] objects =
        [
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Kids[3 0 R]/Count 1>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]/Resources<</Font<</F1 5 0 R>>>>/Contents 4 0 R>>",
            $"<</Length {drawing.Length}>>\nstream\n{drawing}\nendstream",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>"
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var table = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<</Size {objects.Length + 1}/Root 1 0 R>>\nstartxref\n{table}\n%%EOF");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] WordWithChart(string title)
    {
        const string office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        const string c = "http://schemas.openxmlformats.org/drawingml/2006/chart";
        var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(xml);
            }

            Add("[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                <Override PartName="/word/chart1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chart+xml"/></Types>
                """);
            Add("_rels/.rels", $"""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="r1" Type="{office}/officeDocument" Target="word/document.xml"/></Relationships>
                """);
            Add("word/_rels/document.xml.rels", $"""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="r1" Type="{office}/chart" Target="chart1.xml"/></Relationships>
                """);
            Add("word/document.xml", $"""
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:drawing>
                <wp:inline xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing"><a:graphic xmlns:a="{a}">
                <a:graphicData uri="{c}"><c:chart xmlns:c="{c}" xmlns:r="{office}" r:id="r1"/></a:graphicData></a:graphic></wp:inline>
                </w:drawing></w:r></w:p></w:body></w:document>
                """);
            Add("word/chart1.xml", $"""
                <c:chartSpace xmlns:c="{c}" xmlns:a="{a}"><c:chart>
                <c:title><c:tx><c:rich><a:p><a:r><a:t>{System.Security.SecurityElement.Escape(title)}</a:t></a:r></a:p></c:rich></c:tx></c:title>
                <c:plotArea><c:barChart><c:ser><c:idx val="0"/>
                <c:tx><c:strRef><c:strCache><c:pt idx="0"><c:v>Revenue</c:v></c:pt></c:strCache></c:strRef></c:tx>
                <c:cat><c:strRef><c:strCache><c:pt idx="0"><c:v>Q1</c:v></c:pt><c:pt idx="1"><c:v>Q2</c:v></c:pt></c:strCache></c:strRef></c:cat>
                <c:val><c:numRef><c:numCache><c:pt idx="0"><c:v>10</c:v></c:pt><c:pt idx="1"><c:v>25.5</c:v></c:pt></c:numCache></c:numRef></c:val>
                </c:ser></c:barChart></c:plotArea></c:chart></c:chartSpace>
                """);
        }
        return output.ToArray();
    }
}
