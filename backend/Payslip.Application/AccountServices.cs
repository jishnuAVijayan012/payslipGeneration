using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Payslip.Domain;

namespace Payslip.Application;

public static class PasswordPolicy
{
    public const string Rule = "Use at least 8 characters with an upper-case letter, a lower-case letter and a digit.";
    public static bool IsValid(string? p) => p is { Length: >= 8 } && p.Any(char.IsUpper) && p.Any(char.IsLower) && p.Any(char.IsDigit);
    public static string Generate()
    {
        const string U = "ABCDEFGHJKLMNPQRSTUVWXYZ", L = "abcdefghjkmnpqrstuvwxyz", D = "23456789";
        var all = U + L + D; var c = new List<char> { U[RandomNumberGenerator.GetInt32(U.Length)], L[RandomNumberGenerator.GetInt32(L.Length)], D[RandomNumberGenerator.GetInt32(D.Length)] };
        while (c.Count < 12) c.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);
        return new string(c.OrderBy(_ => RandomNumberGenerator.GetInt32(int.MaxValue)).ToArray());
    }
}

public class ActivityLogService
{
    readonly IDb db; readonly IClock clock;
    public const int PageSize = 50;
    public ActivityLogService(IDb db, IClock clock) { this.db = db; this.clock = clock; }

    /// <summary>Adds an entry to the current unit of work (saved with the caller's SaveChanges). Never put passwords, PINs, OTPs or salary values in the text.</summary>
    public void Add(RequestContext c, string action, string? employeeCode = null, string? employeeName = null, string? period = null, string? field = null, string? oldValue = null, string? newValue = null, string? details = null)
        => db.ActivityLog.Add(new ActivityLogEntry { At = clock.UtcNow, UserId = c.UserId, UserEmailSnapshot = c.Email, SessionId = c.SessionId, Action = action, EmployeeCode = employeeCode, EmployeeName = employeeName, PeriodMonth = period, FieldName = field, OldValue = oldValue, NewValue = newValue, Details = details, IpAddress = c.Ip });

    public async Task WriteAsync(RequestContext c, string action, string? employeeCode = null, string? employeeName = null, string? period = null, string? details = null)
    { Add(c, action, employeeCode, employeeName, period, null, null, null, details); await db.SaveChangesAsync(); }

    public async Task<Page<LogItem>> QueryAsync(LogQuery q)
    {
        var rows = db.ActivityLog.AsNoTracking().AsQueryable();
        if (q.User is int uid) rows = rows.Where(l => l.UserId == uid);
        if (!string.IsNullOrWhiteSpace(q.Action)) { var a = q.Action; rows = rows.Where(l => l.Action == a); }
        if (!string.IsNullOrWhiteSpace(q.Employee)) { var e = q.Employee.Trim(); rows = rows.Where(l => (l.EmployeeCode != null && l.EmployeeCode.Contains(e)) || (l.EmployeeName != null && l.EmployeeName.Contains(e))); }
        if (q.From is DateTime f) rows = rows.Where(l => l.At >= f.Date);
        if (q.To is DateTime t) rows = rows.Where(l => l.At < t.Date.AddDays(1));
        var total = await rows.CountAsync(); var page = Math.Max(1, q.Page); var size = q.PageSize is 10 or 20 or 30 or 50 ? q.PageSize : 20;
        var items = await rows.OrderByDescending(l => l.At).ThenByDescending(l => l.LogId).Skip((page - 1) * size).Take(size).ToListAsync();
        return new(items.Select(l => new LogItem(l.LogId, DateTime.SpecifyKind(l.At, DateTimeKind.Utc), l.UserEmailSnapshot, l.Action, l.EmployeeCode, l.EmployeeName, l.PeriodMonth, l.FieldName, l.OldValue, l.NewValue, l.Details, l.IpAddress)).ToList(), total, page, size);
    }
    public static IEnumerable<string> Actions => LogActions.All;
}

public class SettingsService
{
    readonly IDb db; readonly IPasswordHasher hasher; readonly ISecretProtector secrets; readonly IEmailSender mail; readonly ActivityLogService log; readonly IClock clock; readonly ISignatureStore images;
    public SettingsService(IDb db, IPasswordHasher h, ISecretProtector s, IEmailSender m, ActivityLogService l, IClock c, ISignatureStore images) { this.db = db; hasher = h; secrets = s; mail = m; log = l; clock = c; this.images = images; }

    /// <summary>The one company seal printed on every payslip (decided 5 December 2026). Stored like the signatures, file name kept in the settings.</summary>
    public async Task<bool> HasSealAsync() => await LoadSealAsync() != null;   // the image itself, not just a saved file name
    public async Task<byte[]?> LoadSealAsync() => await images.LoadAsync(await Get("Company.Seal"));
    public async Task SaveSealAsync(Stream image, RequestContext ctx)
    {
        var name = await images.SaveAsync(image, await Get("Company.Seal"), label: "company seal", maxWidth: 1000, maxHeight: 1000);
        await Set("Company.Seal", name);
        log.Add(ctx, LogActions.SettingsChanged, details: "Company seal uploaded");
        await db.SaveChangesAsync();
    }
    public async Task RemoveSealAsync(RequestContext ctx)
    {
        var old = await Get("Company.Seal"); if (string.IsNullOrEmpty(old)) return;
        await Set("Company.Seal", ""); images.Delete(old);
        log.Add(ctx, LogActions.SettingsChanged, details: "Company seal removed");
        await db.SaveChangesAsync();
    }

