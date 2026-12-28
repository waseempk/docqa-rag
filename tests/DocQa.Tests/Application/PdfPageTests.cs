using System.Text;
using DocQa.Worker;

namespace DocQa.Tests.Application;

public class PdfPageTests
{
    [Fact]
    public void A_heading_stored_after_its_text_is_read_first_and_columns_stay_together()
    {
        static string At(int x, int y, string text) => $"BT /F1 12 Tf {x} {y} Td ({text}) Tj ET\n";

        var page = Assert.Single(FileReader.Read(".pdf", FigureTests.OnePagePdf(   // it starts with "Some text" at the top
            At(60, 600, "left one") + At(60, 580, "left two") + At(300, 600, "right one") + At(300, 580, "right two")
            + At(60, 640, "The heading"))).Pages);

        Assert.Equal(["Some text", "The heading", "left one", "left two", "right one", "right two"],
            page.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void Each_pdf_page_keeps_its_page_number()
    {
        var pages = FileReader.Read(".pdf", TwoPagePdf("First page", "Second page")).Pages;

        Assert.Equal([1, 2], pages.Select(p => p.Page!.Value));
        Assert.Contains("Second", pages[1].Text);
    }

    // The smallest PDF with two pages of text.
    private static byte[] TwoPagePdf(string first, string second)
    {
        static string Stream(string text)
        {
            var s = $"BT /F1 12 Tf 20 200 Td ({text}) Tj ET";
            return $"<</Length {s.Length}>>\nstream\n{s}\nendstream";
        }

        const string page = "<</Type/Page/Parent 2 0 R/MediaBox[0 0 300 300]/Resources<</Font<</F1 7 0 R>>>>/Contents ";
        string[] objects =
        [
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Kids[3 0 R 4 0 R]/Count 2>>",
            page + "5 0 R>>",
            page + "6 0 R>>",
            Stream(first),
            Stream(second),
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
}
