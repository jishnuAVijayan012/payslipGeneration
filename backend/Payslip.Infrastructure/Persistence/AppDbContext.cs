using Microsoft.EntityFrameworkCore;
using Payslip.Application;
using Payslip.Domain;

namespace Payslip.Infrastructure.Persistence;

public class AppDbContext : DbContext, IDb
{
    public AppDbContext(DbContextOptions<AppDbContext> o) : base(o) { }
    public DbSet<User> Users => Set<User>();
    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<FinancialYear> FinancialYears => Set<FinancialYear>();
    public DbSet<PayslipLine> PayslipLines => Set<PayslipLine>();
    public DbSet<SalaryComponent> SalaryComponents => Set<SalaryComponent>();
    public DbSet<SalaryMonth> SalaryMonths => Set<SalaryMonth>();
    public DbSet<SalaryLine> SalaryLines => Set<SalaryLine>();
    public DbSet<ActivityLogEntry> ActivityLog => Set<ActivityLogEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.HasKey(x => x.UserId); e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(255); e.Property(x => x.FullName).HasMaxLength(150); e.Property(x => x.Designation).HasMaxLength(150);
            e.Property(x => x.Role).HasMaxLength(20); e.Property(x => x.PasswordHash).HasMaxLength(512); e.Property(x => x.SignatureFile).HasMaxLength(100);
        });
        b.Entity<PasswordReset>(e => { e.HasKey(x => x.ResetId); e.HasIndex(x => x.UserId); e.Property(x => x.OtpHash).HasMaxLength(128); e.Property(x => x.ResetTokenHash).HasMaxLength(128); });
        b.Entity<AppSetting>(e => { e.HasKey(x => x.Key); e.Property(x => x.Key).HasMaxLength(100); e.Property(x => x.Value).HasMaxLength(4000); });
        b.Entity<ImportBatch>(e => { e.HasKey(x => x.ImportBatchId); e.Property(x => x.FileName).HasMaxLength(260); });
        b.Entity<Employee>(e => { e.HasKey(x => x.EmployeeId); e.HasIndex(x => x.EmployeeCode).IsUnique(); e.Property(x => x.EmployeeCode).HasMaxLength(30); e.Property(x => x.FullName).HasMaxLength(150); e.Property(x => x.Designation).HasMaxLength(150); });
        b.Entity<FinancialYear>(e => { e.HasKey(x => x.FinancialYearId); e.HasIndex(x => x.Label).IsUnique(); e.Property(x => x.Label).HasMaxLength(10); });
        b.Entity<PayslipLine>(e => { e.HasKey(x => x.PayslipLineId); e.HasIndex(x => x.LineCode).IsUnique(); e.Property(x => x.LineCode).HasMaxLength(20); e.Property(x => x.Label).HasMaxLength(60); e.Property(x => x.Side).HasMaxLength(10); });
        b.Entity<SalaryComponent>(e => { e.HasKey(x => x.ComponentId); e.HasIndex(x => x.Code).IsUnique(); e.Property(x => x.Code).HasMaxLength(20); e.Property(x => x.ExcelHeader).HasMaxLength(60); e.Property(x => x.DisplayName).HasMaxLength(60); e.Property(x => x.Side).HasMaxLength(10); });
        b.Entity<SalaryMonth>(e =>
        {
            e.HasKey(x => x.SalaryMonthId); e.HasIndex(x => new { x.EmployeeId, x.PeriodYear, x.PeriodMonth }).IsUnique();
            e.Property(x => x.FullNameSnapshot).HasMaxLength(150); e.Property(x => x.DesignationSnapshot).HasMaxLength(150);
            e.Property(x => x.SignerName).HasMaxLength(150); e.Property(x => x.SignerDesignation).HasMaxLength(150); e.Property(x => x.SignerSignatureFile).HasMaxLength(100);
            e.Property(x => x.TotalEarnings).HasPrecision(12, 2); e.Property(x => x.TotalDeductions).HasPrecision(12, 2); e.Property(x => x.NetSalary).HasPrecision(12, 2);
            e.Property(x => x.RowVersion).IsConcurrencyToken();
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.FinancialYear).WithMany().HasForeignKey(x => x.FinancialYearId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.SalaryMonthId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SalaryLine>(e => { e.HasKey(x => x.SalaryLineId); e.HasIndex(x => new { x.SalaryMonthId, x.ComponentId }).IsUnique(); e.Property(x => x.Amount).HasPrecision(12, 2); });
        b.Entity<ActivityLogEntry>(e =>
        {
            e.ToTable("ActivityLog"); e.HasKey(x => x.LogId); e.HasIndex(x => x.At); e.HasIndex(x => x.UserId);
            e.Property(x => x.UserEmailSnapshot).HasMaxLength(255); e.Property(x => x.SessionId).HasMaxLength(64); e.Property(x => x.Action).HasMaxLength(40);
            e.Property(x => x.EmployeeCode).HasMaxLength(30); e.Property(x => x.EmployeeName).HasMaxLength(150); e.Property(x => x.PeriodMonth).HasMaxLength(60); e.Property(x => x.FieldName).HasMaxLength(100);
            e.Property(x => x.OldValue).HasMaxLength(100); e.Property(x => x.NewValue).HasMaxLength(100); e.Property(x => x.Details).HasMaxLength(2000); e.Property(x => x.IpAddress).HasMaxLength(64);
        });

        // reference data (spec section 6): loaded by the first migration
        b.Entity<PayslipLine>().HasData(Reference.Components.Select(c => new PayslipLine { PayslipLineId = c.SortOrder, LineCode = c.Code, Label = c.PayslipLabel, Side = c.Side, SortOrder = c.SortOrder }));
        b.Entity<SalaryComponent>().HasData(Reference.Components.Select(c => new SalaryComponent { ComponentId = c.SortOrder, Code = c.Code, ExcelHeader = c.ExcelHeader, DisplayName = c.DisplayName, Side = c.Side, PayslipLineId = c.SortOrder, SortOrder = c.SortOrder }));
    }
}