    async Task<string?> Get(string key) => (await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key))?.Value;
    async Task Set(string key, string value)
    { var s = await db.AppSettings.FirstOrDefaultAsync(x => x.Key == key); if (s == null) db.AppSettings.Add(new AppSetting { Key = key, Value = value }); else s.Value = value; }

    public async Task<(bool PinSet, DateTime? ChangedAt)> PinStatusAsync()
    { var h = await Get("Pin.Hash"); var t = await Get("Pin.ChangedAt"); return (h != null, t == null ? null : DateTime.SpecifyKind(DateTime.Parse(t, null, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Utc)); }

    public async Task SetPinAsync(PinRequest r, RequestContext ctx)
    {
        if (r.Pin is null || !Regex.IsMatch(r.Pin, @"^\d{6}$")) throw new AppException(400, "The PIN must be exactly 6 digits.");
        if (r.Pin != r.Confirm) throw new AppException(400, "The PIN and its confirmation do not match.");
        await Set("Pin.Hash", hasher.Hash(r.Pin)); await Set("Pin.Enc", secrets.Encrypt(r.Pin)); await Set("Pin.ChangedAt", clock.UtcNow.ToString("O"));
        log.Add(ctx, LogActions.PinChanged);            // never the PIN itself
        await db.SaveChangesAsync();
    }

    /// <summary>The idle time saved in Settings. Read by the server's idle check every time, so no stale copy can sign a user out early.</summary>
    public async Task<int> SessionMinutesAsync() => int.TryParse(await Get("Session.Minutes"), out var n) && n is 15 or 30 or 60 ? n : 30;

    /// <summary>Company-wide options (Settings screen).</summary>
    public async Task<GeneralSettingsDto> GetGeneralAsync()
    {
        return new(await Get("Company.Name") ?? "SEEROO IT SOLUTIONS Pvt. Ltd.", await Get("Payslip.Prefix") ?? "",
            PayslipRules.PinLength, await SessionMinutesAsync(),
            await Get("Pin.RequireDownload") != "false", await Get("Payslip.EmailToEmployee") == "true");
    }
    public async Task SetGeneralAsync(GeneralSettingsDto r, RequestContext ctx)
    {
        if (string.IsNullOrWhiteSpace(r.CompanyName) || r.CompanyName.Length > 120) throw new AppException(400, "Enter the company name (up to 120 characters).");
        if ((r.PayslipPrefix ?? "").Length > 20) throw new AppException(400, "The payslip number prefix has at most 20 characters.");
        if (r.SessionMinutes is not (15 or 30 or 60)) throw new AppException(400, "Session timeout must be 15, 30 or 60 minutes.");
        await Set("Company.Name", r.CompanyName.Trim()); await Set("Payslip.Prefix", (r.PayslipPrefix ?? "").Trim());
        await Set("Pin.RequireDownload", r.RequirePinDownload ? "true" : "false"); await Set("Payslip.EmailToEmployee", r.EmailPayslip ? "true" : "false");
        await Set("Session.Minutes", r.SessionMinutes.ToString());
        log.Add(ctx, LogActions.SettingsChanged);
        await db.SaveChangesAsync();
    }

    public async Task<bool> VerifyPinAsync(string? pin) { var h = await Get("Pin.Hash"); return h != null && !string.IsNullOrEmpty(pin) && hasher.Verify(h, pin); }
    /// <summary>The current PIN for the administrator's eye button. Null when it was set before reversible storage existed (set it again once).</summary>
    public async Task<string?> RevealPinAsync() { var e = await Get("Pin.Enc"); if (e == null) return null; try { return secrets.Decrypt(e); } catch { return null; } }
    public async Task<bool> IsPinSetAsync() => await Get("Pin.Hash") != null;

    public async Task<SmtpSettings?> LoadSmtpAsync()
    {
        var host = await Get("Smtp.Host"); if (string.IsNullOrWhiteSpace(host)) return null;
        var pw = await Get("Smtp.Password");
        return new(host, int.TryParse(await Get("Smtp.Port"), out var p) ? p : 587, true /* SSL/TLS is always on; the stored Smtp.Secure value is ignored */, await Get("Smtp.User") ?? "", pw == null ? "" : secrets.Decrypt(pw), await Get("Smtp.Sender") ?? "");
    }
    public async Task<EmailSettingsDto> GetEmailAsync()
    { var s = await LoadSmtpAsync(); return s == null ? new("", 587, true, "", "", false) : new(s.Host, s.Port, s.Secure, s.User, s.Sender, s.Password.Length > 0); }

    public async Task SetEmailAsync(EmailSettingsRequest r, RequestContext ctx)
    {
        if (string.IsNullOrWhiteSpace(r.Host) || r.Port is < 1 or > 65535 || string.IsNullOrWhiteSpace(r.Sender)) throw new AppException(400, "Enter the SMTP server, a valid port and the sender email.");
        await Set("Smtp.Host", r.Host.Trim()); await Set("Smtp.Port", r.Port.ToString()); await Set("Smtp.Secure", "true");   // always on, whatever the request says
        await Set("Smtp.User", r.User?.Trim() ?? ""); await Set("Smtp.Sender", r.Sender.Trim());
        if (!string.IsNullOrEmpty(r.Password)) await Set("Smtp.Password", secrets.Encrypt(r.Password));   // encrypted; omitted = keep
        log.Add(ctx, LogActions.EmailSettingsChanged);              // never the password
        await db.SaveChangesAsync();
    }

    public async Task TestEmailAsync(string? to)
    {
        if (to is null || !Regex.IsMatch(to, @"^\S+@\S+\.\S+$")) throw new AppException(400, "Enter a valid email address for the test.");
        var s = await LoadSmtpAsync() ?? throw new AppException(400, "Save the email settings first.");
        try { await mail.SendAsync(s, to, "Payslip Web test email", "This is a test email from the Payslip Web application. Email settings are working."); }
        catch (Exception) { throw new AppException(400, "The test email could not be sent. Check the server, port, account and password."); }
    }
}

