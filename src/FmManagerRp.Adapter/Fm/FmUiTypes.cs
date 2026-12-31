using System;
using System.Linq;
using System.Reflection;

namespace FmManagerRp.Adapter.Fm;

/// <summary>
/// The UI Toolkit types and members the adapter calls, found by name in the interop assemblies
/// BepInEx generates in the game folder. Resolving calls nothing in the game, so a test can check
/// every lookup against an installed game without starting it; a missing member throws, and the
/// plugin's UI then stays away instead of guessing.
/// </summary>
internal sealed class FmUiTypes
{
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;
    private const string UiToolkit = "UnityEngine.UIElementsModule";

    private FmUiTypes()
    {
    }

    // UnityEngine.UIElements.VisualElement: the tree.
    public Type VisualElement { get; private set; } = null!;

    public ConstructorInfo NewElement { get; private set; } = null!;

    public MethodInfo Add { get; private set; } = null!;

    public MethodInfo Insert { get; private set; } = null!;

    public MethodInfo IndexOf { get; private set; } = null!;

    public MethodInfo Clear { get; private set; } = null!;

    public MethodInfo RemoveFromHierarchy { get; private set; } = null!;

    public MethodInfo Parent { get; private set; } = null!;

    public MethodInfo ChildCount { get; private set; } = null!;

    public MethodInfo ChildAt { get; private set; } = null!;

    /// <summary>VisualElement.panel: null for an element that is in no tree that is drawn.</summary>
    public MethodInfo Panel { get; private set; } = null!;

    /// <summary>VisualElement.worldBound: the rectangle the element takes on screen.</summary>
    public MethodInfo WorldBound { get; private set; } = null!;

    public MethodInfo RectWidth { get; private set; } = null!;

    public MethodInfo RectHeight { get; private set; } = null!;

    public MethodInfo GetName { get; private set; } = null!;

    public MethodInfo SetName { get; private set; } = null!;

    /// <summary>UQueryExtensions.Q(element, name, className): the first descendant with that name.</summary>
    public MethodInfo Query { get; private set; } = null!;

    // Appearance and state.
    public MethodInfo AddToClassList { get; private set; } = null!;

    public MethodInfo EnableInClassList { get; private set; } = null!;

    public MethodInfo SetEnabled { get; private set; } = null!;

    public MethodInfo Focus { get; private set; } = null!;

    public MethodInfo Style { get; private set; } = null!;

    public MethodInfo SetPosition { get; private set; } = null!;

    public MethodInfo SetLeft { get; private set; } = null!;

    public MethodInfo SetTop { get; private set; } = null!;

    public MethodInfo SetWidth { get; private set; } = null!;

    public MethodInfo SetHeight { get; private set; } = null!;

    public MethodInfo SetMaxHeight { get; private set; } = null!;

    public MethodInfo SetDisplay { get; private set; } = null!;

    public ConstructorInfo NewLength { get; private set; } = null!;

    public ConstructorInfo NewStyleLength { get; private set; } = null!;

    public ConstructorInfo NewStylePosition { get; private set; } = null!;

    public ConstructorInfo NewStyleDisplay { get; private set; } = null!;

    public object Pixel { get; private set; } = null!;

    public object Percent { get; private set; } = null!;

    public object PositionAbsolute { get; private set; } = null!;

    public object DisplayFlex { get; private set; } = null!;

    public object DisplayNone { get; private set; } = null!;

    // Controls. Text and buttons are FM's own SIText and SIButton when this build has them.
    public ConstructorInfo NewText { get; private set; } = null!;

    public MethodInfo SetText { get; private set; } = null!;

    public ConstructorInfo NewButton { get; private set; } = null!;

    /// <summary>
    /// Subscribes a click handler: FM's own <c>SIButton.OnClick</c> where this build's button has
    /// it, otherwise Unity's <c>Button.clicked</c>.
    /// </summary>
    public MethodInfo AddClicked { get; private set; } = null!;

    /// <summary>The type of the event a click handler is called with; null when it is called with nothing.</summary>
    public Type? ClickArgument { get; private set; }

    public ConstructorInfo NewTextField { get; private set; } = null!;

    public MethodInfo TextFieldValue { get; private set; } = null!;

    public ConstructorInfo NewScrollView { get; private set; } = null!;

    public MethodInfo ScrollTo { get; private set; } = null!;

    // Events. A managed handler reaches the game as the game's own delegate type.
    public EventBinding KeyDown { get; private set; } = null!;

    public MethodInfo KeyCode { get; private set; } = null!;

    public EventBinding TextChanged { get; private set; } = null!;

    public MethodInfo ChangedText { get; private set; } = null!;

