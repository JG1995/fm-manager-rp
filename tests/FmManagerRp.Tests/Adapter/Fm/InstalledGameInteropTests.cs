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
}

/// <summary>Tests that load the installed game's interop assemblies share one collection.</summary>
[CollectionDefinition(Name)]
public sealed class InstalledGameInterop
{
    public const string Name = "Installed game interop";
}