public class AuthService
{
    readonly IDb db; readonly IPasswordHasher hasher; readonly ISecretProtector secrets; readonly IClock clock; readonly ActivityLogService log; readonly SettingsService settings; readonly IEmailSender mail;
    public AuthService(IDb db, IPasswordHasher h, ISecretProtector s, IClock c, ActivityLogService l, SettingsService st, IEmailSender m) { this.db = db; hasher = h; secrets = s; clock = c; log = l; settings = st; mail = m; }
    static readonly string Dummy = "";
    const string Generic = "Email or password is incorrect.";
    static string Norm(string? e) => (e ?? "").Trim().ToLowerInvariant();

    public async Task<User> LoginAsync(LoginRequest r, RequestContext ctx)
    {
        var email = r.Email ?? ""; var u = await db.Users.FirstOrDefaultAsync(x => x.Email == email || x.Username == email);   // as typed: capitals and spaces are not accepted
        if (u != null && u.Email != email && u.Username != email) u = null;   // MySQL compares without case (and ignores trailing spaces), so compare exactly here too
        var failCtx = ctx with { Email = email };
        if (u == null) { hasher.Verify(hasher.Hash("x"), r.Password ?? ""); await log.WriteAsync(failCtx, LogActions.LoginFailed, details: "Unknown email"); throw new AppException(401, Generic); }
        if (u.LockedUntil > clock.UtcNow) { await log.WriteAsync(failCtx with { UserId = u.UserId }, LogActions.LoginFailed, details: "Account locked"); throw new AppException(423, "This account is locked. Try again in 15 minutes."); }
        var passwordOk = hasher.Verify(u.PasswordHash, r.Password ?? "");
        // said only to someone who knows the password, so the message does not reveal which emails have a disabled account
        if (passwordOk && !u.IsActive) { await log.WriteAsync(failCtx with { UserId = u.UserId }, LogActions.LoginFailed, details: "Inactive account"); throw new AppException(403, "User is currently disabled. Please contact the administrator."); }
        if (!passwordOk)
        {
            u.FailedLoginCount++; string d = "Wrong password";
            if (!u.IsActive) d = "Inactive account";
            if (u.FailedLoginCount >= 5) { u.LockedUntil = clock.UtcNow.AddMinutes(15); u.FailedLoginCount = 0; d += "; account locked for 15 minutes"; }
            log.Add(failCtx with { UserId = u.UserId }, LogActions.LoginFailed, details: d); await db.SaveChangesAsync();
            throw new AppException(401, Generic);
        }
        u.FailedLoginCount = 0; u.LockedUntil = null; await db.SaveChangesAsync();
        await log.WriteAsync(ctx with { UserId = u.UserId, Email = u.Email }, LogActions.Login);
        return u;
    }

    public async Task ChangePasswordAsync(int userId, ChangePasswordRequest r, RequestContext ctx)
    {
        var u = await db.Users.FirstAsync(x => x.UserId == userId);
        if (!hasher.Verify(u.PasswordHash, r.Current ?? "")) throw new AppException(400, "The current password is not correct.");
        if (!PasswordPolicy.IsValid(r.New)) throw new AppException(400, PasswordPolicy.Rule);
        if (r.New == r.Current) throw new AppException(400, "Choose a password different from the current one.");
        u.PasswordHash = hasher.Hash(r.New!); u.MustChangePassword = false; u.UpdatedAt = clock.UtcNow;
        log.Add(ctx, LogActions.PasswordChanged); await db.SaveChangesAsync();
    }

