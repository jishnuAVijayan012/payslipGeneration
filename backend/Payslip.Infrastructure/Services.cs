using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ClosedXML.Excel;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Payslip.Application;
using Payslip.Domain;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using SkiaSharp;

namespace Payslip.Infrastructure;

public class SystemClock : IClock { public DateTime UtcNow => DateTime.UtcNow; }

/// <summary>PBKDF2-HMAC-SHA256, random salt per secret, at least 600,000 iterations; parameters stored with the hash (spec section 11).</summary>
public class Pbkdf2Hasher : IPasswordHasher
{
    public const int Iterations = 600_000;
    readonly int iterations;
    public Pbkdf2Hasher(int iterations = Iterations) { this.iterations = Math.Max(iterations, 1); }
    public string Hash(string secret)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(secret, salt, iterations, HashAlgorithmName.SHA256, 32);
        return $"PBKDF2-SHA256${iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }
    public bool Verify(string hash, string secret)
    {
        var p = hash.Split('$'); if (p.Length != 4 || p[0] != "PBKDF2-SHA256" || !int.TryParse(p[1], out var it)) return false;
        var salt = Convert.FromBase64String(p[2]); var expected = Convert.FromBase64String(p[3]);
        return CryptographicOperations.FixedTimeEquals(Rfc2898DeriveBytes.Pbkdf2(secret, salt, it, HashAlgorithmName.SHA256, expected.Length), expected);
    }
}

/// <summary>AES-GCM for stored secrets and HMAC-SHA256 for OTP hashes; the key comes from the environment, never from the database.</summary>
public class SecretProtector : ISecretProtector
{
    readonly byte[] encKey, macKey;
    public SecretProtector(string base64Key)
    {
        var master = Convert.FromBase64String(base64Key);
        if (master.Length < 32) throw new InvalidOperationException("The encryption key must be at least 32 bytes (base64).");
        encKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, 32, info: Encoding.UTF8.GetBytes("payslip-enc"));
        macKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, master, 32, info: Encoding.UTF8.GetBytes("payslip-mac"));
    }
    public string Encrypt(string plain)
    {
        var nonce = RandomNumberGenerator.GetBytes(12); var data = Encoding.UTF8.GetBytes(plain); var cipher = new byte[data.Length]; var tag = new byte[16];
        using var g = new AesGcm(encKey, 16); g.Encrypt(nonce, data, cipher, tag);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }
    public string Decrypt(string cipherText)
    {
        var all = Convert.FromBase64String(cipherText); var nonce = all[..12]; var tag = all[12..28]; var cipher = all[28..]; var plain = new byte[cipher.Length];
        using var g = new AesGcm(encKey, 16); g.Decrypt(nonce, cipher, tag, plain); return Encoding.UTF8.GetString(plain);
    }
    public string KeyedHash(string value) => Convert.ToHexString(HMACSHA256.HashData(macKey, Encoding.UTF8.GetBytes(value)));
}

public class SmtpEmailSender : IEmailSender
{
    public async Task SendAsync(SmtpSettings s, string to, string subject, string body, CancellationToken ct = default)
    {
        var m = new MimeMessage(); m.From.Add(MailboxAddress.Parse(s.Sender)); m.To.Add(MailboxAddress.Parse(to)); m.Subject = subject; m.Body = new TextPart("plain") { Text = body };
        using var c = new SmtpClient();
        await c.ConnectAsync(s.Host, s.Port, s.Port == 465 ? SecureSocketOptions.SslOnConnect : s.Secure ? SecureSocketOptions.StartTls : SecureSocketOptions.None, ct);
        if (!string.IsNullOrEmpty(s.User)) await c.AuthenticateAsync(s.User, s.Password, ct);
        await c.SendAsync(m, ct); await c.DisconnectAsync(true, ct);
    }

