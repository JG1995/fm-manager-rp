using System;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Core.Creation;
using FmManagerRp.Core.People;

namespace FmManagerRp.Adapter.Selection;

/// <summary>
/// Reads people for the interop trace as well: after each person that was read, it asks FM the
/// properties the selection contract names as trace probes, so that their answers pass the trace.
/// Nothing looks at the answers, and the person's read is returned as it was. The plugin composes
/// it only while the trace is on, because the probes are a read of their own that waits for FM.
/// </summary>
internal sealed class TraceProbingProfilePort : IPersonProfilePort
{
    private readonly IPersonProfilePort _inner;
    private readonly IGameInterop _interop;
    private readonly PersonDirectory _directory;

    /// <param name="interop">The traced game port: what is asked through it is what the trace records.</param>
    /// <param name="directory">Where the read that just succeeded saw the person.</param>
    public TraceProbingProfilePort(IPersonProfilePort inner, IGameInterop interop, PersonDirectory directory)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _interop = interop ?? throw new ArgumentNullException(nameof(interop));
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
    }

    public CreationReadResult<PersonRecord> ReadPerson(int uid, int? recordHint)
    {
        var read = _inner.ReadPerson(uid, recordHint);
        if (read.Succeeded && read.Value is not null && _directory.TryGet(uid, out var person))
        {
            AskProbes(person);
        }

        return read;
    }

    private void AskProbes(FmReference person)
    {
        var stage = new ReadStage();
        foreach (var probe in SelectionContract.Person.TraceProbes)
        {
            stage.Add(person, probe);
        }

        try
        {
            stage.Read(_interop);
        }
        catch (Exception)
        {
            // The probes are asked for the trace alone; a read of them that breaks changes nothing.
        }
    }
}