    public async Task ForgotAsync(ForgotRequest r, string? ip)
    {
        var email = Norm(r.Email); var u = await db.Users.FirstOrDefaultAsync(x => x.Email == email);   // an inactive user may still reset the password; sign-in stays blocked until the account is active
        if (u == null) return;                                         // same reply for any email
        var recent = await db.PasswordResets.Where(p => p.UserId == u.UserId).OrderByDescending(p => p.ResetId).FirstOrDefaultAsync();
        if (recent != null && recent.CreatedAt > clock.UtcNow.AddSeconds(-60)) return;   // one OTP per 60 seconds
        foreach (var old in await db.PasswordResets.Where(p => p.UserId == u.UserId && p.UsedAt == null).ToListAsync()) old.UsedAt = clock.UtcNow;   // one active OTP per account
        var otp = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        db.PasswordResets.Add(new PasswordReset { UserId = u.UserId, OtpHash = secrets.KeyedHash(otp), ExpiresAt = clock.UtcNow.AddMinutes(10), CreatedAt = clock.UtcNow });
        await db.SaveChangesAsync();
        var smtp = await settings.LoadSmtpAsync();
        if (smtp != null) { try { await mail.SendAsync(smtp, u.Email, "Your Payslip Web password reset code", $"Your 6-digit code is {otp}. It is valid for 10 minutes and can be used once. If you did not ask for it, ignore this email."); } catch { /* generic reply; failure is visible in the server log */ } }
        else OtpSink?.Invoke(u.Email, otp);
    }
    /// <summary>Development hook: receives the OTP when no mailbox is configured (never set in production).</summary>
    public static Action<string, string>? OtpSink { get; set; }

    public async Task<string> VerifyOtpAsync(VerifyOtpRequest r)
    {
        const string bad = "The code is not correct or has expired. Request a new one.";
        var email = Norm(r.Email); var u = await db.Users.FirstOrDefaultAsync(x => x.Email == email);
        var pr = u == null ? null : await db.PasswordResets.Where(p => p.UserId == u.UserId && p.UsedAt == null && p.VerifiedAt == null).OrderByDescending(p => p.ResetId).FirstOrDefaultAsync();
        if (pr == null || pr.ExpiresAt < clock.UtcNow || pr.AttemptCount >= 5 || !Regex.IsMatch(r.Otp ?? "", @"^\d{6}$")) { if (pr != null) { pr.AttemptCount++; await db.SaveChangesAsync(); } throw new AppException(400, bad); }
        if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(pr.OtpHash), System.Text.Encoding.UTF8.GetBytes(secrets.KeyedHash(r.Otp!)))) { pr.AttemptCount++; await db.SaveChangesAsync(); throw new AppException(400, bad); }
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        pr.ResetTokenHash = secrets.KeyedHash(token); pr.VerifiedAt = clock.UtcNow; await db.SaveChangesAsync();
        return token;
    }

    public async Task<int> ResetAsync(ResetRequest r)
    {
        var email = Norm(r.Email); var u = await db.Users.FirstOrDefaultAsync(x => x.Email == email);
        var pr = u == null ? null : await db.PasswordResets.Where(p => p.UserId == u.UserId && p.UsedAt == null && p.VerifiedAt != null).OrderByDescending(p => p.ResetId).FirstOrDefaultAsync();
        if (pr == null || pr.ResetTokenHash == null || (pr.OtpHash == "invite" ? pr.ExpiresAt < clock.UtcNow : pr.VerifiedAt < clock.UtcNow.AddMinutes(-10)) || secrets.KeyedHash(r.ResetToken ?? "") != pr.ResetTokenHash) throw new AppException(400, "The reset session expired. Start again.");
        if (!PasswordPolicy.IsValid(r.Password)) throw new AppException(400, PasswordPolicy.Rule);
        u!.PasswordHash = hasher.Hash(r.Password!); u.MustChangePassword = false; u.FailedLoginCount = 0; u.LockedUntil = null; u.UpdatedAt = clock.UtcNow;
        foreach (var p in await db.PasswordResets.Where(p => p.UserId == u.UserId && p.UsedAt == null).ToListAsync()) p.UsedAt = clock.UtcNow;   // earlier OTPs cancelled
        log.Add(new RequestContext(u.UserId, u.Email, "", null, u.Role), LogActions.PasswordReset); await db.SaveChangesAsync();
        return u.UserId;
    }
}

public class UserService
{
    readonly IDb db; readonly IPasswordHasher hasher; readonly IClock clock; readonly ActivityLogService log; readonly SettingsService settings; readonly IEmailSender mail; readonly ISecretProtector secrets; readonly ILogger<UserService> logger;
    public UserService(IDb db, IPasswordHasher h, IClock c, ActivityLogService l, SettingsService st, IEmailSender m, ISecretProtector s, ILogger<UserService> logger) { this.db = db; hasher = h; clock = c; log = l; settings = st; mail = m; secrets = s; this.logger = logger; }
    public const int InviteDays = 3;

