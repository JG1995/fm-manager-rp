namespace FmManagerRp.Adapter.Selection;

/// <summary>The text of the two name boxes of FM's manager creation, or why they could not be read.</summary>
internal sealed record ManagerNamesRead(bool Succeeded, string FirstName, string SecondName, string? Error)
{
    public static ManagerNamesRead Of(string firstName, string secondName) => new(true, firstName, secondName, null);

    public static ManagerNamesRead Failed(string error) => new(false, string.Empty, string.Empty, error);
}

/// <summary>
/// The Name step of FM's manager creation, filled the way the user fills it: through FM's own
/// controls, whose events keep the wizard's count of filled fields right. Main thread only. No
/// method throws; a setter answers null when FM took the value and otherwise says why not.
/// </summary>
internal interface IManagerCreationScreen
{
    bool IsNameStepOpen();

    ManagerNamesRead ReadNames();

    string? SetNames(string firstName, string secondName);

    string? SetGender(bool female);

    /// <param name="nativeGameDate">FM's own date value, as a read of a person's date of birth kept it.</param>
    string? SetDateOfBirth(object nativeGameDate);
}
