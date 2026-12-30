namespace FmManagerRp.Core.People;

public interface IPersonSource
{
    bool TryRead(int uid, out PersonRecord? person);
}