    /// <summary>The list also says, per user, whether they have created a password of their own. The Users page offers Resend welcome email until then, however many mails were already sent.</summary>
    public async Task<List<UserDto>> ListAsync()
    {
        var users = await db.Users.AsNoTracking().Where(u => u.Role != Roles.Admin).OrderBy(u => u.FullName).ToListAsync();
        // Taken from the activity log. A temporary password (MustChangePassword) is not one of their own. Entries older than the account belong to a deleted user whose id was reused.
        var own = new[] { LogActions.PasswordReset, LogActions.PasswordChanged, LogActions.Login };   // the invite link logs PasswordReset; nobody signs in without a password
        var seen = await db.ActivityLog.AsNoTracking().Where(l => own.Contains(l.Action) && l.UserId != null).GroupBy(l => l.UserId!.Value).Select(g => new { g.Key, Last = g.Max(l => l.At) }).ToListAsync();
        var lastSeen = seen.ToDictionary(x => x.Key, x => x.Last);
        return users.Select(u => UserDto.From(u) with { PasswordCreated = !u.MustChangePassword && lastSeen.TryGetValue(u.UserId, out var at) && at >= u.CreatedAt }).ToList();
    }

    public async Task<UserDto> CreateAsync(CreateUserRequest r, RequestContext ctx)
    {
        var email = (r.Email ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(r.FullName) || string.IsNullOrWhiteSpace(r.Designation)) throw new AppException(400, "Name and designation are required.");
        if (string.IsNullOrWhiteSpace(r.EmployeeCode)) throw new AppException(400, "Employee code is required.");
        if (!Regex.IsMatch(email, @"^\S+@\S+\.\S+$")) throw new AppException(400, "Enter a valid email address.");
        if (r.Role is null || !Roles.All.Contains(r.Role)) throw new AppException(400, "Choose the role Admin, HR or Accountant.");
        if (!string.IsNullOrEmpty(r.Password) && !PasswordPolicy.IsValid(r.Password)) throw new AppException(400, PasswordPolicy.Rule);
        if (await db.Users.AnyAsync(u => u.Email == email)) throw new AppException(400, "A user with this email already exists.");
        var now = clock.UtcNow;
        var u = new User { Email = email, FullName = r.FullName.Trim(), Designation = r.Designation.Trim(), Role = r.Role, PasswordHash = hasher.Hash(string.IsNullOrEmpty(r.Password) ? PasswordPolicy.Generate() : r.Password), MustChangePassword = !string.IsNullOrEmpty(r.Password), CreatedByUserId = ctx.UserId, CreatedAt = now, UpdatedAt = now };
        ApplyDetails(u, r.EmployeeCode, r.Mobile, r.DateOfBirth, r.City, r.Department, r.DateOfJoining);
        await ApplyAccessAsync(u, r.Username, r.Permissions);
        u.IsActive = r.Active ?? true;
        db.Users.Add(u); log.Add(ctx, LogActions.UserCreated, details: $"{u.FullName} ({u.Email}), role {u.Role}");
        try { await db.SaveChangesAsync(); }
        catch (Exception ex) { logger.LogError(ex, "Create user failed while saving {Email} (role {Role}) by user {ActorId}", email, r.Role, ctx.UserId); throw; }
        logger.LogInformation("User {UserId} {Email} created by user {ActorId}", u.UserId, u.Email, ctx.UserId);
        // The welcome mail is sent in the background (see SendWelcomeToAsync), so create does not wait for the mail server.
        // WelcomeMailSent: null = queued, false = not sent because no mailbox is configured.
        bool configured; try { configured = await settings.LoadSmtpAsync() != null; } catch { configured = true; }   // a broken setting is reported by the background send's log
        if (!configured) logger.LogWarning("Welcome mail for user {UserId} not sent: SMTP is not configured", u.UserId);
        return UserDto.From(u) with { WelcomeMailSent = configured ? null : false };
    }

