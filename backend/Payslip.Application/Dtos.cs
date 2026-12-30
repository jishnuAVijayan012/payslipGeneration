using Payslip.Domain;

namespace Payslip.Application;

public record UserDto(int Id, string Email, string FullName, string Designation, string Role, bool IsActive, bool MustChangePassword, bool HasSignature,
    string? EmployeeCode = null, string? Mobile = null, string? DateOfBirth = null, string? City = null, string? Department = null, string? DateOfJoining = null,
    string? Username = null, string[]? Permissions = null, bool? WelcomeMailSent = null, bool? PasswordCreated = null)
{
    public static UserDto From(User u) => new(u.UserId, u.Email, u.FullName, u.Designation, u.Role, u.IsActive, u.MustChangePassword, !string.IsNullOrEmpty(u.SignatureFile),
        u.EmployeeCode, u.Mobile, u.DateOfBirth?.ToString("yyyy-MM-dd"), u.City, u.Department, u.DateOfJoining?.ToString("yyyy-MM-dd"),
        u.Username, u.Permissions.Split(',', StringSplitOptions.RemoveEmptyEntries));
}

public record LoginRequest(string? Email, string? Password);
public record ChangePasswordRequest(string? Current, string? New);
public record ForgotRequest(string? Email);
public record VerifyOtpRequest(string? Email, string? Otp);
public record ResetRequest(string? Email, string? ResetToken, string? Password);
public record CreateUserRequest(string? FullName, string? Email, string? Role, string? Designation, string? Password,
    string? EmployeeCode = null, string? Mobile = null, string? DateOfBirth = null, string? City = null, string? Department = null, string? DateOfJoining = null,
    string? Username = null, string[]? Permissions = null, bool? Active = null);
public record UpdateUserRequest(string? FullName, string? Role, string? Designation,
    string? EmployeeCode = null, string? Mobile = null, string? DateOfBirth = null, string? City = null, string? Department = null, string? DateOfJoining = null,
    string? Username = null, string[]? Permissions = null, string? Email = null);
public record UpdateProfileRequest(string? FullName, string? Designation, string? Mobile, string? Department, string? City, string? EmployeeCode = null, string? Email = null);
public record ActiveRequest(bool Active);
public record PinRequest(string? Pin, string? Confirm);
public record GeneralSettingsDto(string CompanyName, string PayslipPrefix, int PinLength, int SessionMinutes, bool RequirePinDownload = true, bool EmailPayslip = false);
public record EmailSettingsDto(string Host, int Port, bool Secure, string User, string Sender, bool HasPassword);
public record EmailSettingsRequest(string? Host, int Port, bool Secure, string? User, string? Password, string? Sender);
public record TestEmailRequest(string? To);
public record GenerateRequest(int EmployeeId, List<int>? SalaryMonthIds, string? Pin);
public record UnlockRequest(string? Reason);

public record SheetRead(string Name, int Employees);
public record ImportResult(bool Ok, List<SheetRead> SheetsRead, List<string> SheetsSkipped, int EmployeesAdded, int MonthsAdded, int RowsAlreadyStored, List<Message> Messages);

public record ComponentDto(string Code, string Label, string Side);
public record EmployeeItem(int Id, string Code, string Name, string Designation);
public record EmployeeHeader(int Id, string Code, string Name, string Designation);
public record Page<T>(List<T> Items, int Total, [property: System.Text.Json.Serialization.JsonPropertyName("page")] int PageNo, int PageSize);
public record MonthCol(int Month, int Year, string Label, int? Id, bool HasData, long RowVersion, bool IsGenerated, DateTime? GeneratedAt, string? GeneratedBy, bool IsEdited,
    Dictionary<string, decimal> Lines, decimal TotalEarnings, decimal TotalDeductions, decimal Net, bool IsCancelled = false,
    string? Name = null);   // the name printed on this month's payslip, which its PDF password is made from
public record MonthsResponse(EmployeeHeader Employee, string Year, List<ComponentDto> Components, List<MonthCol> Months);
public record MonthEdit(int Id, long RowVersion, Dictionary<string, decimal>? Lines);
public record SaveMonthsRequest(string? Year, List<MonthEdit>? Months);

public record LastUpload(string FileName, string UploadedBy, DateTime UploadedAt, int EmployeesAdded, int MonthsAdded);
public record DashboardData(LastUpload? LastUpload, int Employees, int Months);
public record DashboardDto(UserDto User, DashboardData Data);

public record LogItem(long Id, DateTime At, string User, string Action, string? EmployeeCode, string? EmployeeName, string? Period, string? Field, string? OldValue, string? NewValue, string? Details, string? Ip);
public record LogQuery(int? User, string? Action, string? Employee, DateTime? From, DateTime? To, int Page, int PageSize = 20);

public record FileResult(byte[] Bytes, string ContentType, string FileName);
