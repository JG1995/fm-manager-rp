using System;
using System.Linq;
using System.Reflection;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// The FM27 interop types and members the adapter calls, found by name in the interop assemblies
/// BepInEx generates in the game folder. Resolving calls nothing in the game, so a test can check
/// every lookup against an installed game without starting it; a missing member throws, and the
/// live interop then stays unavailable instead of guessing.
/// </summary>
/// <remarks>
/// The member set and the way each is called are ported from ValueScout's game-action dispatcher
/// and Sensible Shortlists' channel reader, both proven against FM27 27.2.
/// </remarks>
internal sealed class FmInteropTypes
{
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;

    private FmInteropTypes()
    {
    }

    // FM.GamePlugin.GameInteropSubsystem: the queue between the UI and the simulation core.
    public Type Subsystem { get; private set; } = null!;

    public MethodInfo AddNode { get; private set; } = null!;

    public MethodInfo RemoveNode { get; private set; } = null!;

    public MethodInfo AddData { get; private set; } = null!;

    public MethodInfo SetTarget { get; private set; } = null!;

    public MethodInfo SetData { get; private set; } = null!;

    public MethodInfo ReleaseData { get; private set; } = null!;

    public MethodInfo OpenChannel { get; private set; } = null!;

    public MethodInfo CloseChannel { get; private set; } = null!;

    public MethodInfo UpdateChannelData { get; private set; } = null!;

    public MethodInfo SendEvent { get; private set; } = null!;

    public MethodInfo ProcessReplies { get; private set; } = null!;

    /// <summary>FM.UI.InteropDataHandler.OnChannelDataChanged, which receives every batch of values.</summary>
    public MethodInfo ChannelDataChanged { get; private set; } = null!;

    // SI.Bindable.Bindings: node keys and data slots.
    public ConstructorInfo KeyConstructor { get; private set; } = null!;

    public MethodInfo RootKey { get; private set; } = null!;

    public Type DataKey { get; private set; } = null!;

    public FieldInfo DataKeyValue { get; private set; } = null!;

    // SI.Bindable.Reference.Core.PropertyID
    public Type PropertyId { get; private set; } = null!;

    public ConstructorInfo PropertyIdConstructor { get; private set; } = null!;

    public FieldInfo PropertyIdValue { get; private set; } = null!;

    public MethodInfo PropertyIdToString { get; private set; } = null!;

    public Type PropertyIdList { get; private set; } = null!;

    public MethodInfo PropertyIdListCount { get; private set; } = null!;

    public MethodInfo PropertyIdListItem { get; private set; } = null!;

    // SI.Interop.InteropReference and its pairs.
    public Type Reference { get; private set; } = null!;

    public MethodInfo ReferenceGetProperties { get; private set; } = null!;

    public PropertyInfo ReferencePairs { get; private set; } = null!;

    public Type Pair { get; private set; } = null!;

    public FieldInfo PairId { get; private set; } = null!;

    public FieldInfo PairValue { get; private set; } = null!;

    public Type PairList { get; private set; } = null!;

    public MethodInfo PairListAdd { get; private set; } = null!;

    public MethodInfo PairListCount { get; private set; } = null!;

    public MethodInfo PairListItem { get; private set; } = null!;

    // SI.Core.TypedValue, records and numbers.
    public Type TypedValue { get; private set; } = null!;

    public MethodInfo TypedIsNull { get; private set; } = null!;

    public MethodInfo TypedDataType { get; private set; } = null!;

    public MethodInfo TypedAsString { get; private set; } = null!;

    public MethodInfo TypedGet { get; private set; } = null!;

    public MethodInfo TypedNull { get; private set; } = null!;

    public MethodInfo TypedCopy { get; private set; } = null!;

    public MethodInfo CreateString { get; private set; } = null!;

    public MethodInfo CreateBoolean { get; private set; } = null!;

    public MethodInfo CreateInt { get; private set; } = null!;

    public MethodInfo CreateLong { get; private set; } = null!;

    public MethodInfo CreateGeneric { get; private set; } = null!;

    public Type TypedValueList { get; private set; } = null!;

    public MethodInfo TypedValueListAdd { get; private set; } = null!;

    public MethodInfo TypedValueListCount { get; private set; } = null!;

    public MethodInfo TypedValueListItem { get; private set; } = null!;

    public Type Record { get; private set; } = null!;

    public MethodInfo RecordAdd { get; private set; } = null!;

    public MethodInfo RecordGetEnumerator { get; private set; } = null!;

    public MethodInfo RecordMoveNext { get; private set; } = null!;

