using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;
using FmManagerRp.Adapter.Threading;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.ManagerCreation;
using FmManagerRp.Core.People;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Selection;

public sealed class LiveManagerCreationPortTests
{
    private const string GameDate = "FM.GamePlugin.GameDate";

    private static readonly PersonRecord Alex = TestPeople.Record(
        1001,
        "Álex Sørensen",
        "Sørensen",
        details: new PersonDetails(Nationality: "Danmark", SecondNationality: "España", CityOfBirth: "Århus"));

    private static readonly PersonRecord Mia = TestPeople.Record(
        1002,
        "Mia O'Neil",
        "O'Neil",
        details: new PersonDetails(Nationality: "Éire"));

    private static readonly object NativeDate = new();

    private static readonly InteropValue KeptDate = new InteropOpaqueValue(GameDate, "12.3.1990");

    /// <summary>A plan that fills Álex's names only.</summary>
    private static readonly ManagerPersona AlexNames = TestPeople.Persona("Álex", "Sørensen");

    /// <summary>A plan that fills Álex's pronouns and date of birth as well.</summary>
    private static readonly ManagerPersona AlexPlan = TestPeople.Persona("Álex", "Sørensen", isFemale: true, fillsDateOfBirth: true);

    [Fact]
    public void ApplyIdentity_WritesBothNames_AndReadsThemBack()
    {
        var fixture = new Fixture();
        fixture.Screen.FirstName = "Typed";
        fixture.Screen.SecondName = "Before";

        var result = fixture.Port.ApplyIdentity(Alex, AlexNames);

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.False(result.FormUnchanged);
        Assert.Equal("Álex", fixture.Screen.FirstName);
        Assert.Equal("Sørensen", fixture.Screen.SecondName);
        Assert.Equal(
            new[] { "IsNameStepOpen", "ReadNames", "SetNames(Álex, Sørensen)", "ReadNames" },
            fixture.Screen.Calls.GetRange(0, 4));
    }

    [Fact]
    public void ApplyIdentity_FillsThePronounsThePlanNames_AndTheDateThePersonsReadKept()
    {
        var woman = new Fixture();
        woman.Sources.Remember(new PersonaSource(1001, KeptDate, NativeDate));
        var man = new Fixture();
        man.Sources.Remember(new PersonaSource(1001, KeptDate, NativeDate));

        var womanResult = woman.Port.ApplyIdentity(Alex, AlexPlan);
        var manResult = man.Port.ApplyIdentity(Alex, AlexPlan with { IsFemale = false });

        Assert.True(woman.Screen.Female);
        Assert.Same(NativeDate, woman.Screen.DateOfBirth);
        Assert.False(man.Screen.Female);
        Assert.Same(NativeDate, man.Screen.DateOfBirth);
        Assert.Empty(womanResult.Refused);
        Assert.Empty(manResult.Refused);
    }

    [Fact]
    public void ApplyIdentity_WritesNothingThePlanDoesNotFill()
    {
        // The plan leaves these to the user, whatever the person's read kept.
        var fixture = new Fixture();
        fixture.Sources.Remember(new PersonaSource(1001, KeptDate, NativeDate));

        var result = fixture.Port.ApplyIdentity(Alex, AlexNames);

        Assert.True(result.Succeeded);
        Assert.Empty(result.Refused);
        Assert.Equal(new[] { "IsNameStepOpen", "ReadNames", "SetNames(Álex, Sørensen)", "ReadNames" }, fixture.Screen.Calls);
    }

    [Fact]
    public void ApplyIdentity_WhenTheNameStepIsNotOpen_FailsWithoutWriting()
    {
        var fixture = new Fixture();
        fixture.Screen.NameStepOpen = false;
        fixture.Sources.Remember(new PersonaSource(1001, KeptDate, NativeDate));

        var result = fixture.Port.ApplyIdentity(Alex, AlexPlan);

        Assert.False(result.Succeeded);
        Assert.Equal("Open the name step of manager creation before applying an existing person.", result.Error);
        Assert.Empty(result.Refused);
        Assert.True(result.FormUnchanged);
        Assert.Equal(new[] { "IsNameStepOpen" }, fixture.Screen.Calls);
    }

