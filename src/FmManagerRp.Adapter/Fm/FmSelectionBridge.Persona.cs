using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;

namespace FmManagerRp.Adapter.Fm;

internal sealed partial class FmSelectionBridge
{
    public InteropReadResult ReadManagerPersonaMember(string member)
    {
        try
        {
            var persona = FindManagerPersona();
            if (persona is null)
            {
                return InteropReadResult.Failure(
                    "The manager-creation persona is not available. Open the manager-creation screen first.");
            }

            var getter = persona.GetType().GetMethod(
                "get_" + member,
                BindingFlags.Public | BindingFlags.Instance,
                null,
                Type.EmptyTypes,
                null);
            if (getter is null)
            {
                return InteropReadResult.Failure($"Manager persona member '{member}' is unavailable in this game build.");
            }

            return GetterValue(getter.Invoke(persona, null), member);
        }
        catch (Exception exception)
        {
            return InteropReadResult.Failure($"Manager persona member '{member}' is unreadable: {Message(exception)}");
        }
    }

    public InteropReadResult ReadCreatedManagerUid()
    {
        var read = ReadManagerPersonaMember(_contract.Layout.ManagerPersonaUidMember);
        return ResolveCreatedManagerUid(read, Volatile.Read(ref _humanManagerIndex));
    }

    internal static InteropReadResult ResolveCreatedManagerUid(InteropReadResult personaRead, int humanManagerIndex)
    {
        if (personaRead.Succeeded && personaRead.Value is InteropIntegerValue uid && uid.Value > 0)
        {
            return personaRead;
        }

        if (humanManagerIndex > 0)
        {
            return InteropReadResult.Success(InteropValue.FromInteger(humanManagerIndex));
        }

        if (!personaRead.Succeeded)
        {
            return InteropReadResult.Failure(
                personaRead.Error ?? "The manager-creation persona is unavailable.");
        }

        return personaRead.Value is InteropNullValue or InteropIntegerValue
            ? InteropReadResult.Success(InteropValue.Null)
            : personaRead;
    }

    public InteropActionResult WriteManagerPersonaMember(string member, InteropValue value)
    {
        try
        {
            var persona = FindManagerPersona();
            if (persona is null)
            {
                return InteropActionResult.Failure(
                    "The manager-creation persona is not available. Open the manager-creation screen first.");
            }

            if (!_managerProperties.TryGetId(member, out var propertyId))
            {
                return InteropActionResult.Failure($"Manager persona member '{member}' is unavailable in this game build.");
            }

            var typedValue = _types.NewTypedValue(value);
            if (!TryInsertPersona(persona, propertyId, typedValue, member, value, out var error))
            {
                return InteropActionResult.Failure(error);
            }

            return InteropActionResult.Ok();
        }
        catch (Exception exception)
        {
            return InteropActionResult.Failure($"Manager persona member '{member}' could not be written: {Message(exception)}");
        }
    }

    public InteropCommitResult CommitManagerCreation()
    {
        var eventSent = false;
        try
        {
            if (ConsumeObservedCommit())
            {
                return WaitForCreatedManagerUid()
                    ? InteropCommitResult.Committed()
                    : InteropCommitResult.Unconfirmed(
                        "FM's manager-creation event was observed but the created manager UID could not be confirmed.");
            }

            var subsystem = _types.GetSubsystem();
            if (subsystem is null)
            {
                return InteropCommitResult.Rejected("FM has not opened a game screen yet.");
            }

            var persona = FindManagerPersona();
            if (persona is null)
            {
                return InteropCommitResult.Rejected("The manager-creation persona is unavailable.");
            }

            object? target = null;
            try
            {
                var getInstance = _types.GameReferenceType.GetMethod(
                    "GetInstance",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    Type.EmptyTypes,
                    null);
                target = getInstance?.Invoke(null, null);
            }
            catch (Exception)
            {
                target = null;
            }

            var data = _types.NewReferenceTypedValue(persona);
            Volatile.Write(ref _suppressCommitCapture, true);
            try
            {
                _types.SendEvent.Invoke(subsystem, new[] { (object)AddManagerEvent, target!, data! });
                eventSent = true;
            }
            finally
            {
                Volatile.Write(ref _suppressCommitCapture, false);
            }

            return WaitForCreatedManagerUid()
                ? InteropCommitResult.Committed()
                : InteropCommitResult.Unconfirmed(
                    "FM did not confirm the created manager UID after the creation event.");
        }
        catch (Exception exception)
        {
            return eventSent
                ? InteropCommitResult.Unconfirmed($"Manager creation could not be confirmed: {Message(exception)}")
                : InteropCommitResult.Rejected($"FM rejected manager creation: {Message(exception)}");
        }
    }