    /// <summary>A callback that sees an event on its way down to the focused control, before that control does.</summary>
    public object TrickleDown { get; private set; } = null!;

    public object BubbleUp { get; private set; } = null!;

    public MethodInfo StopPropagation { get; private set; } = null!;

    /// <summary>DelegateSupport.ConvertDelegate to the delegate type <see cref="AddClicked"/> takes.</summary>
    public MethodInfo ToClickHandler { get; private set; } = null!;

    public MethodInfo Il2CppTypeOf { get; private set; } = null!;

    // The UI document every FM screen hangs under.
    public Type Document { get; private set; } = null!;

    public MethodInfo FindObjectsOfType { get; private set; } = null!;

    /// <summary>Il2CppObjectBase.TryCast&lt;UIDocument&gt;: the object as a document, or null when it is none.</summary>
    public MethodInfo AsDocument { get; private set; } = null!;

    public MethodInfo DocumentRoot { get; private set; } = null!;

    // FM's controls of the manager-creation Name step, which the plugin drives as the user does.
    // Each As… member is Il2CppObjectBase.TryCast to the control's type: null for anything else.
    public MethodInfo AsTextBox { get; private set; } = null!;

    /// <summary>BindableTextEditBox.SetValue(string).</summary>
    public MethodInfo TextBoxSetValue { get; private set; } = null!;

    /// <summary>The text field a BindableTextEditBox shows its value in (m_textField).</summary>
    public MethodInfo TextBoxField { get; private set; } = null!;

    public MethodInfo AsRadioGroup { get; private set; } = null!;

    /// <summary>SIRadioGroup.SelectValue(index, notify, isInitialSelection, forceBinding).</summary>
    public MethodInfo RadioGroupSelect { get; private set; } = null!;

    public MethodInfo AsDateSelector { get; private set; } = null!;

    public MethodInfo DateSelectorBindings { get; private set; } = null!;

    public MethodInfo DateSelectorKey { get; private set; } = null!;

    /// <summary>Bindings.Set(ref Key, TypedValue, SetFlags).</summary>
    public MethodInfo BindingsSet { get; private set; } = null!;

    public object UpdateHandler { get; private set; } = null!;

    public Type TypedValue { get; private set; } = null!;

