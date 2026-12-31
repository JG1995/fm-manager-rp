using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using FmManagerRp.Adapter.Interop;
using FmManagerRp.Adapter.Selection;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// The FM27 interop types and members the live selection path uses, resolved at run time from the
/// interop assemblies BepInEx generated into the game folder. No game assembly is referenced at
/// build time, and a missing member fails closed when the bridge is installed.
/// </summary>
internal sealed class FmTypes
{
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;
    private const uint DrefKey = 1685218662; // "dref"
    private const uint GuidKey = 1198877028; // "Guid"

    public Type SubsystemType { get; private set; } = null!;
    public Type InteropReferenceType { get; private set; } = null!;
    public Type PairType { get; private set; } = null!;
    public Type PairListType { get; private set; } = null!;
    public Type TypedValueType { get; private set; } = null!;
    public Type RecordType { get; private set; } = null!;
    public Type PropertyIdType { get; private set; } = null!;
    public Type BindingsKeyType { get; private set; } = null!;
    public Type Il2CppObjectType { get; private set; } = null!;
    public Type Il2CppObjectBaseType { get; private set; } = null!;
    public Type DynamicNumberType { get; private set; } = null!;
    public Type DynamicNumberUnionType { get; private set; } = null!;
    public Type PersonReferenceType { get; private set; } = null!;
    public Type PersonSearchReferenceType { get; private set; } = null!;
    public Type ManagerPersonaReferenceType { get; private set; } = null!;
    public Type ManagerPersonaModuleType { get; private set; } = null!;
    public Type DynamicReferenceType { get; private set; } = null!;
    public Type GameReferenceType { get; private set; } = null!;
    public Type InteropDataHandlerType { get; private set; } = null!;
    public Type GameSubsystemsType { get; private set; } = null!;

    public MethodInfo AddNode { get; private set; } = null!;
    public MethodInfo RemoveNode { get; private set; } = null!;
    public MethodInfo OpenChannel { get; private set; } = null!;
    public MethodInfo CloseChannel { get; private set; } = null!;
    public MethodInfo SendEvent { get; private set; } = null!;
    public MethodInfo ProcessReplies { get; private set; } = null!;
    public MethodInfo SendRequests { get; private set; } = null!;
    public MethodInfo WaitForReplies { get; private set; } = null!;
    public MethodInfo OnChannelDataChanged { get; private set; } = null!;
    public MethodInfo SpanLength { get; private set; } = null!;
    public MethodInfo ListCount { get; private set; } = null!;
    public MethodInfo ListItem { get; private set; } = null!;
    public MethodInfo TypedIsNull { get; private set; } = null!;
    public MethodInfo TypedDataType { get; private set; } = null!;
    public MethodInfo TypedAsString { get; private set; } = null!;
    public MethodInfo TypedGet { get; private set; } = null!;
    public MethodInfo TypedAs { get; private set; } = null!;
    public MethodInfo TypeFullName { get; private set; } = null!;
    public MethodInfo TryCastRecord { get; private set; } = null!;
    public MethodInfo TryCastTypedValueList { get; private set; } = null!;
    public MethodInfo TryCastReference { get; private set; } = null!;
    public MethodInfo UnboxNumber { get; private set; } = null!;
    public MethodInfo ReferenceTryGetValue { get; private set; } = null!;
    public MethodInfo RecordEnumeratorMethod { get; private set; } = null!;
    public MethodInfo EnumeratorMoveNext { get; private set; } = null!;
    public MethodInfo EnumeratorCurrent { get; private set; } = null!;
    public MethodInfo EntryKey { get; private set; } = null!;
    public MethodInfo EntryValue { get; private set; } = null!;
    public FieldInfo NumberKind { get; private set; } = null!;
    public FieldInfo NumberValue { get; private set; } = null!;
    public FieldInfo UnionSigned { get; private set; } = null!;
    public FieldInfo UnionUnsigned { get; private set; } = null!;
    public FieldInfo UnionFloating { get; private set; } = null!;
    public PropertyInfo PointerProperty { get; private set; } = null!;
    public ConstructorInfo PairListConstructor { get; private set; } = null!;
    public ConstructorInfo PersonReferenceConstructor { get; private set; } = null!;
    public ConstructorInfo PersonSearchReferenceConstructor { get; private set; } = null!;
    public ConstructorInfo PropertyIdConstructor { get; private set; } = null!;
    public ConstructorInfo BindingsKeyConstructor { get; private set; } = null!;
    public MethodInfo PropertyIdToString { get; private set; } = null!;
    public MethodInfo PropertyIdGetId { get; private set; } = null!;
    public MethodInfo CreateString { get; private set; } = null!;
    public MethodInfo CreateBool { get; private set; } = null!;
    public MethodInfo CreateInt { get; private set; } = null!;
    public MethodInfo CreateLong { get; private set; } = null!;
    public MethodInfo CreateUnsigned { get; private set; } = null!;
    public MethodInfo CreateGeneric { get; private set; } = null!;
    public MethodInfo CreateRecord { get; private set; } = null!;
    public MethodInfo RecordAdd { get; private set; } = null!;