    public async Task SendHtmlAsync(SmtpSettings s, string to, string subject, string text, string html, byte[]? logoJpg, CancellationToken ct = default)
    {
        var m = new MimeMessage(); m.From.Add(MailboxAddress.Parse(s.Sender)); m.To.Add(MailboxAddress.Parse(to)); m.Subject = subject;
        var b = new BodyBuilder { TextBody = text, HtmlBody = html };
        if (logoJpg != null) { var img = b.LinkedResources.Add("logo.jpg", logoJpg, new ContentType("image", "jpeg")); img.ContentId = "logo"; }
        m.Body = b.ToMessageBody();
        using var c = new SmtpClient();
        await c.ConnectAsync(s.Host, s.Port, s.Port == 465 ? SecureSocketOptions.SslOnConnect : s.Secure ? SecureSocketOptions.StartTls : SecureSocketOptions.None, ct);
        if (!string.IsNullOrEmpty(s.User)) await c.AuthenticateAsync(s.User, s.Password, ct);
        await c.SendAsync(m, ct); await c.DisconnectAsync(true, ct);
    }
}

/// <summary>Reads .xlsx in memory; macros are not supported; unpacked size is capped at 50 MB.</summary>
public class ClosedXmlWorkbookReader : IWorkbookReader
{
    public const long MaxUnpacked = 50L * 1024 * 1024;
    public RawWorkbook Read(Stream xlsx)
    {
        using var ms = new MemoryStream(); xlsx.CopyTo(ms); ms.Position = 0;
        if (ms.Length < 4 || ms.ReadByte() != 'P' || ms.ReadByte() != 'K') throw new AppException(400, "Not a workbook.");   // genuine .xlsx is a zip container
        ms.Position = 0;
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Read, true))
        {
            if (zip.Entries.Sum(e => e.Length) > MaxUnpacked) throw new AppException(400, "Workbook too large when unpacked.");
            if (zip.GetEntry("xl/workbook.xml") == null || zip.GetEntry("xl/vbaProject.bin") != null) throw new AppException(400, "Not a supported workbook.");
        }
        ms.Position = 0;
        using var wb = new XLWorkbook(ms);
        var sheets = new List<RawSheet>();
        foreach (var ws in wb.Worksheets)
        {
            var used = ws.RangeUsed();
            if (used == null) { sheets.Add(new(ws.Name, new(), new(), false)); continue; }
            int lastCol = Math.Min(used.LastColumn().ColumnNumber(), 60), lastRow = used.LastRow().RowNumber();
            var headers = Enumerable.Range(1, lastCol).Select(c => ws.Cell(1, c).GetString()).ToList();
            var rows = new List<RawRow>(); bool tooMany = lastRow - 1 > 1000 + 200;      // cap what we read; blank rows are filtered later
            for (int r = 2; r <= Math.Min(lastRow, 1203); r++)
            {
                var cells = new object?[lastCol];
                for (int c = 1; c <= lastCol; c++) cells[c - 1] = Convert(ws.Cell(r, c));
                rows.Add(new RawRow(r, cells));
            }
            if (!tooMany && lastRow - 1 > 1000) tooMany = rows.Count(x => x.Cells.Any(v => v != null && !(v is string s && string.IsNullOrWhiteSpace(s)))) > 1000;
            sheets.Add(new(ws.Name, headers, rows, tooMany));
        }
        return new(sheets);
    }
    static object? Convert(IXLCell cell)
    {
        try
        {
            var v = cell.Value;
            if (v.IsBlank) return null; if (v.IsNumber) return v.GetNumber(); if (v.IsText) return v.GetText();
            if (v.IsBoolean) return v.GetBoolean() ? "TRUE" : "FALSE"; if (v.IsDateTime) return v.GetDateTime().ToString("yyyy-MM-dd");
            return null;
        }
        catch { return null; }
    }
}

