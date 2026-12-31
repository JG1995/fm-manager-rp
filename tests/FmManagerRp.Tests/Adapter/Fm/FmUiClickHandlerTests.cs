using System;
using FmManagerRp.Adapter.Fm;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Fm;

/// <summary>The managed side of a button's click: the delegate that is handed to the game.</summary>
public sealed class FmUiClickHandlerTests
{
    [Fact]
    public void ClickWithoutAnArgument_IsHandledByTheActionItself()
    {
        Action onClick = () => { };

        Assert.Same(onClick, FmUi.ClickHandler(null, onClick));
    }

    [Fact]
    public void ClickThatCarriesItsEvent_IsHandledByADelegateOfThatArgument_WhichCallsTheAction()
    {
        var clicks = 0;

        var handler = FmUi.ClickHandler(typeof(string), () => clicks++);

        var typed = Assert.IsType<Action<string>>(handler);
        typed("the click event");
        typed("another click");
        Assert.Equal(2, clicks);
    }
}
