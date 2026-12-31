using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace FmManagerRp.Adapter.Fm;

/// <summary>Reads the items of an Il2Cpp array or list whose element type is only known at run time.</summary>
internal static class Il2CppSequence
{
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.Instance;

    public static IReadOnlyList<object> Enumerate(object? sequence)
    {
        var items = new List<object>();
        if (sequence is null)
        {
            return items;
        }

        if (sequence is IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                if (item is not null)
                {
                    items.Add(item);
                }
            }

            return items;
        }

        var type = sequence.GetType();
        var count = (type.GetProperty("Length", Instance) ?? type.GetProperty("Count", Instance))?.GetValue(sequence);
        var getItem = type.GetProperty("Item", Instance)?.GetMethod;
        if (count is not int length || getItem is null)
        {
            return items;
        }

        for (var index = 0; index < length; index++)
        {
            if (getItem.Invoke(sequence, new object[] { index }) is { } item)
            {
                items.Add(item);
            }
        }

        return items;
    }
}