/// <summary>Signature images: checked by content, re-encoded as PNG, stored under a generated name outside the web folder.</summary>
public class FileSignatureStore : ISignatureStore
{
    readonly string dir;
    public FileSignatureStore(string directory) { dir = directory; Directory.CreateDirectory(dir); }
    public void Delete(string? file) { if (!string.IsNullOrEmpty(file)) { try { File.Delete(Path.Combine(dir, Path.GetFileName(file))); } catch { } } }
    public async Task<string> SaveAsync(Stream image, string? previousFile, CancellationToken ct = default, string label = "signature", int maxWidth = 1000, int maxHeight = 400)
    {
        var bad = $"The {label} must be a PNG or JPG of at most 1 MB.";
        using var ms = new MemoryStream(); var buf = new byte[81920]; int n;
        while ((n = await image.ReadAsync(buf, ct)) > 0) { ms.Write(buf, 0, n); if (ms.Length > 1_048_576) throw new AppException(400, bad); }
        var b = ms.ToArray();
        bool png = b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47, jpg = b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF;
        if (!png && !jpg) throw new AppException(400, bad);
        using var bmp = SKBitmap.Decode(b) ?? throw new AppException(400, bad);
        if (bmp.Width > maxWidth || bmp.Height > maxHeight) throw new AppException(400, $"The {label} must be at most {maxWidth} by {maxHeight} pixels.");
        using var img = SKImage.FromBitmap(bmp); using var data = img.Encode(SKEncodedImageFormat.Png, 90);
        var name = Guid.NewGuid().ToString("N") + ".png";
        await File.WriteAllBytesAsync(Path.Combine(dir, name), data.ToArray(), ct);
        if (!string.IsNullOrEmpty(previousFile)) { try { File.Delete(Path.Combine(dir, Path.GetFileName(previousFile))); } catch { } }
        return name;
    }
    public async Task<byte[]?> LoadAsync(string? file, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(file)) return null; var p = Path.Combine(dir, Path.GetFileName(file));
        return File.Exists(p) ? await File.ReadAllBytesAsync(p, ct) : null;
    }
}

class NotoFontResolver : IFontResolver
{
    public static readonly NotoFontResolver Instance = new();
    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) => new FontResolverInfo(isBold ? "NotoSans-Bold" : "NotoSans-Regular");
    public byte[]? GetFont(string faceName) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", faceName + ".ttf"));
}

/// <summary>Draws the payslip on A4 following SeerooPaySlip-EmployeeName-MONTH-YEAR.docx. Embedded Noto Sans (OFL) contains the rupee sign.</summary>
public class PdfSharpPayslipWriter : IPdfWriter
{
    static readonly object Lock = new();
    static bool fontsReady;
    public PdfSharpPayslipWriter() { lock (Lock) { if (!fontsReady) { GlobalFontSettings.FontResolver = NotoFontResolver.Instance; fontsReady = true; } } }

