namespace FmManagerRp.Core.People;

public interface IPersonSupplement
{
    bool TryRead(int uid, out PersonRecord? person);
}
