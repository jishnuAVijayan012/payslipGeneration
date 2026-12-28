namespace Payslip.Domain;

public static class Roles
{
    public const string Admin = "Admin", HR = "HR", Accountant = "Accountant";
    public static readonly string[] All = { Admin, HR, Accountant };
}

public class User
{
    public int UserId { get; set; }
    public string Email { get; set; } = "";              // unique, lower case
    public string FullName { get; set; } = "";
    public string Designation { get; set; } = "";
    public string Role { get; set; } = Roles.HR;
    public string PasswordHash { get; set; } = "";
    public string? SignatureFile { get; set; }
    // Profile details shown in Users and Profile (informational)
    public string? Username { get; set; }                 // optional sign-in name (lower case)
    public string Permissions { get; set; } = "upload,generate,view,download";   // checked on every call (Administrators have all)
    public string? EmployeeCode { get; set; }
    public string? Mobile { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? City { get; set; }
    public string? Department { get; set; }
    public DateOnly? DateOfJoining { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockedUntil { get; set; }
    // Generate-PIN throttle (5 wrong PINs lock Generate for this user for 15 minutes)
    public int PinFailedCount { get; set; }
    public DateTime? PinLockedUntil { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class PasswordReset
{
    public int ResetId { get; set; }
    public int UserId { get; set; }
    public string OtpHash { get; set; } = "";            // keyed hash, never the OTP
    public DateTime ExpiresAt { get; set; }
    public int AttemptCount { get; set; }
    public DateTime? UsedAt { get; set; }
    public string? ResetTokenHash { get; set; }          // issued after the OTP is verified
    public DateTime? VerifiedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AppSetting { public string Key { get; set; } = ""; public string Value { get; set; } = ""; }

public class ImportBatch
{
    public int ImportBatchId { get; set; }
    public string FileName { get; set; } = "";
    public int UploadedByUserId { get; set; }
    public DateTime UploadedAt { get; set; }
    public int SheetsRead { get; set; }
    public int SheetsSkipped { get; set; }
    public int EmployeesAdded { get; set; }
    public int MonthsAdded { get; set; }
    public int RowsAlreadyStored { get; set; }
}

public class Employee
{
    public int EmployeeId { get; set; }
    public string EmployeeCode { get; set; } = "";       // unique, e.g. SR0195
    public string FullName { get; set; } = "";
    public string Designation { get; set; } = "";
}

public class FinancialYear
{
    public int FinancialYearId { get; set; }
    public string Label { get; set; } = "";              // 2026-27
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
}

public class PayslipLine
{
    public int PayslipLineId { get; set; }
    public string LineCode { get; set; } = "";
    public string Label { get; set; } = "";
    public string Side { get; set; } = "Earning";
    public int SortOrder { get; set; }
}

public class SalaryComponent
{
    public int ComponentId { get; set; }
    public string Code { get; set; } = "";
    public string ExcelHeader { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Side { get; set; } = "Earning";
    public int PayslipLineId { get; set; }
    public int SortOrder { get; set; }
}

public class SalaryMonth
{
    public int SalaryMonthId { get; set; }
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public int FinancialYearId { get; set; }
    public FinancialYear? FinancialYear { get; set; }
    public int PeriodYear { get; set; }
    public int PeriodMonth { get; set; }
    public int ImportBatchId { get; set; }
    public string FullNameSnapshot { get; set; } = "";
    public string DesignationSnapshot { get; set; } = "";
    public decimal TotalEarnings { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal NetSalary { get; set; }
    public bool IsEdited { get; set; }
    public bool IsGenerated { get; set; }
    /// <summary>True after an Administrator cancelled a generated payslip; until it is generated again only an Administrator may edit the month.</summary>
    public bool IsCancelled { get; set; }
    public DateTime? GeneratedAt { get; set; }
    public int? GeneratedByUserId { get; set; }
    /// <summary>The signatory as at generation time. Downloads and the grid read only these, so a later profile or signature change never alters a generated payslip. Cleared on cancel.</summary>
    public string? SignerName { get; set; }
    public string? SignerDesignation { get; set; }
    public string? SignerSignatureFile { get; set; }
    public long RowVersion { get; set; } = 1;            // concurrency token, incremented on every change
    public List<SalaryLine> Lines { get; set; } = new();
}

public class SalaryLine
{
    public int SalaryLineId { get; set; }
    public int SalaryMonthId { get; set; }
    public int ComponentId { get; set; }
    public decimal Amount { get; set; }
}

public class ActivityLogEntry                              // rows are only ever inserted
{
    public long LogId { get; set; }
    public DateTime At { get; set; }
    public int? UserId { get; set; }
    public string UserEmailSnapshot { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string Action { get; set; } = "";
    public string? EmployeeCode { get; set; }
    public string? EmployeeName { get; set; }
    public string? PeriodMonth { get; set; }
    public string? FieldName { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
}

public static class LogActions
{
    public const string Login = "Login", LoginFailed = "Login failed", Logout = "Logout", SessionExpired = "Session expired",
        PasswordChanged = "Password changed", PasswordReset = "Password reset", ProfileUpdated = "Profile updated", SignatureUploaded = "Signature uploaded",
        Upload = "Upload", Edited = "Edited", PinFailed = "PIN failed", Generated = "Generated", Unlocked = "Unlocked",
        UserCreated = "User created", UserChanged = "User changed", UserActivated = "User activated", UserDeactivated = "User deactivated", UserDeleted = "User deleted",
        UserPasswordReset = "User password reset", PinChanged = "PIN changed", EmailSettingsChanged = "Email settings changed", SettingsChanged = "Settings changed",
        WelcomeMailSent = "Welcome email sent", WelcomeMailFailed = "Welcome email failed", Cancelled = "Payslip cancelled", Downloaded = "Downloaded";
    public static readonly string[] All = { Login, LoginFailed, Logout, SessionExpired, PasswordChanged, PasswordReset, ProfileUpdated, SignatureUploaded, Upload, Edited, PinFailed, Generated, Unlocked, UserCreated, UserChanged, UserActivated, UserDeactivated, UserDeleted, UserPasswordReset, PinChanged, EmailSettingsChanged, SettingsChanged, WelcomeMailSent, WelcomeMailFailed, Cancelled, Downloaded };
}
