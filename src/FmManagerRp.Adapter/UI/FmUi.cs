using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FmManagerRp.Adapter.Fm;

namespace FmManagerRp.Adapter.UI;

internal interface IFmUi
{
    object? FindRootVisualElement();

    object CreateVisualElement();

    object CreateLabel(string text);

    object CreateButton(string text, Action onClick);

    object CreateTextField(string value);

    object CreateScrollView();

    void Add(object parent, object child);

    void Clear(object element);

    void Remove(object element);

    void Focus(object element);

    void SetEnabled(object element, bool enabled);

    void SubscribeKeyDown(object element, Action<string, bool> onKey);

    void SubscribeTextField(object element, Action<string> onChanged);

    void SetText(object element, string text);

    object GetElementProperty(object target, string name);

    void StyleLength(object element, string property, float value, bool percent = false);

    void StyleEnum(object element, string property, string enumTypeName, string enumValue);
}

/// <summary>Resolved FM27 UI Toolkit types and small reflection helpers for native controls.</summary>
internal sealed class FmUi : IFmUi
{
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;

    private readonly Type _visualElementType;
    private readonly Type _labelType;
    private readonly Type _buttonType;
    private readonly Type _textFieldType;
    private readonly Type _scrollViewType;
    private readonly Type _styleInterfaceType;
    private readonly Type _lengthType;
    private readonly Type _lengthUnitType;
    private readonly Type _styleLengthType;
    private readonly Type _styleFloatType;
    private readonly Type _styleEnumOpenType;
    private readonly Type _trickleDownType;
    private readonly Type _eventCallbackOpenType;
    private readonly Type _keyDownEventType;
    private readonly Type _changeEventOpenType;
    private readonly Type _objectType;

    private FmUi()
    {
        _visualElementType = Find("UnityEngine.UIElements.VisualElement");
        _labelType = Find("UnityEngine.UIElements.Label");
        _buttonType = Find("UnityEngine.UIElements.Button");
        _textFieldType = Find("UnityEngine.UIElements.TextField");
        _scrollViewType = Find("UnityEngine.UIElements.ScrollView");
        _styleInterfaceType = Find("UnityEngine.UIElements.IStyle");
        _lengthType = Find("UnityEngine.UIElements.Length");
        _lengthUnitType = Find("UnityEngine.UIElements.LengthUnit");
        _styleLengthType = Find("UnityEngine.UIElements.StyleLength");
        _styleFloatType = Find("UnityEngine.UIElements.StyleFloat");
        _styleEnumOpenType = Find("UnityEngine.UIElements.StyleEnum`1");
        _trickleDownType = Find("UnityEngine.UIElements.TrickleDown");
        _eventCallbackOpenType = Find("UnityEngine.UIElements.EventCallback`1");
        _keyDownEventType = Find("UnityEngine.UIElements.KeyDownEvent");
        _changeEventOpenType = Find("UnityEngine.UIElements.ChangeEvent`1");
        _objectType = FmAssemblies.TryFind("UnityEngine.CoreModule", "UnityEngine.Object")
            ?? throw new InvalidOperationException("UnityEngine.Object is unavailable.");
    }

    public static FmUi? TryCreate()
    {
        try
        {
            return new FmUi();
        }
        catch (Exception)
        {
            return null;
        }
    }

