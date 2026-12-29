using Payslip.Domain;
using Xunit;

namespace Payslip.Tests;

public class DomainTests
{
    [Theory]
    [InlineData("91290", "Ninety-One Thousand Two Hundred and Ninety Only")]
    [InlineData("99999", "Ninety-Nine Thousand Nine Hundred and Ninety-Nine Only")]
    [InlineData("100000", "One Lakh Only")]
    [InlineData("100001", "One Lakh and One Only")]
    [InlineData("108709", "One Lakh Eight Thousand Seven Hundred and Nine Only")]
    [InlineData("114956", "One Lakh Fourteen Thousand Nine Hundred and Fifty-Six Only")]
    [InlineData("9999999", "Ninety-Nine Lakh Ninety-Nine Thousand Nine Hundred and Ninety-Nine Only")]
    [InlineData("10000000", "One Crore Only")]
    [InlineData("12345678", "One Crore Twenty-Three Lakh Forty-Five Thousand Six Hundred and Seventy-Eight Only")]
    [InlineData("1000000000", "One Hundred Crore Only")]
    [InlineData("1000000000000", "One Lakh Crore Only")]
    [InlineData("1000", "One Thousand Only")]
    [InlineData("1001", "One Thousand and One Only")]
    [InlineData("90", "Ninety Only")]
    [InlineData("5", "Five Only")]
    [InlineData("0", "Zero Only")]
    [InlineData("1250.50", "One Thousand Two Hundred and Fifty and Fifty Paise Only")]
    [InlineData("1000000", "Ten Lakh Only")]
    public void AmountInWordsCases(string amount, string words) => Assert.Equal(words, AmountInWords.Convert(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Calculator_SumsAndNeverNegativeByRoundingRule()
    {
        var a = Reference.Components.ToDictionary(c => c.Code, _ => 0m);
        a["BASIC_DA"] = 100000m; a["PF"] = 8710m;
        var (e, d, n) = SalaryCalculator.Totals(a);
        Assert.Equal(100000m, e); Assert.Equal(8710m, d); Assert.Equal(91290m, n);
    }

    [Fact] public void Rounding_AwayFromZero() => Assert.Equal(0.13m, SalaryCalculator.Round(0.125m));
    [Fact] public void SixteenComponents() => Assert.Equal(16, Reference.Components.Length);

    [Theory]
    [InlineData(2026, 4, "2026-27")] [InlineData(2026, 12, "2026-27")] [InlineData(2027, 1, "2026-27")] [InlineData(2027, 3, "2026-27")] [InlineData(2027, 4, "2027-28")]
    public void FinancialYear(int y, int m, string label) => Assert.Equal(label, FinancialYearCalc.Label(y, m));
}
