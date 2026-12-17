## Description

This is a mod for Derail Valley to customize Demonstrator and garage spawns with modded rolling stock. For details, see [the mod page on Nexus Mods](https://www.nexusmods.com/derailvalley/mods/1546).

## Details for CCL Mod Authors

### Locomotive Mods

The only prerequisite for a locomotive mod to work with Custom Demonstrators is that the locomotive has a
license requirement. All other setup below is optional.

Custom Demonstrators will read the values that you supply in CCL's setup for demonstrator parts, the museum poster,
and parts prefab models. Make sure that the DM1U and flatcar prefabs are appropriately set up for both, as one will
not fit both correctly.

The demonstrator wrecks that spawn in the world will use the Demo. Old/Relic Rusty paint and are spawned at 0% health. Any damage effects you supply for a locomotive at 0% health (but not exploded) will be in effect.

If you do not want to set up any of those settings, Custom Demonstrators will set up sane defaults for all of them.

### Cargo Mods

If you want to supply a custom utility flatcar, ensure that it can carry all the vanilla demonstrator parts cargoes.

If you want to show a custom model on your flatcar for a custom demonstrator, supply a custom cargo
using the naming convention `CustomDemonstrators_customparts_<livery id>`.
A demonstrator set up for that livery will use your supplied custom cargo. If multiple mods supply a custom cargo
for a livery, all of them will show their supplied model but the cargo name and weight will be taken arbitrarily by
Custom Cargo based on mod load order. If both also supply a model for the vanilla flatcar, whichever wins will also
get its model for that.

## API for other mods

When the player presses one of the force respawn buttons in the settings, this mod tears down and rebuilds the affected locomotives. Any references another mod holds to those cars are stale afterwards. To be told when that happens subscribe to `CustomDemonstrators.Api.ForceApplyEvents.Applied`:

```csharp
using CustomDemonstrators.Api;

ForceApplyEvents.Applied += kind =>
{
    if (kind == ForceApplyKind.Demonstrators)
        ReattachMyDemonstratorState();
};
```

The event is raised on the main thread once the respawn has finished, so the new cars and the comms radio are already in their final state when the event fires.

### Subscribing by reflection

If you'd rather not take a hard dependency on this mod, the same event can be subscribed to by reflection. Note that `Delegate.CreateDelegate` accepts a handler taking the enum's underlying `int` in place of a `ForceApplyKind`, which saves you from having to construct a delegate over a type you can't name:

```csharp
using System;
using System.Reflection;
using UnityModManagerNet;

private static int _demonstratorsKind = -1;

private static void SubscribeToForceApply()
{
    var mod = UnityModManager.FindMod("CustomDemonstrators");
    if (mod == null || !mod.Active || !mod.HasAssembly) return;

    var events = mod.Assembly.GetType("CustomDemonstrators.Api.ForceApplyEvents");
    var kindType = mod.Assembly.GetType("CustomDemonstrators.Api.ForceApplyKind");
    var applied = events?.GetEvent("Applied");
    if (applied == null || kindType == null) return;

    _demonstratorsKind = (int)Enum.Parse(kindType, "Demonstrators");

    applied.AddEventHandler(null, Delegate.CreateDelegate(applied.EventHandlerType,
        typeof(MyMod).GetMethod(nameof(OnForceApplied), BindingFlags.NonPublic | BindingFlags.Static)));
}

private static void OnForceApplied(int kind)
{
    if (kind == _demonstratorsKind)
        ReattachMyDemonstratorState();
}
```

Call this from somewhere that runs after this mod has loaded — its `Load` if you list `CustomDemonstrators` in your `LoadAfter`, or lazily on first use if you'd rather not care about mod order. To unsubscribe later, hold onto the delegate you passed to `AddEventHandler` and hand it to `RemoveEventHandler`.

### Demonstrators this mod didn't place

Everything this mod remembers about a save is written under keys beginning with `CustomDemonstrators_`.
The demonstrator record follows the restorations as they actually stand: it's rewritten from the live
`LocoRestorationController`s whenever the game saves, and whenever one is handed a restoration through
`LoadData` while pointed at a locomotive the record didn't give it. A mod that retargets a restoration
(`locoLivery` / `secondCarLivery`) therefore needs to do nothing for this mod to keep up. Retarget before
calling `LoadData` and the slot's quest board, parts cargo and garage follow immediately; otherwise they
follow on the next load.

Apart from the parts cargo table below, don't write these keys yourself. They're read while the save loads,
so a record written afterwards would describe a world that isn't there.

### Restoring demonstrators from another save

A restored demonstrator may have stood in a slot that holds a different locomotive in the loaded save, or
in one of this mod's own slots that the loaded save doesn't have. Only this mod can point a slot at it, so
ask it to before looking for the restoration by its `SaveID`:

```csharp
using CustomDemonstrators.Api;

// Ask first: both answers describe the world as it currently stands.
// saveIds are LocoRestorationController.SaveIDs as they appear in the earlier save.
var displaces = SaveRecord.SlotOccupants(earlierSave, saveIds);
var reasons = SaveRecord.NewSlotEligibility(earlierSave, saveIds);  // null against one that can have a slot

// Demonstrators in inPlace go back into the slot they came from, displacing whatever stands there now.
// Those in asNewSlots are given a slot of their own instead, leaving their old slot as it is.
if (SaveRecord.RestoreDemonstratorsFrom(earlierSave, inPlace, asNewSlots))
{
    // Each slot now answers to its demonstrator's SaveID: put its cars back and hand it its LoadData.
}
```

Every other slot is left as it is, and so are the settings, so the save will read as out of sync with them
until the player chooses to adopt it or respawn.

`CargoIds` / `CargoValues` are reconciled rather than adopted, since the cargo types registered with the
game this session are already holding the numbers it handed out. If the parts cargo numbers are to come
along, write the table into the loaded save before calling `RestoreDemonstratorsFrom`. The one thing that
cannot move is a number a car in the world is carrying, because a car records the number rather than the
cargo, so the table is corrected to match.

### Doing it by reflection

To avoid a hard dependency on this mod:

```csharp
var mod = UnityModManager.FindMod("CustomDemonstrators");
var restore = mod != null && mod.Active && mod.HasAssembly
    ? mod.Assembly.GetType("CustomDemonstrators.Api.SaveRecord")?.GetMethod("RestoreDemonstratorsFrom",
        BindingFlags.Public | BindingFlags.Static, null,
        [typeof(JObject), typeof(IEnumerable<string>), typeof(IEnumerable<string>)], null)
    : null;
var restored = restore?.Invoke(null, [earlierSave, inPlace, asNewSlots]) is true;
```

A build of this mod that predates it returns `null` from `GetMethod` rather than failing, so check for that.

## Building

Building the project requires some initial setup, after which running `dotnet build` will do a Debug build or running `dotnet build -c Release` will do a Release build.

### References Setup

After cloning the repository, some setup is required in order to successfully build the mod DLLs. You will need to create a new [Directory.Build.targets][references-url] file to specify your local reference paths. This file will be located in the main directory, next to CustomDemonstrators.sln.

Below is an example of the necessary structure. When creating your targets file, you will need to replace the reference paths with the corresponding folders on your system. Make sure to include semicolons **between** each of the paths and no semicolon after the last path. Also note that any shortcuts you might use in file explorer—such as %ProgramFiles%—won't be expanded in these paths. You have to use full, absolute paths.
```xml
<Project>
	<PropertyGroup>
		<ReferencePath>
			C:\Program Files (x86)\Steam\steamapps\common\Derail Valley\DerailValley_Data\Managed\
		</ReferencePath>
		<AssemblySearchPaths>
			$(AssemblySearchPaths);$(ReferencePath);$(ReferencePath.Trim())..\..\Mods\DVLangHelper\;$(ReferencePath.Trim())..\..\Mods\DVCustomCarLoader\
		</AssemblySearchPaths>
	</PropertyGroup>
</Project>
```

## Packaging

To package a build for distribution, you can run the `package.ps1` PowerShell script in the root of the project. If no parameters are supplied, it will create a .zip file ready for distribution in the dist directory. A post build event is configured to run this automatically after each successful Release build.

Linux: `pwsh ./package.ps1`
Windows: `powershell -executionpolicy bypass .\package.ps1`

### Parameters

Some parameters are available for the packaging script.

#### -NoArchive

Leave the package contents uncompressed in the output directory.

#### -OutputDirectory

Specify a different output directory.
For instance, this can be used in conjunction with `-NoArchive` to copy the mod files into your Derail Valley installation directory.

#### -ArchiveSuffix

Append a suffix to the archive's file name, e.g. `-ArchiveSuffix Debug` writes `dist/CustomDemonstratorsDebug.zip`.

## License

Source code is distributed under the MIT license.
See [LICENSE][license-url] for more information.

[license-url]: https://github.com/SharkBaitDLS/dv-stock-car-remover/blob/main/LICENSE
[references-url]: https://learn.microsoft.com/en-us/visualstudio/msbuild/customize-your-build?view=vs-2022
