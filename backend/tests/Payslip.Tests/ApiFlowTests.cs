using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Payslip.Application;
using Xunit;

namespace Payslip.Tests;

/// <summary>Builds the real PDF and remembers what was printed (the file itself is password protected).</summary>
public class RecordingPdfWriter : IPdfWriter
{
    readonly Payslip.Infrastructure.PdfSharpPayslipWriter real = new();
    public PayslipData? Last;
    public byte[] Build(PayslipData data) { Last = data; return real.Build(data); }
}

/// <summary>A clock the test moves forward, to check time limits without waiting.</summary>
public class FakeClock : TimeProvider, IClock
{
    public DateTime UtcNow { get; set; } = DateTime.UtcNow;
    public override DateTimeOffset GetUtcNow() => new(UtcNow);
}

public class Fixture : IDisposable
{
    public readonly RecordingPdfWriter Pdf = new();
    public readonly string Dir = Path.Combine(Path.GetTempPath(), "payslip-test-" + Guid.NewGuid().ToString("N"));
    public readonly WebApplicationFactory<Program> Factory;
    public Fixture()
    {
        Directory.CreateDirectory(Dir);
        Environment.SetEnvironmentVariable("Database__Provider", "sqlite"); Environment.SetEnvironmentVariable("Storage__Directory", Dir);
        Environment.SetEnvironmentVariable("Security__Pbkdf2Iterations", "1000"); Environment.SetEnvironmentVariable("Security__RequireHttps", "false");
        Environment.SetEnvironmentVariable("Security__AuthPerMinute", "10000"); Environment.SetEnvironmentVariable("Dev__LogOtp", "false");
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IPdfWriter>(Pdf)));
        using var s = Factory.Services.CreateScope();
        s.ServiceProvider.GetRequiredService<UserService>().CreateFirstAdminAsync("admin@x.com", "Admin One", "Admin#1234").GetAwaiter().GetResult();
    }
    public void Dispose() { Factory.Dispose(); try { Directory.Delete(Dir, true); } catch { } }
}

public class Client
{
    public readonly HttpClient Http; string token = "";
    public Client(Fixture f) : this(f.Factory) { }
    public Client(WebApplicationFactory<Program> server) { Http = server.CreateClient(new() { HandleCookies = true, AllowAutoRedirect = false }); }
    public async Task Csrf() { var r = await Http.GetFromJsonAsync<JsonElement>("/api/auth/csrf"); token = r.GetProperty("token").GetString()!; }
    HttpRequestMessage Req(HttpMethod m, string url, HttpContent? body) { var r = new HttpRequestMessage(m, url) { Content = body }; r.Headers.Add("X-XSRF-TOKEN", token); return r; }
    public Task<HttpResponseMessage> Post(string url, object? body = null) => Http.SendAsync(Req(HttpMethod.Post, url, JsonContent.Create(body ?? new { })));
    public Task<HttpResponseMessage> Delete(string url) => Http.SendAsync(Req(HttpMethod.Delete, url, null));
    public Task<HttpResponseMessage> Put(string url, object body) => Http.SendAsync(Req(HttpMethod.Put, url, JsonContent.Create(body)));
    public Task<HttpResponseMessage> Upload(string url, string name, byte[] bytes) { var f = new MultipartFormDataContent(); f.Add(new ByteArrayContent(bytes), "file", name); return Http.SendAsync(Req(HttpMethod.Post, url, f)); }
    public async Task<HttpResponseMessage> Login(string e, string p) { await Csrf(); var r = await Post("/api/auth/login", new { email = e, password = p }); await Csrf(); return r; }
    /// <summary>Changing the password signs the user out, so a test that carries on signs in again with the new one.</summary>
    public async Task<HttpResponseMessage> ChangePassword(string email, string current, string next) { var r = await Post("/api/auth/change-password", new { current, @new = next }); if (r.IsSuccessStatusCode) Assert.Equal(HttpStatusCode.OK, (await Login(email, next)).StatusCode); return r; }
    public static async Task<JsonElement> Js(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;
}

public class ApiFlowTests : IClassFixture<Fixture>
{
    readonly Fixture fx; public ApiFlowTests(Fixture f) { fx = f; }

    static readonly string[] Hdr = { "EMPLOYEE CODE", "FULL NAME", "DESIGNATION", "BASIC & DA", "HRA", "TA", "MA", "CEA", "CBA", "PA", "OA", "PF", "ESI", "PTAX", "TDS", "MESS BILL", "LOAN", "ADVANCE", "MDED" };
    static byte[] Book(params (string Sheet, object?[][] Rows)[] sheets)
    {
        using var wb = new XLWorkbook();
        foreach (var (name, rows) in sheets)
        {
            var ws = wb.AddWorksheet(name);
            if (rows.Length == 0) continue;
            for (int c = 0; c < Hdr.Length; c++) ws.Cell(1, c + 1).Value = Hdr[c];
            for (int r = 0; r < rows.Length; r++) for (int c = 0; c < rows[r].Length; c++) { var v = rows[r][c]; if (v is double d) ws.Cell(r + 2, c + 1).Value = d; else if (v is string s) ws.Cell(r + 2, c + 1).Value = s; }
        }
        using var ms = new MemoryStream(); wb.SaveAs(ms); return ms.ToArray();
    }
    static object?[] Emp(string code, string name, double basic, double pf) => new object?[] { code, name, "Engineer", basic, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, pf, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 };

    async Task<Client> Admin() { var c = new Client(fx); var r = await c.Login("admin@x.com", "Admin#1234"); Assert.Equal(HttpStatusCode.OK, r.StatusCode); var u = await Client.Js(r); if (u.GetProperty("mustChangePassword").GetBoolean()) { var cp = await c.ChangePassword("admin@x.com", "Admin#1234", "Admin#5678"); Assert.Equal(HttpStatusCode.OK, cp.StatusCode); } return c; }
    async Task<Client> AdminAfterChange() { var c = new Client(fx); var r = await c.Login("admin@x.com", "Admin#5678"); if (r.StatusCode != HttpStatusCode.OK) return await Admin(); return c; }