    public static FmTypes Resolve()
    {
        var subsystem = Find("FM.GamePlugin", "FM.GamePlugin.GameInteropSubsystem");
        var reference = Find("SI.Interop", "SI.Interop.InteropReference");
        var pair = Find("SI.Interop", "SI.Interop.InteropReference+Pair");
        var typedValue = Find("SI.Core", "SI.Core.TypedValue");
        var record = Find("SI.Core", "SI.Core.Record");
        var number = Find("SI.Core", "SI.Core.DynamicNumber");
        var union = Find("SI.Core", "SI.Core.DynamicNumber+Union");
        var propertyId = Find("SI.Bindable.Reference.Core", "SI.Bindable.Reference.Core.PropertyID");
        var bindingsKey = Find("SI.Bindable", "SI.Bindable.Bindings+Key");
        var handler = Find("FM.UI", "FM.UI.InteropDataHandler");
        var subsystemRegistry = Find("SI.Core", "SI.Core.GameSubsystems");
        var il2CppObject = Find("Il2Cppmscorlib", "Il2CppSystem.Object");
        var il2CppType = Find("Il2Cppmscorlib", "Il2CppSystem.Type");
        var list = Find("Il2Cppmscorlib", "Il2CppSystem.Collections.Generic.List`1");
        var pairList = list.MakeGenericType(pair);
        var typedValueList = list.MakeGenericType(typedValue);
        var span = Find("Il2Cppmscorlib", "Il2CppSystem.ReadOnlySpan`1").MakeGenericType(typeof(ulong));
        var objectBase = il2CppObject.BaseType;
        while (objectBase is not null && objectBase.Name != "Il2CppObjectBase")
        {
            objectBase = objectBase.BaseType;
        }

        if (objectBase is null)
        {
            throw new InvalidOperationException("Il2CppObjectBase is unavailable in this game build.");
        }

        var tryCast = Generic(objectBase, "TryCast");
        var unbox = Generic(objectBase, "Unbox");
        var enumerator = Member(
            record.GetMethod("GetEnumerator", Instance, null, Type.EmptyTypes, null),
            "Record.GetEnumerator");
        var current = Member(enumerator.ReturnType.GetMethod("get_Current", Instance), "Record enumerator Current");
        var create = typedValue.GetMethods(Static)
            .Single(method => method.Name == "Create" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1);

        return new FmTypes
        {
            SubsystemType = subsystem,
            InteropReferenceType = reference,
            PairType = pair,
            PairListType = pairList,
            TypedValueType = typedValue,
            RecordType = record,
            PropertyIdType = propertyId,
            BindingsKeyType = bindingsKey,
            Il2CppObjectType = il2CppObject,
            Il2CppObjectBaseType = objectBase,
            DynamicNumberType = number,
            DynamicNumberUnionType = union,
            PersonReferenceType = Find("FM.UI", "FM.UI.PersonReference"),
            PersonSearchReferenceType = Find("FM.UI", "FM.UI.PersonSearchReference"),
            ManagerPersonaReferenceType = Find("FM.UI", "FM.UI.ManagerPersonaReference"),
            ManagerPersonaModuleType = Find("FM.UI", "FM.UI.ManagerPersonaModule"),
            DynamicReferenceType = Find("SI.Bindable", "SI.Bindable.DynamicReference"),
            GameReferenceType = Find("FM.UI", "FM.UI.GameReference"),
            InteropDataHandlerType = handler,
            GameSubsystemsType = subsystemRegistry,
            AddNode = Member(
                subsystem.GetMethod("AddNode", new[] { bindingsKey, bindingsKey, propertyId }),
                "GameInteropSubsystem.AddNode"),
            RemoveNode = Member(
                subsystem.GetMethod("RemoveNode", new[] { bindingsKey }),
                "GameInteropSubsystem.RemoveNode"),
            OpenChannel = Member(
                subsystem.GetMethod("OpenChannel", new[] { reference, propertyId, bindingsKey }),
                "GameInteropSubsystem.OpenChannel"),
            CloseChannel = Member(
                subsystem.GetMethod("CloseChannel", new[] { bindingsKey }),
                "GameInteropSubsystem.CloseChannel"),
            SendEvent = Member(
                subsystem.GetMethod("SendEvent", new[] { typeof(uint), reference, typedValue }),
                "GameInteropSubsystem.SendEvent"),
            ProcessReplies = Member(
                subsystem.GetMethod("ProcessReplies", Instance, null, Type.EmptyTypes, null),
                "GameInteropSubsystem.ProcessReplies"),
            SendRequests = Member(
                subsystem.GetMethod("SendRequests", Instance, null, Type.EmptyTypes, null),
                "GameInteropSubsystem.SendRequests"),
            WaitForReplies = Member(
                subsystem.GetMethod("WaitForReplies", new[] { typeof(int) }),
                "GameInteropSubsystem.WaitForReplies"),
            OnChannelDataChanged = Member(
                handler.GetMethod("OnChannelDataChanged", Instance),
                "InteropDataHandler.OnChannelDataChanged"),
            SpanLength = Member(span.GetMethod("get_Length", Instance), "ReadOnlySpan< ulong>.Length"),
            ListCount = Member(typedValueList.GetMethod("get_Count", Instance), "List<TypedValue>.Count"),
            ListItem = Member(typedValueList.GetMethod("get_Item", Instance), "List<TypedValue>.Item"),
            TypedIsNull = Member(typedValue.GetMethod("get_IsNull", Instance), "TypedValue.IsNull"),
            TypedDataType = Member(typedValue.GetMethod("get_DataType", Instance), "TypedValue.DataType"),
            TypedAsString = Member(typedValue.GetMethod("AsString", Instance, null, Type.EmptyTypes, null), "TypedValue.AsString"),
            TypedGet = Member(
                typedValue.GetMethods(Instance).Single(method => method.Name == "Get"
                    && !method.IsGenericMethodDefinition
                    && method.GetParameters().Length == 0),
                "TypedValue.Get"),
            TypedAs = Member(
                typedValue.GetMethods(Instance).Single(method => method.Name == "As"
                    && method.IsGenericMethodDefinition
                    && method.GetParameters().Length == 0),
                "TypedValue.As"),
            TypeFullName = Member(il2CppType.GetMethod("get_FullName", Instance), "Il2CppSystem.Type.FullName"),
            TryCastRecord = tryCast.MakeGenericMethod(record),
            TryCastTypedValueList = tryCast.MakeGenericMethod(typedValueList),
            TryCastReference = tryCast.MakeGenericMethod(reference),
            UnboxNumber = unbox.MakeGenericMethod(number),
            ReferenceTryGetValue = Member(
                reference.GetMethod("TryGetValue", new[] { typeof(uint), typeof(int).MakeByRefType() }),
                "InteropReference.TryGetValue"),
            RecordEnumeratorMethod = enumerator,
            EnumeratorMoveNext = Member(enumerator.ReturnType.GetMethod("MoveNext", Instance), "Record enumerator MoveNext"),
            EnumeratorCurrent = current,
            EntryKey = Member(current.ReturnType.GetMethod("get_Key", Instance), "Record entry Key"),
            EntryValue = Member(current.ReturnType.GetMethod("get_Value", Instance), "Record entry Value"),
            NumberKind = Member(number.GetField("_Kind_k__BackingField"), "DynamicNumber kind"),
            NumberValue = Member(number.GetField("m_value"), "DynamicNumber.m_value"),
            UnionSigned = Member(union.GetField("SignedWhole"), "DynamicNumber Union.SignedWhole"),
            UnionUnsigned = Member(union.GetField("UnsignedWhole"), "DynamicNumber Union.UnsignedWhole"),
            UnionFloating = Member(union.GetField("FloatingPoint"), "DynamicNumber Union.FloatingPoint"),
            PointerProperty = Member(objectBase.GetProperty("Pointer", Instance), "Il2CppObjectBase.Pointer"),
            PairListConstructor = Member(
                pairList.GetConstructor(Instance, null, Type.EmptyTypes, null),
                "List<Pair>()"),
            PersonReferenceConstructor = Member(
                Find("FM.UI", "FM.UI.PersonReference").GetConstructor(new[] { pairList }),
                "PersonReference(List<Pair>)"),
            PersonSearchReferenceConstructor = Member(
                Find("FM.UI", "FM.UI.PersonSearchReference").GetConstructor(new[] { pairList }),
                "PersonSearchReference(List<Pair>)"),
            PropertyIdConstructor = Member(propertyId.GetConstructor(new[] { typeof(uint) }), "PropertyID(uint)"),
            BindingsKeyConstructor = Member(bindingsKey.GetConstructor(new[] { typeof(ulong) }), "Bindings.Key(ulong)"),
            PropertyIdToString = Member(
                propertyId.GetMethod("ToString", Instance, null, Type.EmptyTypes, null),
                "PropertyID.ToString"),
            PropertyIdGetId = Member(propertyId.GetMethod("get_ID", Instance, null, Type.EmptyTypes, null), "PropertyID.ID"),
            CreateString = Member(typedValue.GetMethod("Create", new[] { typeof(string) }), "TypedValue.Create(string)"),
            CreateBool = Member(typedValue.GetMethod("Create", new[] { typeof(bool) }), "TypedValue.Create(bool)"),
            CreateInt = Member(typedValue.GetMethod("Create", new[] { typeof(int) }), "TypedValue.Create(int)"),
            CreateLong = Member(typedValue.GetMethod("Create", new[] { typeof(long) }), "TypedValue.Create(long)"),
            CreateUnsigned = Member(typedValue.GetMethod("Create", new[] { typeof(ulong) }), "TypedValue.Create(ulong)"),
            CreateGeneric = create,
            CreateRecord = create.MakeGenericMethod(record),
            RecordAdd = Member(record.GetMethod("Add", new[] { typeof(uint), typedValue }), "Record.Add(uint, TypedValue)"),
        };
    }

