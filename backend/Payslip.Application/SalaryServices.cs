using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using Payslip.Domain;

namespace Payslip.Application;

public class SalaryService
{
    public const int PageSize = 50;
    readonly IDb db; readonly IClock clock; readonly ActivityLogService log;
    public SalaryService(IDb db, IClock c, ActivityLogService l) { this.db = db; clock = c; log = l; }

    public async Task<DashboardDto> DashboardAsync(int userId)
    {
        var u = UserDto.From(await db.Users.AsNoTracking().FirstAsync(x => x.UserId == userId));
        var b = await db.ImportBatches.AsNoTracking().OrderByDescending(x => x.ImportBatchId).FirstOrDefaultAsync();
        LastUpload? last = null;
        if (b != null) { var by = await db.Users.AsNoTracking().Where(x => x.UserId == b.UploadedByUserId).Select(x => x.FullName).FirstOrDefaultAsync() ?? ""; last = new(b.FileName, by, DateTime.SpecifyKind(b.UploadedAt, DateTimeKind.Utc), b.EmployeesAdded, b.MonthsAdded); }
        return new(u, new(last, await db.Employees.CountAsync(), await db.SalaryMonths.CountAsync()));
    }

    public async Task<List<string>> YearsAsync() => (await db.FinancialYears.AsNoTracking().Select(y => y.Label).ToListAsync()).OrderByDescending(x => x).ToList();

    public async Task<Page<EmployeeItem>> EmployeesAsync(string? year, int page, string? search = null)
    {
        year ??= (await YearsAsync()).FirstOrDefault();
        page = Math.Max(1, page);
        var q = db.SalaryMonths.AsNoTracking().Where(m => m.FinancialYear!.Label == year).Select(m => m.Employee!).Distinct();
        search = search?.Trim();
        if (!string.IsNullOrEmpty(search)) q = q.Where(e => e.FullName.StartsWith(search) || e.FullName.Contains(" " + search) || e.EmployeeCode.StartsWith(search));
        var total = await q.CountAsync();
        var items = await q.OrderBy(e => e.EmployeeCode).Skip((page - 1) * PageSize).Take(PageSize).Select(e => new EmployeeItem(e.EmployeeId, e.EmployeeCode, e.FullName, e.Designation)).ToListAsync();
        return new(items, total, page, PageSize);
    }

    public async Task<MonthsResponse> MonthsAsync(int employeeId, string? year)
    {
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.EmployeeId == employeeId) ?? throw new AppException(404, "Employee not found.");
        year ??= (await YearsAsync()).FirstOrDefault() ?? throw new AppException(404, "No data loaded.");
        var months = await db.SalaryMonths.AsNoTracking().Include(m => m.Lines).Where(m => m.EmployeeId == employeeId && m.FinancialYear!.Label == year).ToListAsync();
        var comps = await db.SalaryComponents.AsNoTracking().ToDictionaryAsync(c => c.ComponentId, c => c.Code);
        var genBy = months.Where(m => m.GeneratedByUserId != null).Select(m => m.GeneratedByUserId!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => genBy.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var cols = new List<MonthCol>();
        foreach (var mo in FinancialYearCalc.MonthOrder)
        {
            int y = FinancialYearCalc.YearOf(year, mo); var label = $"{FinancialYearCalc.MonthNames[mo - 1][..3]} {y}"; var sm = months.FirstOrDefault(m => m.PeriodMonth == mo && m.PeriodYear == y);
            if (sm == null) { cols.Add(new(mo, y, label, null, false, 0, false, null, null, false, new(), 0, 0, 0)); continue; }
            var lines = Reference.Components.ToDictionary(c => c.Code, _ => 0m); foreach (var l in sm.Lines) lines[comps[l.ComponentId]] = l.Amount;
            cols.Add(new(mo, y, label, sm.SalaryMonthId, true, sm.RowVersion, sm.IsGenerated, sm.GeneratedAt == null ? null : DateTime.SpecifyKind(sm.GeneratedAt.Value, DateTimeKind.Utc), sm.GeneratedByUserId is int gid && names.TryGetValue(gid, out var gn) ? gn : null, sm.IsEdited, lines, sm.TotalEarnings, sm.TotalDeductions, sm.NetSalary, sm.IsCancelled));
        }
        return new(new(e.EmployeeId, e.EmployeeCode, e.FullName, e.Designation), year, Reference.Components.Select(c => new ComponentDto(c.Code, c.PayslipLabel, c.Side)).ToList(), cols);
    }

