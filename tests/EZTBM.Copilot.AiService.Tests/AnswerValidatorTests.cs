using System.Collections.Generic;
using Xunit;
using EZTBM.Copilot.AiService.Orchestration;

namespace EZTBM.Copilot.AiService.Tests
{

/// <summary>
/// Added after live production testing surfaced real false-positive bugs -- every single
/// hand-run test against the live app flagged a "hallucination" warning on answers that were
/// actually correct. These tests pin the two concrete bugs found and fixed so they can't
/// silently regress: decimal-vs-string comparison, and digits glued onto identifiers.
/// </summary>
public class AnswerValidatorTests
{
    [Fact]
    public void Validate_DollarAmountWithTrailingDotZeroInToolResult_MatchesCommaFormattedProse()
    {
        // This is the exact real-world shape: Newtonsoft serializes a whole-dollar decimal as
        // "4181667.0", the model writes "$4,181,667" in prose -- these must be recognized as
        // the same number.
        var toolResults = new List<string> { "{\"total\":4181667.0}" };
        var warning = AnswerValidator.Validate("The total was $4,181,667.", toolResults);
        Assert.Null(warning);
    }

    [Fact]
    public void Validate_NumberGluedToIdentifier_IsNotTreatedAsAClaimedValue()
    {
        // "CC300" must never extract "300" as if it were a data value the answer is claiming --
        // it's part of a cost center code, not a number from a tool result.
        var toolResults = new List<string> { "{\"total\":500.0}" };
        var warning = AnswerValidator.Validate("CC300's total was $500.", toolResults);
        Assert.Null(warning);
    }

    [Fact]
    public void Validate_PercentageWithDifferentDecimalFormatting_StillMatchesByValue()
    {
        var toolResults = new List<string> { "{\"share_of_total\":18.2}" };
        var warning = AnswerValidator.Validate("That's about 18.2% of the total.", toolResults);
        Assert.Null(warning);
    }

    [Fact]
    public void Validate_AbbreviatedMillionsFigure_MatchesTheFullValueWithinTolerance()
    {
        // The model routinely abbreviates for readability ("$1.52M" for $1,523,445) -- this is
        // legitimate rounding, not a hallucination, and must not be flagged.
        var toolResults = new List<string> { "{\"amount\":1523445.0}" };
        var warning = AnswerValidator.Validate("Hardware Expense was $1.52M of the total.", toolResults);
        Assert.Null(warning);
    }

    [Fact]
    public void Validate_GenuinelyInventedNumber_IsStillFlagged()
    {
        // The fix must not become so lenient it stops catching a real hallucination.
        var toolResults = new List<string> { "{\"total\":500.0}" };
        var warning = AnswerValidator.Validate("The total was $999,999.", toolResults);
        Assert.NotNull(warning);
        Assert.Contains("999,999", warning);
    }

    [Fact]
    public void Validate_NullOrEmptyAnswer_ReturnsNull()
    {
        Assert.Null(AnswerValidator.Validate(null, new List<string>()));
        Assert.Null(AnswerValidator.Validate("", new List<string>()));
    }
}
}