    public static T Member<T>(T? member, string name)
        where T : class =>
        member ?? throw new InvalidOperationException($"FM interop member '{name}' is unavailable in this game build.");

    public static Type Find(string assemblyName, string typeName) =>
        FmReflection.TryFind(assemblyName, typeName)
        ?? throw new InvalidOperationException(
            $"FM interop type '{typeName}' was not found in {assemblyName}.");

    public object NewPairList(IEnumerable<(uint Id, int Value)> pairs)
    {
        var list = PairListConstructor.Invoke(Array.Empty<object>());
        var add = PairListType.GetMethod("Add", new[] { PairType })
            ?? throw new InvalidOperationException("List<Pair>.Add is unavailable.");
        foreach (var (id, value) in pairs)
        {
            var pair = Activator.CreateInstance(PairType)!;
            FmReflection.Set(pair, "m_id", id);
            FmReflection.Set(pair, "m_value", value);
            add.Invoke(list, new[] { pair });
        }

        return list;
    }

    public object NewPersonReference(IEnumerable<(uint Id, int Value)> pairs) =>
        PersonReferenceConstructor.Invoke(new[] { NewPairList(pairs) });

    public object NewPersonSearchReference(IEnumerable<(uint Id, int Value)> pairs) =>
        PersonSearchReferenceConstructor.Invoke(new[] { NewPairList(pairs) });

