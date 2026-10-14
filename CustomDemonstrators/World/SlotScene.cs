using System;
using System.Linq;
using System.Reflection;
using DV.CashRegister;
using DV.LocoRestoration;
using DV.Shops;
using DV.ThingTypes;
using HarmonyLib;
using UnityEngine;
using CustomDemonstrators.Saves;
using CustomDemonstrators.Slots;
using RestorationState = DV.LocoRestoration.LocoRestorationController.RestorationState;

namespace CustomDemonstrators.World;

internal static class SlotScene
{
    // Where a slot ended up, so the pieces built after the marker don't have to work it out again.
    internal readonly struct SlotHome(GameObject marker, string? stall, bool placed)
    {
        internal readonly GameObject Marker = marker;

        // The museum stall it claimed, if it got one.
        internal readonly string? Stall = stall;

        // Whether it sits where the player put it rather than in a stall.
        internal readonly bool Placed = placed;
    }

    internal static SlotHome CreateHome(string locoId, GarageCarSpawner template)
    {
        var anchor = template.locoSpawnPoint.transform;
        var marker = new GameObject($"CustomDemonstrators_{locoId}_Home");
        marker.transform.SetParent(anchor, worldPositionStays: false);

        // Settings only speak for a save they were baked into; otherwise the save's own record is all we have.
        var placement = Placement(locoId);
        if (placement is Placement p)
        {
            marker.transform.localPosition = p.Offset;
            marker.transform.localRotation = Quaternion.Euler(0f, p.Yaw, 0f);
            return new SlotHome(marker, null, placed: true);
        }

        var claimed = MuseumStalls.StallFor(locoId);
        if (MuseumStalls.Midpoint(claimed) is Vector3 midpoint)
        {
            marker.transform.position = midpoint;
            return new SlotHome(marker, claimed, placed: false);
        }

        if (!string.IsNullOrEmpty(claimed))
        {
            Main.Logger.Warning($"Additional demonstrator '{locoId}' is assigned stall '{claimed}' but no "
                + "such track exists in this world; falling back to sharing the template slot's stall.");
        }
        else
        {
            // Things will get cozy if you clear both locomotives but it should otherwise work *okay*
            Main.Logger.Warning($"Additional demonstrator '{locoId}' has no stall and will share the "
                + "template slot's.");
        }
        return new SlotHome(marker, null, placed: false);
    }

    // The placement to build this slot at, taken from the settings while they're the ones this save was baked
    // from and copied into the save as we go, so a later load can rebuild it without them.
    internal static Placement? Placement(string locoId)
    {
        if (!SaveGuard.AllowDemonstratorChanges()) return MuseumStalls.PlacementFor(locoId);

        var placement = Main.Settings.GetAdditionalSlot(locoId)?.Home;
        MuseumStalls.RecordPlacement(locoId, placement);
        return placement;
    }

    // The object a slot's spawner and controller are built on when it has no board to carry them. The
    // museum keeps both on the board, so a slot without a board still gets one shared object for consistency.
    // Held inactive so everything is configured before the Awakes that register it run.
    internal static GameObject CreateContainer(string locoId, Transform? parent)
    {
        var obj = new GameObject($"CustomDemonstrators_{locoId}_Restoration");
        obj.SetActive(false);
        obj.transform.SetParent(parent, worldPositionStays: false);
        return obj;
    }

    internal static GarageCarSpawner CreateSpawner(
        GameObject host, GarageType_v2 garage, GameObject home, GarageCarSpawner template) =>
        CreateSpawner(host, garage, home, template.spawnLocoPlayerSqrDistanceFromTrack, template.flipSpawnLoco);

    internal static GarageCarSpawner CreateSpawner(
        GameObject host, GarageType_v2 garage, GameObject home, RestorationTemplates.Snapshot template) =>
        CreateSpawner(host, garage, home, template.SpawnLocoPlayerSqrDistanceFromTrack, template.FlipSpawnLoco);