    public static FmUiTypes Resolve()
    {
        var element = Ui("VisualElement");
        var textElement = Ui("TextElement");
        var button = Ui("Button");
        var textField = Ui("TextField");
        var scrollView = Ui("ScrollView");
        var style = Ui("IStyle");
        var length = Ui("Length");
        var lengthUnit = Ui("LengthUnit");
        var styleLength = Ui("StyleLength");
        var styleEnum = Ui("StyleEnum`1");
        var position = Ui("Position");
        var display = Ui("DisplayStyle");
        var trickleDown = Ui("TrickleDown");
        var eventCallback = Ui("EventCallback`1");
        var keyDown = Ui("KeyDownEvent");
        var textChanged = Ui("ChangeEvent`1").MakeGenericType(typeof(string));
        var document = Ui("UIDocument");
        var unityObject = FmAssemblies.Find("UnityEngine.CoreModule", "UnityEngine.Object");
        var rect = FmAssemblies.Find("UnityEngine.CoreModule", "UnityEngine.Rect");
        var il2CppType = FmAssemblies.Find("Il2Cppmscorlib", "Il2CppSystem.Type");
        var objectBase = ObjectBaseOf(element);
        var interop = objectBase.Assembly;
        var tryCast = Member(
            objectBase.GetMethods(Instance).SingleOrDefault(method => method.Name == "TryCast"
                && method.IsGenericMethodDefinition
                && method.GetParameters().Length == 0),
            "Il2CppObjectBase.TryCast");
        var text = FmControl("SI.Bindable.SIText", textElement) ?? Ui("Label");
        var clickable = FmControl("SI.Bindable.SIButton", button) ?? button;

        // FM's button raises its own OnClick from its clickable and lets the keyboard focus a
        // button only when it has FM events or an OnClick handler; Unity's clicked alone leaves it
        // out of keyboard navigation. A build without FM's button has Unity's and its clicked.
        var addClicked = (clickable == button ? null : Find(clickable, "add_OnClick", parameters: null))
            ?? Member(Find(button, "add_clicked", parameters: null), "Button.clicked");
        var clickHandler = addClicked.GetParameters()[0].ParameterType;
        var convertDelegate = Member(
            interop.GetType("Il2CppInterop.Runtime.DelegateSupport")?.GetMethods(Static)
                .SingleOrDefault(method => method.Name == "ConvertDelegate" && method.IsGenericMethodDefinition),
            "DelegateSupport.ConvertDelegate");
        var registerCallback = Member(
            element.GetMethods(Instance).SingleOrDefault(method => method.Name == "RegisterCallback"
                && method.IsGenericMethodDefinition
                && method.GetGenericArguments().Length == 1
                && method.GetParameters().Length == 2
                && method.GetParameters()[1].ParameterType == trickleDown),
            "VisualElement.RegisterCallback<TEvent>(EventCallback<TEvent>, TrickleDown)");
        EventBinding Binding(Type eventType) => new(
            eventType,
            registerCallback.MakeGenericMethod(eventType),
            convertDelegate.MakeGenericMethod(eventCallback.MakeGenericType(eventType)));
        var textBox = FmAssemblies.Find("SI.Bindable", "SI.Bindable.BindableTextEditBox");
        var radioGroup = FmAssemblies.Find("SI.Bindable", "SI.Bindable.SIRadioGroup");
        var dateSelector = FmAssemblies.Find("FM.UI", "FM.UI.Widgets.DateSelectorWidget");
        var bindings = FmAssemblies.Find("SI.Bindable", "SI.Bindable.Bindings");
        var bindingKey = FmAssemblies.Find("SI.Bindable", "SI.Bindable.Bindings+Key");
        var setFlags = FmAssemblies.Find("SI.Bindable", "SI.Bindable.Bindings+SetFlags");
        var typedValue = FmAssemblies.Find("SI.Core", "SI.Core.TypedValue");

        return new FmUiTypes
        {
            VisualElement = element,
            NewElement = Constructor(element),
            Add = Method(element, "Add", element),
            Insert = Method(element, "Insert", typeof(int), element),
            IndexOf = Method(element, "IndexOf", element),
            Clear = Method(element, "Clear"),
            RemoveFromHierarchy = Method(element, "RemoveFromHierarchy"),
            Parent = Getter(element, "parent"),
            ChildCount = Getter(element, "childCount"),
            ChildAt = Method(element, "get_Item", typeof(int)),
            Panel = Getter(element, "panel"),
            WorldBound = Returning(rect, Getter(element, "worldBound")),
            RectWidth = Returning(typeof(float), Getter(rect, "width")),
            RectHeight = Returning(typeof(float), Getter(rect, "height")),
            GetName = Getter(element, "name"),
            SetName = Setter(element, "name"),
            Query = Method(Ui("UQueryExtensions"), "Q", element, typeof(string), typeof(string)),
            AddToClassList = Method(element, "AddToClassList", typeof(string)),
            EnableInClassList = Method(element, "EnableInClassList", typeof(string), typeof(bool)),
            SetEnabled = Method(element, "SetEnabled", typeof(bool)),
            Focus = Method(element, "Focus"),
            Style = Getter(element, "style"),
            SetPosition = Setter(style, "position"),
            SetLeft = Setter(style, "left"),
            SetTop = Setter(style, "top"),
            SetWidth = Setter(style, "width"),
            SetHeight = Setter(style, "height"),
            SetMaxHeight = Setter(style, "maxHeight"),
            SetDisplay = Setter(style, "display"),
            NewLength = Constructor(length, typeof(float), lengthUnit),
            NewStyleLength = Constructor(styleLength, length),
            NewStylePosition = Constructor(styleEnum.MakeGenericType(position), position),
            NewStyleDisplay = Constructor(styleEnum.MakeGenericType(display), display),
            Pixel = Enum.Parse(lengthUnit, "Pixel"),
            Percent = Enum.Parse(lengthUnit, "Percent"),
            PositionAbsolute = Enum.Parse(position, "Absolute"),
            DisplayFlex = Enum.Parse(display, "Flex"),
            DisplayNone = Enum.Parse(display, "None"),
            NewText = Constructor(text),
            SetText = Setter(textElement, "text"),
            NewButton = Constructor(clickable),
            AddClicked = addClicked,
            ClickArgument = clickHandler.IsGenericType ? clickHandler.GetGenericArguments()[0] : null,
            NewTextField = Constructor(textField),
            TextFieldValue = Getter(textField, "value"),
            NewScrollView = Constructor(scrollView),
            ScrollTo = Method(scrollView, "ScrollTo", element),
            KeyDown = Binding(keyDown),
            KeyCode = Getter(keyDown, "keyCode"),
            TextChanged = Binding(textChanged),
            ChangedText = Getter(textChanged, "newValue"),
            TrickleDown = Enum.Parse(trickleDown, "TrickleDown"),
            BubbleUp = Enum.Parse(trickleDown, "NoTrickleDown"),
            StopPropagation = Method(Ui("EventBase"), "StopPropagation"),
            ToClickHandler = convertDelegate.MakeGenericMethod(clickHandler),
            Il2CppTypeOf = Method(
                Member(interop.GetType("Il2CppInterop.Runtime.Il2CppType"), "Il2CppInterop.Runtime.Il2CppType"),
                "From",
                typeof(Type)),
            Document = document,
            FindObjectsOfType = Method(unityObject, "FindObjectsOfType", il2CppType),
            AsDocument = tryCast.MakeGenericMethod(document),
            DocumentRoot = Getter(document, "rootVisualElement"),
            AsTextBox = tryCast.MakeGenericMethod(textBox),
            TextBoxSetValue = Method(textBox, "SetValue", typeof(string)),
            TextBoxField = Returning(textField, Getter(textBox, "m_textField")),
            AsRadioGroup = tryCast.MakeGenericMethod(radioGroup),
            RadioGroupSelect = Method(radioGroup, "SelectValue", typeof(int), typeof(bool), typeof(bool), typeof(bool)),
            AsDateSelector = tryCast.MakeGenericMethod(dateSelector),
            DateSelectorBindings = Returning(bindings, Getter(dateSelector, "m_bindings")),
            DateSelectorKey = Returning(bindingKey, Getter(dateSelector, "m_bindingKey")),
            BindingsSet = Method(bindings, "Set", bindingKey.MakeByRefType(), typedValue, setFlags),
            UpdateHandler = Enum.Parse(setFlags, "UpdateHandler"),
            TypedValue = typedValue,
        };
    }

