using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Payslip.Application;
using Payslip.Domain;
using Payslip.Infrastructure;
using Payslip.Infrastructure.Persistence;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

builder.Host.UseSerilog((ctx, lc) => lc.MinimumLevel.Information().MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning).Enrich.FromLogContext()
    .WriteTo.Console().WriteTo.File(Path.Combine(cfg["Storage:Directory"] ?? "data", "logs", "payslip-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30));

var dataDir = Path.GetFullPath(cfg["Storage:Directory"] ?? "data"); Directory.CreateDirectory(dataDir);
var provider = (cfg["Database:Provider"] ?? "mysql").ToLowerInvariant();
var conn = cfg.GetConnectionString("Default") ?? (provider == "sqlite" ? $"Data Source={Path.Combine(dataDir, "payslip.db")}" : throw new InvalidOperationException("ConnectionStrings:Default is required."));

builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (provider == "sqlite") o.UseSqlite(conn);
    else o.UseMySql(conn, new MySqlServerVersion(new Version(8, 0, 36)));
});
builder.Services.AddScoped<IDb>(sp => sp.GetRequiredService<AppDbContext>());

// encryption key comes from the environment; a local key file is created only for the SQLite development setup
string key = cfg["Security:Key"] ?? "";
if (string.IsNullOrWhiteSpace(key))
{
    if (provider != "sqlite") throw new InvalidOperationException("Security__Key (base64, 32+ bytes) must be set in the environment.");
    var kf = Path.Combine(dataDir, "dev.key"); if (!File.Exists(kf)) File.WriteAllText(kf, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))); key = File.ReadAllText(kf).Trim();
}
builder.Services.AddSingleton<ISecretProtector>(new SecretProtector(key));
builder.Services.AddSingleton<IPasswordHasher>(new Pbkdf2Hasher(int.TryParse(cfg["Security:Pbkdf2Iterations"], out var it) ? Math.Max(it, 1) : Pbkdf2Hasher.Iterations));
builder.Services.AddSingleton<IClock, Payslip.Infrastructure.SystemClock>();
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<IWorkbookReader, ClosedXmlWorkbookReader>();
builder.Services.AddSingleton<IPdfWriter, PdfSharpPayslipWriter>();
builder.Services.AddSingleton<ISignatureStore>(new FileSignatureStore(Path.Combine(dataDir, "signatures")));
builder.Services.AddSingleton(cfg.GetSection("Payslip").Get<PayslipOptions>() ?? new PayslipOptions());
foreach (var t in new[] { typeof(ActivityLogService), typeof(SettingsService), typeof(AuthService), typeof(UserService), typeof(ProfileService), typeof(ImportService), typeof(SalaryService), typeof(PayslipService) }) builder.Services.AddScoped(t);

// the keys that encrypt the sign-in cookie are kept with the data, so a redeployed container can still read it
builder.Services.AddDataProtection().SetApplicationName("payslip").PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "payslip.auth"; o.Cookie.HttpOnly = true; o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = cfg.GetValue("Security:RequireHttps", true) ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromHours(8); o.SlidingExpiration = true;       // renewed while in use; the idle timeout set in Settings is enforced below
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "x", _ => new FixedWindowRateLimiterOptions { PermitLimit = cfg.GetValue("Security:AuthPerMinute", 20), Window = TimeSpan.FromMinutes(1) }));
});
// Swagger UI at /swagger: on outside Production, or when Swagger:Enabled=true (env Swagger__Enabled)
var swaggerOn = !builder.Environment.IsProduction() || cfg.GetValue<bool>("Swagger:Enabled");
if (swaggerOn)
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(o =>
    {
        o.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo { Title = "Payslip API", Version = "v1", Description = "Sign in with POST /api/auth/login. Non-GET calls need the X-XSRF-TOKEN header: call GET /api/auth/csrf first (it sets the XSRF-TOKEN cookie) and paste the returned token into the header field." });
        o.OperationFilter<Payslip.Api.XsrfHeaderFilter>();
    });
}
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 6 * 1024 * 1024);
builder.WebHost.ConfigureKestrel(o => { o.AddServerHeader = false; o.Limits.MaxRequestBodySize = 6 * 1024 * 1024; });
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNameCaseInsensitive = true);

