using FGScanner.Util;
using Xunit;

namespace FGScanner.Tests;

public class RackLocationRangeTests
{
    [Theory]
    [InlineData("R1-01", true)]
    [InlineData("R1-02", true)]
    [InlineData("R1-09", true)]
    [InlineData("R1-10", true)]
    [InlineData(" r1-05 ", true)]
    [InlineData("R1-00", false)]
    [InlineData("R1-11", false)]
    [InlineData("R1-010", false)]
    [InlineData("R1-1", false)]
    [InlineData("R2-05", false)]
    [InlineData("R1-05-OVERFLOW", false)]
    [InlineData(null, false)]
    public void Contains_IncludesEndpointsAndOnlyMatchingRackNumberFormat(string? rack, bool expected)
    {
        var range = RackLocationRange.Parse(" r1-01 ", "r1-10");
        Assert.Equal(expected, range.Contains(rack!));
        Assert.Equal("R1-01..R1-10", range.ScopeKey);
    }

    [Fact]
    public void Contains_UnpaddedNumbersUseNumericOrder()
    {
        var range = RackLocationRange.Parse("R1-2", "R1-10");
        Assert.True(range.Contains("R1-3"));
        Assert.True(range.Contains("R1-10"));
        Assert.False(range.Contains("R1-1"));
        Assert.False(range.Contains("R1-11"));
        Assert.False(range.Contains("R1-03"));
    }

    [Fact]
    public void Contains_EqualEndpointsSelectOneRack()
    {
        var range = RackLocationRange.Parse("R1-05", "R1-05");
        Assert.True(range.Contains("R1-05"));
        Assert.False(range.Contains("R1-04"));
        Assert.False(range.Contains("R1-06"));
    }

    [Theory]
    [InlineData("", "R1-10")]
    [InlineData("R1-01", "")]
    [InlineData("R1-10", "R1-01")]
    [InlineData("R1-01", "R2-10")]
    [InlineData("R1-01", "R1-010")]
    [InlineData("R1-01", "R1-10-OVERFLOW")]
    [InlineData("RACK-A", "RACK-B")]
    [InlineData("R1-01", "R1-999999999999")]
    public void Parse_RejectsInvalidOrAmbiguousRanges(string from, string to)
    {
        Assert.Throws<ArgumentException>(() => RackLocationRange.Parse(from, to));
    }
}