    public MethodInfo RecordCurrent { get; private set; } = null!;

    public MethodInfo RecordEntryKey { get; private set; } = null!;

    public MethodInfo RecordEntryValue { get; private set; } = null!;

    public FieldInfo NumberKind { get; private set; } = null!;

    public FieldInfo NumberValue { get; private set; } = null!;

    public FieldInfo NumberSigned { get; private set; } = null!;

    public FieldInfo NumberUnsigned { get; private set; } = null!;

    public FieldInfo NumberFloating { get; private set; } = null!;

    // Il2CppInterop object plumbing.
    public MethodInfo ObjectGetIl2CppType { get; private set; } = null!;

    public MethodInfo TypeFullName { get; private set; } = null!;

    public MethodInfo TypeIsEnum { get; private set; } = null!;

    public PropertyInfo ObjectPointer { get; private set; } = null!;

    public MethodInfo SpanLength { get; private set; } = null!;

    public MethodInfo TryCastRecord { get; private set; } = null!;

    public MethodInfo TryCastTypedValueList { get; private set; } = null!;

    public MethodInfo TryCastReference { get; private set; } = null!;

    public MethodInfo UnboxNumber { get; private set; } = null!;

    public MethodInfo UnboxBoolean { get; private set; } = null!;

    public MethodInfo ConvertToInt64 { get; private set; } = null!;

    /// <summary>FM.UI.GameReference.Instance: the running game, when one is open.</summary>
    public MethodInfo GameReferenceInstance { get; private set; } = null!;

