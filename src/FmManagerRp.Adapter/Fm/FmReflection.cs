using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// Finds FM27's generated interop types and members at run time, so the adapter builds without
/// the game's proprietary assemblies and fails closed when a member is missing.
/// </summary>
internal static class FmReflection
{
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;

    public static Type? TryFind(string assemblyName, string typeName)
    {
        try
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(candidate => candidate.GetName().Name == assemblyName)
                ?? LoadInterop(assemblyName);
            var type = assembly.GetType(typeName, throwOnError: false);
            if (type is not null)
            {
                return type;
            }

            foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = loaded.GetType(typeName, throwOnError: false);
                if (type is not null)
                {
                    return type;
                }
            }
        }
        catch (Exception)
        {
            return null;
        }

        return null;
    }

    public static Type Find(string assemblyName, string typeName) =>
        TryFind(assemblyName, typeName)
        ?? throw new InvalidOperationException($"{typeName} was not found in {assemblyName}.");

    public static object? InvokeStatic(Type type, string methodName, params object?[] args) =>
        InvokeMember(type, null, methodName, args, Static);

    public static object? Invoke(object target, string methodName, params object?[] args) =>
        InvokeMember(target.GetType(), target, methodName, args, Instance);

    public static object? GetStatic(Type type, string memberName)
    {
        var property = type.GetProperty(memberName, Static);
        if (property is not null)
        {
            return property.GetValue(null);
        }

        var field = type.GetField(memberName, Static);
        return field?.GetValue(null);
    }

    public static object? Get(object target, string memberName)
    {
        var type = target.GetType();
        var property = type.GetProperty(memberName, Instance);
        if (property is not null)
        {
            return property.GetValue(target);
        }

        var field = type.GetField(memberName, Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return field?.GetValue(target);
    }

    public static void Set(object target, string memberName, object? value)
    {
        var type = target.GetType();
        var property = type.GetProperty(memberName, Instance);
        if (property is not null)
        {
            property.SetValue(target, value);
            return;
        }

        var field = type.GetField(memberName, Instance | BindingFlags.NonPublic | BindingFlags.Public)
            ?? throw new MissingMemberException(type.FullName, memberName);
        field.SetValue(target, value);
    }

    public static object? New(Type type, params object?[] args)
    {
        var constructor = type.GetConstructors(Instance)
            .FirstOrDefault(candidate => Matches(candidate.GetParameters(), args));
        if (constructor is null)
        {
            throw new MissingMethodException(type.FullName, ".ctor");
        }

        return constructor.Invoke(args);
    }

    public static object? InvokeMember(
        Type type,
        object? target,
        string name,
        object?[] args,
        BindingFlags flags)
    {
        var candidates = type.GetMethods(flags)
            .Where(method => method.Name == name && Matches(method.GetParameters(), args))
            .ToArray();
        if (candidates.Length == 0)
        {
            throw new MissingMethodException(type.FullName, name);
        }

        var selected = candidates.FirstOrDefault(method => method.GetParameters()
            .Select((parameter, index) => args[index] is null || parameter.ParameterType.IsInstanceOfType(args[index]))
            .All(match => match)) ?? candidates[0];
        return selected.Invoke(target, args);
    }

    public static object? InvokeGeneric(
        Type type,
        object? target,
        string name,
        Type genericArgument,
        params object?[] args)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            .FirstOrDefault(candidate => candidate.Name == name
                && candidate.IsGenericMethodDefinition
                && candidate.GetGenericArguments().Length == 1
                && Matches(candidate.GetParameters(), args))
            ?? throw new MissingMethodException(type.FullName, name);
        return method.MakeGenericMethod(genericArgument).Invoke(target, args);
    }

    private static bool Matches(ParameterInfo[] parameters, object?[] args)
    {
        if (parameters.Length != args.Length)
        {
            return false;
        }

        for (var index = 0; index < parameters.Length; index++)
        {
            var argument = args[index];
            if (argument is null)
            {
                if (parameters[index].ParameterType.IsValueType)
                {
                    return false;
                }

                continue;
            }

            var parameterType = parameters[index].ParameterType;
            if (!parameterType.IsInstanceOfType(argument)
                && parameterType != argument.GetType())
            {
                return false;
            }
        }

        return true;
    }

    public static IReadOnlyList<object> Enumerate(object? enumerable)
    {
        if (enumerable is null)
        {
            return Array.Empty<object>();
        }

        if (enumerable is IEnumerable sequence)
        {
            var items = new List<object>();
            foreach (var item in sequence)
            {
                if (item is not null)
                {
                    items.Add(item);
                }
            }

            return items;
        }

        var length = Get(enumerable!, "Length") ?? Get(enumerable!, "Count");
        if (length is not int count)
        {
            return Array.Empty<object>();
        }

        var value = new List<object>(count);
        var getValue = enumerable.GetType().GetMethod("GetValue", new[] { typeof(int) });
        var getItem = enumerable.GetType().GetProperty("Item", Instance)?.GetMethod;
        for (var index = 0; index < count; index++)
        {
            object? item;
            if (getValue is not null)
            {
                item = getValue.Invoke(enumerable, new object[] { index });
            }
            else if (getItem is not null)
            {
                item = getItem.Invoke(enumerable, new object[] { index });
            }
            else if (enumerable is IEnumerable fallback)
            {
                item = fallback.Cast<object?>().ElementAtOrDefault(index);
            }
            else
            {
                break;
            }

            if (item is not null)
            {
                value.Add(item);
            }
        }

        return value;
    }

    private static Assembly LoadInterop(string assemblyName)
    {
        try
        {
            return Assembly.Load(assemblyName);
        }
        catch (Exception)
        {
            var path = Path.Combine(Paths.BepInExRootPath, "interop", assemblyName + ".dll");
            return Assembly.LoadFrom(path);
        }
    }
}