    public object? FindRootVisualElement()
    {
        try
        {
            var documentType = FmAssemblies.TryFind("UnityEngine.UIElementsModule", "UnityEngine.UIElements.UIDocument");
            if (documentType is null)
            {
                return null;
            }

            var il2cppType = ToIl2CppType(documentType);
            if (il2cppType is null)
            {
                return null;
            }

            var documents = new List<object>();
            foreach (var method in _objectType.GetMethods(Static).Where(method =>
                (method.Name == "FindObjectsOfType" || method.Name == "FindObjectsByType")
                && method.GetParameters().Length >= 1
                && (method.GetParameters()[0].ParameterType == typeof(Type)
                    || method.GetParameters()[0].ParameterType.IsInstanceOfType(il2cppType))))
            {
                try
                {
                    var parameters = method.GetParameters();
                    var arguments = new object?[parameters.Length];
                    arguments[0] = parameters[0].ParameterType == typeof(Type) ? documentType : il2cppType;
                    for (var index = 1; index < parameters.Length; index++)
                    {
                        arguments[index] = parameters[index].ParameterType.IsValueType
                            ? Activator.CreateInstance(parameters[index].ParameterType)
                            : null;
                    }

                    documents.AddRange(Il2CppSequence.Enumerate(method.Invoke(null, arguments)));
                }
                catch (Exception)
                {
                    // Try the next discovery method.
                }
            }

            if (documents.Count == 0)
            {
                var resources = FmAssemblies.TryFind("UnityEngine.CoreModule", "UnityEngine.Resources");
                var findAll = resources?.GetMethods(Static)
                    .FirstOrDefault(method => method.Name == "FindObjectsOfTypeAll"
                        && method.GetParameters().Length == 1
                        && (method.GetParameters()[0].ParameterType == typeof(Type)
                            || method.GetParameters()[0].ParameterType.IsInstanceOfType(il2cppType)));
                if (findAll is not null)
                {
                    try
                    {
                        var parameters = findAll.GetParameters();
                        var argument = parameters[0].ParameterType == typeof(Type) ? (object)documentType : il2cppType;
                        documents.AddRange(Il2CppSequence.Enumerate(findAll.Invoke(null, new object[] { argument })));
                    }
                    catch (Exception)
                    {
                        // No roots found below.
                    }
                }
            }

            object? best = null;
            var bestChildren = -1;
            foreach (var candidate in documents)
            {
                if (candidate is null)
                {
                    continue;
                }

                var document = CastToDocument(candidate, documentType);
                if (document is null)
                {
                    continue;
                }

                object? root;
                try
                {
                    root = GetProperty(document, "rootVisualElement");
                }
                catch (Exception)
                {
                    root = null;
                }

                if (root is null)
                {
                    continue;
                }

                var children = GetInt(root, "childCount");
                if (children > bestChildren)
                {
                    best = root;
                    bestChildren = children;
                }
            }

            return best;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static object? CastToDocument(object candidate, Type documentType)
    {
        if (documentType.IsInstanceOfType(candidate))
        {
            return candidate;
        }

        var tryCast = candidate.GetType().GetMethods(Instance)
            .FirstOrDefault(method => method.Name == "TryCast"
                && method.IsGenericMethodDefinition
                && method.GetParameters().Length == 0);
        if (tryCast is null)
        {
            return null;
        }

        try
        {
            return tryCast.MakeGenericMethod(documentType).Invoke(candidate, null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static object? ToIl2CppType(Type managedType)
    {
        var il2CppType = FmAssemblies.TryFind("Il2CppInterop.Runtime", "Il2CppInterop.Runtime.Il2CppType");
        var from = il2CppType?.GetMethod("From", Static, null, new[] { typeof(Type) }, null);
        if (from is null)
        {
            return null;
        }

        try
        {
            return from.Invoke(null, new object[] { managedType });
        }
        catch (Exception)
        {
            return null;
        }
    }

    public object CreateVisualElement() => New(_visualElementType);

    public object CreateLabel(string text)
    {
        var label = New(_labelType);
        SetProperty(label, "text", text);
        return label;
    }

    public object CreateButton(string text, Action onClick)
    {
        var button = New(_buttonType);
        SetProperty(button, "text", text);
        SubscribeClick(button, onClick);
        return button;
    }

    public object CreateTextField(string value)
    {
        var field = New(_textFieldType);
        SetText(field, value);
        return field;
    }

    public object CreateScrollView() => New(_scrollViewType);

    public void Add(object parent, object child)
    {
        var add = _visualElementType.GetMethod("Add", Instance, null, new[] { _visualElementType }, null)
            ?? _visualElementType.GetMethod("Add", Instance);
        add?.Invoke(parent, new[] { child });
    }

    public void Clear(object element) =>
        _visualElementType.GetMethod("Clear", Instance, null, Type.EmptyTypes, null)?.Invoke(element, null);

    public void Remove(object element) =>
        _visualElementType.GetMethod("RemoveFromHierarchy", Instance, null, Type.EmptyTypes, null)?.Invoke(element, null);

    public void Focus(object element)
    {
        try
        {
            _visualElementType.GetMethod("Focus", Instance, null, Type.EmptyTypes, null)?.Invoke(element, null);
        }
        catch (Exception)
        {
            // Focus can be refused before the element is attached to a panel.
        }
    }

    public void SetEnabled(object element, bool enabled)
    {
        try
        {
            _visualElementType.GetMethod("SetEnabled", Instance, null, new[] { typeof(bool) }, null)
                ?.Invoke(element, new object[] { enabled });
        }
        catch (Exception)
        {
            // Best effort; the view still renders the state.
        }
    }

    public static void SubscribeClick(object element, Action onClick)
    {
        var eventInfo = element.GetType().GetEvent("clicked", BindingFlags.Public | BindingFlags.Instance);
        if (eventInfo is not null)
        {
            try
            {
                eventInfo.AddEventHandler(element, (Delegate)CreateDelegate(eventInfo.EventHandlerType!, onClick));
                return;
            }
            catch (Exception)
            {
                // Fall through to the add_clicked method.
            }
        }

        var add = element.GetType().GetMethod("add_clicked", Instance);
        if (add is null)
        {
            return;
        }

        var handler = add.GetParameters()[0].ParameterType;
        var converted = CreateDelegate(handler, onClick);
        add.Invoke(element, new[] { converted });
    }

    public void SubscribeKeyDown(object element, Action<string, bool> onKey)
    {
        RegisterEvent(
            element,
            _keyDownEventType,
            evt =>
            {
                var keyCode = GetProperty(evt, "keyCode");
                var name = keyCode?.ToString() ?? string.Empty;
                var shift = GetProperty(evt, "shiftKey") is bool value && value;
                onKey(name, shift);
            },
            trickleDown: true);
    }

    public void SubscribeTextField(object element, Action<string> onChanged)
    {
        var changeEventType = _changeEventOpenType.MakeGenericType(typeof(string));
        RegisterEvent(
            element,
            changeEventType,
            evt =>
            {
                var value = GetProperty(evt, "newValue") as string ?? GetTextFieldValue(element);
                onChanged(value);
            });
    }

    public static string GetTextFieldValue(object textField) =>
        GetProperty(textField, "value") as string ?? string.Empty;

    public static void SetText(object element, string text)
    {
        var setWithoutNotify = element.GetType().GetMethod("SetValueWithoutNotify", Instance, null, new[] { typeof(string) }, null);
        if (setWithoutNotify is not null)
        {
            setWithoutNotify.Invoke(element, new object[] { text });
            return;
        }

        var textProperty = element.GetType().GetProperty("text", Instance);
        if (textProperty is not null && textProperty.CanWrite && textProperty.PropertyType == typeof(string))
        {
            textProperty.SetValue(element, text);
            return;
        }

        SetProperty(element, "value", text);
    }

    void IFmUi.SetText(object element, string text) => SetText(element, text);

    public void StyleLength(object element, string property, float value, bool percent = false)
    {
        var style = GetProperty(element, "style");
        if (style is null)
        {
            return;
        }

        var setter = _styleInterfaceType.GetMethod("set_" + property, Instance);
        if (setter is null)
        {
            return;
        }

        var parameterType = setter.GetParameters()[0].ParameterType;
        if (parameterType == _styleLengthType)
        {
            var unit = Enum.Parse(_lengthUnitType, percent ? "Percent" : "Pixel");
            var length = Activator.CreateInstance(_lengthType, new[] { (object)value, unit })!;
            var styleLength = Activator.CreateInstance(_styleLengthType, new[] { length })!;
            setter.Invoke(style, new[] { styleLength });
            return;
        }

        if (parameterType == _styleFloatType)
        {
            var styleFloat = Activator.CreateInstance(_styleFloatType, new[] { (object)value })!;
            setter.Invoke(style, new[] { styleFloat });
        }
    }

    public void StyleEnum(object element, string property, string enumTypeName, string enumValue)
    {
        var style = GetProperty(element, "style");
        var enumType = FmAssemblies.TryFind("UnityEngine.UIElementsModule", "UnityEngine.UIElements." + enumTypeName);
        if (style is null || enumType is null)
        {
            return;
        }

        var value = Enum.Parse(enumType, enumValue);
        var styleEnum = Activator.CreateInstance(_styleEnumOpenType.MakeGenericType(enumType), new[] { value })!;
        _styleInterfaceType.GetMethod("set_" + property, Instance)?.Invoke(style, new[] { styleEnum });
    }

    public object GetElementProperty(object target, string name) => GetProperty(target, name) ?? string.Empty;

    public void AddClass(object element, string className) =>
        _visualElementType.GetMethod("AddToClassList", Instance, null, new[] { typeof(string) }, null)
            ?.Invoke(element, new object[] { className });

    private void RegisterEvent(object element, Type eventType, Action<object> handler, bool trickleDown = false)
    {
        var callbackType = _eventCallbackOpenType.MakeGenericType(eventType);
        var thunkType = typeof(EventThunk<>).MakeGenericType(eventType);
        var thunk = Activator.CreateInstance(thunkType)!;
        thunkType.GetField(nameof(EventThunk<object>.Handler))!.SetValue(thunk, handler);
        var invoke = thunkType.GetMethod(nameof(EventThunk<object>.Invoke), Instance)!;
        var callback = CreateDelegate(callbackType, thunk, invoke);

        var register = _visualElementType.GetMethods(Instance)
            .Where(method => method.Name == "RegisterCallback" && method.IsGenericMethodDefinition)
            .OrderBy(method => method.GetParameters().Length)
            .FirstOrDefault();
        if (register is null)
        {
            return;
        }

        var closed = register.MakeGenericMethod(eventType);
        var parameters = closed.GetParameters();
        var arguments = parameters.Length == 1
            ? new[] { callback }
            : new[] { callback, Enum.ToObject(_trickleDownType, trickleDown ? 1 : 0) };
        closed.Invoke(element, arguments);
    }

    private static object CreateDelegate(Type delegateType, Action callback)
    {
        try
        {
            return Delegate.CreateDelegate(delegateType, callback.Target, callback.Method);
        }
        catch (Exception)
        {
            return ConvertDelegate(delegateType, callback);
        }
    }

    private static object CreateDelegate(Type delegateType, object target, MethodInfo method)
    {
        try
        {
            return Delegate.CreateDelegate(delegateType, target, method);
        }
        catch (Exception)
        {
            var parameter = method.GetParameters().FirstOrDefault();
            var managedType = parameter is null
                ? typeof(Action)
                : typeof(Action<>).MakeGenericType(parameter.ParameterType);
            var managed = Delegate.CreateDelegate(managedType, target, method);
            return ConvertDelegate(delegateType, managed);
        }
    }

    private static object ConvertDelegate(Type delegateType, Delegate managed)
    {
        var convert = typeof(Il2CppInterop.Runtime.DelegateSupport)
            .GetMethods(Static)
            .First(method => method.Name == "ConvertDelegate" && method.IsGenericMethodDefinition);
        return convert.MakeGenericMethod(delegateType).Invoke(null, new object[] { managed })!;
    }

    private static object New(Type type)
    {
        var constructor = type.GetConstructor(Instance, null, Type.EmptyTypes, null)
            ?? throw new InvalidOperationException($"{type.Name} has no parameterless constructor.");
        return constructor.Invoke(null);
    }

    private static object? GetProperty(object target, string name)
    {
        var property = target.GetType().GetProperty(name, Instance);
        if (property is not null)
        {
            return property.GetValue(target);
        }

        var method = target.GetType().GetMethod("get_" + name, Instance, null, Type.EmptyTypes, null);
        return method?.Invoke(target, null);
    }

    private static int GetInt(object target, string name) =>
        GetProperty(target, name) is int value ? value : 0;

    private static void SetProperty(object target, string name, object? value)
    {
        var property = target.GetType().GetProperty(name, Instance);
        if (property is not null)
        {
            property.SetValue(target, value);
            return;
        }

        var method = target.GetType().GetMethod("set_" + name, Instance);
        method?.Invoke(target, new[] { value });
    }

    private static Type Find(string typeName) =>
        FmAssemblies.TryFind("UnityEngine.UIElementsModule", typeName)
        ?? throw new InvalidOperationException($"{typeName} is unavailable in this game build.");

    private sealed class EventThunk<TEvent>
    {
        public Action<object> Handler = _ => { };

        public void Invoke(TEvent evt) => Handler(evt!);
    }
}