    /// <summary>Saves edits: numbers ≥ 0 with ≤ 2 decimals, net ≥ 0, generated months locked, stale row versions refused. One log entry per changed value.</summary>
    public async Task<MonthsResponse> SaveAsync(int employeeId, SaveMonthsRequest r, RequestContext ctx)
    {
        var e = await db.Employees.FirstOrDefaultAsync(x => x.EmployeeId == employeeId) ?? throw new AppException(404, "Employee not found.");
        if (r.Months == null || r.Months.Count == 0) throw new AppException(400, "There is nothing to save.");
        var comps = await db.SalaryComponents.ToDictionaryAsync(c => c.Code);
        var codeById = comps.ToDictionary(kv => kv.Value.ComponentId, kv => kv.Key);
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var edit in r.Months)
        {
            var sm = await db.SalaryMonths.Include(m => m.Lines).FirstOrDefaultAsync(m => m.SalaryMonthId == edit.Id && m.EmployeeId == employeeId) ?? throw new AppException(404, "Month not found.");
            var period = $"{FinancialYearCalc.Mon3(sm.PeriodMonth)}{sm.PeriodYear}";
            if (sm.IsGenerated) throw new AppException(400, $"{FinancialYearCalc.MonthName(sm.PeriodMonth)} {sm.PeriodYear} is generated and cannot be edited. An administrator can cancel the payslip first.");
            // a cancelled payslip can be edited by an Administrator only; HR and Accountant edit months that were never generated (7 December 2026)
            if (sm.IsCancelled && ctx.Role != Roles.Admin) throw new AppException(403, $"The payslip for {FinancialYearCalc.MonthName(sm.PeriodMonth)} {sm.PeriodYear} was cancelled by the administrator. Only an administrator can edit it.");
            if (sm.RowVersion != edit.RowVersion) throw new AppException(409, "This month was changed by someone else. Reload and try again.");
            var amounts = sm.Lines.ToDictionary(l => codeById[l.ComponentId], l => l.Amount);
            var changes = new List<(string Field, decimal Old, decimal New)>();
            foreach (var (code, value) in edit.Lines ?? new())
            {
                var def = Reference.ByCode(code) ?? throw new AppException(400, $"Unknown component {code}.");
                if (value < 0 || !SalaryCalculator.HasAtMostTwoDecimals(value)) throw new AppException(400, $"{def.PayslipLabel}: enter an amount of zero or more with at most 2 decimals.");
                if (value > 9_999_999_999m) throw new AppException(400, $"{def.PayslipLabel}: the amount is too large.");
                if (amounts[code] != value) { changes.Add((def.PayslipLabel, amounts[code], value)); amounts[code] = value; }
            }
            if (changes.Count == 0) continue;
            var (te, td, net) = SalaryCalculator.Totals(amounts);
            if (net < 0) throw new AppException(400, $"{FinancialYearCalc.MonthName(sm.PeriodMonth)} {sm.PeriodYear}: deductions cannot exceed earnings.");
            foreach (var l in sm.Lines) l.Amount = amounts[codeById[l.ComponentId]];
            sm.TotalEarnings = te; sm.TotalDeductions = td; sm.NetSalary = net; sm.IsEdited = true; sm.RowVersion++;
            foreach (var (field, o, n) in changes) log.Add(ctx, LogActions.Edited, e.EmployeeCode, e.FullName, period, field, o.ToString("0.00"), n.ToString("0.00"));
        }
        try { await db.SaveChangesAsync(); await tx.CommitAsync(); }
        catch (DbUpdateConcurrencyException) { throw new AppException(409, "This month was changed by someone else. Reload and try again."); }
        return await MonthsAsync(employeeId, r.Year);
    }
}

public class PayslipService
{
    readonly IDb db; readonly IClock clock; readonly ActivityLogService log; readonly SettingsService settings; readonly IPdfWriter pdf; readonly ISignatureStore sigs; readonly PayslipOptions opt;
    public PayslipService(IDb db, IClock c, ActivityLogService l, SettingsService s, IPdfWriter p, ISignatureStore sg, PayslipOptions o) { this.db = db; clock = c; log = l; settings = s; pdf = p; sigs = sg; opt = o; }