    public static FmInteropTypes Resolve()
    {
        var subsystem = FmAssemblies.Find("FM.GamePlugin", "FM.GamePlugin.GameInteropSubsystem");
        var handler = FmAssemblies.Find("FM.UI", "FM.UI.InteropDataHandler");
        var gameReference = FmAssemblies.Find("FM.UI", "FM.UI.GameReference");
        var bindings = FmAssemblies.Find("SI.Bindable", "SI.Bindable.Bindings");
        var key = FmAssemblies.Find("SI.Bindable", "SI.Bindable.Bindings+Key");
        var dataKey = FmAssemblies.Find("SI.Bindable", "SI.Bindable.Bindings+DataKey");
        var propertyId = FmAssemblies.Find("SI.Bindable.Reference.Core", "SI.Bindable.Reference.Core.PropertyID");
        var reference = FmAssemblies.Find("SI.Interop", "SI.Interop.InteropReference");
        var pair = FmAssemblies.Find("SI.Interop", "SI.Interop.InteropReference+Pair");
        var typedValue = FmAssemblies.Find("SI.Core", "SI.Core.TypedValue");
        var record = FmAssemblies.Find("SI.Core", "SI.Core.Record");
        var number = FmAssemblies.Find("SI.Core", "SI.Core.DynamicNumber");
        var union = FmAssemblies.Find("SI.Core", "SI.Core.DynamicNumber+Union");
        var il2CppObject = FmAssemblies.Find("Il2Cppmscorlib", "Il2CppSystem.Object");
        var il2CppType = FmAssemblies.Find("Il2Cppmscorlib", "Il2CppSystem.Type");
        var il2CppConvert = FmAssemblies.Find("Il2Cppmscorlib", "Il2CppSystem.Convert");
        var list = FmAssemblies.Find("Il2Cppmscorlib", "Il2CppSystem.Collections.Generic.List`1");
        var span = FmAssemblies.Find("Il2Cppmscorlib", "Il2CppSystem.ReadOnlySpan`1").MakeGenericType(typeof(ulong));
        var pairList = list.MakeGenericType(pair);
        var propertyIdList = list.MakeGenericType(propertyId);
        var typedValueList = list.MakeGenericType(typedValue);
        var objectBase = ObjectBaseOf(il2CppObject);
        var tryCast = GenericOnObjectBase(objectBase, "TryCast");
        var unbox = GenericOnObjectBase(objectBase, "Unbox");
        var enumerator = Member(
            record.GetMethod("GetEnumerator", Instance, null, Type.EmptyTypes, null),
            "Record.GetEnumerator");
        var current = Member(enumerator.ReturnType.GetMethod("get_Current", Instance), "Record enumerator Current");

        return new FmInteropTypes
        {
            Subsystem = subsystem,
            AddNode = Member(subsystem.GetMethod("AddNode", new[] { key, key, propertyId }), "GameInteropSubsystem.AddNode"),
            RemoveNode = Member(subsystem.GetMethod("RemoveNode", new[] { key }), "GameInteropSubsystem.RemoveNode"),
            AddData = Member(subsystem.GetMethod("AddData", new[] { dataKey }), "GameInteropSubsystem.AddData"),
            SetTarget = Member(subsystem.GetMethod("SetTarget", new[] { key, dataKey }), "GameInteropSubsystem.SetTarget"),
            SetData = Member(subsystem.GetMethod("SetData", new[] { dataKey, typedValue }), "GameInteropSubsystem.SetData"),
            ReleaseData = Member(subsystem.GetMethod("ReleaseData", new[] { dataKey }), "GameInteropSubsystem.ReleaseData"),
            OpenChannel = Member(
                subsystem.GetMethod("OpenChannel", new[] { reference, propertyId, key }),
                "GameInteropSubsystem.OpenChannel"),
            CloseChannel = Member(subsystem.GetMethod("CloseChannel", new[] { key }), "GameInteropSubsystem.CloseChannel"),
            UpdateChannelData = Member(
                subsystem.GetMethod("UpdateChannelData", new[] { key, typedValue }),
                "GameInteropSubsystem.UpdateChannelData"),
            SendEvent = Member(
                subsystem.GetMethod("SendEvent", new[] { typeof(uint), reference, typedValue }),
                "GameInteropSubsystem.SendEvent"),
            ProcessReplies = Member(
                subsystem.GetMethod("ProcessReplies", Instance | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null),
                "GameInteropSubsystem.ProcessReplies"),
            ChannelDataChanged = Member(
                handler.GetMethod("OnChannelDataChanged", Instance),
                "InteropDataHandler.OnChannelDataChanged"),
            KeyConstructor = Member(key.GetConstructor(new[] { typeof(ulong) }), "Bindings.Key(ulong)"),
            RootKey = Member(bindings.GetMethod("get_RootKey", Static), "Bindings.RootKey"),
            DataKey = dataKey,
            DataKeyValue = Member(dataKey.GetField("m_key"), "Bindings.DataKey.m_key"),
            PropertyId = propertyId,
            PropertyIdConstructor = Member(propertyId.GetConstructor(new[] { typeof(uint) }), "PropertyID(uint)"),
            PropertyIdValue = Member(propertyId.GetField("id"), "PropertyID.id"),
            PropertyIdToString = Member(
                propertyId.GetMethod("ToString", Instance, null, Type.EmptyTypes, null),
                "PropertyID.ToString"),
            PropertyIdList = propertyIdList,
            PropertyIdListCount = Member(propertyIdList.GetMethod("get_Count", Instance), "List<PropertyID>.Count"),
            PropertyIdListItem = Member(propertyIdList.GetMethod("get_Item", Instance), "List<PropertyID>.Item"),
            Reference = reference,
            ReferenceGetProperties = Member(
                reference.GetMethod("GetProperties", new[] { propertyIdList }),
                "InteropReference.GetProperties"),
            ReferencePairs = Member(reference.GetProperty("m_id", Instance), "InteropReference.m_id"),
            Pair = pair,
            PairId = Member(pair.GetField("m_id"), "InteropReference.Pair.m_id"),
            PairValue = Member(pair.GetField("m_value"), "InteropReference.Pair.m_value"),
            PairList = pairList,
            PairListAdd = Member(pairList.GetMethod("Add", new[] { pair }), "List<Pair>.Add"),
            PairListCount = Member(pairList.GetMethod("get_Count", Instance), "List<Pair>.Count"),
            PairListItem = Member(pairList.GetMethod("get_Item", Instance), "List<Pair>.Item"),
            TypedValue = typedValue,
            TypedIsNull = Member(typedValue.GetMethod("get_IsNull", Instance), "TypedValue.IsNull"),
            TypedDataType = Member(typedValue.GetMethod("get_DataType", Instance), "TypedValue.DataType"),
            TypedAsString = Member(
                typedValue.GetMethod("AsString", Instance, null, Type.EmptyTypes, null),
                "TypedValue.AsString"),
            TypedGet = Member(
                typedValue.GetMethods(Instance).SingleOrDefault(method => method.Name == "Get"
                    && !method.IsGenericMethodDefinition
                    && method.GetParameters().Length == 0),
                "TypedValue.Get()"),
            TypedNull = Member(typedValue.GetMethod("get_Null", Static), "TypedValue.Null"),
            TypedCopy = Member(typedValue.GetMethod("CreateCopyFrom", new[] { typedValue }), "TypedValue.CreateCopyFrom"),
            CreateString = Member(typedValue.GetMethod("Create", new[] { typeof(string) }), "TypedValue.Create(string)"),
            CreateBoolean = Member(typedValue.GetMethod("Create", new[] { typeof(bool) }), "TypedValue.Create(bool)"),
            CreateInt = Member(typedValue.GetMethod("Create", new[] { typeof(int) }), "TypedValue.Create(int)"),
            CreateLong = Member(typedValue.GetMethod("Create", new[] { typeof(long) }), "TypedValue.Create(long)"),
            CreateGeneric = Member(
                typedValue.GetMethods(Static).SingleOrDefault(method => method.Name == "Create"
                    && method.IsGenericMethodDefinition
                    && method.GetParameters().Length == 1),
                "TypedValue.Create<T>"),
            TypedValueList = typedValueList,
            TypedValueListAdd = Member(typedValueList.GetMethod("Add", new[] { typedValue }), "List<TypedValue>.Add"),
            TypedValueListCount = Member(typedValueList.GetMethod("get_Count", Instance), "List<TypedValue>.Count"),
            TypedValueListItem = Member(typedValueList.GetMethod("get_Item", Instance), "List<TypedValue>.Item"),
            Record = record,
            RecordAdd = Member(record.GetMethod("Add", new[] { typeof(uint), typedValue }), "Record.Add"),
            RecordGetEnumerator = enumerator,
            RecordMoveNext = Member(enumerator.ReturnType.GetMethod("MoveNext", Instance), "Record enumerator MoveNext"),
            RecordCurrent = current,
            RecordEntryKey = Member(current.ReturnType.GetMethod("get_Key", Instance), "Record entry Key"),
            RecordEntryValue = Member(current.ReturnType.GetMethod("get_Value", Instance), "Record entry Value"),
            NumberKind = Member(number.GetField("_Kind_k__BackingField"), "DynamicNumber kind"),
            NumberValue = Member(number.GetField("m_value"), "DynamicNumber.m_value"),
            NumberSigned = Member(union.GetField("SignedWhole"), "DynamicNumber.Union.SignedWhole"),
            NumberUnsigned = Member(union.GetField("UnsignedWhole"), "DynamicNumber.Union.UnsignedWhole"),
            NumberFloating = Member(union.GetField("FloatingPoint"), "DynamicNumber.Union.FloatingPoint"),
            ObjectGetIl2CppType = Member(
                il2CppObject.GetMethod("GetIl2CppType", Instance, null, Type.EmptyTypes, null),
                "Il2CppSystem.Object.GetIl2CppType"),
            TypeFullName = Member(il2CppType.GetMethod("get_FullName", Instance), "Il2CppSystem.Type.FullName"),
            TypeIsEnum = Member(il2CppType.GetMethod("get_IsEnum", Instance), "Il2CppSystem.Type.IsEnum"),
            ObjectPointer = Member(objectBase.GetProperty("Pointer", Instance), "Il2CppObjectBase.Pointer"),
            SpanLength = Member(span.GetMethod("get_Length", Instance), "ReadOnlySpan<ulong>.Length"),
            TryCastRecord = tryCast.MakeGenericMethod(record),
            TryCastTypedValueList = tryCast.MakeGenericMethod(typedValueList),
            TryCastReference = tryCast.MakeGenericMethod(reference),
            UnboxNumber = unbox.MakeGenericMethod(number),
            UnboxBoolean = unbox.MakeGenericMethod(typeof(bool)),
            ConvertToInt64 = Member(
                il2CppConvert.GetMethod("ToInt64", new[] { il2CppObject }),
                "Il2CppSystem.Convert.ToInt64(Object)"),
            GameReferenceInstance = Member(gameReference.GetMethod("get_Instance", Static), "GameReference.Instance"),
        };
    }

    public static T Member<T>(T? member, string name)
        where T : class =>
        member ?? throw new InvalidOperationException($"FM interop member '{name}' is unavailable in this game build.");

    private static Type ObjectBaseOf(Type il2CppObject)
    {
        var type = il2CppObject.BaseType;
        while (type is not null && type.Name != "Il2CppObjectBase")
        {
            type = type.BaseType;
        }

        return type ?? throw new InvalidOperationException("Il2CppObjectBase is unavailable in this game build.");
    }

    private static MethodInfo GenericOnObjectBase(Type objectBase, string name) =>
        Member(
            objectBase.GetMethods(Instance).SingleOrDefault(method => method.Name == name
                && method.IsGenericMethodDefinition
                && method.GetParameters().Length == 0),
            $"Il2CppObjectBase.{name}");
}