builder.Services.AddResponseCompression();   // gzip/br for text and JSON (not enabled over HTTPS by default, which avoids BREACH)

var app = builder.Build();

// ---------- command line ----------
if (args.Length > 0 && args[0] is "migrate" or "create-admin")
{
    using var scope = app.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (args[0] == "migrate" || provider == "sqlite") { if (provider == "sqlite") await db.Database.EnsureCreatedAsync(); else await db.Database.MigrateAsync(); }   // create-admin never needs DDL rights
    if (args[0] == "create-admin")
    {
        var email = Environment.GetEnvironmentVariable("FIRST_ADMIN_EMAIL"); var pw = Environment.GetEnvironmentVariable("FIRST_ADMIN_PASSWORD"); var name = Environment.GetEnvironmentVariable("FIRST_ADMIN_NAME") ?? "Administrator";
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(pw)) { Console.Error.WriteLine("Set FIRST_ADMIN_EMAIL and FIRST_ADMIN_PASSWORD (and optionally FIRST_ADMIN_NAME)."); return 2; }
        try { await scope.ServiceProvider.GetRequiredService<UserService>().CreateFirstAdminAsync(email, name, pw); Console.WriteLine($"Administrator {email} created. The password must be changed at first login."); }
        catch (AppException ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
    else Console.WriteLine("Database is up to date.");
    return 0;
}
if (cfg.GetValue("Database:AutoMigrate", provider == "sqlite")) { using var s = app.Services.CreateScope(); var db = s.ServiceProvider.GetRequiredService<AppDbContext>(); if (provider == "sqlite") await db.Database.EnsureCreatedAsync(); else await db.Database.MigrateAsync(); }
if (!string.IsNullOrWhiteSpace(cfg["App:PublicUrl"])) AppInfo.PublicUrl = cfg["App:PublicUrl"]!;
if (cfg.GetValue("Dev:LogOtp", false)) AuthService.OtpSink = (e, o) => Log.Warning("DEV ONLY: reset code for {Email} is {Otp}", e, o);

// ---------- pipeline ----------
var sessions = new Payslip.Api.SessionStore(dataDir);
var json = new { };

app.UseSerilogRequestLogging(o => o.GetLevel = (c, _, _) => Serilog.Events.LogEventLevel.Debug);
app.Use(async (c, next) =>
{
    var h = c.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff"; h["X-Frame-Options"] = "DENY"; h["Referrer-Policy"] = "no-referrer";
    h["Content-Security-Policy"] = c.Request.Path.StartsWithSegments("/swagger") ? "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'self'" : "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; script-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});
app.Use(async (c, next) =>
{
    // Every response error carries the same traceId that is written to the server log, so a failed request can be found by that id.
    var traceId = c.TraceIdentifier;
    c.Response.OnStarting(() => { c.Response.Headers["X-Trace-Id"] = traceId; return Task.CompletedTask; });
    try { await next(); }
    catch (AppException ex) when (!c.Response.HasStarted)
    {
        if (ex.Status >= 500) Log.Error(ex, "{Method} {Path} failed with {Status} [{TraceId}] user {UserId}", c.Request.Method, c.Request.Path, ex.Status, traceId, c.User.FindFirstValue(ClaimTypes.NameIdentifier));
        else Log.Information("{Method} {Path} rejected {Status}: {Message} [{TraceId}]", c.Request.Method, c.Request.Path, ex.Status, ex.Message, traceId);
        c.Response.StatusCode = ex.Status; c.Response.ContentType = "application/json";
        await c.Response.WriteAsJsonAsync(new { ok = false, error = ex.Message, code = ex.Code, traceId, messages = ex.Messages.Count > 0 ? ex.Messages : null });
    }
    catch (DbUpdateConcurrencyException ex) when (!c.Response.HasStarted)
    {
        Log.Warning(ex, "{Method} {Path} concurrency conflict [{TraceId}]", c.Request.Method, c.Request.Path, traceId);
        c.Response.StatusCode = 409; await c.Response.WriteAsJsonAsync(new { ok = false, error = "This data was changed by someone else. Reload and try again.", code = "conflict", traceId });
    }
    catch (Exception ex) when (!c.Response.HasStarted)
    {
        var inner = ex.InnerException?.Message;
        Log.Error(ex, "Unhandled {ExceptionType} on {Method} {Path} [{TraceId}] user {UserId}: {Message} | inner: {Inner}", ex.GetType().Name, c.Request.Method, c.Request.Path, traceId, c.User.FindFirstValue(ClaimTypes.NameIdentifier), ex.Message, inner);
        c.Response.StatusCode = 500; c.Response.ContentType = "application/json";
        // Production hides internals; Development (and Diagnostics:Detail=true) also returns the real reason.
        var detail = app.Environment.IsDevelopment() || cfg.GetValue("Diagnostics:Detail", false) ? $"{ex.GetType().Name}: {inner ?? ex.Message}" : null;
        await c.Response.WriteAsJsonAsync(new { ok = false, error = "Something went wrong. Please try again.", code = "server_error", traceId, detail });
    }
});
if (swaggerOn)
{
    app.UseSwagger();
    app.UseSwaggerUI(o => { o.SwaggerEndpoint("/swagger/v1/swagger.json", "Payslip API v1"); o.RoutePrefix = "swagger"; o.EnablePersistAuthorization(); });
}
app.UseResponseCompression();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = ctx.File.Name == "index.html" ? "no-cache" : ctx.Context.Request.Path.StartsWithSegments("/assets") ? "public,max-age=31536000,immutable" : "public,max-age=3600" });
app.UseRateLimiter();
app.UseAuthentication();

// anti-forgery: double-submit token (cookie XSRF-TOKEN must equal header X-XSRF-TOKEN) on every non-GET API call
app.Use(async (c, next) =>
{
    if (c.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(c.Request.Method) && !HttpMethods.IsHead(c.Request.Method) && !HttpMethods.IsOptions(c.Request.Method))
    {
        var cookie = c.Request.Cookies["XSRF-TOKEN"]; var header = c.Request.Headers["X-XSRF-TOKEN"].ToString();
        if (string.IsNullOrEmpty(cookie) || cookie != header) { c.Response.StatusCode = 400; await c.Response.WriteAsJsonAsync(new { error = "The request could not be verified. Reload the page and try again." }); return; }
    }
    await next();
});

// session idle timeout, active flag and "must change password"
app.Use(async (c, next) =>
{
    if (c.User.Identity?.IsAuthenticated == true && c.Request.Path.StartsWithSegments("/api"))
    {
        var sid = c.User.FindFirstValue("sid") ?? ""; var now = c.RequestServices.GetRequiredService<IClock>().UtcNow;
        var email = c.User.FindFirstValue(ClaimTypes.Email) ?? ""; int uid = int.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (!sessions.TryGet(sid, out var last) || now - last > TimeSpan.FromMinutes(await c.RequestServices.GetRequiredService<SettingsService>().SessionMinutesAsync()))
        {
            sessions.Remove(sid); await c.SignOutAsync();
            if (last != default) { using var s = c.RequestServices.CreateScope(); await s.ServiceProvider.GetRequiredService<ActivityLogService>().WriteAsync(new(uid, email, sid, c.Connection.RemoteIpAddress?.ToString(), null), LogActions.SessionExpired); }
            c.Response.StatusCode = 401; await c.Response.WriteAsJsonAsync(new { error = "Your session expired. Please log in again.", code = "session" }); return;
        }
        sessions.Touch(sid, now);
        if (!c.Request.Path.StartsWithSegments("/api/auth"))
        {
            var db = c.RequestServices.GetRequiredService<IDb>(); var u = await db.Users.AsNoTracking().Where(x => x.UserId == uid).Select(x => new { x.IsActive, x.MustChangePassword }).FirstOrDefaultAsync();
            if (u == null || !u.IsActive) { sessions.Remove(sid); await c.SignOutAsync(); c.Response.StatusCode = 401; await c.Response.WriteAsJsonAsync(new { error = "Your session expired. Please log in again.", code = "session" }); return; }
            if (u.MustChangePassword) { c.Response.StatusCode = 403; await c.Response.WriteAsJsonAsync(new { error = "You must change your password before continuing.", code = "mustChange" }); return; }
        }
    }
    await next();
});
app.UseAuthorization();

RequestContext Ctx(HttpContext c) => new(int.TryParse(c.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null, c.User.FindFirstValue(ClaimTypes.Email) ?? "", c.User.FindFirstValue("sid") ?? "", c.Connection.RemoteIpAddress?.ToString(), c.User.FindFirstValue(ClaimTypes.Role));
int Uid(HttpContext c) => int.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!);

var api = app.MapGroup("/api");
var open = api.MapGroup("/auth");
var secured = api.MapGroup("").RequireAuthorization();
var admin = api.MapGroup("").RequireAuthorization(p => p.RequireRole(Roles.Admin));

// ---------- auth ----------
open.MapGet("/csrf", (HttpContext c) =>
{
    var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    c.Response.Cookies.Append("XSRF-TOKEN", token, new CookieOptions { HttpOnly = false, SameSite = SameSiteMode.Strict, Secure = c.Request.IsHttps, Path = "/" });
    return Results.Ok(new { token });
});
open.MapPost("/login", async (LoginRequest r, AuthService svc, HttpContext c) =>
{
    var u = await svc.LoginAsync(r, Ctx(c)); var sid = $"{u.UserId}.{Guid.NewGuid():N}";
    var id = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, u.UserId.ToString()), new Claim(ClaimTypes.Email, u.Email), new Claim(ClaimTypes.Role, u.Role), new Claim("sid", sid) }, CookieAuthenticationDefaults.AuthenticationScheme);
    sessions.Touch(sid, c.RequestServices.GetRequiredService<IClock>().UtcNow);
    await c.SignInAsync(new ClaimsPrincipal(id), new AuthenticationProperties { IsPersistent = false });
    return Results.Ok(UserDto.From(u));
}).RequireRateLimiting("auth");
open.MapPost("/logout", async (HttpContext c, ActivityLogService log) =>
{
    if (c.User.Identity?.IsAuthenticated == true) { sessions.Remove(c.User.FindFirstValue("sid") ?? ""); await log.WriteAsync(Ctx(c), LogActions.Logout); }
    await c.SignOutAsync(); return Results.Ok();
});
open.MapGet("/me", async (HttpContext c, ProfileService p) => c.User.Identity?.IsAuthenticated == true ? Results.Ok(await p.GetAsync(Uid(c))) : Results.Json(new { error = "Not signed in." }, statusCode: 401));
open.MapPost("/change-password", async (ChangePasswordRequest r, AuthService svc, HttpContext c) => { if (c.User.Identity?.IsAuthenticated != true) return Results.Json(new { error = "Not signed in." }, statusCode: 401); await svc.ChangePasswordAsync(Uid(c), r, Ctx(c)); sessions.RemoveAll(Uid(c)); await c.SignOutAsync(); return Results.Ok(); });   // signed out everywhere: log in again with the new password
open.MapPost("/forgot", async (ForgotRequest r, AuthService svc, HttpContext c) => { await svc.ForgotAsync(r, c.Connection.RemoteIpAddress?.ToString()); return Results.Ok(new { message = "If the email is registered, an OTP has been sent." }); }).RequireRateLimiting("auth");
open.MapPost("/verify-otp", async (VerifyOtpRequest r, AuthService svc) => Results.Ok(new { resetToken = await svc.VerifyOtpAsync(r) })).RequireRateLimiting("auth");
open.MapPost("/reset", async (ResetRequest r, AuthService svc) => { sessions.RemoveAll(await svc.ResetAsync(r)); return Results.Ok(); }).RequireRateLimiting("auth");