    /// <summary>Called from a background scope after create; never throws. The outcome is logged and also written to the activity log (admin sees it in the app).</summary>
    public async Task SendWelcomeToAsync(int userId)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.UserId == userId);
        if (u == null) { logger.LogWarning("Welcome mail skipped: user {UserId} no longer exists", userId); return; }
        var (ok, reason) = await SendWelcomeAsync(u);
        try
        {
            var sys = new RequestContext(null, "system", "", null, null);
            await log.WriteAsync(sys, ok ? LogActions.WelcomeMailSent : LogActions.WelcomeMailFailed, details: ok ? u.Email : $"{u.Email}: {reason}");
        }
        catch (Exception ex) { logger.LogError(ex, "Could not write the welcome mail result for user {UserId} to the activity log", userId); }
    }

    /// <summary>Admin action: send the welcome email now and report the exact outcome (used to resend and to see why a mail did not go out).</summary>
    public async Task<(bool Sent, string? Reason)> ResendWelcomeAsync(int id, RequestContext ctx)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.UserId == id) ?? throw new AppException(404, "User not found.");
        var (ok, reason) = await SendWelcomeAsync(u);
        try { await log.WriteAsync(ctx, ok ? LogActions.WelcomeMailSent : LogActions.WelcomeMailFailed, details: ok ? u.Email : $"{u.Email}: {reason}"); }
        catch (Exception ex) { logger.LogError(ex, "Could not write the welcome mail result for user {UserId} to the activity log", id); }
        return (ok, reason);
    }

    /// <summary>Welcome mail with a one-time link to the Create password page (no OTP needed). The template lives here; it is not editable in the app.</summary>
    async Task<(bool Ok, string? Reason)> SendWelcomeAsync(User u)
    {
        // The account already exists at this point, so nothing here may fail the request: every problem is logged and reported as welcomeMailSent=false.
        try { return await SendWelcomeCoreAsync(u); }
        catch (Exception ex) { var why = $"{ex.GetType().Name}: {ex.InnerException?.Message ?? ex.Message}"; logger.LogError(ex, "Welcome mail for user {UserId} {Email} failed ({Reason})", u.UserId, u.Email, why); return (false, Trunc(why)); }
    }

    static string Trunc(string t) => t.Length <= 300 ? t : t[..300];

    async Task<(bool Ok, string? Reason)> SendWelcomeCoreAsync(User u)
    {
        var smtp = await settings.LoadSmtpAsync();
        if (smtp == null) { logger.LogWarning("Welcome mail for user {UserId} not sent: SMTP is not configured", u.UserId); return (false, "SMTP is not configured"); }
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)); var now = clock.UtcNow;
        foreach (var old in await db.PasswordResets.Where(p => p.UserId == u.UserId && p.UsedAt == null).ToListAsync()) old.UsedAt = now;
        db.PasswordResets.Add(new PasswordReset { UserId = u.UserId, OtpHash = "invite", ResetTokenHash = secrets.KeyedHash(token), VerifiedAt = now, ExpiresAt = now.AddDays(InviteDays), CreatedAt = now });
        await db.SaveChangesAsync();
        var link = $"{AppInfo.PublicUrl.TrimEnd('/')}/set-password?email={Uri.EscapeDataString(u.Email)}&token={token}";
        var first = System.Net.WebUtility.HtmlEncode(u.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? u.FullName);
        var text = $"Hi {first},\n\nAn account has been created for you on {AppInfo.Name}. To finish setting it up, create your password using the link below:\n{link}\n\nThe link works for {InviteDays} days.\n\nThanks,\nThe {AppInfo.Name} Team\n{AppInfo.PublicUrl}";
        var html = $@"<div style=""font-family:Arial,Helvetica,sans-serif;font-size:15px;color:#1b2733;max-width:560px"">
