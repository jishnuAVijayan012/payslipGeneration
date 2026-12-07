using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Payslip.Domain;

namespace Payslip.Application;

/// <summary>Data access port implemented by the EF Core context in Infrastructure.</summary>
public interface IDb
{
    DbSet<User> Users { get; }
    DbSet<PasswordReset> PasswordResets { get; }
    DbSet<AppSetting> AppSettings { get; }
    DbSet<ImportBatch> ImportBatches { get; }
    DbSet<Employee> Employees { get; }
    DbSet<FinancialYear> FinancialYears { get; }
    DbSet<SalaryComponent> SalaryComponents { get; }
    DbSet<SalaryMonth> SalaryMonths { get; }
    DbSet<SalaryLine> SalaryLines { get; }
    DbSet<ActivityLogEntry> ActivityLog { get; }
    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IPasswordHasher { string Hash(string secret); bool Verify(string hash, string secret); }
public interface ISecretProtector { string Encrypt(string plain); string Decrypt(string cipher); string KeyedHash(string value); }
public interface IClock { DateTime UtcNow { get; } }
public interface IEmailSender
{
    Task SendAsync(SmtpSettings s, string to, string subject, string body, CancellationToken ct = default);
    /// <summary>HTML mail with a plain-text alternative; the optional logo is embedded and referenced in the HTML as cid:logo.</summary>
    Task SendHtmlAsync(SmtpSettings s, string to, string subject, string text, string html, byte[]? logoJpg, CancellationToken ct = default);
}
public interface ISignatureStore
{
    /// <summary>Validates by content (PNG/JPG, ≤1 MB, ≤1000×400), re-encodes and stores under a generated name. Returns the stored file name.</summary>
    /// <param name="label">Used in the error texts: "signature" or "company seal".</param>
    Task<string> SaveAsync(Stream image, string? previousFile, CancellationToken ct = default, string label = "signature", int maxWidth = 1000, int maxHeight = 400);
    Task<byte[]?> LoadAsync(string? file, CancellationToken ct = default);
    /// <summary>Deletes a stored image (used when the company seal is removed). A missing file is ignored.</summary>
    void Delete(string? file);
}
public interface IWorkbookReader { RawWorkbook Read(Stream xlsx); }
public interface IPdfWriter { byte[] Build(PayslipData data); }

public record SmtpSettings(string Host, int Port, bool Secure, string User, string Password, string Sender);
public record RawRow(int RowNumber, object?[] Cells);
public record RawSheet(string Name, List<string> Headers, List<RawRow> Rows, bool TooManyRows);
public record RawWorkbook(List<RawSheet> Sheets);

public record PayslipData(string CompanyName, string CompanyAddress, string EmployeeName, string Designation, int Month, int Year,
    IReadOnlyDictionary<string, decimal> Amounts, decimal TotalEarnings, decimal TotalDeductions, decimal Net, string NetInWords,
    string SignerName, string SignerDesignation, byte[]? Signature, byte[]? Seal = null, string EmployeeCode = "");

public class PayslipOptions
{
    public string CompanyName { get; set; } = "SEEROO IT SOLUTIONS Pvt. Ltd.";
    public string CompanyAddress { get; set; } = "Santhigiri Campus, NAD Road, Kalamassery, Cochin – 683503";
}

/// <summary>Who is calling: filled by the API from the session, used for the activity log.</summary>
public record RequestContext(int? UserId, string Email, string SessionId, string? Ip, string? Role)
{
    public static RequestContext System => new(null, "system", "", null, null);
}

public class AppException : Exception
{
    public int Status { get; }
    public List<Message> Messages { get; }
    public string? Code { get; }
    public AppException(int status, string message, List<Message>? messages = null, string? code = null) : base(message) { Status = status; Messages = messages ?? new(); Code = code; }
}

public record Message(string Level, string Text);
