namespace FmManagerRp.Core.People;

public sealed record PersonTraits(bool IsGenerated, bool IsNewgen, bool IsHumanManaged, bool IsRetired)
{
    public static PersonTraits Real { get; } = new(false, false, false, false);
}