<p><img src=""cid:logo"" alt=""{AppInfo.Name}"" width=""220"" style=""display:block;border:0""></p>
<p>Hi {first},</p>
<p>An account has been created for you on <strong>{AppInfo.Name}</strong>. To finish setting it up, create your password using the link below:</p>
<p><a href=""{link}"" style=""display:inline-block;background:#1f6feb;color:#fff;text-decoration:none;padding:10px 18px;border-radius:6px"">Create your password</a></p>
<p style=""font-size:13px;color:#5e6b78"">Or paste this address in your browser:<br><a href=""{link}"">{link}</a><br>The link works for {InviteDays} days.</p>
<p>Thanks,<br>The {AppInfo.Name} Team<br><a href=""{AppInfo.PublicUrl}"">{AppInfo.PublicUrl}</a></p></div>";
        byte[]? logo = null; var lp = Path.Combine(AppContext.BaseDirectory, "Assets", "email-logo.jpg");
        try { if (File.Exists(lp)) logo = await File.ReadAllBytesAsync(lp); }
        catch (Exception ex) { logger.LogWarning(ex, "Welcome mail: the logo {Path} could not be read ({Message}); sending without the logo", lp, ex.Message); }   // a missing logo must never stop the mail
        try { await mail.SendHtmlAsync(smtp, u.Email, $"Your {AppInfo.Name} account", text, html, logo); logger.LogInformation("Welcome mail sent to user {UserId} {Email}", u.UserId, u.Email); return (true, null); }
        catch (Exception ex) { var why = $"{ex.GetType().Name}: {ex.Message}"; logger.LogError(ex, "Welcome mail to {Email} could not be sent via {Host}:{Port} ({Reason})", u.Email, smtp.Host, smtp.Port, why); return (false, Trunc($"{smtp.Host}:{smtp.Port} {why}")); }
    }

    public async Task<UserDto> UpdateAsync(int id, UpdateUserRequest r, RequestContext ctx)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.UserId == id) ?? throw new AppException(404, "User not found.");
        if (string.IsNullOrWhiteSpace(r.FullName) || string.IsNullOrWhiteSpace(r.Designation)) throw new AppException(400, "Name and designation are required.");
        if (string.IsNullOrWhiteSpace(r.EmployeeCode)) throw new AppException(400, "Employee code is required.");
        if (r.Role is null || !Roles.All.Contains(r.Role)) throw new AppException(400, "Choose the role Admin, HR or Accountant.");
        if (u.UserId == ctx.UserId && r.Role != u.Role) throw new AppException(400, "You cannot change your own role.");
        var changes = new List<string>();
        var oldEmail = u.Email;
        await ChangeEmailAsync(db, u, r.Email, clock.UtcNow);
        if (u.Email != oldEmail) changes.Add($"email {oldEmail} to {u.Email}");
        if (u.FullName != r.FullName.Trim()) changes.Add($"name {u.FullName} to {r.FullName.Trim()}");
        if (u.Designation != r.Designation.Trim()) changes.Add($"designation {u.Designation} to {r.Designation.Trim()}");
        if (u.Role != r.Role) changes.Add($"role {u.Role} to {r.Role}");
        u.FullName = r.FullName.Trim(); u.Designation = r.Designation.Trim(); u.Role = r.Role; u.UpdatedAt = clock.UtcNow;
        ApplyDetails(u, r.EmployeeCode, r.Mobile, r.DateOfBirth, r.City, r.Department, r.DateOfJoining);
        var before = u.Permissions;
        await ApplyAccessAsync(u, r.Username, r.Permissions);
        if (before != u.Permissions) changes.Add($"permissions {before} to {u.Permissions}");
        if (changes.Count > 0) log.Add(ctx, LogActions.UserChanged, details: $"{u.Email}: {string.Join("; ", changes)}");
        await db.SaveChangesAsync(); return UserDto.From(u);
    }

    /// <summary>Only an administrator reaches this. The email is the sign-in name, so it must be valid and unused; null or blank leaves it as it is.</summary>
    internal static async Task ChangeEmailAsync(IDb db, User u, string? value, DateTime now)
    {
        var email = (value ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0 || email == u.Email) return;
        if (!Regex.IsMatch(email, @"^\S+@\S+\.\S+$")) throw new AppException(400, "Enter a valid email address.");
        if (await db.Users.AnyAsync(x => x.Email == email && x.UserId != u.UserId)) throw new AppException(400, "A user with this email already exists.");
        u.Email = email;
        foreach (var p in await db.PasswordResets.Where(p => p.UserId == u.UserId && p.UsedAt == null).ToListAsync()) p.UsedAt = now;   // codes and links sent to the old address stop working
    }

    public static readonly string[] AllPermissions = { "upload", "generate", "view", "download" };
    async Task ApplyAccessAsync(User u, string? username, string[]? perms)
    {
        var name = Clean(username)?.ToLowerInvariant();
        if (name != null)
        {
            if (!Regex.IsMatch(name, @"^[a-z0-9._-]{3,40}$")) throw new AppException(400, "Username: 3 to 40 letters, digits, dot, dash or underscore.");
            if (await db.Users.AnyAsync(x => x.Username == name && x.UserId != u.UserId)) throw new AppException(400, "This username is already taken.");
        }
        u.Username = name;
        if (perms != null) u.Permissions = string.Join(',', AllPermissions.Where(p => perms.Contains(p)));
    }

    /// <summary>Administrators may do everything; HR and Accountant users need the permission ticked on their account.</summary>
    public async Task<bool> HasPermissionAsync(int userId, params string[] needed)
    {
        var u = await db.Users.AsNoTracking().Where(x => x.UserId == userId).Select(x => new { x.Role, x.Permissions, x.IsActive }).FirstOrDefaultAsync();
        if (u == null || !u.IsActive) return false;
        if (u.Role == Roles.Admin) return true;
        var have = u.Permissions.Split(',', StringSplitOptions.RemoveEmptyEntries);
        return needed.All(have.Contains);
    }

    static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    static DateOnly? ParseDate(string? s, string what)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        return DateOnly.TryParseExact(s.Trim(), "yyyy-MM-dd", out var d) ? d : throw new AppException(400, $"{what} must be a date.");
    }
    static void ApplyDetails(User u, string? code, string? mobile, string? dob, string? city, string? dept, string? join)
    {
        u.EmployeeCode = Clean(code); u.Mobile = Clean(mobile); u.City = Clean(city); u.Department = Clean(dept);
        u.DateOfBirth = ParseDate(dob, "Date of birth"); u.DateOfJoining = ParseDate(join, "Date of joining");
    }

    public async Task<UserDto> SetActiveAsync(int id, bool active, RequestContext ctx)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.UserId == id) ?? throw new AppException(404, "User not found.");
        if (!active && u.UserId == ctx.UserId) throw new AppException(400, "You cannot deactivate your own account.");
        if (!active && u.Role == Roles.Admin && !await db.Users.AnyAsync(x => x.Role == Roles.Admin && x.IsActive && x.UserId != u.UserId)) throw new AppException(400, "The last active administrator cannot be deactivated.");
        u.IsActive = active; u.UpdatedAt = clock.UtcNow;
        log.Add(ctx, active ? LogActions.UserActivated : LogActions.UserDeactivated, details: u.Email); await db.SaveChangesAsync(); return UserDto.From(u);
    }

    /// <summary>Deletes a user who has no payslips or uploads on record; otherwise the account should be deactivated so the history stays readable.</summary>
    public async Task DeleteAsync(int id, RequestContext ctx)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.UserId == id) ?? throw new AppException(404, "User not found.");
        if (u.UserId == ctx.UserId) throw new AppException(400, "You cannot delete your own account.");
        if (u.Role == Roles.Admin) throw new AppException(400, "The administrator account cannot be deleted.");
        if (await db.SalaryMonths.AnyAsync(m => m.GeneratedByUserId == id) || await db.ImportBatches.AnyAsync(b => b.UploadedByUserId == id))
            throw new AppException(400, "This user has uploaded salary data or generated payslips, so the account cannot be deleted. Deactivate it instead.");
        db.PasswordResets.RemoveRange(await db.PasswordResets.Where(p => p.UserId == id).ToListAsync());
        db.Users.Remove(u);
        log.Add(ctx, LogActions.UserDeleted, details: $"{u.FullName} ({u.Email})");
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) { logger.LogError(ex, "Delete user {UserId} failed: {Message}", id, ex.InnerException?.Message ?? ex.Message); throw new AppException(500, "The user could not be deleted. The database refused the change (check that the database account may DELETE on Users and PasswordResets).", code: "user_delete_failed"); }
        logger.LogInformation("User {UserId} {Email} deleted by user {ActorId}", id, u.Email, ctx.UserId);
    }

    public async Task<string> ResetPasswordAsync(int id, RequestContext ctx)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.UserId == id) ?? throw new AppException(404, "User not found.");
        var pw = PasswordPolicy.Generate();
        u.PasswordHash = hasher.Hash(pw); u.MustChangePassword = true; u.FailedLoginCount = 0; u.LockedUntil = null; u.UpdatedAt = clock.UtcNow;
        log.Add(ctx, LogActions.UserPasswordReset, details: u.Email); await db.SaveChangesAsync(); return pw;      // shown once, never logged
    }

    /// <summary>One-time command: creates the first administrator; refuses if any user exists.</summary>
    public async Task CreateFirstAdminAsync(string email, string name, string password)
    {
        if (await db.Users.AnyAsync()) throw new AppException(409, "A user already exists. The first-administrator command can only run on an empty system.");
        if (!PasswordPolicy.IsValid(password)) throw new AppException(400, PasswordPolicy.Rule);
        var now = clock.UtcNow;
        db.Users.Add(new User { Email = email.Trim().ToLowerInvariant(), FullName = name, Designation = "System Administrator", Role = Roles.Admin, PasswordHash = hasher.Hash(password), MustChangePassword = true, CreatedAt = now, UpdatedAt = now });
        await db.SaveChangesAsync();
    }
}