    public async Task<FileResult> GenerateAsync(GenerateRequest r, RequestContext ctx)
    {
        var ids = (r.SalaryMonthIds ?? new()).Distinct().ToList();
        if (ids.Count == 0) throw new AppException(400, "Tick at least one month.");
        var me = await db.Users.FirstAsync(u => u.UserId == ctx.UserId);
        var months = await db.SalaryMonths.Include(m => m.Lines).Include(m => m.Employee).Where(m => ids.Contains(m.SalaryMonthId) && m.EmployeeId == r.EmployeeId).OrderBy(m => m.PeriodYear * 12 + m.PeriodMonth).ToListAsync();
        if (months.Count != ids.Count) throw new AppException(404, "Month not found.");
        var emp = months[0].Employee!; var tried = string.Join(", ", months.Select(m => $"{FinancialYearCalc.Mon3(m.PeriodMonth)}{m.PeriodYear}"));

        if (me.Role != Roles.Admin && string.IsNullOrEmpty(me.SignatureFile)) throw new AppException(400, "Upload your signature in your profile before generating payslips.", code: "signature_required");   // signature is mandatory for HR and Accountant
        await CheckPinAsync(me, emp, tried, r.Pin, ctx);
        if (!await settings.HasSealAsync()) throw new AppException(400, "The company seal is not uploaded. Upload it in Settings before generating payslips.", code: "seal_required");

        foreach (var m in months) if (m.IsGenerated) throw new AppException(400, $"Payslip for {FinancialYearCalc.MonthName(m.PeriodMonth)} {m.PeriodYear} is already generated.");
        var comps = await db.SalaryComponents.AsNoTracking().ToDictionaryAsync(c => c.ComponentId, c => c.Code);
        var signature = await sigs.LoadAsync(me.SignatureFile);
        var seal = await settings.LoadSealAsync();
        var company = (await settings.GetGeneralAsync()).CompanyName;
        var files = new List<(string Name, byte[] Bytes)>();
        foreach (var m in months)    // all PDFs first: if any fails none is marked
        {
            try
            {
                var amounts = m.Lines.ToDictionary(l => comps[l.ComponentId], l => l.Amount); var (te, td, net) = SalaryCalculator.Totals(amounts);
                if (net < 0) throw new InvalidOperationException("negative net");
                files.Add(($"SeerooPaySlip-{Compact(m.FullNameSnapshot)}-{FinancialYearCalc.Mon3(m.PeriodMonth)}-{m.PeriodYear}.pdf",
                    pdf.Build(new PayslipData(company, opt.CompanyAddress, m.FullNameSnapshot, m.DesignationSnapshot, m.PeriodMonth, m.PeriodYear, amounts, te, td, net, AmountInWords.Convert(net), me.FullName, me.Designation, signature, seal, emp.EmployeeCode))));
            }
            catch (Exception) { throw new AppException(500, $"The payslip for {FinancialYearCalc.MonthName(m.PeriodMonth)} {m.PeriodYear} could not be created. Nothing was generated."); }
        }
        var now = clock.UtcNow;
        foreach (var m in months) { m.IsGenerated = true; m.IsCancelled = false; m.GeneratedAt = now; m.GeneratedByUserId = me.UserId; m.RowVersion++; }
        log.Add(ctx, LogActions.Generated, emp.EmployeeCode, emp.FullName, tried, details: $"{string.Join(", ", files.Select(f => f.Name))}; signature of {me.FullName}");
        await db.SaveChangesAsync();

        if (files.Count == 1) return new(files[0].Bytes, "application/pdf", files[0].Name);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true)) foreach (var f in files) { var en = zip.CreateEntry(f.Name); await using var s = en.Open(); await s.WriteAsync(f.Bytes); }
        int y1 = months.Min(m => m.PeriodYear), y2 = months.Max(m => m.PeriodYear);
        return new(ms.ToArray(), "application/zip", $"SeerooPaySlip-{Compact(months[0].FullNameSnapshot)}-{(y1 == y2 ? y1.ToString() : $"{y1}-{y2}")}.zip");
    }

    /// <summary>PIN: five wrong PINs by one user lock Generate and Download for that user for 15 minutes.</summary>
    async Task CheckPinAsync(User me, Employee emp, string tried, string? pin, RequestContext ctx)
    {
        if (me.PinLockedUntil > clock.UtcNow) throw new AppException(423, "Generate is locked for 15 minutes after too many wrong PINs.");
        if (!await settings.IsPinSetAsync()) throw new AppException(400, "No PIN has been set yet. Ask the administrator to set it in Settings.");
        if (!await settings.VerifyPinAsync(pin))
        {
            me.PinFailedCount++; var locked = me.PinFailedCount >= 5; if (locked) { me.PinLockedUntil = clock.UtcNow.AddMinutes(15); me.PinFailedCount = 0; }
            log.Add(ctx, LogActions.PinFailed, emp.EmployeeCode, emp.FullName, tried, details: locked ? "Generate locked for 15 minutes" : null); await db.SaveChangesAsync();
            throw new AppException(403, "PIN is incorrect.");   // the lock applies from the next try (VAL-07)
        }
        me.PinFailedCount = 0; me.PinLockedUntil = null;
    }

    /// <summary>Downloads the PDF of months that are already generated again, after the PIN. It is rebuilt from the saved figures and carries the signature of the user who generated it.</summary>
    public async Task<FileResult> DownloadAsync(GenerateRequest r, RequestContext ctx)
    {
        var ids = (r.SalaryMonthIds ?? new()).Distinct().ToList();
        if (ids.Count == 0) throw new AppException(400, "Pick at least one month.");
        var me = await db.Users.FirstAsync(u => u.UserId == ctx.UserId);
        var months = await db.SalaryMonths.Include(m => m.Lines).Include(m => m.Employee).Where(m => ids.Contains(m.SalaryMonthId) && m.EmployeeId == r.EmployeeId).OrderBy(m => m.PeriodYear * 12 + m.PeriodMonth).ToListAsync();
        if (months.Count != ids.Count) throw new AppException(404, "Month not found.");
        var emp = months[0].Employee!; var tried = string.Join(", ", months.Select(m => $"{FinancialYearCalc.Mon3(m.PeriodMonth)}{m.PeriodYear}"));
        await CheckPinAsync(me, emp, tried, r.Pin, ctx);

        foreach (var m in months) if (!m.IsGenerated) throw new AppException(400, $"Payslip for {FinancialYearCalc.MonthName(m.PeriodMonth)} {m.PeriodYear} is not generated yet.");
        var comps = await db.SalaryComponents.AsNoTracking().ToDictionaryAsync(c => c.ComponentId, c => c.Code);
        var seal = await settings.LoadSealAsync();
        var company = (await settings.GetGeneralAsync()).CompanyName;
        var signers = new Dictionary<int, User?>();
        var files = new List<(string Name, byte[] Bytes)>();
        foreach (var m in months)
        {
            try
            {
                var uid = m.GeneratedByUserId ?? me.UserId;
                if (!signers.TryGetValue(uid, out var by)) signers[uid] = by = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == uid);
                by ??= me;
                var signature = await sigs.LoadAsync(by.SignatureFile);
                var amounts = m.Lines.ToDictionary(l => comps[l.ComponentId], l => l.Amount); var (te, td, net) = SalaryCalculator.Totals(amounts);
                files.Add(($"SeerooPaySlip-{Compact(m.FullNameSnapshot)}-{FinancialYearCalc.Mon3(m.PeriodMonth)}-{m.PeriodYear}.pdf",
                    pdf.Build(new PayslipData(company, opt.CompanyAddress, m.FullNameSnapshot, m.DesignationSnapshot, m.PeriodMonth, m.PeriodYear, amounts, te, td, net, AmountInWords.Convert(net), by.FullName, by.Designation, signature, seal, emp.EmployeeCode))));
            }
            catch (Exception) { throw new AppException(500, $"The payslip for {FinancialYearCalc.MonthName(m.PeriodMonth)} {m.PeriodYear} could not be created."); }
        }
        log.Add(ctx, LogActions.Downloaded, emp.EmployeeCode, emp.FullName, tried, details: string.Join(", ", files.Select(f => f.Name)));
        await db.SaveChangesAsync();

        if (files.Count == 1) return new(files[0].Bytes, "application/pdf", files[0].Name);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true)) foreach (var f in files) { var en = zip.CreateEntry(f.Name); await using var s = en.Open(); await s.WriteAsync(f.Bytes); }
        int y1 = months.Min(m => m.PeriodYear), y2 = months.Max(m => m.PeriodYear);
        return new(ms.ToArray(), "application/zip", $"SeerooPaySlip-{Compact(months[0].FullNameSnapshot)}-{(y1 == y2 ? y1.ToString() : $"{y1}-{y2}")}.zip");
    }

    static string Compact(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray());

    /// <summary>
    /// The Administrator cancels a generated payslip (7 December 2026): the month goes back to "not generated, open for generation" and is marked cancelled,
    /// so only an Administrator can edit it until it is generated again. The log says "Administrator cancelled this payslip".
    /// </summary>
    public async Task CancelAsync(int salaryMonthId, string? reason, RequestContext ctx)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new AppException(400, "Give a reason for cancelling the payslip.");
        var m = await db.SalaryMonths.Include(x => x.Employee).FirstOrDefaultAsync(x => x.SalaryMonthId == salaryMonthId) ?? throw new AppException(404, "Month not found.");
        if (!m.IsGenerated) throw new AppException(400, "This month is not generated.");
        m.IsGenerated = false; m.IsCancelled = true; m.GeneratedAt = null; m.GeneratedByUserId = null; m.RowVersion++;
        log.Add(ctx, LogActions.Cancelled, m.Employee!.EmployeeCode, m.Employee.FullName, $"{FinancialYearCalc.Mon3(m.PeriodMonth)}{m.PeriodYear}", details: $"Administrator cancelled this payslip. Reason: {reason.Trim()}");
        await db.SaveChangesAsync();
    }
}
