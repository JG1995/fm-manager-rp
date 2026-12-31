using System;
using System.Linq;
using FmManagerRp.Adapter.Fm;
using FmManagerRp.Tests.TestSupport;
using Xunit;

namespace FmManagerRp.Tests.Adapter.Fm;

/// <summary>
/// Checks the adapter's run-time lookups against the interop assemblies of an installed FM27,
/// without starting the game. A game update that renames or removes a member fails here first.
/// </summary>
[Collection(InstalledGameInterop.Name)]
public sealed class InstalledGameInteropTests
{
    [GameInteropFact]
    public void EveryUiMemberTheAdapterCalls_ResolvesInTheInstalledGame()
    {
        GameInstall.UseInteropAssemblies();

        var types = FmUiTypes.Resolve();

        Assert.StartsWith(GameInstall.InteropDirectory!, types.VisualElement.Assembly.Location, StringComparison.Ordinal);

        // Text and buttons are FM's own controls, which carry FM's look.
        Assert.Equal("SI.Bindable.SIText", types.NewText.DeclaringType!.FullName);
        Assert.Equal("SI.Bindable.SIButton", types.NewButton.DeclaringType!.FullName);
        Assert.True(types.SetText.DeclaringType!.IsAssignableFrom(types.NewText.DeclaringType));
        Assert.True(types.AddClicked.DeclaringType!.IsAssignableFrom(types.NewButton.DeclaringType));

        // FM's button takes its click through its own OnClick event, which carries the event. A
        // button that has only Unity's clicked is one FM does not let the keyboard focus.
        Assert.Equal("add_OnClick", types.AddClicked.Name);
        Assert.Equal("UnityEngine.UIElements.EventBase", types.ClickArgument?.FullName);
        Assert.Equal(
            typeof(Action<>).MakeGenericType(types.ClickArgument!),
            FmUi.ClickHandler(types.ClickArgument, () => { }).GetType());

        // An element's size on screen is read as two floats of Unity's rectangle.
        Assert.Equal("UnityEngine.Rect", types.WorldBound.ReturnType.FullName);
        Assert.Equal(typeof(float), types.RectWidth.ReturnType);
        Assert.Equal(typeof(float), types.RectHeight.ReturnType);

        // The members are called with exactly these arguments.
        Assert.Equal(
            new[] { "UnityEngine.UIElements.VisualElement", "System.String", "System.String" },
            types.Query.GetParameters().Select(parameter => parameter.ParameterType.FullName));
        Assert.Equal(types.VisualElement, types.Query.ReturnType);
        Assert.Equal(typeof(string), types.TextFieldValue.ReturnType);
        Assert.Equal(typeof(string), types.ChangedText.ReturnType);
        Assert.Equal(typeof(int), types.IndexOf.ReturnType);
        Assert.Equal(types.AddClicked.GetParameters().Single().ParameterType, types.ToClickHandler.ReturnType);
        foreach (var binding in new[] { types.KeyDown, types.TextChanged })
        {
            var register = binding.Register.GetParameters();
            Assert.Equal(new[] { binding.ToCallback.ReturnType, types.TrickleDown.GetType() }, register.Select(parameter => parameter.ParameterType));
            Assert.Equal(binding.Event, binding.ToCallback.ReturnType.GetGenericArguments().Single());
        }

        Assert.NotEqual(types.TrickleDown, types.BubbleUp);
        Assert.True(types.KeyCode.ReturnType.IsEnum);
        Assert.Equal(types.Document, types.AsDocument.ReturnType);
        Assert.Equal(types.VisualElement, types.DocumentRoot.ReturnType);

        // FM's controls of the manager-creation Name step.
        Assert.Equal("SI.Bindable.BindableTextEditBox", types.AsTextBox.ReturnType.FullName);
        Assert.Equal(types.AsTextBox.ReturnType, types.TextBoxSetValue.DeclaringType);
        Assert.Equal(new[] { typeof(string) }, types.TextBoxSetValue.GetParameters().Select(parameter => parameter.ParameterType));
        Assert.Equal(types.TextFieldValue.DeclaringType, types.TextBoxField.ReturnType);
        Assert.Equal("SI.Bindable.SIRadioGroup", types.AsRadioGroup.ReturnType.FullName);
        Assert.Equal(
            new[] { "index", "notify", "isInitialSelection", "forceBinding" },
            types.RadioGroupSelect.GetParameters().Select(parameter => parameter.Name));
        Assert.Equal(
            new[] { typeof(int), typeof(bool), typeof(bool), typeof(bool) },
            types.RadioGroupSelect.GetParameters().Select(parameter => parameter.ParameterType));
        Assert.Equal("FM.UI.Widgets.DateSelectorWidget", types.AsDateSelector.ReturnType.FullName);
        Assert.Equal("SI.Bindable.BindingSubsystem", types.DateSelectorBindings.ReturnType.FullName);
        Assert.Equal("SI.Bindable.Bindings", types.BindingsSet.DeclaringType!.FullName);
        Assert.Equal(
            new[] { types.DateSelectorKey.ReturnType.MakeByRefType(), types.TypedValue, types.UpdateHandler.GetType() },
            types.BindingsSet.GetParameters().Select(parameter => parameter.ParameterType));
        Assert.Equal("SI.Core.TypedValue", types.TypedValue.FullName);
        Assert.Equal(1, Convert.ToInt32(types.UpdateHandler, System.Globalization.CultureInfo.InvariantCulture));
    }

