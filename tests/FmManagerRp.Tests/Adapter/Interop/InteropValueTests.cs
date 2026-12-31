using System;
using System.Linq;
using FmManagerRp.Adapter.Interop;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Interop;

public sealed class InteropValueTests
{
    [Fact]
    public void List_ThatHoldsAllOfFmsItems_IsComplete()
    {
        var list = new InteropListValue(Numbers(3));

        Assert.Equal(3, list.TotalCount);
        Assert.True(list.IsComplete);
    }

    [Fact]
    public void List_ThatHoldsOnlyFmsFirstItems_SaysHowManyFmHas()
    {
        var list = new InteropListValue(Numbers(256), totalCount: 30_000);

        Assert.Equal(256, list.Items.Count);
        Assert.Equal(30_000, list.TotalCount);
        Assert.False(list.IsComplete);
    }

    [Fact]
    public void EmptyList_IsComplete()
    {
        Assert.True(new InteropListValue(Array.Empty<InteropValue>()).IsComplete);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    public void List_CannotHoldMoreItemsThanFmHas(int totalCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new InteropListValue(Numbers(3), totalCount));
    }

    private static InteropValue[] Numbers(int count) =>
        Enumerable.Range(0, count).Select(index => InteropValue.FromInteger(index)).ToArray();
}
