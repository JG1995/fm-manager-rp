using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

/// <summary>FM's date values as a reader sees them. The samples are values FM sent in the live run of 2026-12-31.</summary>
public sealed class GameDateTextTests
{
    private static InteropValue Date(string printed) => new InteropOpaqueValue("FM.GamePlugin.GameDate", printed);

    [Fact]
    public void ADateOfBirth_IsShownAsDayMonthAndYear()
    {
        // Mauricio Pochettino, born on 2 March 1972: the year above bit 17, the 62nd day of a leap year.
        Assert.Equal("2 March 1972", GameDateText.Format(Date("GameDate { Data1 = 258489856, Type = FmdateSiDate }")));
    }

    [Theory]
    [InlineData(1972, 1, "1 January 1972")]
    [InlineData(1972, 60, "29 February 1972")]
    [InlineData(1972, 366, "31 December 1972")]
    [InlineData(1973, 60, "1 March 1973")]
    [InlineData(1973, 365, "31 December 1973")]
    public void TheDayIsCountedFromTheFirstOfJanuary_InTheYearsOwnCalendar(int year, int dayOfYear, string expected)
    {
        var data = ((long)year << 17) | ((long)dayOfYear << 8);

        Assert.Equal(expected, GameDateText.Format(Date("GameDate { Data1 = " + data + ", Type = FmdateSiDate }")));
    }

    [Fact]
    public void ADateWithoutADay_IsShownAsItsYear()
    {
        // As FM dates the start of a job it knows only the year of.
        Assert.Equal("2026", GameDateText.Format(Date("GameDate { Data1 = 265551872, Type = FmdateSiDate }")));
    }

    [Theory]
    [InlineData("GameDate { Data1 = 258489856, Type = SomethingElse }")]
    [InlineData("GameDate { Data1 = 0, Type = FmdateSiDate }")]
    [InlineData("GameDate { Data1 = 258569728, Type = FmdateSiDate }")]
    [InlineData("not a date")]
    public void WhatIsNoDateTheAdapterKnows_IsShownAsFmPrintsIt(string printed) =>
        Assert.Equal(printed, GameDateText.Format(Date(printed)));

    [Fact]
    public void OtherValues_AreShownAsTheirOwnText()
    {
        Assert.Equal("2 March 1972", GameDateText.Format(InteropValue.FromString("2 March 1972")));
        Assert.Equal("1972", GameDateText.Format(InteropValue.FromInteger(1972)));
        Assert.Null(GameDateText.Format(InteropValue.Null));
        Assert.Null(GameDateText.Format(null));
    }
}