    public byte[] Build(PayslipData d)
    {
        using var doc = new PdfDocument(); doc.Info.Title = "Salary Statement"; var page = doc.AddPage(); page.Size = PdfSharp.PageSize.A4;
        using var g = XGraphics.FromPdfPage(page);
        XFont reg = new("NotoSans", 9.5), bold = new("NotoSans", 9.5, XFontStyleEx.Bold), big = new("NotoSans", 13, XFontStyleEx.Bold), small = new("NotoSans", 9), title = new("NotoSans", 10.5, XFontStyleEx.Bold);
        double L = 56, W = page.Width.Point - 112, y = 40, cx = page.Width.Point / 2;
        // logo: centred above the company name, 144 pt wide, as in SeerooPaySlip-EmployeeName-MONTH-YEAR.docx
        using (var logo = XImage.FromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "logo.png"))) { double lw = 144; g.DrawImage(logo, cx - lw / 2, y, lw, lw * logo.PixelHeight / logo.PixelWidth); y += lw * logo.PixelHeight / logo.PixelWidth + 12; }
        void Center(string s, XFont f) { var w = g.MeasureString(s, f).Width; g.DrawString(s, f, XBrushes.Black, cx - w / 2, y + 10); }
        Center(d.CompanyName, big); y += 17; Center(d.CompanyAddress, small); y += 24;
        Center($"Salary Statement for the Month of {FinancialYearCalc.MonthName(d.Month)} {d.Year}", title); y += 24;
        g.DrawString("Employee Name:", bold, XBrushes.Black, L, y + 10); g.DrawString(d.EmployeeName, reg, XBrushes.Black, L + 82, y + 10); y += 15;
        if (!string.IsNullOrWhiteSpace(d.EmployeeCode)) { g.DrawString("Employee Code:", bold, XBrushes.Black, L, y + 10); g.DrawString(d.EmployeeCode, reg, XBrushes.Black, L + g.MeasureString("Employee Code: ", bold).Width, y + 10); y += 15; }
        g.DrawString("Designation:", bold, XBrushes.Black, L, y + 10); g.DrawString(d.Designation, reg, XBrushes.Black, L + g.MeasureString("Designation: ", bold).Width, y + 10); y += 22;   // value one space after the label
        double[] cw = { W * .31, W * .19, W * .31, W * .19 }; double rh = 20; var pen = new XPen(XColors.Black, 0.6);
        void Cell(double x, double w, string s, bool b, bool right, double h = 20, double yy = -1)
        {
            yy = yy < 0 ? y : yy; g.DrawRectangle(pen, x, yy, w, h); if (s.Length == 0) return; var f = b ? bold : reg; var tw = g.MeasureString(s, f).Width;
            g.DrawString(s, f, XBrushes.Black, right ? x + w - 5 - tw : x + 5, yy + h / 2 + 3.4);
        }
        string Amt(decimal v) => v.ToString("#,##0.00", System.Globalization.CultureInfo.InvariantCulture);   // 50,000.00 as in the sample
        void Row4(string a, string av, string b2, string bv, bool bd) { Cell(L, cw[0], a, bd, false); Cell(L + cw[0], cw[1], av, bd, true); Cell(L + cw[0] + cw[1], cw[2], b2, bd, false); Cell(L + cw[0] + cw[1] + cw[2], cw[3], bv, bd, true); y += rh; }
        Row4("Earnings", "Amount", "Deductions", "Amount", true);
        var earn = Reference.Earnings.ToList(); var ded = Reference.Deductions.ToList();
        for (int i = 0; i < Math.Max(earn.Count, ded.Count); i++)
        {
            string a = "", av = "", b2 = "", bv = "";
            if (i < earn.Count) { a = earn[i].PayslipLabel; av = Amt(d.Amounts.GetValueOrDefault(earn[i].Code)); }
            if (i < ded.Count) { b2 = ded[i].PayslipLabel; bv = Amt(d.Amounts.GetValueOrDefault(ded[i].Code)); }
            Row4(a, av, b2, bv, false);
        }
        Row4("Total Earnings", Amt(d.TotalEarnings), "Total Deductions", Amt(d.TotalDeductions), true);
        // long text is wrapped inside its cell
        List<string> Wrap(string text, XFont f, double width)
        {
            var lines = new List<string>(); var cur = "";
            foreach (var word in text.Split(' '))
            {
                var trial = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length > 0 && g.MeasureString(trial, f).Width > width) { lines.Add(cur); cur = word; } else cur = trial;
                while (cur.Length > 1 && g.MeasureString(cur, f).Width > width)   // a single word wider than the cell is broken
                {
                    var n = cur.Length - 1; while (n > 1 && g.MeasureString(cur[..n], f).Width > width) n--;
                    lines.Add(cur[..n]); cur = cur[n..];
                }
            }
            if (cur.Length > 0) lines.Add(cur);
            return lines;
        }
        {   // net salary in words can be long: wrap it inside the cell and grow the row
            var netLines = Wrap($"{Amt(d.Net)} – {d.NetInWords}", bold, W - cw[0] - 10);
            double nh = Math.Max(24, netLines.Count * 13 + 11);
            Cell(L, cw[0], "Net Salary (₹)", true, false, nh);
            g.DrawRectangle(pen, L + cw[0], y, W - cw[0], nh);
            for (int k = 0; k < netLines.Count; k++) g.DrawString(netLines[k], bold, XBrushes.Black, L + cw[0] + 5, y + 5 + 13 * k + 9.4);
            y += nh;
        }
        Cell(L, W, "Salary Account Online Transfer", false, false); y += rh;
        // last row of the table: the employee signs on the left; the company seal and signature are on the right, under the Deductions columns
        double split = L + cw[0] + cw[1], edge = L + W - 5, textW = L + W - split - 10;
        g.DrawString("Signature of the Employee", reg, XBrushes.Black, L + 5, y + 14);
        void Right(string s, XFont f, double yy) { var w = g.MeasureString(s, f).Width; g.DrawString(s, f, XBrushes.Black, edge - w, yy); }
        Right("For Seeroo IT Solutions", reg, y + 14);
        // signature block: the band between "For Seeroo IT Solutions" and "Authorized Signatory" (y+20 .. y+72). The signature is flush right;
        // the seal sits directly to its left (10 pt gap), both centred in the band.
        double bandTop = y + 20, bandH = 52, sigLeft = edge;
        if (d.Signature is { Length: > 0 })
        {
            try
            {
                using var ms = new MemoryStream(d.Signature); using var sig = XImage.FromStream(ms);
                double sh = 44, sw = Math.Min(sh * sig.PixelWidth / sig.PixelHeight, 140); sh = sw * sig.PixelHeight / sig.PixelWidth;
                g.DrawImage(sig, edge - sw, bandTop + (bandH - sh) / 2, sw, sh); sigLeft = edge - sw;
            }
            catch { /* unreadable signature: leave the space empty */ }
        }
        if (d.Seal is { Length: > 0 })
        {
            // company seal: left of the signature, never wider than 80 pt or taller than 52 pt
            try
            {
                using var ms = new MemoryStream(d.Seal); using var seal = XImage.FromStream(ms);
                double ratio = (double)seal.PixelWidth / seal.PixelHeight, shh = Math.Min(bandH, 80 / ratio), sww = shh * ratio;
                g.DrawImage(seal, sigLeft - 10 - sww, bandTop + (bandH - shh) / 2, sww, shh);
            }
            catch { /* unreadable seal: leave the space empty */ }
        }
        double ly = y + 76;
        Right("Authorized Signatory", reg, ly);
        foreach (var line in Wrap(d.SignerName, bold, textW)) Right(line, bold, ly += 14);
        foreach (var line in Wrap(d.SignerDesignation, reg, textW)) Right(line, reg, ly += 14);
        double signH = ly + 8 - y;
        g.DrawRectangle(pen, L, y, split - L, signH); g.DrawRectangle(pen, split, y, L + W - split, signH);
        // The PDF opens only with the employee's password (PayslipPassword: first letters of the name + employee code, in capitals). Printing stays allowed.
        if (!string.IsNullOrWhiteSpace(d.EmployeeCode))
        {
            var sec = doc.SecuritySettings;
            sec.UserPassword = PayslipPassword.For(d.EmployeeName, d.EmployeeCode);
            sec.OwnerPassword = Guid.NewGuid().ToString("N");          // nobody needs the owner password; it only stops permission changes
            sec.PermitPrint = true; sec.PermitExtractContent = false; sec.PermitModifyDocument = false; sec.PermitAnnotations = false; sec.PermitAssembleDocument = false;
        }
        using var outMs = new MemoryStream(); doc.Save(outMs); return outMs.ToArray();
    }
}