// ---------- profile / dashboard ----------
secured.MapGet("/profile", async (HttpContext c, ProfileService p) => Results.Ok(await p.GetAsync(Uid(c))));
secured.MapPut("/profile", async (UpdateProfileRequest r, HttpContext c, ProfileService p) => Results.Ok(await p.UpdateAsync(Uid(c), r, Ctx(c))));
secured.MapPost("/profile/signature", async (HttpContext c, ProfileService p) =>
{
    var form = await c.Request.ReadFormAsync(); var f = form.Files["file"] ?? throw new AppException(400, "Choose a signature image.");
    await using var st = f.OpenReadStream(); return Results.Ok(await p.SaveSignatureAsync(Uid(c), st, Ctx(c)));
});
secured.MapGet("/profile/signature", async (HttpContext c, ProfileService p) => { var b = await p.GetSignatureAsync(Uid(c)); return b == null ? Results.NotFound() : Results.File(b, "image/png"); });
secured.MapGet("/dashboard", async (HttpContext c, SalaryService s) => Results.Ok(await s.DashboardAsync(Uid(c))));

// ---------- users & settings (admin) ----------
admin.MapGet("/users", async (UserService s) => Results.Ok(await s.ListAsync()));
admin.MapPost("/users", async (CreateUserRequest r, UserService s, HttpContext c) =>
{
    var dto = await s.CreateAsync(r, Ctx(c));
    if (dto.WelcomeMailSent == null)   // queued: send in a new scope so the response does not wait for the mail server
    {
        var scopes = c.RequestServices.GetRequiredService<IServiceScopeFactory>(); var newId = dto.Id;
        _ = Task.Run(async () =>
        {
            try { using var scope = scopes.CreateScope(); await scope.ServiceProvider.GetRequiredService<UserService>().SendWelcomeToAsync(newId); }
            catch (Exception ex) { Log.Error(ex, "Background welcome mail for user {UserId} failed", newId); }
        });
    }
    return Results.Ok(dto);
});
admin.MapPut("/users/{id:int}", async (int id, UpdateUserRequest r, UserService s, HttpContext c) => Results.Ok(await s.UpdateAsync(id, r, Ctx(c))));
admin.MapPost("/users/{id:int}/active", async (int id, ActiveRequest r, UserService s, HttpContext c) => Results.Ok(await s.SetActiveAsync(id, r.Active, Ctx(c))));
admin.MapDelete("/users/{id:int}", async (int id, UserService s, HttpContext c) => { await s.DeleteAsync(id, Ctx(c)); return Results.Ok(new { ok = true, deleted = id }); });
admin.MapPost("/users/{id:int}/welcome-email", async (int id, UserService s, HttpContext c) => { var (sent, reason) = await s.ResendWelcomeAsync(id, Ctx(c)); return Results.Ok(new { sent, reason }); });
admin.MapPost("/users/{id:int}/reset-password", async (int id, UserService s, HttpContext c) => Results.Ok(new { password = await s.ResetPasswordAsync(id, Ctx(c)) }));
secured.MapGet("/settings/pin-length", async (HttpContext c, SettingsService s, ProfileService p) => Results.Ok(new { pinLength = (await s.GetGeneralAsync()).PinLength, sealSet = await s.HasSealAsync(), signatureSet = await p.GetSignatureAsync(Uid(c)) != null }));
admin.MapGet("/settings/status", async (SettingsService s) => { var (set, at) = await s.PinStatusAsync(); return Results.Ok(new { pinSet = set, pinChangedAt = at, sealSet = await s.HasSealAsync() }); });
// company seal (one for the whole company, printed on every payslip)
admin.MapPost("/settings/seal", async (HttpContext c, SettingsService s) =>
{
    var form = await c.Request.ReadFormAsync(); var f = form.Files["file"] ?? throw new AppException(400, "Choose a company seal image.");
    await using var st = f.OpenReadStream(); await s.SaveSealAsync(st, Ctx(c)); return Results.Ok();
});
admin.MapGet("/settings/seal", async (SettingsService s, HttpContext c) => { c.Response.Headers.CacheControl = "no-store"; var b = await s.LoadSealAsync(); return b == null ? Results.NotFound() : Results.File(b, "image/png"); });
admin.MapDelete("/settings/seal", async (SettingsService s, HttpContext c) => { await s.RemoveSealAsync(Ctx(c)); return Results.NoContent(); });
admin.MapGet("/settings/pin", async (SettingsService s, HttpContext c) => { c.Response.Headers.CacheControl = "no-store"; return Results.Ok(new { pin = await s.RevealPinAsync() }); });
admin.MapPut("/settings/pin", async (PinRequest r, SettingsService s, HttpContext c) => { await s.SetPinAsync(r, Ctx(c)); return Results.Ok(); });
admin.MapGet("/settings/general", async (SettingsService s) => Results.Ok(await s.GetGeneralAsync()));
admin.MapPut("/settings/general", async (GeneralSettingsDto r, SettingsService s, HttpContext c) => { await s.SetGeneralAsync(r, Ctx(c)); return Results.Ok(); });
admin.MapGet("/settings/email", async (SettingsService s) => Results.Ok(await s.GetEmailAsync()));
admin.MapPut("/settings/email", async (EmailSettingsRequest r, SettingsService s, HttpContext c) => { await s.SetEmailAsync(r, Ctx(c)); return Results.Ok(); });
admin.MapPost("/settings/email/test", async (TestEmailRequest r, SettingsService s) => { await s.TestEmailAsync(r.To); return Results.Ok(new { message = "Test email sent." }); });
admin.MapPost("/payslips/{id:int}/cancel", async (int id, UnlockRequest r, PayslipService s, HttpContext c) => { await s.CancelAsync(id, r.Reason, Ctx(c)); return Results.Ok(); });
admin.MapPost("/payslips/{id:int}/unlock", async (int id, UnlockRequest r, PayslipService s, HttpContext c) => { await s.CancelAsync(id, r.Reason, Ctx(c)); return Results.Ok(); });   // old name, same action
admin.MapGet("/activity-log", async (HttpContext c, ActivityLogService s) =>
{
    var q = c.Request.Query; DateTime? D(string k) => DateTime.TryParseExact(q[k], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    return Results.Ok(await s.QueryAsync(new(int.TryParse(q["user"], out var u) ? u : null, q["action"], q["employee"], D("from"), D("to"), int.TryParse(q["page"], out var p) ? p : 1, int.TryParse(q["pageSize"], out var ps) ? ps : 20)));
});
admin.MapGet("/activity-log/actions", () => Results.Ok(ActivityLogService.Actions));

// ---------- import, employees, grid, payslips ----------
secured.MapPost("/import", async (HttpContext c, ImportService s) =>
{
    var form = await c.Request.ReadFormAsync(); var f = form.Files["file"];
    if (f == null) throw new AppException(400, "Select a valid .xlsx workbook of at most 5 MB.", new() { new("Error", "Select a valid .xlsx workbook of at most 5 MB.") });
    await using var st = f.OpenReadStream(); return Results.Ok(await s.ImportAsync(st, f.FileName, f.Length, Ctx(c)));
}).Need("upload");
secured.MapGet("/years", async (SalaryService s) => Results.Ok(await s.YearsAsync()));
secured.MapGet("/employees", async (string? year, int? page, string? search, SalaryService s) => Results.Ok(await s.EmployeesAsync(year, page ?? 1, search))).Need("view");
secured.MapGet("/employees/{id:int}/months", async (int id, string? year, SalaryService s) => Results.Ok(await s.MonthsAsync(id, year))).Need("view");
secured.MapPut("/employees/{id:int}/months", async (int id, SaveMonthsRequest r, SalaryService s, HttpContext c) => Results.Ok(await s.SaveAsync(id, r, Ctx(c)))).Need("view");
secured.MapPost("/payslips/generate", async (GenerateRequest r, PayslipService s, HttpContext c) =>
{
    var f = await s.GenerateAsync(r, Ctx(c));
    c.Response.Headers.CacheControl = "no-store"; c.Response.Headers.ContentDisposition = $"attachment; filename=\"{f.FileName}\"";
    return Results.File(f.Bytes, f.ContentType, f.FileName);
}).Need("generate", "download");
secured.MapPost("/payslips/download", async (GenerateRequest r, PayslipService s, HttpContext c) =>
{
    var f = await s.DownloadAsync(r, Ctx(c));
    c.Response.Headers.CacheControl = "no-store"; c.Response.Headers.ContentDisposition = $"attachment; filename=\"{f.FileName}\"";
    return Results.File(f.Bytes, f.ContentType, f.FileName);
}).Need("download");

api.MapFallback(() => Results.Json(new { error = "Not found." }, statusCode: 404));
app.MapFallbackToFile("index.html");
app.Run();
return 0;

public partial class Program { }

/// <summary>Per-user permissions (Add/Edit user): upload, generate, view, download. Administrators always pass.</summary>
public static class PermissionFilters
{
    public static RouteHandlerBuilder Need(this RouteHandlerBuilder b, params string[] perms) => b.AddEndpointFilter(async (ctx, next) =>
    {
        var c = ctx.HttpContext;
        var uid = int.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (!await c.RequestServices.GetRequiredService<UserService>().HasPermissionAsync(uid, perms))
            throw new AppException(403, "You do not have permission for this. Ask an administrator to tick it on your account.");
        return await next(ctx);
    });
}