    private static GarageCarSpawner CreateSpawner(
        GameObject host, GarageType_v2 garage, GameObject home, float playerSqrDistanceFromTrack, bool flip)
    {
        var spawner = host.AddComponent<GarageCarSpawner>();
        spawner.garageType = garage;
        spawner.locoSpawnPoint = home;
        spawner.spawnLocoPlayerSqrDistanceFromTrack = playerSqrDistanceFromTrack;
        spawner.flipSpawnLoco = flip;
        return spawner;
    }

    private static readonly MethodInfo? InitializeData =
        AccessTools.Method(typeof(CashRegisterModule), "InitializeData");

    private static readonly MethodInfo? RegisterUnitsChanged =
        AccessTools.Method(typeof(CashRegisterWithModules), "OnUnitsToBuyChanged");

    private static readonly MethodInfo? SetUnitsToBuy =
        AccessTools.Method(typeof(CashRegisterModule), "SetUnitsToBuy", [typeof(float)]);

    internal static CashRegisterWithModules? FindRegister(CashRegisterModule module) =>
        Resources.FindObjectsOfTypeAll<CashRegisterWithModules>()
            .FirstOrDefault(r => r != null
                && r.gameObject.scene.IsValid()
                && r.registerModules != null
                && r.registerModules.Contains(module));

    internal static (GenericThingCashRegisterModule order, GenericThingCashRegisterModule install)
        CreateRegisterModules(string locoId, RestorationTemplates.Snapshot template, LocoRestorationController museum,
            CashRegisterWithModules? register)
    {
        var host = register != null ? register.gameObject : museum.orderPartsModule.gameObject;

        var order = AddModule(host, template.OrderPrice, template.OrderKey);
        var install = AddModule(host, template.InstallPrice, template.InstallKey);

        if (register != null)
        {
            register.registerModules = [.. register.registerModules, order, install];

            if (register.isActiveAndEnabled && RegisterUnitsChanged != null)
            {
                var handler = (Action)Delegate.CreateDelegate(typeof(Action), register, RegisterUnitsChanged);
                order.OnUnitsToBuyChanged += handler;
                install.OnUnitsToBuyChanged += handler;
            }
        }
        else
        {
            Main.Logger.Warning($"Additional demonstrator '{locoId}' could not find the museum cash register; "
                + "its parts purchases will not appear on the register display.");
        }

        return (order, install);
    }

    private static GenericThingCashRegisterModule AddModule(GameObject host, float price, string localizationKey)
    {
        var module = host.AddComponent<GenericThingCashRegisterModule>();
        module.price = price;
        module.localizationKey = localizationKey;
        InitializeData?.Invoke(module, null);
        return module;
    }

    internal static void DetachRegisterModules(
        CashRegisterWithModules? register, params GenericThingCashRegisterModule?[] modules)
    {
        if (register != null && register.registerModules != null)
        {
            register.registerModules =
                [.. register.registerModules.Where(m => m != null && !modules.Contains(m))];
        }

        foreach (var module in modules)
        {
            if (module == null) continue;
            // Zero the basket first so a pending purchase doesn't linger in the register's total.
            SetUnitsToBuy?.Invoke(module, [0f]);
            UnityEngine.Object.Destroy(module);
        }
    }

    internal static string? TrackNameAt(Vector3 position) =>
        TrackAt(position) is RailTrack track ? track.name : null;

    private static RailTrack? TrackAt(Vector3 position) =>
        RailTrack.GetClosest(position).track is var track && track != null ? track : null;

