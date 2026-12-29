using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payslip.Infrastructure.Persistence.Migrations
{
    /// <summary>28 December 2026: each generated payslip keeps its signatory, so later profile or signature changes do not alter it.</summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261228100000_AddPayslipSignerSnapshot")]
    public partial class AddPayslipSignerSnapshot : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(name: "SignerName", table: "SalaryMonths", type: "varchar(150)", maxLength: 150, nullable: true);
            migrationBuilder.AddColumn<string>(name: "SignerDesignation", table: "SalaryMonths", type: "varchar(150)", maxLength: 150, nullable: true);
            migrationBuilder.AddColumn<string>(name: "SignerSignatureFile", table: "SalaryMonths", type: "varchar(100)", maxLength: 100, nullable: true);
            // payslips generated before this change: keep the signatory they show today
            migrationBuilder.Sql("UPDATE SalaryMonths m JOIN Users u ON u.UserId = m.GeneratedByUserId SET m.SignerName = u.FullName, m.SignerDesignation = u.Designation, m.SignerSignatureFile = u.SignatureFile WHERE m.IsGenerated = 1;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "SignerName", table: "SalaryMonths");
            migrationBuilder.DropColumn(name: "SignerDesignation", table: "SalaryMonths");
            migrationBuilder.DropColumn(name: "SignerSignatureFile", table: "SalaryMonths");
        }
    }
}