    [Fact]
    public async Task FullFlow_Import_Edit_Pin_Generate_Lock_Unlock_Log()
    {
        var a = await AdminAfterChange();
        // anti-forgery: a POST without the header is refused
        var raw = await a.Http.PostAsJsonAsync("/api/auth/logout", new { }); Assert.Equal(HttpStatusCode.BadRequest, raw.StatusCode);
        // PIN
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Put("/api/settings/pin", new { pin = "123", confirm = "123" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Put("/api/settings/pin", new { pin = "246810", confirm = "246810" })).StatusCode);
        // import: SR0195 OCT 100000 / PF 8710
        Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/profile/signature", "s.png", TestPng())).StatusCode);   // generating needs a signature
        var book = Book(("SEP2026", Array.Empty<object?[]>()), ("OCT2026", new[] { Emp("SR0195", "Anju Thomas", 100000, 8710), Emp("SR0267", "Reeba Alex", 50000, 0) }));
        var imp = await a.Upload("/api/import", "SALARY.xlsx", book); Assert.Equal(HttpStatusCode.OK, imp.StatusCode);
        var ij = await Client.Js(imp); Assert.Equal(2, ij.GetProperty("employeesAdded").GetInt32()); Assert.Equal(2, ij.GetProperty("monthsAdded").GetInt32()); Assert.Equal(1, ij.GetProperty("sheetsSkipped").GetArrayLength());
        // insert-only: same file again stores nothing new, changes nothing
        var again = await Client.Js(await a.Upload("/api/import", "SALARY.xlsx", book)); Assert.Equal(0, again.GetProperty("monthsAdded").GetInt32()); Assert.Equal(2, again.GetProperty("rowsAlreadyStored").GetInt32());
        // grid
        Assert.Equal("2026-27", (await a.Http.GetFromJsonAsync<string[]>("/api/years"))![0]);
        var emps = await a.Http.GetFromJsonAsync<JsonElement>("/api/employees?year=2026-27&page=1"); Assert.Equal(2, emps.GetProperty("total").GetInt32());
        int id = emps.GetProperty("items")[0].GetProperty("id").GetInt32();
        var grid = await a.Http.GetFromJsonAsync<JsonElement>($"/api/employees/{id}/months?year=2026-27");
        Assert.Equal(12, grid.GetProperty("months").GetArrayLength()); Assert.Equal(16, grid.GetProperty("components").GetArrayLength());
        var oct = grid.GetProperty("months").EnumerateArray().First(m => m.GetProperty("month").GetInt32() == 10);
        Assert.Equal(91290m, oct.GetProperty("net").GetDecimal()); Assert.Equal(100000m, oct.GetProperty("totalEarnings").GetDecimal()); Assert.Equal(8710m, oct.GetProperty("totalDeductions").GetDecimal());
        int mid = oct.GetProperty("id").GetInt32(); long rv = oct.GetProperty("rowVersion").GetInt64();
        // validation: negative, 3 decimals, net below zero
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Put($"/api/employees/{id}/months", new { year = "2026-27", months = new[] { new { id = mid, rowVersion = rv, lines = new Dictionary<string, decimal> { ["HRA"] = -1m } } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Put($"/api/employees/{id}/months", new { year = "2026-27", months = new[] { new { id = mid, rowVersion = rv, lines = new Dictionary<string, decimal> { ["HRA"] = 1.234m } } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Put($"/api/employees/{id}/months", new { year = "2026-27", months = new[] { new { id = mid, rowVersion = rv, lines = new Dictionary<string, decimal> { ["PF"] = 200000m } } } })).StatusCode);
        // edit + stale version conflict
        var ed = await a.Put($"/api/employees/{id}/months", new { year = "2026-27", months = new[] { new { id = mid, rowVersion = rv, lines = new Dictionary<string, decimal> { ["HRA"] = 1000m } } } }); Assert.Equal(HttpStatusCode.OK, ed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.Put($"/api/employees/{id}/months", new { year = "2026-27", months = new[] { new { id = mid, rowVersion = rv, lines = new Dictionary<string, decimal> { ["HRA"] = 2000m } } } })).StatusCode);
        // no company seal yet: generating is refused with a clear message
        var noSeal = await a.Post("/api/payslips/generate", new { employeeId = id, salaryMonthIds = new[] { mid }, pin = "246810" });
        Assert.Equal(HttpStatusCode.BadRequest, noSeal.StatusCode); Assert.Contains("seal_required", await noSeal.Content.ReadAsStringAsync());
        byte[] sealPng;
        using (var bmp = new SkiaSharp.SKBitmap(40, 40)) { bmp.Erase(SkiaSharp.SKColors.Red); using var img = SkiaSharp.SKImage.FromBitmap(bmp); sealPng = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray(); }
        Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/settings/seal", "seal.png", sealPng)).StatusCode);
        // wrong PIN, then right PIN
        var bad = await a.Post("/api/payslips/generate", new { employeeId = id, salaryMonthIds = new[] { mid }, pin = "000000" }); Assert.Equal(HttpStatusCode.Forbidden, bad.StatusCode);
        var ok = await a.Post("/api/payslips/generate", new { employeeId = id, salaryMonthIds = new[] { mid }, pin = "246810" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode); Assert.Equal("application/pdf", ok.Content.Headers.ContentType!.MediaType);
        var pdf = await ok.Content.ReadAsByteArrayAsync(); Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(HttpStatusCode.NoContent, (await a.Delete("/api/settings/seal")).StatusCode);   // leave no seal behind for the other tests
        Assert.Contains("SeerooPaySlip-", ok.Content.Headers.ContentDisposition!.FileName!.Trim('"')); Assert.EndsWith("-OCT-2026.pdf", ok.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
        // generated month is locked for editing and cannot be generated twice
        var g2 = await a.Post("/api/payslips/generate", new { employeeId = id, salaryMonthIds = new[] { mid }, pin = "246810" }); Assert.Equal(HttpStatusCode.BadRequest, g2.StatusCode);
        var grid2 = await a.Http.GetFromJsonAsync<JsonElement>($"/api/employees/{id}/months?year=2026-27");
        long rv2 = grid2.GetProperty("months").EnumerateArray().First(m => m.GetProperty("month").GetInt32() == 10).GetProperty("rowVersion").GetInt64();
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Put($"/api/employees/{id}/months", new { year = "2026-27", months = new[] { new { id = mid, rowVersion = rv2, lines = new Dictionary<string, decimal> { ["HRA"] = 5m } } } })).StatusCode);
        // the PDF is password protected: first 3 letters of the name + employee code, in capitals (it cannot be opened without it)
        Assert.Contains("/Encrypt", System.Text.Encoding.Latin1.GetString(pdf));
        Assert.ThrowsAny<Exception>(() => { using var s0 = new MemoryStream(pdf); PdfSharp.Pdf.IO.PdfReader.Open(s0, "WRONG1", PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import); });
        using (var s1 = new MemoryStream(pdf)) Assert.Equal(1, PdfSharp.Pdf.IO.PdfReader.Open(s1, "ANJSR0195", PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import).PageCount);
        // cancelling needs a reason; the month goes back to not generated and is marked cancelled
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Post($"/api/payslips/{mid}/cancel", new { reason = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Post($"/api/payslips/{mid}/cancel", new { reason = "Wrong HRA" })).StatusCode);
        var grid3 = await a.Http.GetFromJsonAsync<JsonElement>($"/api/employees/{id}/months?year=2026-27");
        var oct3 = grid3.GetProperty("months").EnumerateArray().First(m => m.GetProperty("month").GetInt32() == 10);
        Assert.False(oct3.GetProperty("isGenerated").GetBoolean()); Assert.True(oct3.GetProperty("isCancelled").GetBoolean());
        // HR cannot edit the cancelled payslip; the administrator can
        Assert.Equal(HttpStatusCode.OK, (await a.Post("/api/users", new { fullName = "Cancel HR", employeeCode = "E101", email = "cancelhr@x.com", role = "HR", designation = "HR Executive", password = "Temp#1234" })).StatusCode);
        var hr = new Client(fx); Assert.Equal(HttpStatusCode.OK, (await hr.Login("cancelhr@x.com", "Temp#1234")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hr.ChangePassword("cancelhr@x.com", "Temp#1234", "Hr#56789a")).StatusCode);
        long rv3 = oct3.GetProperty("rowVersion").GetInt64();
        Assert.Equal(HttpStatusCode.Forbidden, (await hr.Put($"/api/employees/{id}/months", new { year = "2026-27", months = new[] { new { id = mid, rowVersion = rv3, lines = new Dictionary<string, decimal> { ["HRA"] = 1500m } } } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Put($"/api/employees/{id}/months", new { year = "2026-27", months = new[] { new { id = mid, rowVersion = rv3, lines = new Dictionary<string, decimal> { ["HRA"] = 1500m } } } })).StatusCode);
        // activity log holds old/new values, PIN failure, generation and unlock
        var log = await a.Http.GetFromJsonAsync<JsonElement>("/api/activity-log?page=1"); var items = log.GetProperty("items").EnumerateArray().ToList();
        string[] actions = items.Select(i => i.GetProperty("action").GetString()!).ToArray();
        foreach (var x in new[] { "Upload", "Edited", "PIN failed", "Generated", "Payslip cancelled", "PIN changed" }) Assert.Contains(x, actions);
        Assert.Contains("Administrator cancelled this payslip", items.First(i => i.GetProperty("action").GetString() == "Payslip cancelled").GetProperty("details").GetString());
        var edited = items.First(i => i.GetProperty("action").GetString() == "Edited" && i.GetProperty("newValue").GetString() == "1000.00"); Assert.Equal("0.00", edited.GetProperty("oldValue").GetString()); Assert.Equal("1000.00", edited.GetProperty("newValue").GetString());
        Assert.DoesNotContain("246810", JsonSerializer.Serialize(log));
    }

    // Resend welcome email stays on the Users page until the person has a password of their own, however many mails went out
    static async Task<bool> PasswordCreated(Client admin, string email)
        => (await Client.Js(await admin.Http.GetAsync("/api/users"))).EnumerateArray().Single(u => u.GetProperty("email").GetString() == email).GetProperty("passwordCreated").GetBoolean();

    [Fact]
    public async Task Users_InvitedUser_CountsAsPending_UntilThePasswordIsCreated()
    {
        var a = await AdminAfterChange();
        const string email = "invited@x.com";
        Assert.Equal(HttpStatusCode.OK, (await a.Post("/api/users", new { fullName = "Invited User", employeeCode = "E801", email, role = "HR", designation = "HR Executive" })).StatusCode);
        Assert.False(await PasswordCreated(a, email));

        const string token = "invite-token";
        using (var s = fx.Factory.Services.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<IDb>(); var secrets = s.ServiceProvider.GetRequiredService<ISecretProtector>();
            var id = db.Users.Single(u => u.Email == email).UserId; var now = DateTime.UtcNow;
            db.ActivityLog.Add(new Payslip.Domain.ActivityLogEntry { Action = Payslip.Domain.LogActions.WelcomeMailSent, Details = email, At = now });
            db.PasswordResets.Add(new Payslip.Domain.PasswordReset { UserId = id, OtpHash = "invite", ResetTokenHash = secrets.KeyedHash(token), VerifiedAt = now, ExpiresAt = now.AddDays(3), CreatedAt = now });
            await db.SaveChangesAsync();
        }
        Assert.False(await PasswordCreated(a, email));   // the mail was sent, but no password yet

        var u = new Client(fx); await u.Csrf();
        Assert.Equal(HttpStatusCode.OK, (await u.Post("/api/auth/reset", new { email, resetToken = token, password = "Created#1234" })).StatusCode);
        Assert.True(await PasswordCreated(a, email));
    }

    [Fact]
    public async Task Users_TemporaryPassword_CountsAsPending_UntilItIsChanged()
    {
        var a = await AdminAfterChange();
        const string email = "temp@x.com";
        Assert.Equal(HttpStatusCode.OK, (await a.Post("/api/users", new { fullName = "Temp User", employeeCode = "E802", email, role = "HR", designation = "HR Executive", password = "Temp#1234" })).StatusCode);
        var u = new Client(fx); Assert.Equal(HttpStatusCode.OK, (await u.Login(email, "Temp#1234")).StatusCode);
        Assert.False(await PasswordCreated(a, email));   // signing in with the temporary password is not creating one

        Assert.Equal(HttpStatusCode.OK, (await u.ChangePassword(email, "Temp#1234", "Created#1234")).StatusCode);
        Assert.True(await PasswordCreated(a, email));

        // an admin reset replaces their password with a temporary one, so it is pending again
        var id = (await Client.Js(await a.Http.GetAsync("/api/users"))).EnumerateArray().Single(x => x.GetProperty("email").GetString() == email).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await a.Post($"/api/users/{id}/reset-password", new { })).StatusCode);
        Assert.False(await PasswordCreated(a, email));
    }

    // the Select Employee drop-down reads page after page until it has "total"; this pins that the pages add up to everyone
    [Fact]
    public async Task EmployeeList_PagesAddUpToEveryEmployee_PastFifty()
    {
        var a = await AdminAfterChange();
        var rows = Enumerable.Range(1, 120).Select(i => Emp($"PG{i:000}", $"Paged Person {i}", 5000, 0)).ToArray();
        Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/import", "many.xlsx", Book(("JUN2031", rows)))).StatusCode);

        var codes = new List<string>();
        var total = 0;
        for (var page = 1; page <= 3; page++)
        {
            var r = await Client.Js(await a.Http.GetAsync($"/api/employees?year=2031-32&page={page}"));
            total = r.GetProperty("total").GetInt32();
            codes.AddRange(r.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("code").GetString()!));
        }

        Assert.Equal(120, total);
        Assert.Equal(rows.Length, codes.Distinct().Count());
    }

    [Fact]
    public async Task Import_Rules_RejectBadFiles_AndStoreNothing()
    {
        var a = await AdminAfterChange();
        var badName = await a.Upload("/api/import", "x.xlsx", Book(("Sheet1", new[] { Emp("SR1", "A", 10, 0) }))); Assert.Equal(HttpStatusCode.UnprocessableEntity, badName.StatusCode);
        var dup = await a.Upload("/api/import", "x.xlsx", Book(("JAN2027", new[] { Emp("SR1", "A", 10, 0), Emp("SR1", "A", 10, 0) }))); Assert.Equal(HttpStatusCode.UnprocessableEntity, dup.StatusCode);
        var neg = await a.Upload("/api/import", "x.xlsx", Book(("JAN2027", new[] { Emp("SR1", "A", 10, 99) }))); Assert.Equal(HttpStatusCode.UnprocessableEntity, neg.StatusCode);   // deductions exceed earnings
        var notXlsx = await a.Upload("/api/import", "x.xlsx", System.Text.Encoding.UTF8.GetBytes("hello")); Assert.Equal(HttpStatusCode.UnprocessableEntity, notXlsx.StatusCode);
        var exe = await a.Upload("/api/import", "x.exe", Book(("JAN2027", new[] { Emp("SR1", "A", 10, 0) }))); Assert.Equal(HttpStatusCode.UnprocessableEntity, exe.StatusCode);
        var emps = await a.Http.GetFromJsonAsync<JsonElement>("/api/employees?year=2027-28&page=1"); Assert.Equal(0, emps.GetProperty("total").GetInt32());
        var ej = await Client.Js(dup); Assert.False(ej.GetProperty("ok").GetBoolean()); Assert.Contains(ej.GetProperty("messages").EnumerateArray(), m => m.GetProperty("text").GetString()!.Contains("duplicate"));
    }

    [Fact]
    public async Task Pin_WrongFiveTimes_LocksGenerate_AndWrongPasswordLocksAccount()
    {
        var a = await AdminAfterChange();
        Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/profile/signature", "s.png", TestPng())).StatusCode);   // generating needs a signature
        await a.Put("/api/settings/pin", new { pin = "246810", confirm = "246810" });
        var imp = await a.Upload("/api/import", "p.xlsx", Book(("FEB2027", new[] { Emp("SR9001", "Pin Test", 5000, 0) }))); Assert.Equal(HttpStatusCode.OK, imp.StatusCode);
        var emps = await a.Http.GetFromJsonAsync<JsonElement>("/api/employees?year=2026-27&page=1");
        var it = emps.GetProperty("items").EnumerateArray().First(e => e.GetProperty("code").GetString() == "SR9001"); int id = it.GetProperty("id").GetInt32();
        var grid = await a.Http.GetFromJsonAsync<JsonElement>($"/api/employees/{id}/months?year=2026-27"); int mid = grid.GetProperty("months").EnumerateArray().First(m => m.GetProperty("hasData").GetBoolean()).GetProperty("id").GetInt32();
        for (int i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Forbidden, (await a.Post("/api/payslips/generate", new { employeeId = id, salaryMonthIds = new[] { mid }, pin = "111111" })).StatusCode);
        Assert.Equal(HttpStatusCode.Locked, (await a.Post("/api/payslips/generate", new { employeeId = id, salaryMonthIds = new[] { mid }, pin = "246810" })).StatusCode);   // even the right PIN is refused during the lock

        Assert.Equal(HttpStatusCode.OK, (await a.Post("/api/users", new { fullName = "Lock Me", employeeCode = "E102", email = "lock@x.com", role = "Accountant", designation = "Clerk", password = "Temp#1234" })).StatusCode);
        var c = new Client(fx); await c.Csrf();
        for (int i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await c.Post("/api/auth/login", new { email = "lock@x.com", password = "wrong" })).StatusCode);
        Assert.Equal(HttpStatusCode.Locked, (await c.Post("/api/auth/login", new { email = "lock@x.com", password = "Temp#1234" })).StatusCode);
    }

    [Fact]
    public async Task Unauthenticated_And_NonAdmin_AreRefused()
    {
        var anon = new Client(fx); await anon.Csrf();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Http.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.Http.GetAsync("/api/users")).StatusCode);
        var a = await AdminAfterChange();
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Post("/api/users", new { fullName = "No Code", email = "nocode@x.com", role = "HR", designation = "HR Executive", password = "Temp#1234" })).StatusCode);   // employee code is required
        var cu = await a.Post("/api/users", new { fullName = "Hari HR", employeeCode = "E103", email = "hr@x.com", role = "HR", designation = "HR Executive", password = "Temp#1234" }); Assert.Equal(HttpStatusCode.OK, cu.StatusCode);
        var h = new Client(fx); var lr = await h.Login("hr@x.com", "Temp#1234"); Assert.Equal(HttpStatusCode.OK, lr.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Http.GetAsync("/api/dashboard")).StatusCode);                   // must change password first
        Assert.Equal(HttpStatusCode.OK, (await h.ChangePassword("hr@x.com", "Temp#1234", "Hr#56789a")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.Http.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Http.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Put("/api/settings/pin", new { pin = "123456", confirm = "123456" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await h.Http.GetAsync("/api/activity-log")).StatusCode);
    }

    static byte[] Png(SkiaSharp.SKColor color)
    {
        using var bmp = new SkiaSharp.SKBitmap(40, 20); bmp.Erase(color); using var img = SkiaSharp.SKImage.FromBitmap(bmp); return img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public async Task GeneratedPayslip_KeepsItsSignatory_UntilCancelledAndGeneratedAgain()
    {
        var a = await AdminAfterChange();
        await a.Put("/api/settings/pin", new { pin = "246810", confirm = "246810" });
        Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/settings/seal", "seal.png", Png(SkiaSharp.SKColors.Red))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/import", "s.xlsx", Book(("MAR2027", new[] { Emp("SR7001", "Sign Test", 5000, 0) })))).StatusCode);
        var emps = await a.Http.GetFromJsonAsync<JsonElement>("/api/employees?year=2026-27&page=1");
        int id = emps.GetProperty("items").EnumerateArray().First(e => e.GetProperty("code").GetString() == "SR7001").GetProperty("id").GetInt32();
        async Task<JsonElement> March() => (await a.Http.GetFromJsonAsync<JsonElement>($"/api/employees/{id}/months?year=2026-27")).GetProperty("months").EnumerateArray().First(m => m.GetProperty("hasData").GetBoolean());
        int mid = (await March()).GetProperty("id").GetInt32();

        var created = await a.Post("/api/users", new { fullName = "Old Name", employeeCode = "E701", email = "signer@x.com", role = "HR", designation = "Old Title", password = "Temp#1234" }); Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        int signerId = (await Client.Js(created)).GetProperty("id").GetInt32();
        var h = new Client(fx); Assert.Equal(HttpStatusCode.OK, (await h.Login("signer@x.com", "Temp#1234")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.ChangePassword("signer@x.com", "Temp#1234", "Hr#56789a")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.Upload("/api/profile/signature", "s.png", Png(SkiaSharp.SKColors.Blue))).StatusCode);
        var body = new { employeeId = id, salaryMonthIds = new[] { mid }, pin = "246810" };
        Assert.Equal(HttpStatusCode.OK, (await h.Post("/api/payslips/generate", body)).StatusCode);
        var original = fx.Pdf.Last!; Assert.NotNull(original.Signature);

        // name, designation and signature all change after generation
        Assert.Equal(HttpStatusCode.OK, (await a.Put($"/api/users/{signerId}", new { fullName = "New Name", role = "HR", designation = "New Title", employeeCode = "E701" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.Upload("/api/profile/signature", "s.png", Png(SkiaSharp.SKColors.Green))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await a.Post("/api/payslips/download", body)).StatusCode);
        Assert.Equal("Old Name", fx.Pdf.Last!.SignerName); Assert.Equal("Old Title", fx.Pdf.Last!.SignerDesignation); Assert.Equal(original.Signature, fx.Pdf.Last!.Signature);
        Assert.Equal("Old Name", (await March()).GetProperty("generatedBy").GetString());

        // cancelled and generated again: the current details are used
        Assert.Equal(HttpStatusCode.OK, (await a.Post($"/api/payslips/{mid}/cancel", new { reason = "New signatory" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.Post("/api/payslips/generate", body)).StatusCode);
        Assert.Equal("New Name", fx.Pdf.Last!.SignerName); Assert.Equal("New Title", fx.Pdf.Last!.SignerDesignation); Assert.NotEqual(original.Signature, fx.Pdf.Last!.Signature);
        Assert.Equal("New Name", (await March()).GetProperty("generatedBy").GetString());
    }

    static WebApplicationFactory<Program> ServerAt(FakeClock clock) => new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.ConfigureTestServices(s =>
    {
        s.AddSingleton<IClock>(clock);
        s.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>("Cookies", o => o.TimeProvider = clock);   // the cookie ages with the same clock
    }));

    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(60)]
    public async Task SessionTimeout_EndsOnlyAfterTheIdleTimeInSettings(int minutes)
    {
        var admin = await AdminAfterChange();
        object Settings(int m) => new { companyName = "X", payslipPrefix = "", pinLength = 6, sessionMinutes = m, requirePinDownload = true, emailPayslip = false };
        Assert.Equal(HttpStatusCode.OK, (await admin.Put("/api/settings/general", Settings(minutes))).StatusCode);
        try
        {
            var clock = new FakeClock();
            using var server = ServerAt(clock);     // a freshly started server must use the saved value
            var u = new Client(server);
            Assert.Equal(HttpStatusCode.OK, (await u.Login("admin@x.com", "Admin#5678")).StatusCode);
            async Task<HttpStatusCode> After(TimeSpan idle, string url) { clock.UtcNow += idle; return (await u.Http.GetAsync(url)).StatusCode; }

            var justInside = TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(1);
            for (var i = 0; i < 40; i++)            // in use for far longer than any fixed limit, with pauses just inside the idle time
                Assert.Equal(HttpStatusCode.OK, await After(justInside, i % 2 == 0 ? "/api/dashboard" : "/api/auth/me"));   // /auth/me is the browser's activity report
            Assert.Equal(HttpStatusCode.OK, await After(TimeSpan.FromMinutes(minutes), "/api/dashboard"));
            Assert.Equal(HttpStatusCode.Unauthorized, await After(TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(1), "/api/dashboard"));
        }
        finally { await admin.Put("/api/settings/general", Settings(30)); }
    }

    [Fact]
    public async Task SessionTimeout_RestartDoesNotSignAnyoneOut()
    {
        await AdminAfterChange();
        var a = new Client(fx); var b = new Client(fx);
        static string Cookie(HttpResponseMessage r) => r.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("payslip.auth=")).Split(';')[0];
        var stays = Cookie(await a.Login("admin@x.com", "Admin#5678"));
        var left = Cookie(await b.Login("admin@x.com", "Admin#5678"));
        Assert.Equal(HttpStatusCode.OK, (await b.Post("/api/auth/logout")).StatusCode);

        using var restarted = new WebApplicationFactory<Program>();
        async Task<HttpStatusCode> Get(string cookie)
        {
            using var http = restarted.CreateClient(new() { HandleCookies = false });
            var q = new HttpRequestMessage(HttpMethod.Get, "/api/dashboard"); q.Headers.Add("Cookie", cookie);
            return (await http.SendAsync(q)).StatusCode;
        }
        Assert.Equal(HttpStatusCode.OK, await Get(stays));
        Assert.Equal(HttpStatusCode.Unauthorized, await Get(left));   // signed out stays signed out
    }

    [Fact]
    public async Task Signature_RejectsNonImages()
    {
        var a = await AdminAfterChange();
        // other tests share this administrator and may already have uploaded one: the refused file must not change what is stored
        async Task<string> Stored() { var r = await a.Http.GetAsync("/api/profile/signature"); return r.StatusCode + Convert.ToBase64String(await r.Content.ReadAsByteArrayAsync()); }
        var before = await Stored();
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Upload("/api/profile/signature", "s.png", System.Text.Encoding.UTF8.GetBytes("<html>"))).StatusCode);
        Assert.Equal(before, await Stored());
    }

    [Fact]
    public async Task StoredName_IsUsedForThePayslip_WhenALaterFileSpellsTheNameDifferently()
    {
        await AdminAfterChange();
        using var server = ServerAt(new FakeClock { UtcNow = DateTime.UtcNow.AddMinutes(16) });   // past a PIN lock left by another test
        var a = new Client(server);
        Assert.Equal(HttpStatusCode.OK, (await a.Login("admin@x.com", "Admin#5678")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/profile/signature", "s.png", TestPng())).StatusCode);   // generating needs a signature
        await a.Put("/api/settings/pin", new { pin = "246810", confirm = "246810" });
        foreach (var (sheet, name) in new[] { ("NOV2026", "Anu Joseph"), ("DEC2026", "K Anu Joseph") })
            Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/import", "n.xlsx", Book((sheet, new[] { Emp("SR8801", name, 5000, 0) })))).StatusCode);
        var emps = await a.Http.GetFromJsonAsync<JsonElement>("/api/employees?year=2026-27&page=1&search=SR8801");
        int id = emps.GetProperty("items")[0].GetProperty("id").GetInt32();
        var grid = await a.Http.GetFromJsonAsync<JsonElement>($"/api/employees/{id}/months?year=2026-27");
        var dec = grid.GetProperty("months").EnumerateArray().First(m => m.GetProperty("month").GetInt32() == 12);
        Assert.Equal("Anu Joseph", dec.GetProperty("name").GetString());
        var shown = Payslip.Domain.PayslipPassword.For("Anu Joseph", "SR8801");
        using (var scope = server.Services.CreateScope())   // a month imported before the fix still holds the file's spelling
        {
            var db = scope.ServiceProvider.GetRequiredService<Payslip.Application.IDb>();
            db.SalaryMonths.Single(m => m.SalaryMonthId == dec.GetProperty("id").GetInt32()).FullNameSnapshot = "K Anu Joseph"; await db.SaveChangesAsync();
        }
        using (var bmp = new SkiaSharp.SKBitmap(40, 40))
        using (var img = SkiaSharp.SKImage.FromBitmap(bmp)) Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/settings/seal", "seal.png", img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray())).StatusCode);
        var res = await a.Post("/api/payslips/generate", new { employeeId = id, salaryMonthIds = new[] { dec.GetProperty("id").GetInt32() }, pin = "246810" });
        Assert.True(res.StatusCode == HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        Assert.Equal("SeerooPaySlip-AnuJoseph-DEC-2026.pdf", res.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
        using var pdf = new MemoryStream(await res.Content.ReadAsByteArrayAsync());
        Assert.Equal(1, PdfSharp.Pdf.IO.PdfReader.Open(pdf, shown, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import).PageCount);
        Assert.Equal(HttpStatusCode.NoContent, (await a.Delete("/api/settings/seal")).StatusCode);   // leave no seal behind for the other tests
    }

    [Theory]
    [InlineData("HR")]
    [InlineData("Accountant")]
    [InlineData("Admin")]
    public async Task ChangingOrResettingThePassword_SignsTheUserOutEverywhere(string role)
    {
        var admin = await AdminAfterChange();
        var key = Guid.NewGuid().ToString("N")[..8]; var email = $"out{key}@x.com";
        Assert.Equal(HttpStatusCode.OK, (await admin.Post("/api/users", new { fullName = "Out User", employeeCode = $"O{key}", email, role, designation = "Officer", password = "Temp#1234" })).StatusCode);
        var u = new Client(fx);
        Assert.Equal(HttpStatusCode.OK, (await u.Login(email, "Temp#1234")).StatusCode);
        var elsewhere = new Client(fx);   // the same user on another device
        Assert.Equal(HttpStatusCode.OK, (await elsewhere.Login(email, "Temp#1234")).StatusCode);
        foreach (var (current, next) in new[] { ("Temp#1234", "First#1234"), ("First#1234", "Second#1234") })   // the forced change, then one from the profile
        {
            Assert.Equal(HttpStatusCode.OK, (await u.Post("/api/auth/change-password", new { current, @new = next })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await u.Http.GetAsync("/api/auth/me")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await u.Http.GetAsync("/api/profile")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await elsewhere.Http.GetAsync("/api/profile")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await u.Login(email, next)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await elsewhere.Login(email, next)).StatusCode);
        }
        // "Forgot password", done from a third browser
        var otp = ""; Payslip.Application.AuthService.OtpSink = (to, code) => { if (to == email) otp = code; };
        var forgot = new Client(fx); await forgot.Csrf();
        Assert.Equal(HttpStatusCode.OK, (await forgot.Post("/api/auth/forgot", new { email })).StatusCode);
        var token = (await Client.Js(await forgot.Post("/api/auth/verify-otp", new { email, otp }))).GetProperty("resetToken").GetString();
        Assert.Equal(HttpStatusCode.OK, (await forgot.Post("/api/auth/reset", new { email, resetToken = token, password = "Third#1234" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await u.Http.GetAsync("/api/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await elsewhere.Http.GetAsync("/api/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.Http.GetAsync("/api/profile")).StatusCode);   // other people stay signed in
    }

    [Theory]
    [InlineData("HR")]
    [InlineData("Accountant")]
    public async Task HrAndAccountant_CanChangeTheirName_ButNotDesignationEmailOrEmployeeCode(string role)
    {
        var admin = await AdminAfterChange();
        var key = Guid.NewGuid().ToString("N")[..8]; var email = $"ro{key}@x.com";
        var created = await admin.Post("/api/users", new { fullName = "Read Only", employeeCode = $"R{key}", email, role, designation = "Officer", password = "Temp#1234" }); Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        int id = (await Client.Js(created)).GetProperty("id").GetInt32();
        var u = new Client(fx);
        Assert.Equal(HttpStatusCode.OK, (await u.Login(email, "Temp#1234")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await u.ChangePassword(email, "Temp#1234", "Read#56789")).StatusCode);

        var own = new { fullName = "Changed", designation = "Director", email = "other@x.com", mobile = "", department = "", city = "", employeeCode = "X1" };
        Assert.Equal(HttpStatusCode.OK, (await u.Put("/api/profile", own)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await u.Put($"/api/users/{id}", new { fullName = "Changed", role = "Admin", designation = "Director", employeeCode = "X1" })).StatusCode);
        var me = await u.Http.GetFromJsonAsync<JsonElement>("/api/profile");
        Assert.Equal(("Changed", "Officer", email, $"R{key}"), (me.GetProperty("fullName").GetString(), me.GetProperty("designation").GetString(), me.GetProperty("email").GetString(), me.GetProperty("employeeCode").GetString()));
    }

    [Fact]
    public async Task Admin_CanChangeEmails_TheirOwnAndOtherUsers()
    {
        var admin = await AdminAfterChange();
        var key = Guid.NewGuid().ToString("N")[..8];
        async Task<int> Create(string email, string role, string code) { var r = await admin.Post("/api/users", new { fullName = "Mail User", employeeCode = code, email, role, designation = "Officer", password = "Temp#1234" }); Assert.Equal(HttpStatusCode.OK, r.StatusCode); return (await Client.Js(r)).GetProperty("id").GetInt32(); }
        int hr = await Create($"hr{key}@x.com", "HR", $"H{key}"); await Create($"ad{key}@x.com", "Admin", $"A{key}");
        object User(string? email) => new { fullName = "Mail User", role = "HR", designation = "Officer", employeeCode = $"H{key}", email };

        // another user's email, on Edit user
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Put($"/api/users/{hr}", User("not-an-email"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Put($"/api/users/{hr}", User($"AD{key}@x.com"))).StatusCode);   // taken
        var changed = await Client.Js(await admin.Put($"/api/users/{hr}", User($" New{key}@X.com "))); Assert.Equal($"new{key}@x.com", changed.GetProperty("email").GetString());
        var kept = await Client.Js(await admin.Put($"/api/users/{hr}", User(null))); Assert.Equal($"new{key}@x.com", kept.GetProperty("email").GetString());   // not sent: unchanged
        var u = new Client(fx);
        Assert.Equal(HttpStatusCode.Unauthorized, (await u.Login($"hr{key}@x.com", "Temp#1234")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await u.Login($"new{key}@x.com", "Temp#1234")).StatusCode);

        // an administrator's own email, on Profile
        var me = new Client(fx);
        Assert.Equal(HttpStatusCode.OK, (await me.Login($"ad{key}@x.com", "Temp#1234")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await me.ChangePassword($"ad{key}@x.com", "Temp#1234", "Adm#56789")).StatusCode);
        object Own(string email) => new { fullName = "Mail User", designation = "Officer", mobile = "", department = "", city = "", employeeCode = $"A{key}", email };
        Assert.Equal(HttpStatusCode.BadRequest, (await me.Put("/api/profile", Own($"new{key}@x.com"))).StatusCode);   // taken
        var own = await Client.Js(await me.Put("/api/profile", Own($"boss{key}@x.com"))); Assert.Equal($"boss{key}@x.com", own.GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.OK, (await new Client(fx).Login($"boss{key}@x.com", "Adm#56789")).StatusCode);
    }

    [Fact]
    public async Task InactiveUser_IsToldTheAccountIsDisabled()
    {
        var admin = await AdminAfterChange();
        var key = Guid.NewGuid().ToString("N")[..8]; var email = $"off{key}@x.com";
        var created = await admin.Post("/api/users", new { fullName = "Off User", employeeCode = $"F{key}", email, role = "HR", designation = "Officer", password = "Temp#1234" }); Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        int id = (await Client.Js(created)).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await admin.Post($"/api/users/{id}/active", new { active = false })).StatusCode);
        var u = new Client(fx);
        async Task<(HttpStatusCode, string?)> Try(string password) { var r = await u.Login(email, password); return (r.StatusCode, r.IsSuccessStatusCode ? null : (await Client.Js(r)).GetProperty("error").GetString()); }

        // more than five tries: the right password of a disabled account does not count towards the lock
        for (int i = 0; i < 6; i++) Assert.Equal((HttpStatusCode.Forbidden, "User is currently disabled. Please contact the administrator."), await Try("Temp#1234"));
        // a wrong password says nothing about the account
        Assert.Equal((HttpStatusCode.Unauthorized, "Email or password is incorrect."), await Try("Wrong#1234"));

        Assert.Equal(HttpStatusCode.OK, (await admin.Post($"/api/users/{id}/active", new { active = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await u.Login(email, "Temp#1234")).StatusCode);
    }

    [Fact]
    public async Task Login_NeedsTheEmailExactly_WithoutCapitalsOrSpaces()
    {
        var admin = await AdminAfterChange();
        var key = Guid.NewGuid().ToString("N")[..8]; var email = $"exact{key}@x.com";
        Assert.Equal(HttpStatusCode.OK, (await admin.Post("/api/users", new { fullName = "Exact User", employeeCode = $"E{key}", email, role = "HR", designation = "Officer", password = "Temp#1234" })).StatusCode);
        foreach (var typed in new[] { email.ToUpperInvariant(), "E" + email[1..], " " + email, email + " ", email.Replace("@", " @") })
            Assert.Equal(HttpStatusCode.Unauthorized, (await new Client(fx).Login(typed, "Temp#1234")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await new Client(fx).Login(email, "Temp#1234")).StatusCode);
    }

    [Fact]
    public async Task UploadLog_CountsCalendarMonths_AndSkippedRecords()
    {
        var admin = await AdminAfterChange();
        object?[][] Staff(int count) => Enumerable.Range(1, count).Select(i => Emp($"LOG{i}", $"Log Person {i}", 1000, 0)).ToArray();
        async Task<string> Logged(string file, params (string, object?[][])[] sheets)
        {
            Assert.Equal(HttpStatusCode.OK, (await admin.Upload("/api/import", file, Book(sheets))).StatusCode);
            using var scope = fx.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Payslip.Application.IDb>();
            return db.ActivityLog.Single(a => a.Details!.StartsWith(file + ":")).Details!;
        }

        Assert.Equal("one.xlsx: sheets read 2, empty sheets skipped 1; employees added 3; months added 2; salary records added 6; records skipped (already exist) 0; errors 0",
            await Logged("one.xlsx", ("APR2041", Staff(3)), ("MAY2041", Staff(3)), ("JUN2041", Array.Empty<object?[]>())));
        Assert.Equal("again.xlsx: sheets read 1, empty sheets skipped 0; employees added 0; months added 0; salary records added 0; records skipped (already exist) 3; errors 0",
            await Logged("again.xlsx", ("APR2041", Staff(3))));
        Assert.Equal("more.xlsx: sheets read 1, empty sheets skipped 0; employees added 2; months added 1; salary records added 2; records skipped (already exist) 3; errors 0",
            await Logged("more.xlsx", ("APR2041", Staff(5))));
    }

    static byte[] TestPng() { using var bmp = new SkiaSharp.SKBitmap(40, 40); using var img = SkiaSharp.SKImage.FromBitmap(bmp); return img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray(); }

    /// <summary>Generation needs both images, for every role. "Lost" means the database still names a file that is no longer on disk.</summary>
    [Theory]
    [InlineData("HR", "ok", "none", "seal_required")]
    [InlineData("HR", "none", "ok", "signature_required")]
    [InlineData("HR", "none", "none", "signature_required")]
    [InlineData("HR", "ok", "lost", "seal_required")]
    [InlineData("HR", "lost", "ok", "signature_required")]
    [InlineData("Admin", "none", "ok", "signature_required")]
    [InlineData("Admin", "ok", "none", "seal_required")]
    [InlineData("HR", "ok", "ok", null)]
    [InlineData("Admin", "ok", "ok", null)]
    public async Task Generate_NeedsBothTheSignatureAndTheSeal(string role, string signature, string seal, string? refusal)
    {
        var admin = await AdminAfterChange();
        await admin.Put("/api/settings/pin", new { pin = "246810", confirm = "246810" });
        var key = Guid.NewGuid().ToString("N")[..8];
        var (email, code) = ($"gen{key}@x.com", $"G{key}");
        Assert.Equal(HttpStatusCode.OK, (await admin.Post("/api/users", new { fullName = "Gen User", employeeCode = code, email, role, designation = "Officer", password = "Temp#1234" })).StatusCode);
        var u = new Client(fx);
        Assert.Equal(HttpStatusCode.OK, (await u.Login(email, "Temp#1234")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await u.ChangePassword(email, "Temp#1234", "Gen#56789a")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.Upload("/api/import", "g.xlsx", Book(("JAN2027", new[] { Emp(code, "Gen Employee", 5000, 0) })))).StatusCode);
        var emps = await admin.Http.GetFromJsonAsync<JsonElement>($"/api/employees?year=2026-27&page=1&search={code}");
        int id = emps.GetProperty("items")[0].GetProperty("id").GetInt32();
        async Task<JsonElement> January() => (await admin.Http.GetFromJsonAsync<JsonElement>($"/api/employees/{id}/months?year=2026-27")).GetProperty("months").EnumerateArray().First(m => m.GetProperty("hasData").GetBoolean());

        var signatures = Path.Combine(fx.Dir, "signatures");
        async Task Put(Client who, string url, string state)
        {
            if (state == "none") return;
            var before = Directory.GetFiles(signatures);
            Assert.Equal(HttpStatusCode.OK, (await who.Upload(url, "i.png", TestPng())).StatusCode);
            if (state == "lost") foreach (var f in Directory.GetFiles(signatures).Except(before)) File.Delete(f);
        }
        await admin.Delete("/api/settings/seal");
        await Put(u, "/api/profile/signature", signature);
        await Put(admin, "/api/settings/seal", seal);
        try
        {
            // what the PIN dialog is told before the user types
            var ready = await u.Http.GetFromJsonAsync<JsonElement>("/api/settings/pin-length");
            Assert.Equal(signature == "ok", ready.GetProperty("signatureSet").GetBoolean());
            Assert.Equal(seal == "ok", ready.GetProperty("sealSet").GetBoolean());

            var res = await u.Post("/api/payslips/generate", new { employeeId = id, salaryMonthIds = new[] { (await January()).GetProperty("id").GetInt32() }, pin = "246810" });
            var body = refusal == null ? "" : await res.Content.ReadAsStringAsync();
            Assert.Equal(refusal == null ? HttpStatusCode.OK : HttpStatusCode.BadRequest, res.StatusCode);
            if (refusal != null) Assert.Contains(refusal, body);
            Assert.Equal(refusal == null, (await January()).GetProperty("isGenerated").GetBoolean());
        }
        finally { await admin.Delete("/api/settings/seal"); }
    }

    [Theory]
    [InlineData("Priya Nair", "EMP001", "PRIEMP001")]
    [InlineData("anju thomas", "sr0195", "ANJSR0195")]
    [InlineData("Anu", "E101", "ANUE101")]                    // a three-letter name is used in full
    [InlineData("Dr. A. K. Menon", " SR 12 ", "DRASR12")]   // only letters of the name count; spaces in the code are dropped
    [InlineData("Jo", "X1", "JOX1")]                         // a short name uses all its letters
    public void PayslipPassword_IsFirstThreeLettersPlusCode_InCapitals(string name, string code, string expected)
        => Assert.Equal(expected, Payslip.Domain.PayslipPassword.For(name, code));

    [Fact]
    public async Task AdminEmployeeCode_CanBeEnteredAndChanged()
    {
        var a = await AdminAfterChange();
        object Body(string code) => new { fullName = "Administrator", designation = "Administrator", mobile = "", department = "", city = "", employeeCode = code };
        var first = await (await a.Put("/api/profile", Body("ADM-001"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ADM-001", first.GetProperty("employeeCode").GetString());
        var second = await (await a.Put("/api/profile", Body("OTHER-9"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("OTHER-9", second.GetProperty("employeeCode").GetString());
    }

    [Fact]
    public async Task CompanySeal_AdminUploadsAndRemoves_NonImageRejected_SessionLimitIs60()
    {
        var a = await AdminAfterChange();
        Assert.Equal(HttpStatusCode.NotFound, (await a.Http.GetAsync("/api/settings/seal")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Upload("/api/settings/seal", "seal.png", System.Text.Encoding.UTF8.GetBytes("<html>"))).StatusCode);

        // a real 40x40 PNG
        byte[] png;
        using (var bmp = new SkiaSharp.SKBitmap(40, 40)) { bmp.Erase(SkiaSharp.SKColors.Red); using var img = SkiaSharp.SKImage.FromBitmap(bmp); png = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray(); }
        Assert.Equal(HttpStatusCode.OK, (await a.Upload("/api/settings/seal", "seal.png", png)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Http.GetAsync("/api/settings/seal")).StatusCode);
        Assert.Contains("\"sealSet\":true", await (await a.Http.GetAsync("/api/settings/status")).Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await a.Delete("/api/settings/seal")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.Http.GetAsync("/api/settings/seal")).StatusCode);

        // the idle time is 15, 30 or 60 minutes only
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Put("/api/settings/general", new { companyName = "X", payslipPrefix = "", pinLength = 6, sessionMinutes = 120, requirePinDownload = true, emailPayslip = false })).StatusCode);
    }
}