/// <summary>Maps FM's runtime property names to their opaque numeric ids.</summary>
internal sealed class FmPropertyCatalog
{
    private readonly Type _propertyIdType;
    private readonly MethodInfo _propertyIdToString;
    private readonly Dictionary<string, uint> _idsByName = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, string> _namesById = new();

    private FmPropertyCatalog(Type propertyIdType, object propertyId)
    {
        _propertyIdType = propertyIdType;
        _propertyIdToString = propertyIdType.GetMethod("ToString", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)
            ?? throw new InvalidOperationException("PropertyID.ToString is unavailable.");
    }

    public static FmPropertyCatalog ForDescriptor(Type descriptorType)
    {
        var instance = CreateDescriptor(descriptorType);
        var methods = descriptorType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.Name == "GetProperties")
            .ToArray();
        var getProperties = methods.FirstOrDefault(method => method.GetParameters().Length == 1)
            ?? throw new MissingMethodException(descriptorType.FullName, "GetProperties");

        var listType = getProperties.GetParameters()[0].ParameterType;
        var list = Activator.CreateInstance(listType)
            ?? throw new InvalidOperationException("Could not create FM property list.");
        getProperties.Invoke(instance, new[] { list });

        var propertyIdType = listType.GetGenericArguments().FirstOrDefault()
            ?? throw new InvalidOperationException("FM property list has no PropertyID type.");
        var catalog = new FmPropertyCatalog(propertyIdType, Activator.CreateInstance(propertyIdType)!);
        foreach (var item in FmReflection.Enumerate(list))
        {
            var name = catalog.Describe(item);
            if (name is null)
            {
                continue;
            }

            var id = Convert.ToUInt32(FmReflection.Get(item, "id") ?? FmReflection.Get(item, "ID")!, CultureInfo.InvariantCulture);
            catalog._idsByName[name] = id;
            catalog._namesById[id] = name;
        }

        return catalog;
    }

    public string? DescribeName(uint id)
    {
        if (_namesById.TryGetValue(id, out var cached))
        {
            return cached;
        }

        var propertyId = CreatePropertyId(id);
        var description = _propertyIdToString.Invoke(propertyId, null) as string;
        if (string.IsNullOrEmpty(description))
        {
            return null;
        }

        var separator = description.IndexOf(':');
        var name = separator > 0 ? description.Substring(0, separator) : description;
        _namesById[id] = name;
        _idsByName[name] = id;
        return name;
    }

    public bool TryGetId(string name, out uint id)
    {
        if (_idsByName.TryGetValue(name, out id))
        {
            return true;
        }

        foreach (var pair in _namesById)
        {
            // The descriptor list can be sparse; any property already described is enough.
            if (string.Equals(pair.Value, name, StringComparison.Ordinal))
            {
                id = pair.Key;
                _idsByName[name] = id;
                return true;
            }
        }

        id = 0;
        return false;
    }

    private string? Describe(object propertyId)
    {
        var description = _propertyIdToString.Invoke(propertyId, null) as string;
        if (string.IsNullOrEmpty(description))
        {
            return null;
        }

        var separator = description.IndexOf(':');
        return separator > 0 ? description.Substring(0, separator) : description;
    }

    private object CreatePropertyId(uint id)
    {
        var constructor = _propertyIdType.GetConstructor(new[] { typeof(uint) });
        if (constructor is not null)
        {
            return constructor.Invoke(new object[] { id });
        }

        var created = Activator.CreateInstance(_propertyIdType)!;
        var field = _propertyIdType.GetField("id", BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("PropertyID.id is unavailable.");
        field.SetValue(created, id);
        return created;
    }

    private static object CreateDescriptor(Type descriptorType)
    {
        var getInstance = descriptorType.GetMethod("GetInstance", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
        if (getInstance is not null)
        {
            try
            {
                var instance = getInstance.Invoke(null, null);
                if (instance is not null)
                {
                    return instance;
                }
            }
            catch (Exception)
            {
                // Fall through to a fresh instance.
            }
        }

        return Activator.CreateInstance(descriptorType)
            ?? throw new InvalidOperationException($"Could not create {descriptorType.FullName}.");
    }
}
