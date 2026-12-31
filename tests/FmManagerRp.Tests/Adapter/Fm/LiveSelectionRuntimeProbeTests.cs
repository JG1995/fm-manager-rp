using System;
using System.Collections.Generic;
using FmManagerRp.Adapter.Fm;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Fm;

/// <summary>
/// The live probe's own decisions, checked without starting the game. Its gateway is built from
/// the installed game's interop assemblies and never called: the dispatcher of these tests answers
/// in the game thread's place.
/// </summary>
[Collection(InstalledGameInterop.Name)]
public sealed class LiveSelectionRuntimeProbeTests
{
    [GameInteropFact]
    public void HasType_FindsTheContractsClasses_AndNoInventedOne()
    {
        var probe = NewProbe(new ScriptedGameThread());

        Assert.All(SelectionContract.RequiredTypes, type => Assert.True(probe.HasType(type), type));
        Assert.False(probe.HasType("FM.UI.NoSuchReference"));
    }

    [GameInteropFact]
    public void HasMember_AnswersFromWhatTheClassDeclares_AndAsksEachClassOnce()
    {
        var gameThread = new ScriptedGameThread { Declared = new[] { "UniqueId", "Name" } };
        var probe = NewProbe(gameThread);

        Assert.True(probe.HasMember("FM.UI.PersonReference", "UniqueId"));
        Assert.True(probe.HasMember("FM.UI.PersonReference", "Name"));
        Assert.False(probe.HasMember("FM.UI.PersonReference", "FirstName"));
        Assert.Equal(1, gameThread.Asked);

        Assert.True(probe.HasMember("FM.UI.ClubReference", "Name"));
        Assert.Equal(2, gameThread.Asked);
    }

    [GameInteropFact]
    public void HasMember_ClassThatListsNothingYet_IsAskedAgainOnTheNextCheck()
    {
        var gameThread = new ScriptedGameThread();
        var probe = NewProbe(gameThread);

        Assert.False(probe.HasMember("FM.UI.PersonReference", "UniqueId"));

        gameThread.Declared = new[] { "UniqueId" };

        Assert.True(probe.HasMember("FM.UI.PersonReference", "UniqueId"));
        Assert.Equal(2, gameThread.Asked);
    }

    [GameInteropFact]
    public void HasMember_WhenTheGameThreadDoesNotTick_IsNo_AndTheOtherClassesDoNotWaitOutTheSameTimeout()
    {
        var gameThread = new ScriptedGameThread { Failure = new TimeoutException("The main-thread dispatch did not complete before the timeout.") };
        var probe = NewProbe(gameThread);

        Assert.All(
            SelectionContract.RequiredMembers,
            member => Assert.False(probe.HasMember(member.TypeName, member.Member)));

        Assert.Equal(1, gameThread.Asked);
    }

    [GameInteropFact]
    public void HasMember_WhenTheGameRefusesOneClass_IsNoForThatClass_AndStillAsksTheOthers()
    {
        var gameThread = new ScriptedGameThread { Failure = new InvalidOperationException("boom") };
        var probe = NewProbe(gameThread);

        Assert.False(probe.HasMember("FM.UI.PersonReference", "UniqueId"));

        gameThread.Failure = null;
        gameThread.Declared = new[] { "Name" };

        Assert.True(probe.HasMember("FM.UI.ClubReference", "Name"));
    }

    [GameInteropFact]
    public void GameBuild_OutsideTheGame_IsUnknown()
    {
        // Neither a loaded game_plugin.dll nor BepInEx's game folder exists in a test run.
        Assert.Null(NewProbe(new ScriptedGameThread()).GameBuild());
    }

    private static LiveSelectionRuntimeProbe NewProbe(IMainThreadDispatcher gameThread)
    {
        GameInstall.UseInteropAssemblies();
        var types = FmInteropTypes.Resolve();
        return new LiveSelectionRuntimeProbe(new FmGateway(types, new FmValueConverter(types)), gameThread);
    }

    /// <summary>Stands in for the game's main thread: it answers a class's property list itself and never runs game code.</summary>
    private sealed class ScriptedGameThread : IMainThreadDispatcher
    {
        public IReadOnlyCollection<string> Declared { get; set; } = Array.Empty<string>();

        public Exception? Failure { get; set; }

        public int Asked { get; private set; }

        public bool IsMainThread => false;

        public void Post(Action action)
        {
        }

        public T Invoke<T>(Func<T> callback)
        {
            Asked++;
            if (Failure is not null)
            {
                throw Failure;
            }

            return (T)Declared;
        }
    }
}