    [GameInteropFact]
    public void EveryInteropMemberTheAdapterCalls_ResolvesInTheInstalledGame()
    {
        GameInstall.UseInteropAssemblies();

        var types = FmInteropTypes.Resolve();

        Assert.Equal("FM.GamePlugin.GameInteropSubsystem", types.Subsystem.FullName);
        Assert.StartsWith(GameInstall.InteropDirectory!, types.Subsystem.Assembly.Location, StringComparison.Ordinal);
    }

    [GameInteropFact]
    public void HookedMethods_NameTheArgumentsTheHooksBindTo()
    {
        GameInstall.UseInteropAssemblies();
        var types = FmInteropTypes.Resolve();

        // Harmony binds a hook's arguments by the game method's parameter names.
        var channelData = types.ChannelDataChanged.GetParameters();
        Assert.Equal(new[] { "keys", "generations", "values", "sizes" }, channelData.Select(parameter => parameter.Name));
        Assert.Equal(types.TypedValueList, channelData[2].ParameterType);

        var sendEvent = types.SendEvent.GetParameters();
        Assert.Equal(new[] { "eventID", "objectTo", "data" }, sendEvent.Select(parameter => parameter.Name));
        Assert.Equal(typeof(uint), sendEvent[0].ParameterType);
        Assert.Equal(types.Reference, sendEvent[1].ParameterType);
        Assert.Equal(types.TypedValue, sendEvent[2].ParameterType);

        Assert.Empty(types.ProcessReplies.GetParameters());
    }

    [GameInteropFact]
    public void EveryReferenceClassOfTheSelectionContract_ResolvesAndDeclaresItsPropertyTable()
    {
        GameInstall.UseInteropAssemblies();
        var types = FmInteropTypes.Resolve();

        foreach (var typeName in FmManagerRp.Adapter.Selection.SelectionContract.RequiredTypes)
        {
            var type = FmAssemblies.TryFindByName(typeName);
            Assert.True(type is not null, $"{typeName} does not resolve in the installed game.");

            // The compatibility probe lists a class's properties by calling this method in the running game.
            var table = FmGateway.FindDeclaredPropertyTable(type!, types.PropertyIdList);
            Assert.True(table is not null, $"{typeName} declares no GetPropertiesInternal(List<PropertyID>).");
            Assert.True(table!.IsPublic && table.IsStatic, $"{typeName}.GetPropertiesInternal is not public and static.");
            Assert.Equal(type, table.DeclaringType);
            Assert.Equal(new[] { types.PropertyIdList }, table.GetParameters().Select(parameter => parameter.ParameterType));
        }
    }

    [GameInteropFact]
    public void EveryReferenceClassOfTheSelectionContract_CanBeAddressed_FromItsPairsOrAsFmsOwnSingleObject()
    {
        GameInstall.UseInteropAssemblies();
        var types = FmInteropTypes.Resolve();

        var interopReference = types.ReferenceGetProperties.DeclaringType!;
        var addressed = 0;
        foreach (var typeName in FmManagerRp.Adapter.Selection.SelectionContract.RequiredTypes)
        {
            var type = FmAssemblies.TryFindByName(typeName)!;
            if (!interopReference.IsAssignableFrom(type))
            {
                // A record FM hands over as a value, such as a job: it is read, never asked.
                continue;
            }

            // Every read opens a channel on an object of the class; without one nothing can be read.
            addressed++;
            var source = FmGateway.FindReferenceSource(type, types.PairList);
            Assert.True(source is not null, $"{typeName} can neither be built from pairs nor taken from a static Instance.");
        }

        Assert.True(addressed >= 4, "The game, the search, a search result and a person are all asked.");

        // The game itself is FM's own single object: its class has no constructor that takes pairs.
        var game = FmGateway.FindReferenceSource(
            FmAssemblies.TryFindByName(FmManagerRp.Adapter.Selection.SelectionContract.Game.Type)!,
            types.PairList)!;
        Assert.Null(game.FromPairs);
        Assert.Equal("get_Instance", game.Instance!.Name);
        Assert.True(game.Instance.IsStatic);

        // A person is one of many and is built from the pairs that name it.
        var person = FmGateway.FindReferenceSource(
            FmAssemblies.TryFindByName(FmManagerRp.Adapter.Selection.SelectionContract.Person.Type)!,
            types.PairList)!;
        Assert.NotNull(person.FromPairs);
    }
}

/// <summary>Tests that load the installed game's interop assemblies share one collection.</summary>
[CollectionDefinition(Name)]
public sealed class InstalledGameInterop
{
    public const string Name = "Installed game interop";
}
