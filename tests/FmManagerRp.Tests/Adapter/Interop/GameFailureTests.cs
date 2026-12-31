using System;
using System.Reflection;
using FmManagerRp.Adapter.Interop;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Interop;

public sealed class GameFailureTests
{
    [Fact]
    public void Reason_OfAGameException_IsItsFirstLine_WithoutTheNativeStackTrace()
    {
        var thrownByTheGame = new InvalidOperationException(
            "System.NullReferenceException: Object reference not set to an instance of an object.\n"
            + "--- BEGIN IL2CPP STACK TRACE ---\n  at SI.Bindable.BindableTextEditBox.SetValue\n--- END IL2CPP STACK TRACE ---\n");

        var reason = GameFailure.Reason(new TargetInvocationException(thrownByTheGame));

        Assert.Equal("System.NullReferenceException: Object reference not set to an instance of an object.", reason);
    }

    [Theory]
    [InlineData("The second-name box of manager creation was not found.")]
    [InlineData("Ünïcödé stays as it is")]
    [InlineData("")]
    public void Reason_OfAOneLineMessage_IsThatMessage(string message)
    {
        Assert.Equal(message, GameFailure.Reason(new InvalidOperationException(message)));
    }

    [Fact]
    public void Reason_OfWindowsLineEndings_StopsBeforeThem()
    {
        Assert.Equal("first", GameFailure.Reason(new InvalidOperationException("first\r\nsecond")));
    }
}