    private bool ConsumeObservedCommit()
    {
        if (!Volatile.Read(ref _commitObserved))
        {
            return false;
        }

        Volatile.Write(ref _commitObserved, false);
        return true;
    }

    private bool WaitForCreatedManagerUid()
    {
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (wait.Elapsed < Longest)
        {
            PumpFor(TimeSpan.FromMilliseconds(100));
            var created = ReadCreatedManagerUid();
            if (created.Succeeded && created.Value is InteropIntegerValue uid && uid.Value > 0)
            {
                return true;
            }
        }

        return false;
    }

    private object? FindManagerPersona()
    {
        try
        {
            var unityObject = FmReflection.TryFind("UnityEngine.CoreModule", "UnityEngine.Object");
            if (unityObject is null)
            {
                return null;
            }

            var find = unityObject.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(method => method.Name == "FindObjectOfType"
                    && method.GetParameters().Length == 1
                    && method.GetParameters()[0].ParameterType == typeof(Type));
            var module = find?.Invoke(null, new object[] { _types.ManagerPersonaModuleType });
            if (module is null)
            {
                var all = unityObject.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(method => method.Name == "FindObjectsOfType"
                        && method.GetParameters().Length == 1
                        && method.GetParameters()[0].ParameterType == typeof(Type));
                if (all?.Invoke(null, new object[] { _types.ManagerPersonaModuleType }) is System.Collections.IEnumerable objects)
                {
                    module = objects.Cast<object>().FirstOrDefault();
                }
            }

            if (module is null)
            {
                return null;
            }

            object? property = null;
            var getter = module.GetType().GetMethod("get_m_managerPersonaReference", BindingFlags.Public | BindingFlags.Instance);
            if (getter is not null)
            {
                property = getter.Invoke(module, null);
            }

            if (property is null)
            {
                var field = module.GetType().GetField(
                    "m_managerPersonaReference",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                property = field?.GetValue(module);
            }

            return property;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool TryInsertPersona(
        object persona,
        uint propertyId,
        object typedValue,
        string member,
        InteropValue value,
        out string error)
    {
        var mutation = persona.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(method => method.Name == "InsertOrAssignWithNotify"
                && method.IsGenericMethodDefinition
                && method.GetParameters().Length == 3);
        if (mutation is not null)
        {
            var argumentType = value is InteropStringValue ? typeof(string) : typeof(int);
            var argument = value is InteropStringValue text ? (object)text.Value : (int)((InteropIntegerValue)value).Value;
            try
            {
                var closed = mutation.MakeGenericMethod(argumentType);
                closed.Invoke(persona, new[] { (object)propertyId, argument, member });
                error = string.Empty;
                return true;
            }
            catch (Exception exception)
            {
                error = $"Manager persona member '{member}' could not be written: {Message(exception)}";
                return false;
            }
        }

        error = "FM's manager persona does not expose a writable record in this game build.";
        return false;
    }

    private static InteropReadResult GetterValue(object? value, string member)
    {
        return value switch
        {
            null => InteropReadResult.Success(InteropValue.Null),
            string text => InteropReadResult.Success(InteropValue.FromString(text)),
            uint unsigned => InteropReadResult.Success(InteropValue.FromInteger(unsigned)),
            int integer => InteropReadResult.Success(InteropValue.FromInteger(integer)),
            long longValue => InteropReadResult.Success(InteropValue.FromInteger(longValue)),
            bool boolean => InteropReadResult.Success(InteropValue.FromBoolean(boolean)),
            _ => InteropReadResult.Failure($"Manager persona member '{member}' has an unsupported value type."),
        };
    }

    private static IReadOnlyList<int> ExtractUids(InteropValue? value)
    {
        if (value is not InteropListValue list)
        {
            return Array.Empty<int>();
        }

        return list.Items
            .OfType<InteropReferenceValue>()
            .Where(reference => reference.RecordKind == 1 && reference.Index > 0)
            .Select(reference => reference.Index)
            .Distinct()
            .ToArray();
    }

    private static string Message(Exception exception)
    {
        var inner = exception is TargetInvocationException { InnerException: { } innerException }
            ? innerException
            : exception;
        return inner.Message;
    }
}