    public object NewPropertyId(uint id) => PropertyIdConstructor.Invoke(new object[] { id });

    public object NewKey(ulong number) => BindingsKeyConstructor.Invoke(new object[] { number });

    public object NewDefaultKey() => Activator.CreateInstance(BindingsKeyType)!;

    public object NewTypedValue(InteropValue value)
    {
        switch (value)
        {
            case InteropStringValue text:
                return CreateString.Invoke(null, new object[] { text.Value })!;
            case InteropBooleanValue boolean:
                return CreateBool.Invoke(null, new object[] { boolean.Value })!;
            case InteropIntegerValue integer:
                if (integer.Value >= int.MinValue && integer.Value <= int.MaxValue)
                {
                    return CreateInt.Invoke(null, new object[] { (int)integer.Value })!;
                }

                if (integer.Value >= long.MinValue && integer.Value <= long.MaxValue)
                {
                    return CreateLong.Invoke(null, new object[] { integer.Value })!;
                }

                throw new InvalidOperationException("The value is outside FM's integer range.");
            default:
                throw new InvalidOperationException($"FM cannot receive a {value.GetType().Name} value.");
        }
    }

    public object? NewReferenceTypedValue(object reference)
    {
        var type = reference.GetType();
        try
        {
            return CreateGeneric.MakeGenericMethod(type).Invoke(null, new[] { reference });
        }
        catch (Exception)
        {
            try
            {
                return CreateGeneric.MakeGenericMethod(DynamicReferenceType).Invoke(null, new[] { reference });
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    public object NewRecordValue(IEnumerable<(uint Key, object TypedValue)> items, out object record)
    {
        record = Activator.CreateInstance(RecordType)!;
        foreach (var (key, value) in items)
        {
            RecordAdd.Invoke(record, new object[] { key, value });
        }

        return CreateRecord.Invoke(null, new[] { record })!;
    }

    public bool TryReadPair(object reference, out uint key, out int value, uint wantedKey)
    {
        var args = new object[] { wantedKey, 0 };
        var found = (bool)ReferenceTryGetValue.Invoke(reference, args)!;
        key = wantedKey;
        value = (int)args[1];
        return found;
    }

    public bool TryReadDref(object reference, out int combined)
    {
        var args = new object[] { DrefKey, 0 };
        var found = (bool)ReferenceTryGetValue.Invoke(reference, args)!;
        combined = (int)args[1];
        return found;
    }

    public bool TryReadGuid(object reference, out int guid)
    {
        var args = new object[] { GuidKey, 0 };
        var found = (bool)ReferenceTryGetValue.Invoke(reference, args)!;
        guid = (int)args[1];
        return found;
    }

    public string DescribeProperty(uint id)
    {
        try
        {
            var property = NewPropertyId(id);
            var description = PropertyIdToString.Invoke(property, null) as string;
            if (!string.IsNullOrEmpty(description))
            {
                var separator = description.IndexOf(':');
                return separator > 0 ? description.Substring(0, separator) : description;
            }
        }
        catch (Exception)
        {
            // Fall through to the numeric id.
        }

        return id.ToString(CultureInfo.InvariantCulture);
    }

    public object? GetSubsystem()
    {
        try
        {
            var get = GameSubsystemsType.GetMethods(Static)
                .FirstOrDefault(method => method.Name == "Get"
                    && method.IsGenericMethodDefinition
                    && method.GetParameters().Length == 0);
            if (get is null)
            {
                return null;
            }

            return get.MakeGenericMethod(SubsystemType).Invoke(null, null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static MethodInfo Generic(Type type, string name) =>
        Member(
            type.GetMethods(Instance).SingleOrDefault(method => method.Name == name
                && method.IsGenericMethodDefinition
                && method.GetParameters().Length == 0),
            $"Il2CppObjectBase.{name}");
}
