using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Core.People;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Who a person is and what kind of person, as every live read takes it: the search, the profile
/// and the current manager ask for the same properties and judge the answers by the same rule. A
/// value FM did not supply in the expected form makes the person unreadable; nothing is guessed.
/// </summary>
internal static class LivePerson
{
    public static void AskIdentity(ReadStage stage, FmReference person)
    {
        stage.Add(person, SelectionContract.Person.UniqueId);
        stage.Add(person, SelectionContract.Person.Name);
        stage.Add(person, SelectionContract.Person.Surname);
    }

    public static void AskTraits(ReadStage stage, FmReference person)
    {
        stage.Add(person, SelectionContract.Person.IsVirtual);
        stage.Add(person, SelectionContract.Person.Regenerated);
        stage.Add(person, SelectionContract.Person.IsHuman);
        stage.Add(person, SelectionContract.Person.IsRetired);
    }

    /// <summary>The unique id, which must be a positive number that fits FM's own integer.</summary>
    public static bool TryReadUid(StageAnswers answers, FmReference person, out int uid, [NotNullWhen(false)] out string? problem)
    {
        var answer = answers.Of(person, SelectionContract.Person.UniqueId);
        if (LiveValue.ValueOf(answer) is InteropIntegerValue number)
        {
            if (number.Value is > 0 and <= int.MaxValue)
            {
                uid = (int)number.Value;
                problem = null;
                return true;
            }

            uid = 0;
            problem = Unreadable(
                SelectionContract.Person.UniqueId,
                "FM supplied " + number.Value.ToString(CultureInfo.InvariantCulture) + ", which is no unique id.");
            return false;
        }

        uid = 0;
        problem = Unreadable(SelectionContract.Person.UniqueId, LiveValue.Problem(answer, "a whole number"));
        return false;
    }

    /// <summary>The display name and the surname, both of which must be text.</summary>
    public static bool TryReadIdentity(
        StageAnswers answers,
        FmReference person,
        int uid,
        [NotNullWhen(true)] out PersonIdentity? identity,
        [NotNullWhen(false)] out string? problem)
    {
        identity = null;
        if (!TryReadText(answers, person, SelectionContract.Person.Name, out var name, out problem)
            || !TryReadText(answers, person, SelectionContract.Person.Surname, out var surname, out problem))
        {
            return false;
        }

        identity = new PersonIdentity(uid, name, surname);
        return true;
    }

    /// <summary>The four flags eligibility is decided on, each of which must be a yes or a no.</summary>
    public static bool TryReadTraits(
        StageAnswers answers,
        FmReference person,
        [NotNullWhen(true)] out PersonTraits? traits,
        [NotNullWhen(false)] out string? problem)
    {
        traits = null;
        if (!TryReadFlag(answers, person, SelectionContract.Person.IsVirtual, emptyMeansNo: false, out var isGenerated, out problem)
            || !TryReadFlag(answers, person, SelectionContract.Person.Regenerated, emptyMeansNo: false, out var isNewgen, out problem)

            // FM may leave this one empty, and then no human manages the person.
            || !TryReadFlag(answers, person, SelectionContract.Person.IsHuman, emptyMeansNo: true, out var isHuman, out problem)
            || !TryReadFlag(answers, person, SelectionContract.Person.IsRetired, emptyMeansNo: false, out var isRetired, out problem))
        {
            return false;
        }

        traits = new PersonTraits(isGenerated, isNewgen, isHuman, isRetired);
        return true;
    }

    private static bool TryReadText(
        StageAnswers answers,
        FmReference person,
        string member,
        [NotNullWhen(true)] out string? text,
        [NotNullWhen(false)] out string? problem)
    {
        var answer = answers.Of(person, member);
        text = LiveValue.Text(answer);
        problem = text is null ? Unreadable(member, LiveValue.Problem(answer, "text")) : null;
        return text is not null;
    }

    private static bool TryReadFlag(
        StageAnswers answers,
        FmReference person,
        string member,
        bool emptyMeansNo,
        out bool flag,
        [NotNullWhen(false)] out string? problem)
    {
        var answer = answers.Of(person, member);
        var read = LiveValue.Boolean(answer) ?? (emptyMeansNo && LiveValue.IsEmpty(answer) ? false : (bool?)null);
        flag = read ?? false;
        problem = read is null ? Unreadable(member, LiveValue.Problem(answer, "a yes/no value")) : null;
        return read is not null;
    }

    private static string Unreadable(string member, string why) =>
        $"The person's '{member}' could not be read: {why}";
}
