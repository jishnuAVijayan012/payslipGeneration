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

    static Page Draw(string signer = "Meera Nair", string signerDesignation = "HR Manager", (int W, int H)? signature = null, (int W, int H)? seal = null, decimal net = 0, string code = "")
    {
        var (sig, stamp) = (signature ?? (1000, 100), seal ?? (400, 400));   // a size of 0 means no image
        static byte[] Png(int w, int h) { using var b = new SkiaSharp.SKBitmap(w, h); using var i = SkiaSharp.SKImage.FromBitmap(b); return i.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90).ToArray(); }
        var amounts = Reference.Earnings.Concat(Reference.Deductions).ToDictionary(c => c.Code, _ => 1000m);
        // without an employee code the file is not password protected; with one it is opened with that password. A wide signature is the hardest to fit.
        var bytes = new PdfSharpPayslipWriter().Build(new PayslipData("SEEROO IT SOLUTIONS Pvt. Ltd.", "Cochin", "Sample Employee", "Designer", 9, 2026, amounts, 8000, 8000, net, AmountInWords.Convert(net),
            signer, signerDesignation, sig.W == 0 ? null : Png(sig.W, sig.H), stamp.W == 0 ? null : Png(stamp.W, stamp.H), code));
        using var doc = code.Length == 0 ? PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import) : PdfReader.Open(new MemoryStream(bytes), PayslipPassword.For("Sample Employee", code), PdfDocumentOpenMode.Import);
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

    [Theory]
    [InlineData("114956")]
    [InlineData("987654321.99")]
    public void LongNetSalaryInWords_WrapsAndGrowsItsRow(string net)
    {
        static Box NetCell(Page p) => p.Cells.Where(c => c.W > p.Width / 2 && c.W < p.Cells.Max(x => x.W)).Single();   // wider than any other cell, narrower than the table
        var (small, large) = (NetCell(Draw()), NetCell(Draw(net: decimal.Parse(net, CultureInfo.InvariantCulture))));
        Assert.True(large.H > small.H, "the words do not wrap onto a second line");
    }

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

    static bool Overlap(Box a, Box b) => a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    [Theory]
    [InlineData(1000, 400, 800, 400)]     // large signature, wide seal
    [InlineData(100, 400, 100, 400)]      // tall, narrow images
    [InlineData(1000, 20, 1000, 20)]      // very flat images
    [InlineData(0, 0, 400, 400)]          // no signature
    [InlineData(1000, 100, 0, 0)]         // no seal
    [InlineData(0, 0, 0, 0)]
    public void AnyImageShape_StaysInItsCell_WithoutOverlapping(int sw, int sh, int cw, int ch)
    {
        var page = Draw(signature: (sw, sh), seal: (cw, ch));
        var company = page.Cells.OrderBy(c => c.Y).Take(2).MaxBy(c => c.X)!;
        var images = page.Images.Skip(1).ToList();
        Assert.Equal((sw == 0 ? 0 : 1) + (cw == 0 ? 0 : 1), images.Count);
        Assert.All(images, i => Assert.True(Inside(i, company), $"image {i} is outside {company}"));
        if (images.Count == 2) Assert.False(Overlap(images[0], images[1]), "seal and signature overlap");
        Assert.All(page.Texts, t => Assert.All(images, i => Assert.False(t.Y > i.Y && t.Y < i.Y + i.H && t.X >= company.X, "text is printed over an image")));
    }

    [Theory]
    [InlineData("Venkatanarasimharajuvaripetasubramanianramachandrankrishnamoorthyvenkateswaralu")]   // nowhere to wrap
    [InlineData("WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW")]
    public void LongNameWithoutSpaces_StaysInItsCell(string name)
    {
        var page = Draw(name, name);
        var company = page.Cells.OrderBy(c => c.Y).Take(2).MaxBy(c => c.X)!;
        var split = company.X;
        // text in the last row starts either at the employee's label (left edge) or inside the company cell
        Assert.All(page.Texts.Where(t => t.Y < company.Y + company.H), t => Assert.True(t.X >= split || Math.Abs(t.X - page.Cells.Min(c => c.X) - 5) < 1, $"text at {t.X} crosses into the employee cell"));
        Assert.True(company.Y > 0, "the table runs off the page");
    }

    [Fact]
    public void EmployeeCode_IsPrinted_BetweenTheNameAndTheDesignation()
    {
        var (without, page) = (Draw(), Draw(code: "SR0195"));
        Assert.Equal(without.Texts.Count + 2, page.Texts.Count);   // the label and the code
        var (name, label, value, designation) = (page.Texts[3], page.Texts[5], page.Texts[6], page.Texts[7]);
        Assert.True(name.Y > label.Y && label.Y > designation.Y, "the code is not between the name and the designation");
        Assert.Equal(name.X, label.X, 1);
        using var doc = new PdfSharp.Pdf.PdfDocument();
        using var g = XGraphics.FromPdfPage(doc.AddPage());
        var expected = g.MeasureString("Employee Code: ", new XFont("NotoSans", 9.5, XFontStyleEx.Bold)).Width;
        Assert.Equal(label.Y, value.Y, 1);
        Assert.InRange(value.X - label.X, expected - 1, expected + 1);
        Assert.True(page.Texts.Min(t => t.Y) > page.Cells.Min(c => c.Y), "the longer page pushes text below the table");
        Assert.True(page.Cells.Min(c => c.Y) > 0, "the table runs off the page");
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
