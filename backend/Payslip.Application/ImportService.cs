using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Payslip.Domain;

namespace Payslip.Application;

/// <summary>Excel import (spec section 7): validate every sheet first, then insert only rows not stored yet, all in one transaction.</summary>
public class ImportService
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int MaxSheets = 12, MaxRows = 1000;
    readonly IDb db; readonly IWorkbookReader reader; readonly IClock clock; readonly ActivityLogService log;
    public ImportService(IDb db, IWorkbookReader r, IClock c, ActivityLogService l) { this.db = db; reader = r; clock = c; log = l; }

    static string Norm(string? s) => Regex.Replace((s ?? "").Trim(), @"\s+", " ").ToUpperInvariant();
    static readonly string[] Months3 = { "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" };

    record ParsedRow(int Row, string Code, string Name, string Designation, Dictionary<string, decimal> Amounts);
    record ParsedSheet(string Name, int Year, int Month, List<ParsedRow> Rows);

    public async Task<ImportResult> ImportAsync(Stream file, string fileName, long length, RequestContext ctx)
    {
        var msgs = new List<Message>(); var skipped = new List<string>(); var parsed = new List<ParsedSheet>();
        void Err(string t) => msgs.Add(new("Error", t)); void Warn(string t) => msgs.Add(new("Warning", t)); void Info(string t) => msgs.Add(new("Info", t));

        // IMP-01
        if (!fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || length > MaxBytes || length == 0) { Err("Select a valid .xlsx workbook of at most 5 MB."); return await Refuse(ctx, fileName, msgs); }
        RawWorkbook wb;
        try { wb = reader.Read(file); } catch (AppException) { Err("Select a valid .xlsx workbook of at most 5 MB."); return await Refuse(ctx, fileName, msgs); }
        catch (Exception) { Err("Select a valid .xlsx workbook of at most 5 MB."); return await Refuse(ctx, fileName, msgs); }
        if (wb.Sheets.Count > MaxSheets) { Err($"The workbook has {wb.Sheets.Count} sheets; the limit is {MaxSheets}."); return await Refuse(ctx, fileName, msgs); }

        var required = new List<string> { "EMPLOYEE CODE", "FULL NAME", "DESIGNATION" }; required.AddRange(Reference.Components.Select(c => c.ExcelHeader));
        var known = new HashSet<string>(required) { "TOTAL SALARY", "TOTAL DEDUCTIONS" };
        var seenPeriods = new HashSet<(int, int)>();

        foreach (var sh in wb.Sheets)
        {
            // IMP-02
            var m = Regex.Match(sh.Name.Trim(), @"^([A-Za-z]{3})(\d{4})$");
            int mi = m.Success ? Array.IndexOf(Months3, m.Groups[1].Value.ToUpperInvariant()) : -1;
            if (!m.Success || mi < 0) { Err($"Sheet “{sh.Name}”: name must look like OCT2026."); continue; }
            int year = int.Parse(m.Groups[2].Value), month = mi + 1;
            if (!seenPeriods.Add((year, month))) { Err($"Sheet “{sh.Name}”: the month {sh.Name.ToUpperInvariant()} appears on more than one sheet."); continue; }
            var rows = sh.Rows.Where(r => r.Cells.Any(c => c != null && !(c is string s && string.IsNullOrWhiteSpace(s)))).ToList();
            // IMP-03
            if (rows.Count == 0) { skipped.Add(sh.Name); Info($"Sheet {sh.Name} has no data and was skipped."); continue; }
            // IMP-12
            if (sh.TooManyRows || rows.Count > MaxRows) { Err($"Sheet {sh.Name} has more than {MaxRows} rows; the limit is {MaxRows}."); continue; }
            var col = new Dictionary<string, int>();
            for (int i = 0; i < sh.Headers.Count; i++) { var h = Norm(sh.Headers[i]); if (h.Length == 0) continue; if (!col.ContainsKey(h)) col[h] = i; if (!known.Contains(h)) Warn($"Sheet {sh.Name}: column “{sh.Headers[i].Trim()}” is not recognised and was not imported."); }   // IMP-05
            var missing = required.Where(h => !col.ContainsKey(h)).ToList();
            if (missing.Count > 0) { foreach (var h in missing) Err($"Sheet {sh.Name}: column “{h}” is missing."); continue; }   // IMP-04

            var ps = new ParsedSheet(sh.Name.ToUpperInvariant(), year, month, new()); var codes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows)
            {
                string Text(string h) => col[h] < r.Cells.Length ? Convert.ToString(r.Cells[col[h]], CultureInfo.InvariantCulture)?.Trim() ?? "" : "";
                var code = Text("EMPLOYEE CODE"); var name = Text("FULL NAME"); var desig = Text("DESIGNATION"); bool bad = false;
                // IMP-06
                if (code.Length == 0) { Err($"Sheet {sh.Name} row {r.RowNumber}: Employee code is empty."); bad = true; }
                if (name.Length == 0) { Err($"Sheet {sh.Name} row {r.RowNumber}: Full name is empty."); bad = true; }
                if (desig.Length == 0) { Err($"Sheet {sh.Name} row {r.RowNumber}: Designation is empty."); bad = true; }
                // IMP-09
                if (code.Length > 0) { if (codes.TryGetValue(code, out var first)) { Err($"Rows {first} and {r.RowNumber}: duplicate code {code} in sheet {sh.Name}."); bad = true; } else codes[code] = r.RowNumber; }
                var amounts = new Dictionary<string, decimal>();
                foreach (var c in Reference.Components)
                {
                    var raw = col[c.ExcelHeader] < r.Cells.Length ? r.Cells[col[c.ExcelHeader]] : null;
                    if (raw == null || (raw is string rs && string.IsNullOrWhiteSpace(rs))) { amounts[c.Code] = 0; Warn($"Sheet {sh.Name} row {r.RowNumber}: column {c.ExcelHeader} is blank; 0 used."); continue; }   // IMP-08
                    decimal v;
                    if (raw is double d) v = (decimal)d;
                    else if (raw is decimal dd) v = dd;
                    else if (!decimal.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture)?.Trim().Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out v)) { Err($"Sheet {sh.Name} row {r.RowNumber}, column {c.ExcelHeader}: “{raw}” is not a number."); bad = true; continue; }   // IMP-07
                    v = Math.Round(v, 10);
                    if (v < 0 || !SalaryCalculator.HasAtMostTwoDecimals(v)) { Err($"Sheet {sh.Name} row {r.RowNumber}, column {c.ExcelHeader}: amount must be zero or more with at most 2 decimals."); bad = true; continue; }
                    amounts[c.Code] = v;
                }
                if (bad) continue;
                var (te, td, net) = SalaryCalculator.Totals(amounts);
                if (net < 0) { Err($"Sheet {sh.Name} row {r.RowNumber}: deductions exceed earnings."); continue; }   // IMP-11
                // IMP-10
                foreach (var (hdr, calc) in new[] { ("TOTAL SALARY", te), ("TOTAL DEDUCTIONS", td) })
                    if (col.TryGetValue(hdr, out var ci) && ci < r.Cells.Length && r.Cells[ci] is double tv && Math.Abs((decimal)tv - calc) > 0.004m)
                        Warn($"Sheet {sh.Name} row {r.RowNumber}: {hdr.ToLowerInvariant()} {tv:0.##} in the file, {calc:0.##} calculated; calculated value used.");
                ps.Rows.Add(new ParsedRow(r.RowNumber, code, name, desig, amounts));
            }
            parsed.Add(ps);
        }
        if (parsed.Count == 0 && !msgs.Any(m => m.Level == "Error")) Err("The workbook has no data to import.");
        if (msgs.Any(m => m.Level == "Error")) return await Refuse(ctx, fileName, msgs, wb.Sheets.Count - skipped.Count);

        // ---- insert only, in one transaction ----
        await using var tx = await db.Database.BeginTransactionAsync();
        var batch = new ImportBatch { FileName = Path.GetFileName(fileName), UploadedByUserId = ctx.UserId ?? 0, UploadedAt = clock.UtcNow, SheetsRead = parsed.Count, SheetsSkipped = skipped.Count };
        db.ImportBatches.Add(batch); await db.SaveChangesAsync();
        var emps = await db.Employees.ToDictionaryAsync(e => e.EmployeeCode, StringComparer.OrdinalIgnoreCase);
        var stored = (await db.SalaryMonths.Select(s => new { s.EmployeeId, s.PeriodYear, s.PeriodMonth }).ToListAsync()).Select(s => (s.EmployeeId, s.PeriodYear, s.PeriodMonth)).ToHashSet();
        var years = await db.FinancialYears.ToDictionaryAsync(y => y.Label);
        var comps = await db.SalaryComponents.ToDictionaryAsync(c => c.Code);
        int newEmps = 0, newMonths = 0, already = 0; var monthsWithNewRecords = new HashSet<(int, int)>(); var reads = new List<SheetRead>(); int skippedInfo = 0;
        foreach (var ps in parsed)
        {
            var label = FinancialYearCalc.Label(ps.Year, ps.Month);
            if (!years.TryGetValue(label, out var fy)) { var (s, e) = FinancialYearCalc.Range(label); fy = new FinancialYear { Label = label, StartDate = s, EndDate = e }; db.FinancialYears.Add(fy); years[label] = fy; await db.SaveChangesAsync(); }
            foreach (var r in ps.Rows)
            {
                var existed = emps.TryGetValue(r.Code, out var emp);
                if (existed && !string.Equals(emp!.FullName, r.Name, StringComparison.Ordinal)) Warn($"Row {r.Row}: {r.Code} is stored as {emp.FullName}, file says {r.Name}. The stored name is used.");   // IMP-14
                if (!existed) { emp = new Employee { EmployeeCode = r.Code, FullName = r.Name, Designation = r.Designation }; db.Employees.Add(emp); await db.SaveChangesAsync(); emps[r.Code] = emp; newEmps++; }
                if (stored.Contains((emp!.EmployeeId, ps.Year, ps.Month))) { already++; if (skippedInfo++ < 50) Info($"Row {r.Row} ({r.Code}, {ps.Name}) already exists and was not changed."); continue; }   // IMP-13
                var (te, td, net) = SalaryCalculator.Totals(r.Amounts);
                var sm = new SalaryMonth { EmployeeId = emp.EmployeeId, FinancialYearId = fy.FinancialYearId, PeriodYear = ps.Year, PeriodMonth = ps.Month, ImportBatchId = batch.ImportBatchId, FullNameSnapshot = emp.FullName, DesignationSnapshot = r.Designation, TotalEarnings = te, TotalDeductions = td, NetSalary = net };
                foreach (var c in Reference.Components) sm.Lines.Add(new SalaryLine { ComponentId = comps[c.Code].ComponentId, Amount = r.Amounts[c.Code] });
                db.SalaryMonths.Add(sm); stored.Add((emp.EmployeeId, ps.Year, ps.Month)); newMonths++; monthsWithNewRecords.Add((ps.Year, ps.Month));
            }
            reads.Add(new SheetRead(ps.Name, ps.Rows.Count));
            await db.SaveChangesAsync();
        }
        if (skippedInfo > 50) Info($"{skippedInfo - 50} more rows already existed and were not changed.");
        batch.EmployeesAdded = newEmps; batch.MonthsAdded = newMonths; batch.RowsAlreadyStored = already;
        // newMonths counts salary records (one per employee per month); the log shows the calendar months and the records separately
        log.Add(ctx, LogActions.Upload, details: $"{batch.FileName}: sheets read {parsed.Count}, empty sheets skipped {skipped.Count}; employees added {newEmps}; months added {monthsWithNewRecords.Count}; salary records added {newMonths}; records skipped (already exist) {already}; errors 0");
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return new ImportResult(true, reads, skipped, newEmps, newMonths, already, msgs);
    }

    async Task<ImportResult> Refuse(RequestContext ctx, string fileName, List<Message> msgs, int sheets = 0)
    {
        int errors = msgs.Count(m => m.Level == "Error");
        await log.WriteAsync(ctx, LogActions.Upload, details: $"{Path.GetFileName(fileName)}: refused, nothing stored; sheets read {sheets}; errors {errors}");
        throw new AppException(422, "The workbook was not imported. Nothing was stored.", msgs);
    }
}
