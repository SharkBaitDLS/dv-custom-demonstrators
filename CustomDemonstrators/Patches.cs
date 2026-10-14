using System.Reflection;
using DV;
using DV.LocoRestoration;
using HarmonyLib;
using CustomDemonstrators.Maps;
using CustomDemonstrators.Multiplayer;
using CustomDemonstrators.Saves;
using CustomDemonstrators.Slots;
using CustomDemonstrators.World;
using CustomDemonstrators.World.Parts;

namespace CustomDemonstrators;

// Every patch here is a timing hook, so they are listed in the order they fire.

// Re-check the save guard whenever a save file is loaded
[HarmonyPatch(typeof(WorldStreamingInit), "Awake")]
internal static class WorldStreamingInit_Awake_Patch
{
    private static void Prefix()
    {
        SaveGuard.Invalidate();
        GarageOwnership.ResetForNewSave();
        RestorationPartsCustomizer.Reset();
        PartsWarehouse.Reset();
        CommsRadioRefresher.Reset();
        SaveConfig.Reset();
        MuseumStalls.Reset();
        GarageHomes.Reset();
        DemonstratorSlots.Reset();
        RestorationTemplates.Reset();
        MapStalls.Reset();
        AddedGarages.Reset();
        RestorationPopups.Reset();
        GaragePreviews.Reset();
        GarageLiveries.DropDeadRegistrations();
        DemonstratorSetup.ReturnLentLicenses();
        HostRecord.NoteWorldBuilding();
    }
}

// Multiplayer client post-save load
[HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.FindStartGameData))]
internal static class SaveGameManager_FindStartGameData_Patch
{
    private static void Postfix() => JoinedGame.OnSaveFound();
}

// Apply replacements before any consumer reads garage data. Unity's component init order between
// these is undefined, so we patch all 3 methods. GarageLiveries.Apply is idempotent so
// we'll still only do the actual work once from whichever patch gets invoked first.

[HarmonyPatch(typeof(GarageCarSpawner), "Awake")]
internal static class GarageCarSpawner_Awake_Patch
{
    private static void Prefix() => GarageLiveries.Apply();
}

// There's a static model inside the locked garages of their contents. Replace it with a CCL prefab.
[HarmonyPatch(typeof(GaragePadlockUnlocker), "Start")]
internal static class GaragePadlockUnlocker_Start_Patch
{
    private static void Prefix(GaragePadlockUnlocker __instance) => GaragePreviews.Replace(__instance);
}

[HarmonyPatch(typeof(CommsRadioCrewVehicle), "Awake")]
internal static class CommsRadioCrewVehicle_Awake_Patch
{
    private static void Prefix() => GarageLiveries.Apply();

    // Capture the instance now: it can't be FindObjectOfType'd on demand once the radio is holstered
    // (an inactive inventory item), which is exactly its state while we force a respawn from the menu.
    private static void Postfix(CommsRadioCrewVehicle __instance) => CommsRadioRefresher.Capture(__instance);
}

[HarmonyPatch(typeof(LocoRestorationController), "Awake")]
internal static class LocoRestorationController_Awake_Patch
{
    // Capture the templates even though Mapify has suppressed Awake
    private static void Prefix(LocoRestorationController __instance) => RestorationTemplates.Capture(__instance);

    private static void Postfix(LocoRestorationController __instance, bool __runOriginal)
    {
        // If this was a mapify load, then the original museum has already been destroyed
        if (!__runOriginal) return;

        GarageLiveries.Apply();
        DemonstratorSetup.ApplyTo(__instance);
    }
}

// A slot is built before the save is replayed into it, so this is where the state it came back as lands.
// Outside of a load, it's another mod manipulating the controllers.
[HarmonyPatch(typeof(LocoRestorationController), nameof(LocoRestorationController.LoadData))]
internal static class LocoRestorationController_LoadData_Patch
{
    private static void Postfix(LocoRestorationController __instance)
    {
        ObservedRecord.OnLoadData(__instance);
        DemonstratorRespawner.SettleLoadedSlot(__instance);
    }
}

// Any time the game writes demonstrator state, we should keep the record in sync
[HarmonyPatch(typeof(SaveGameManager), "UpdateInternalData")]
internal static class SaveGameManager_UpdateInternalData_Patch
{
    private static void Postfix() => ObservedRecord.OnSave();
}

// Build the demonstrator slots and garages this mod adds on top of the game's own. Both career entry points
// are patched because a new career and a loaded save reach the same window by different routes.

[HarmonyPatch(typeof(StartGameData_FromSaveGame), "DoLoad")]
internal static class StartGameData_FromSaveGame_DoLoad_Patch
{
    private static void Prefix() => Additions.BuildAll();
}

[HarmonyPatch(typeof(StartGameData_NewCareer), "DoLoad")]
internal static class StartGameData_NewCareer_DoLoad_Patch
{
    private static void Prefix() => Additions.BuildAll();
}

// Multiplayer client save load entry point
[HarmonyPatch]
internal static class StartGameData_ServerSave_DoLoad_Patch
{
    private static MethodBase? Target() =>
        AccessTools.TypeByName("Multiplayer.Components.SaveGame.StartGameData_ServerSave") is { } type
            ? AccessTools.Method(type, "DoLoad")
            : null;

    private static bool Prepare() => Target() != null;

    private static MethodBase TargetMethod() => Target()!;

    private static void Prefix() => Additions.BuildAll();
}

internal static class Additions
{
    internal static void BuildAll()
    {
        GarageLiveries.RepointSpawners(GarageLiveries.Apply());
        MapStalls.ReportOnce();
        DemonstratorSlots.BuildAll();
        AddedGarages.BuildAll();
    }
}

[HarmonyPatch(typeof(CarSpawner), "PrepareTrainCarForDeleting")]
internal static class CarSpawner_PrepareTrainCarForDeleting_Patch
{
    private static void Postfix(TrainCar trainCar) => CarLifecycle.OnPreparedForDelete(trainCar);
}

// Restoration steps announce themselves through a popup that only holds one message at a time, so
// slots sharing a license would clobber each other when the license is purchased. Instead, queue them.
[HarmonyPatch(typeof(LocoRestorationController), "SetState")]
internal static class LocoRestorationController_SetState_Patch
{
    private static void Prefix() => RestorationPopups.BeginCapture();

    private static void Finalizer() => RestorationPopups.EndCapture();
}

// Vanilla finds the track a wreck must be hauled to by name, and track names are not guaranteed unique.
// This is only relevant to hand-placed slots since the museum roundhouse tracks *are* uniquely named.
[HarmonyPatch(typeof(LocoRestorationController), "OnTrackChanged")]
internal static class LocoRestorationController_OnTrackChanged_Patch
{
    private static void Prefix(LocoRestorationController __instance) => DemonstratorSlots.PinDestination(__instance);
}

[HarmonyPatch(typeof(TutorialHelper), nameof(TutorialHelper.ShowTutorialFloatie))]
internal static class TutorialHelper_ShowTutorialPopup_Patch
{
    private static bool Prefix(string message, bool manualDismiss) =>
        RestorationPopups.ShouldShow(message, manualDismiss);
}

[HarmonyPatch(typeof(TutorialHelper), nameof(TutorialHelper.HideTutorialFloatie))]
internal static class TutorialHelper_HideTutorialPopup_Patch
{
    private static void Postfix() => RestorationPopups.OnDismissed();
}
