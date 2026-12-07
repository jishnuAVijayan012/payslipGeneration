using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payslip.Infrastructure.Persistence.Migrations
{
    /// <summary>7 December 2026: an Administrator can cancel a generated payslip; the month is then marked cancelled until it is generated again.</summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261207100000_AddSalaryMonthCancelled")]
    public partial class AddSalaryMonthCancelled : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsCancelled",
                table: "SalaryMonths",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsCancelled",
                table: "SalaryMonths");
        }
    }
}
