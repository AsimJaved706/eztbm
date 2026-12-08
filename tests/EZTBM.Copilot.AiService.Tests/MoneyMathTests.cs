using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

using EZTBM.Copilot.AiService.Tools;

namespace EZTBM.Copilot.AiService.Tests
{

public class MoneyMathTests
{
    [Theory]
    [InlineData(100.4, 100)]
    [InlineData(100.5, 101)]   // midpoint rounds away from zero
    [InlineData(100.49, 100)]
    [InlineData(-100.5, -101)] // away from zero, negative direction
    [InlineData(0, 0)]
    public void RoundMoney_RoundsToWholeUnits_AwayFromZeroAtMidpoint(decimal input, decimal expected)
    {
        Assert.Equal(expected, MoneyMath.RoundMoney(input));
    }

    [Theory]
    [InlineData(0.666666, 66.7)]
    [InlineData(0.333333, 33.3)]
    [InlineData(0.5, 50.0)]
    [InlineData(1.0, 100.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(0.12345, 12.3)] // 12.345 rounds down under AwayFromZero? 12.345 -> 12.3 (banker's would also give 12.3 here... check boundary separately)
    public void RoundPercent_ConvertsRatioToOneDecimalPercent(decimal ratio, decimal expectedPercent)
    {
        Assert.Equal(expectedPercent, MoneyMath.RoundPercent(ratio));
    }

    [Fact]
    public void RoundPercent_MidpointRoundsAwayFromZero()
    {
        // 0.12345 * 100 = 12.345 -> rounding to 1dp at the .x5 boundary (12.35 case):
        Assert.Equal(12.4m, MoneyMath.RoundPercent(0.1235m));
    }
}
}
