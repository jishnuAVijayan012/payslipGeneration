using System.Globalization;
using Payslip.Application;
using Payslip.Domain;
using Payslip.Infrastructure;
using PdfSharp.Drawing;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;
using Xunit;

namespace Payslip.Tests;

/// <summary>Reads back where the logo, table cells, images and text were drawn on the generated page.</summary>
public class PayslipLayoutTests
{
    record Box(double X, double Y, double W, double H);          // PDF coordinates: the origin is bottom left
    record Page(double Width, List<Box> Cells, List<Box> Images, List<(double X, double Y)> Texts);

    static Page Draw(string signer = "Meera Nair", string signerDesignation = "HR Manager")
    {
        static byte[] Png(int w, int h) { using var b = new SkiaSharp.SKBitmap(w, h); using var i = SkiaSharp.SKImage.FromBitmap(b); return i.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90).ToArray(); }
        var amounts = Reference.Earnings.Concat(Reference.Deductions).ToDictionary(c => c.Code, _ => 1000m);
        // no employee code: the file is not password protected, so it can be read back. A wide signature is the hardest to fit.
        var bytes = new PdfSharpPayslipWriter().Build(new PayslipData("SEEROO IT SOLUTIONS Pvt. Ltd.", "Cochin", "Sample Employee", "Designer", 9, 2026, amounts, 8000, 8000, 0, "Zero Only",
            signer, signerDesignation, Png(1000, 100), Png(400, 400)));
        using var doc = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
        var page = new Page(doc.Pages[0].Width.Point, new(), new(), new());
        double tx = 0, ty = 0; Box? matrix = null;
        foreach (var op in ContentReader.ReadContent(doc.Pages[0]).OfType<COperator>())
        {
            double N(int i) => op.Operands[i] is CReal r ? r.Value : ((CInteger)op.Operands[i]).Value;
            switch (op.OpCode.Name)
            {
                case "re": page.Cells.Add(new(N(0), N(1), N(2), N(3))); break;
                case "cm": matrix = new(N(4), N(5), N(0), N(3)); break;
                case "Do": page.Images.Add(matrix!); break;
                case "BT": tx = ty = 0; break;
                case "Td": tx += N(0); ty += N(1); break;
                case "Tj": page.Texts.Add((tx, ty)); break;
            }
        }
        return page;
    }

    static bool Inside(Box inner, Box outer) => inner.X >= outer.X && inner.Y >= outer.Y && inner.X + inner.W <= outer.X + outer.W && inner.Y + inner.H <= outer.Y + outer.H;

    [Fact]
    public void Logo_IsCentredAtTheTop()
    {
        var page = Draw();
        var logo = page.Images[0];
        Assert.Equal(page.Width / 2, logo.X + logo.W / 2, 1);
        Assert.All(page.Texts, t => Assert.True(t.Y < logo.Y));
    }

    [Theory]
    [InlineData("Meera Nair", "HR Manager")]
    [InlineData("Venkatanarasimharajuvaripeta Subramanian Ramachandran Krishnamoorthy", "Senior Deputy General Manager for Human Resources and Administration")]
    public void Signatures_AndSeal_AreInsideTheTable(string signer, string signerDesignation)
    {
        var page = Draw(signer, signerDesignation);
        var row = page.Cells.OrderBy(c => c.Y).Take(2).ToList();   // the last row: employee on the left, company on the right
        Assert.Equal(row[0].Y, row[1].Y, 1);
        var top = page.Cells.Except(row).Min(c => c.Y);
        Assert.Equal(top, row[0].Y + row[0].H, 1);                 // joined to the rows above
        var company = row.MaxBy(c => c.X)!;
        Assert.All(page.Images.Skip(1), i => Assert.True(Inside(i, company), $"image {i} is outside {company}"));
        var lowest = page.Texts.Min(t => t.Y);
        Assert.True(lowest > row[0].Y, "text is printed below the table");
    }

    [Fact]
    public void Designation_FollowsItsLabel_AfterOneSpace()
    {
        var page = Draw();
        var (label, value) = (page.Texts[5], page.Texts[6]);       // company, address, title, name label, name, then these two
        using var doc = new PdfSharp.Pdf.PdfDocument();
        using var g = XGraphics.FromPdfPage(doc.AddPage());
        var expected = g.MeasureString("Designation: ", new XFont("NotoSans", 9.5, XFontStyleEx.Bold)).Width;
        Assert.Equal(label.Y, value.Y, 1);
        Assert.InRange(value.X - label.X, expected - 1, expected + 1);
        Assert.True(value.Y > page.Cells.Max(c => c.Y + c.H), "the table is printed over the designation");
    }
}
