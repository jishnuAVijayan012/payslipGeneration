using System.Globalization;

namespace Payslip.Domain;

public record ComponentDef(string Code, string ExcelHeader, string DisplayName, string Side, string PayslipLabel, int SortOrder)
{
    public bool IsEarning => Side == "Earning";
}

/// <summary>
/// Password that opens a generated payslip PDF (decided in the call of 7 December 2026): the first 3 letters of the employee's name
/// followed by the employee code, all in capitals, e.g. "Priya Nair" with code "EMP001" gives PRIEMP001.
/// Only letters count for the name (spaces, dots and digits are skipped); a shorter name uses all its letters.
/// </summary>
public static class PayslipPassword
{
    public const int NameLetters = 3;   // also in the web app: PDF_NAME_LETTERS

    public static string For(string? employeeName, string? employeeCode)
    {
        var letters = new string((employeeName ?? "").Where(char.IsLetter).Take(NameLetters).ToArray());
        return (letters + (employeeCode ?? "").Trim()).ToUpperInvariant().Replace(" ", "");
    }
}

/// <summary>Reference data loaded by the first migration (spec section 6) and used by every layer.</summary>
public static class Reference
{
    public static readonly ComponentDef[] Components =
    {
        new("BASIC_DA","BASIC & DA","Basic Salary & DA","Earning","Basic Salary & DA",1),
        new("HRA","HRA","HRA","Earning","HRA",2),
        new("TA","TA","Transport Allowance","Earning","Transport Allowance",3),
        new("MA","MA","Medical Allowance","Earning","Medical Allowance",4),
        new("CEA","CEA","Children Education Allowance","Earning","Children Education Allowance",5),
        new("CBA","CBA","Children Boarding Allowance","Earning","Children Boarding Allowance",6),
        new("PA","PA","Project Allowance","Earning","Project Allowance",7),
        new("OA","OA","Other Allowances","Earning","Other Allowances",8),
        new("PF","PF","E.Provident Fund","Deduction","E.Provident Fund",9),
        new("ESI","ESI","ESI","Deduction","ESI",10),
        new("PTAX","PTAX","Professional Tax","Deduction","Professional Tax",11),
        new("TDS","TDS","TDS","Deduction","TDS",12),
        new("MESS","MESS BILL","Mess Bill","Deduction","Mess Bill",13),
        new("LOAN","LOAN","Loan","Deduction","Loan",14),
        new("ADVANCE","ADVANCE","Advance","Deduction","Advance",15),
        new("MDED","MDED","Misc. Deduction","Deduction","Misc. Deduction",16),
    };
    public static IEnumerable<ComponentDef> Earnings => Components.Where(c => c.IsEarning);
    public static IEnumerable<ComponentDef> Deductions => Components.Where(c => !c.IsEarning);
    public static ComponentDef? ByCode(string code) => Components.FirstOrDefault(c => c.Code == code);
}

public static class SalaryCalculator
{
    public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>Totals from component amounts keyed by component code. Missing components count as 0.</summary>
    public static (decimal Earnings, decimal Deductions, decimal Net) Totals(IReadOnlyDictionary<string, decimal> amounts)
    {
        decimal e = 0, d = 0;
        foreach (var c in Reference.Components)
        {
            amounts.TryGetValue(c.Code, out var v);
            if (c.IsEarning) e += v; else d += v;
        }
        e = Round(e); d = Round(d);
        return (e, d, Round(e - d));
    }

    public static bool HasAtMostTwoDecimals(decimal v) => decimal.Round(v, 2) == v;
}

public static class FinancialYearCalc
{
    /// <summary>April–December belong to the year starting that April; January–March to the year that started the previous April.</summary>
    public static string Label(int year, int month)
    {
        int start = month >= 4 ? year : year - 1;
        return $"{start}-{(start + 1) % 100:00}";
    }
    public static (DateOnly Start, DateOnly End) Range(string label)
    {
        int s = int.Parse(label[..4]);
        return (new DateOnly(s, 4, 1), new DateOnly(s + 1, 3, 31));
    }
    /// <summary>Calendar year of a month within a financial year label.</summary>
    public static int YearOf(string label, int month) { int s = int.Parse(label[..4]); return month >= 4 ? s : s + 1; }
    public static readonly int[] MonthOrder = { 4, 5, 6, 7, 8, 9, 10, 11, 12, 1, 2, 3 };
    public static readonly string[] MonthNames = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };
    public static string MonthName(int m) => MonthNames[m - 1];
    public static string Mon3(int m) => MonthNames[m - 1][..3].ToUpperInvariant();
}

/// <summary>Net salary in English words, Indian grouping (thousand, lakh, crore), e.g. "One Lakh Eight Thousand Seven Hundred and Nine Only".</summary>
public static class AmountInWords
{
    static readonly string[] Ones = { "", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen" };
    static readonly string[] Tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };
    static string Two(int n) => n < 20 ? Ones[n] : Tens[n / 10] + (n % 10 > 0 ? "-" + Ones[n % 10] : "");
    static string Three(int n) => n >= 100 ? Ones[n / 100] + " Hundred" + (n % 100 > 0 ? " and " + Two(n % 100) : "") : Two(n);

    // crore is the largest unit, so a bigger count of crores is itself written in words ("One Lakh Crore")
    static string Words(long n)
    {
        var groups = new List<(long Value, string Name)> { (n / 1_00_00_000, "Crore"), (n / 1_00_000 % 100, "Lakh"), (n / 1000 % 100, "Thousand"), (n % 1000, "") };
        groups.RemoveAll(x => x.Value == 0);
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < groups.Count; i++)
        {
            var (v, name) = groups[i];
            if (sb.Length > 0) sb.Append(i == groups.Count - 1 && v < 100 ? " and " : " ");   // "One Thousand and One"
            sb.Append(v >= 1000 ? Words(v) : Three((int)v)); if (name.Length > 0) sb.Append(' ').Append(name);
        }
        return sb.ToString();
    }

    public static string Convert(decimal amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        long total = (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);
        long rupees = total / 100; int paise = (int)(total % 100);
        if (rupees == 0 && paise == 0) return "Zero Only";
        var sb = new System.Text.StringBuilder(Words(rupees));
        if (paise > 0) sb.Append(sb.Length > 0 ? " and " : "").Append(Two(paise)).Append(" Paise");
        return sb.Append(" Only").ToString();
    }
}