    /// <summary>
    /// One kind of UI event: its type, VisualElement.RegisterCallback for it, and
    /// DelegateSupport.ConvertDelegate to the callback type the game takes for it.
    /// </summary>
    public sealed record EventBinding(Type Event, MethodInfo Register, MethodInfo ToCallback);

    private static Type Ui(string name) => FmAssemblies.Find(UiToolkit, "UnityEngine.UIElements." + name);

    /// <summary>FM's own control, when this build has one that can be created and used as the Unity control it derives from.</summary>
    private static Type? FmControl(string typeName, Type unityControl)
    {
        var control = FmAssemblies.TryFind("SI.Bindable", typeName);
        return control is not null
            && unityControl.IsAssignableFrom(control)
            && control.GetConstructor(Instance, null, Type.EmptyTypes, null) is not null
                ? control
                : null;
    }

    private static Type ObjectBaseOf(Type wrapper)
    {
        var type = wrapper.BaseType;
        while (type is not null && type.Name != "Il2CppObjectBase")
        {
            type = type.BaseType;
        }

        return type ?? throw new InvalidOperationException("Il2CppObjectBase is unavailable in this game build.");
    }

    private static ConstructorInfo Constructor(Type type, params Type[] parameters) =>
        Member(type.GetConstructor(Instance, null, parameters, null), Describe(type, ".ctor", parameters));

    private static MethodInfo Method(Type type, string name, params Type[] parameters) =>
        Member(Find(type, name, parameters), Describe(type, name, parameters));

    /// <summary>
    /// The method of that name on the type or the nearest base that declares it, with exactly these
    /// parameters when they are given. Generic methods never match: several members share a name
    /// with a generic twin, which a lookup by name and parameter types cannot tell apart.
    /// </summary>
    private static MethodInfo? Find(Type type, string name, Type[]? parameters)
    {
        for (var declaring = type; declaring is not null; declaring = declaring.BaseType)
        {
            var found = declaring
                .GetMethods(Instance | Static | BindingFlags.DeclaredOnly)
                .Where(method => method.Name == name
                    && !method.IsGenericMethodDefinition
                    && (parameters is null
                        || method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters)))
                .ToArray();
            if (found.Length > 0)
            {
                return found.Length == 1 ? found[0] : null;
            }
        }

        return null;
    }

    private static MethodInfo Getter(Type type, string property) =>
        Member(Find(type, "get_" + property, Type.EmptyTypes), type.Name + "." + property);

    /// <summary>The getter, when what it returns can be used as <paramref name="expected"/>.</summary>
    private static MethodInfo Returning(Type expected, MethodInfo getter) =>
        Member(
            expected.IsAssignableFrom(getter.ReturnType) ? getter : null,
            $"{getter.DeclaringType?.Name}.{getter.Name} returning {expected.Name}");

    private static MethodInfo Setter(Type type, string property) =>
        Member(Find(type, "set_" + property, parameters: null), type.Name + "." + property + " (set)");

    private static T Member<T>(T? member, string name)
        where T : class =>
        FmInteropTypes.Member(member, name);

    private static string Describe(Type type, string name, Type[] parameters) =>
        type.Name + "." + name + "(" + string.Join(", ", parameters.Select(parameter => parameter.Name)) + ")";
}