public class ProfileService
{
    readonly IDb db; readonly ISignatureStore store; readonly ActivityLogService log; readonly IClock clock;
    public ProfileService(IDb db, ISignatureStore s, ActivityLogService l, IClock c) { this.db = db; store = s; log = l; clock = c; }
    public async Task<UserDto> GetAsync(int id) => UserDto.From(await db.Users.AsNoTracking().FirstAsync(u => u.UserId == id));
    public async Task<UserDto> SaveSignatureAsync(int id, Stream image, RequestContext ctx)
    {
        var u = await db.Users.FirstAsync(x => x.UserId == id);
        u.SignatureFile = await store.SaveAsync(image, previousFile: null); u.UpdatedAt = clock.UtcNow;   // the old image stays: payslips already generated still print it
        log.Add(ctx, LogActions.SignatureUploaded); await db.SaveChangesAsync(); return UserDto.From(u);
    }
    public async Task<UserDto> UpdateAsync(int id, UpdateProfileRequest r, RequestContext ctx)
    {
        var u = await db.Users.FirstAsync(x => x.UserId == id);
        if (string.IsNullOrWhiteSpace(r.FullName) || string.IsNullOrWhiteSpace(r.Designation)) throw new AppException(400, "Name and designation are required.");
        u.FullName = r.FullName.Trim();
        if (u.Role == Roles.Admin)   // HR and Accountant change their name only; designation, email and employee code stay as the administrator set them
        {
            u.Designation = r.Designation.Trim();
            await UserService.ChangeEmailAsync(db, u, r.Email, clock.UtcNow);
        }
        u.Mobile = string.IsNullOrWhiteSpace(r.Mobile) ? null : r.Mobile.Trim(); u.Department = string.IsNullOrWhiteSpace(r.Department) ? null : r.Department.Trim(); u.City = string.IsNullOrWhiteSpace(r.City) ? null : r.City.Trim();
        // The Administrator may enter or change their own Employee code; a blank value keeps the current one.
        var code = string.IsNullOrWhiteSpace(r.EmployeeCode) ? null : r.EmployeeCode.Trim();
        if (code != null && u.Role == Roles.Admin)
        {
            if (await db.Users.AnyAsync(x => x.UserId != id && x.EmployeeCode == code)) throw new AppException(400, "This employee code is already used by another user.");
            u.EmployeeCode = code;
        }
        u.UpdatedAt = clock.UtcNow;
        log.Add(ctx, LogActions.ProfileUpdated); await db.SaveChangesAsync(); return UserDto.From(u);
    }
    public async Task<byte[]?> GetSignatureAsync(int id) { var u = await db.Users.AsNoTracking().FirstAsync(x => x.UserId == id); return await store.LoadAsync(u.SignatureFile); }
}

/// <summary>Values the request pipeline reads on every call (set from Settings).</summary>
/// <summary>Fixed business rules (decided at the review of 1 December 2026).</summary>
public static class PayslipRules { public const int PinLength = 6; }
/// <summary>Where the web app is reached from outside; used for the link in the welcome email.</summary>
public static class AppInfo { public static volatile string PublicUrl = "https://payslipdemo.worldatclick.com"; public const string Name = "Payslip Generation"; }