    // Puts a hand-placed slot on its new spot. Returns whether anything moved.
    internal static bool MoveHome(
        string locoId, GameObject? marker, LocoRestorationController? controller, ref RailTrack? destination)
    {
        if (marker == null || Placement(locoId) is not Placement placement) return false;

        var rotation = Quaternion.Euler(0f, placement.Yaw, 0f);
        if (marker.transform.localPosition == placement.Offset
            && marker.transform.localRotation == rotation) return false;

        marker.transform.localPosition = placement.Offset;
        marker.transform.localRotation = rotation;

        // Track IDs are not guaranteed unique so they must be compared by identity
        var track = TrackAt(marker.transform.position);
        if (controller == null || track == null || track == destination)
        {
            Main.Logger.Log($"Moved the demonstrator slot for {locoId}.");
            return true;
        }

        destination = track;
        controller.destinationTrackId = track.name;
        PinDestination(controller, track);

        // The arrival check only runs when a car changes track, so we manually check when the track changes
        bool arrived = false;
        if (controller.State == RestorationState.S3_RerailedCars)
        {
            CheckArrival?.Invoke(controller, null);
            arrived = controller.State == RestorationState.S4_OnDestinationTrack;
        }

        var outcome = arrived ? ", where its wreck is already delivered."
            : controller.State is > RestorationState.S0_Initialized and < RestorationState.S4_OnDestinationTrack
                ? ", which is where its wreck now has to be hauled."
                : ".";
        Main.Logger.Log($"Moved the demonstrator slot for {locoId} to track {track.name}{outcome}");
        return true;
    }

    private static readonly FieldInfo? DestinationRailTrack =
        AccessTools.Field(typeof(LocoRestorationController), "destinationRailTrack");

    private static readonly MethodInfo? CheckArrival =
        AccessTools.Method(typeof(LocoRestorationController), "OnTrackChanged");

    internal static void PinDestination(LocoRestorationController controller, RailTrack track)
    {
        if (DestinationRailTrack != null && !ReferenceEquals(DestinationRailTrack.GetValue(controller), track))
            DestinationRailTrack.SetValue(controller, track);
    }

    internal static (string Name, RailTrack? Track) DestinationTrackFor(string locoId, SlotHome home, string fallback)
    {
        if (!string.IsNullOrEmpty(home.Stall)) return (home.Stall!, null);

        // A hand-placed slot has to find the right spot
        if (!home.Placed || home.Marker == null) return (fallback, null);

        var track = TrackAt(home.Marker.transform.position);
        if (track == null)
        {
            Main.Logger.Warning($"Additional demonstrator '{locoId}' found no track near its garage position; "
                + $"its restoration will be delivered to {fallback} instead.");
            return (fallback, null);
        }

        Main.Logger.Log($"Additional demonstrator '{locoId}' will be restored on track {track.name}.");
        return (track.name, track);
    }

    internal static LocoRestorationController CreateController(
        GameObject host, TrainCarLivery loco, TrainCarLivery? secondCar, RestorationTemplates.Snapshot template,
        GarageCarSpawner spawner, GenericThingCashRegisterModule order, GenericThingCashRegisterModule install,
        LocoRestorationSpawnPoint[] spawnPoints, string destinationTrackId)
    {
        var controller = host.AddComponent<LocoRestorationController>();

        // Everything the slot shares with the museum at large — restoration license, destination track,
        // themes, part delivery warehouse — is copied wholesale, then the per-slot pieces are overridden.
        template.CopyTo(controller);

        controller.locoLivery = loco;
        controller.secondCarLivery = secondCar;
        controller.garageSpawner = spawner;
        controller.orderPartsModule = order;
        controller.installPartsModule = install;
        controller.spawnPoints = spawnPoints;
        controller.destinationTrackId = destinationTrackId;

        // A wreck can only leave its blocked state if a LocoZoneBlocker exists on the car or can be built
        // from a prefab. Fall back to the template if we can't find one.
        controller.locoBlockerPrefab = ZoneBlockers.First(
            ZoneBlockers.PrefabFor(loco),
            ZoneBlockers.PrefabFor(template.Loco),
            controller.locoBlockerPrefab);
        controller.secondCarBlockerPrefab = ZoneBlockers.First(
            ZoneBlockers.PrefabFor(secondCar),
            ZoneBlockers.PrefabFor(template.SecondCar),
            controller.secondCarBlockerPrefab,
            controller.locoBlockerPrefab);

        return controller;
    }
}