    [Fact]
    public void ApplyIdentity_WhenTheCurrentNamesCannotBeRead_FailsWithoutWriting()
    {
        var fixture = new Fixture();
        fixture.Screen.ReadFailure = "The first-name box holds no text field.";

        var result = fixture.Port.ApplyIdentity(Alex, AlexNames);

        Assert.False(result.Succeeded);
        Assert.Equal(
            "The name fields of manager creation could not be read, so nothing was filled in: The first-name box holds no text field.",
            result.Error);
        Assert.True(result.FormUnchanged);
        Assert.Equal(new[] { "IsNameStepOpen", "ReadNames" }, fixture.Screen.Calls);
    }

    [Fact]
    public void ApplyIdentity_WhenTheSecondNameIsRefused_RestoresBothNames()
    {
        var fixture = new Fixture();
        fixture.Screen.FirstName = "Typed";
        fixture.Screen.SecondName = "Before";
        fixture.Screen.RefuseSecondName = name => name == "Sørensen" ? "The second-name box was not found." : null;
        fixture.Sources.Remember(new PersonaSource(1001, KeptDate, NativeDate));

        var result = fixture.Port.ApplyIdentity(Alex, AlexPlan);

        Assert.False(result.Succeeded);
        Assert.Equal(
            "FM did not take the selected names: The second-name box was not found. The name fields hold what they held before.",
            result.Error);
        Assert.Equal("Typed", fixture.Screen.FirstName);
        Assert.Equal("Before", fixture.Screen.SecondName);
        Assert.Empty(result.Refused);
        Assert.True(result.FormUnchanged);
        Assert.DoesNotContain(fixture.Screen.Calls, call => call.StartsWith("SetGender", StringComparison.Ordinal));
        Assert.DoesNotContain(fixture.Screen.Calls, call => call.StartsWith("SetDateOfBirth", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplyIdentity_WhenFmShowsOtherNamesThanWereWritten_RestoresBothNames()
    {
        var fixture = new Fixture();
        fixture.Screen.FirstName = "Typed";
        fixture.Screen.SecondName = "Before";
        fixture.Screen.Shown = name => name.Replace('ø', 'o');

        var result = fixture.Port.ApplyIdentity(Alex, AlexNames);

        Assert.False(result.Succeeded);
        Assert.Equal(
            "FM did not take the selected names: The name fields hold “Álex” and “Sorensen” instead of “Álex” and “Sørensen”. "
            + "The name fields hold what they held before.",
            result.Error);
        Assert.True(result.FormUnchanged);
        Assert.Equal("Typed", fixture.Screen.FirstName);
        Assert.Equal("Before", fixture.Screen.SecondName);
    }

    [Fact]
    public void ApplyIdentity_WhenTheNamesCannotBeReadBack_RestoresBothNames()
    {
        var fixture = new Fixture();
        fixture.Screen.FirstName = "Typed";
        fixture.Screen.SecondName = "Before";
        var reads = 0;
        fixture.Screen.ReadFailureOn = () => ++reads == 2 ? "The second-name box holds no text field." : null;

        var result = fixture.Port.ApplyIdentity(Alex, AlexNames);

        Assert.False(result.Succeeded);
        Assert.Equal(
            "FM did not take the selected names: The second-name box holds no text field. The name fields hold what they held before.",
            result.Error);
        Assert.Equal("Typed", fixture.Screen.FirstName);
        Assert.Equal("Before", fixture.Screen.SecondName);
    }

    [Fact]
    public void ApplyIdentity_WhenRestoringFailsToo_SaysSo()
    {
        var fixture = new Fixture();
        fixture.Screen.FirstName = "Typed";
        fixture.Screen.SecondName = "Before";
        fixture.Screen.RefuseSecondName = _ => "The second-name box was not found.";

        var result = fixture.Port.ApplyIdentity(Alex, AlexNames);

        Assert.False(result.Succeeded);
        Assert.Equal(
            "FM did not take the selected names: The second-name box was not found. "
            + "The name fields could not be put back either (The second-name box was not found.); check both before continuing.",
            result.Error);
        Assert.False(result.FormUnchanged);
        Assert.Equal("Typed", fixture.Screen.FirstName);
    }

    [Fact]
    public void ApplyIdentity_OptionalFieldsFmRefuses_AreReportedRefused_AndTheNamesStay()
    {
        var fixture = new Fixture();
        fixture.Screen.GenderFailure = "The pronouns control was not found.";
        fixture.Screen.DateFailure = "The date control has no binding.";
        fixture.Sources.Remember(new PersonaSource(1002, new InteropOpaqueValue(GameDate, "1.1.1980"), NativeDate));

        var result = fixture.Port.ApplyIdentity(Mia, TestPeople.Persona("Mia", "O'Neil", isFemale: true, fillsDateOfBirth: true));

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { PersonaField.Pronouns, PersonaField.DateOfBirth }, result.Refused);
        Assert.Equal("Mia", fixture.Screen.FirstName);
        Assert.Equal("O'Neil", fixture.Screen.SecondName);
    }

    [Fact]
    public void ApplyIdentity_OneOptionalFieldFailing_DoesNotStopTheOther()
    {
        var fixture = new Fixture();
        fixture.Screen.GenderFailure = "The pronouns control was not found.";
        fixture.Sources.Remember(new PersonaSource(1002, new InteropOpaqueValue(GameDate, "1.1.1980"), NativeDate));

        var result = fixture.Port.ApplyIdentity(Mia, TestPeople.Persona("Mia", "O'Neil", isFemale: false, fillsDateOfBirth: true));

        Assert.Equal(new[] { PersonaField.Pronouns }, result.Refused);
        Assert.Same(NativeDate, fixture.Screen.DateOfBirth);
    }

    [Fact]
    public void ApplyIdentity_PlanWithoutPronouns_LeavesThePronounsAlone_AndRefusesNothing()
    {
        var fixture = new Fixture();
        fixture.Sources.Remember(new PersonaSource(1001, KeptDate, NativeDate));

        var result = fixture.Port.ApplyIdentity(Alex, AlexPlan with { IsFemale = null });

        Assert.Empty(result.Refused);
        Assert.Null(fixture.Screen.Female);
        Assert.Same(NativeDate, fixture.Screen.DateOfBirth);
        Assert.DoesNotContain(fixture.Screen.Calls, call => call.StartsWith("SetGender", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(DatesFmsControlDoesNotTake))]
    public void ApplyIdentity_ADateThatIsNotFmsOwnGameDate_IsNotWritten_AndReportedRefused(InteropValue? date, bool hasNative)
    {
        var fixture = new Fixture();
        fixture.Sources.Remember(new PersonaSource(1001, date, hasNative ? NativeDate : null));

        var result = fixture.Port.ApplyIdentity(Alex, AlexPlan);

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { PersonaField.DateOfBirth }, result.Refused);
        Assert.True(fixture.Screen.Female);
        Assert.Null(fixture.Screen.DateOfBirth);
        Assert.DoesNotContain(fixture.Screen.Calls, call => call.StartsWith("SetDateOfBirth", StringComparison.Ordinal));
    }

    public static IEnumerable<object?[]> DatesFmsControlDoesNotTake()
    {
        yield return new object?[] { null, true };
        yield return new object?[] { InteropValue.Null, true };
        yield return new object?[] { InteropValue.FromString("12.3.1990"), true };
        yield return new object?[] { InteropValue.FromInteger(260_965_632), true };
        yield return new object?[] { new InteropOpaqueValue("FM.GamePlugin.GameDateTime", "12.3.1990"), true };
        yield return new object?[] { new InteropOpaqueValue(GameDate, "12.3.1990"), false };
    }

    [Fact]
    public void ApplyIdentity_UsesTheDateThatWasKeptForThatPersonOnly()
    {
        var fixture = new Fixture();
        fixture.Sources.Remember(new PersonaSource(1002, new InteropOpaqueValue(GameDate, "1.1.1980"), NativeDate));

        var result = fixture.Port.ApplyIdentity(Alex, AlexPlan);

        Assert.Equal(new[] { PersonaField.DateOfBirth }, result.Refused);
        Assert.Null(fixture.Screen.DateOfBirth);
    }

    [Fact]
    public void ApplyIdentity_MakesEveryScreenCallThroughTheDispatcher()
    {
        var fixture = new Fixture();
        fixture.Sources.Remember(new PersonaSource(1001, KeptDate, NativeDate));

        fixture.Port.ApplyIdentity(Alex, AlexPlan);

        Assert.Equal(
            new[] { "IsNameStepOpen", "ReadNames", "SetNames(Álex, Sørensen)", "ReadNames", "SetGender(True)", "SetDateOfBirth" },
            fixture.Screen.Calls);
        Assert.Empty(fixture.Screen.CallsOffTheGamesThread);
        Assert.Equal(fixture.Screen.Calls.Count, fixture.Dispatcher.Invocations);
    }

    [Fact]
    public void ApplyIdentity_WhenTheGamesThreadDoesNotAnswer_FailsInsteadOfThrowing()
    {
        var fixture = new Fixture();
        fixture.Dispatcher.Failure = new TimeoutException("The main-thread dispatch did not complete before the timeout.");

        var result = fixture.Port.ApplyIdentity(Alex, AlexNames);

        Assert.False(result.Succeeded);
        Assert.Equal(
            "FM's manager creation could not be reached: The main-thread dispatch did not complete before the timeout.",
            result.Error);
        Assert.Empty(fixture.Screen.Calls);
        Assert.True(result.FormUnchanged);
    }

    [Fact]
    public void ApplyIdentity_WhenReachingTheGameThrowsWhatTheGameThrew_SaysWhyInOneLine()
    {
        var fixture = new Fixture();
        fixture.Dispatcher.Failure = new TargetInvocationException(new InvalidOperationException(
            "The panel is gone.\n--- BEGIN IL2CPP STACK TRACE ---\n  at UnityEngine.UIElements.VisualElement.Q"));

        var result = fixture.Port.ApplyIdentity(Alex, AlexNames);

        Assert.Equal("FM's manager creation could not be reached: The panel is gone.", result.Error);
    }

    [Fact]
    public void ApplyIdentity_WhenTheGamesThreadStallsAfterTheNamesWereWritten_DoesNotClaimTheFormIsUnchanged()
    {
        var fixture = new Fixture();
        fixture.Screen.FirstName = "Typed";
        fixture.Screen.SecondName = "Before";

        // The step is open, the names are read and written; then the game's thread stops answering.
        fixture.Dispatcher.FailAfter(3, new TimeoutException("The main-thread dispatch did not complete before the timeout."));

        var result = fixture.Port.ApplyIdentity(Alex, AlexNames);

        Assert.False(result.Succeeded);
        Assert.False(result.FormUnchanged);
        Assert.Equal("Álex", fixture.Screen.FirstName);
    }

    [Fact]
    public void ApplyIdentity_WhenTheGamesThreadStallsAfterTheNames_ReportsTheOptionalFieldsRefused()
    {
        var fixture = new Fixture();
        fixture.Sources.Remember(new PersonaSource(1001, KeptDate, NativeDate));
        fixture.Dispatcher.FailAfter(4, new TimeoutException("The main-thread dispatch did not complete before the timeout."));

        var result = fixture.Port.ApplyIdentity(Alex, AlexPlan);

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { PersonaField.Pronouns, PersonaField.DateOfBirth }, result.Refused);
        Assert.Equal("Álex", fixture.Screen.FirstName);
    }

    [Fact]
    public void ReadCurrentManager_AnswersWhatTheReaderAnswers()
    {
        var manager = CurrentManagerRead.Read(new PersonIdentity(2_000_001, "Álex Sørensen", "Sørensen"), 77);
        var fixture = new Fixture(() => manager);

        Assert.Same(manager, fixture.Port.ReadCurrentManager());
        Assert.Empty(fixture.Screen.Calls);
    }

    [Fact]
    public void UnsupportedGameReason_InASinglePlayerCareer_IsNone_AndBothFlagsAreReadInOneBatch()
    {
        var fixture = new Fixture();

        Assert.Null(fixture.Port.UnsupportedGameReason());

        var batch = Assert.Single(fixture.Career.Interop.Reads);
        Assert.Equal(new[] { "IsOnlineGame", "IsFantasyDraftGame" }, batch.Select(request => request.Property));
        Assert.All(batch, request => Assert.Equal(FakeCareer.Game, request.Target));
        Assert.Empty(fixture.Screen.Calls);
    }

    [Fact]
    public void UnsupportedGameReason_FlagsFmLeavesEmpty_CountAsNo()
    {
        var fixture = new Fixture();
        fixture.Career.Set(FakeCareer.Game, "IsOnlineGame", InteropValue.Null);
        fixture.Career.Set(FakeCareer.Game, "IsFantasyDraftGame", InteropValue.Null);

        Assert.Null(fixture.Port.UnsupportedGameReason());
    }

    [Theory]
    [InlineData("IsOnlineGame", "Existing-person selection is not available in network games.")]
    [InlineData("IsFantasyDraftGame", "Existing-person selection is not available in fantasy draft games.")]
    public void UnsupportedGameReason_InANetworkOrFantasyDraftGame_SaysWhich(string flag, string expected)
    {
        var fixture = new Fixture();
        fixture.Career.Set(FakeCareer.Game, flag, InteropValue.FromBoolean(true));

        Assert.Equal(expected, fixture.Port.UnsupportedGameReason());
    }

    [Theory]
    [InlineData("IsOnlineGame")]
    [InlineData("IsFantasyDraftGame")]
    public void UnsupportedGameReason_WhenAFlagCannotBeRead_FailsClosed(string flag)
    {
        var unanswered = new Fixture();
        unanswered.Career.Set(FakeCareer.Game, flag, ChannelAnswer.Unanswered(flag));
        var failed = new Fixture();
        failed.Career.Set(FakeCareer.Game, flag, ChannelAnswer.Failed("FM did not answer in time."));
        var anotherKind = new Fixture();
        anotherKind.Career.Set(FakeCareer.Game, flag, InteropValue.FromString("yes"));

        Assert.Equal(
            $"The kind of game could not be read: FM did not answer the read of '{flag}'.",
            unanswered.Port.UnsupportedGameReason());
        Assert.Equal("The kind of game could not be read: FM did not answer in time.", failed.Port.UnsupportedGameReason());
        Assert.Equal(
            "The kind of game could not be read: FM supplied text where a yes/no value was expected.",
            anotherKind.Port.UnsupportedGameReason());
    }

    [Fact]
    public void UnsupportedGameReason_WithoutAGame_IsNone_BecauseTheManagerReadReportsThat()
    {
        var fixture = new Fixture();
        fixture.Career.Interop.Game = GameRead.NoGame();

        Assert.Null(fixture.Port.UnsupportedGameReason());
        Assert.Empty(fixture.Career.Interop.Reads);
    }

    [Fact]
    public void UnsupportedGameReason_WhenTheGameItselfCannotBeRead_FailsClosed()
    {
        var fixture = new Fixture();
        fixture.Career.Interop.Game = GameRead.Failed("FM's running game could not be read: boom");

        Assert.Equal(
            "The kind of game could not be read: FM's running game could not be read: boom",
            fixture.Port.UnsupportedGameReason());
    }

    private sealed class Fixture
    {
        public Fixture(Func<CurrentManagerRead>? readCurrentManager = null)
        {
            Screen = new FakeScreen(Dispatcher);
            Port = new LiveManagerCreationPort(
                Career.Interop,
                Screen,
                Sources,
                Dispatcher,
                readCurrentManager ?? CurrentManagerRead.NoManager);
        }

        public FakeCareer Career { get; } = new();

        public RecordingDispatcher Dispatcher { get; } = new();

        public PersonaSourceCache Sources { get; } = new();

        public FakeScreen Screen { get; }

        public LiveManagerCreationPort Port { get; }
    }

    /// <summary>Runs an invoked call at once and marks the time it runs as the game's thread.</summary>
    private sealed class RecordingDispatcher : IMainThreadDispatcher
    {
        private int _failFrom = int.MaxValue;

        public bool IsMainThread { get; private set; }

        public int Invocations { get; private set; }

        /// <summary>Thrown instead of running a call, as when the game's thread does not answer in time.</summary>
        public Exception? Failure { get; set; }

        public void FailAfter(int invocations, Exception failure)
        {
            _failFrom = invocations;
            Failure = failure;
        }

        public void Post(Action action) =>
            throw new InvalidOperationException("The port waits for each answer, so it has nothing to post.");

        public T Invoke<T>(Func<T> callback)
        {
            if (Failure is not null && (_failFrom == int.MaxValue || Invocations >= _failFrom))
            {
                throw Failure;
            }

            Invocations++;
            IsMainThread = true;
            try
            {
                return callback();
            }
            finally
            {
                IsMainThread = false;
            }
        }
    }

    /// <summary>The name step of FM's manager creation, held in memory.</summary>
    private sealed class FakeScreen : IManagerCreationScreen
    {
        private readonly IMainThreadDispatcher _dispatcher;

        public FakeScreen(IMainThreadDispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public bool NameStepOpen { get; set; } = true;

        public string FirstName { get; set; } = string.Empty;

        public string SecondName { get; set; } = string.Empty;

        /// <summary>What FM shows for a name that is written, as when its box filters characters.</summary>
        public Func<string, string> Shown { get; set; } = name => name;

        public Func<string, string?>? RefuseSecondName { get; set; }

        public string? ReadFailure { get; set; }

        public Func<string?>? ReadFailureOn { get; set; }

        public string? GenderFailure { get; set; }

        public string? DateFailure { get; set; }

        public bool? Female { get; private set; }

        public object? DateOfBirth { get; private set; }

        public List<string> Calls { get; } = new();

        public List<string> CallsOffTheGamesThread { get; } = new();

        public bool IsNameStepOpen()
        {
            Record("IsNameStepOpen");
            return NameStepOpen;
        }

        public ManagerNamesRead ReadNames()
        {
            Record("ReadNames");
            var failure = ReadFailure ?? ReadFailureOn?.Invoke();
            return failure is null ? ManagerNamesRead.Of(FirstName, SecondName) : ManagerNamesRead.Failed(failure);
        }

        public string? SetNames(string firstName, string secondName)
        {
            Record($"SetNames({firstName}, {secondName})");
            FirstName = Shown(firstName);
            if (RefuseSecondName?.Invoke(secondName) is { } refusal)
            {
                return refusal;
            }

            SecondName = Shown(secondName);
            return null;
        }

        public string? SetGender(bool female)
        {
            Record($"SetGender({female})");
            if (GenderFailure is null)
            {
                Female = female;
            }

            return GenderFailure;
        }

        public string? SetDateOfBirth(object nativeGameDate)
        {
            Record("SetDateOfBirth");
            if (DateFailure is null)
            {
                DateOfBirth = nativeGameDate;
            }

            return DateFailure;
        }

        private void Record(string call)
        {
            Calls.Add(call);
            if (!_dispatcher.IsMainThread)
            {
                CallsOffTheGamesThread.Add(call);
            }
        }
    }
}
