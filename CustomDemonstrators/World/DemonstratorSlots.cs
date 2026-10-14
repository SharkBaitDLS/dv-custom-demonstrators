using System;
using System.Collections.Generic;
using System.Linq;
using DV.CashRegister;
using DV.LocoRestoration;
using DV.Shops;
using DV.ThingTypes;
using UnityEngine;
using CustomDemonstrators.Saves;
using CustomDemonstrators.Slots;

namespace CustomDemonstrators.World;

internal static class DemonstratorSlots
{
    // Everything a live slot owns, kept so a slot removed mid-game can be taken apart again.
    private sealed class BuiltSlot
    {
        public GarageType_v2 Garage = null!;
        public GarageCarSpawner? Spawner;
        public GameObject? Home;
        public GameObject? Board;
        public LocoRestorationController? Controller;
        public CashRegisterWithModules? Register;
        public GenericThingCashRegisterModule? Order;
        public GenericThingCashRegisterModule? Install;
        public CargoType_v2? CargoTemplate;
        public CargoType_v2? Cargo;
        public RailTrack? Destination;
    }

    private static readonly Dictionary<string, BuiltSlot> _slots = [];
    private static bool _built;

    // Scene objects die with the world, the ScriptableObjects we registered into Globals do not, so they
    // are torn out here and rebuilt on the next load rather than accumulating across sessions.
    internal static void Reset()
    {
        _built = false;
        SlotTypes.Reset();

        var types = GameTypes.Current;
        if (types != null && _slots.Count > 0)
        {
            foreach (var slot in _slots.Values)
            {
                types.garages.Remove(slot.Garage);
                if (slot.Cargo != null) types.cargos.Remove(slot.Cargo);
            }
            types.RecalculateCaches();
        }

        // Parts cargos are rebuilt from scratch each load to guarantee the next load starts from a pristine copy
        foreach (var slot in _slots.Values)
        {
            if (slot.Cargo != null) UnityEngine.Object.Destroy(slot.Cargo);
        }

        _slots.Clear();
    }

    internal static void BuildAll()
    {
        if (_built) return;
        _built = true;

        var types = GameTypes.Current;
        if (types == null) return;

        var template = Template();
        if (template == null)
        {
            if (Main.Settings.AdditionalSlots.Count > 0)
                Main.Logger.Warning("No vanilla demonstrator to use as a template; additional demonstrator slots were skipped.");
            return;
        }

        var wanted = DesiredLocoIds().ToList();
        if (wanted.Count == 0) return;

        var spawnPoints = AllSpawnPoints();
        Main.Logger.Log($"Building {wanted.Count} additional demonstrator slot(s) from template "
            + $"{template.locoLivery.id}; {spawnPoints.Length} wreck anchor(s) pooled across "
            + $"{LocoRestorationController.allLocoRestorationControllers.Count} restoration(s).");

        bool added = false;
        foreach (var locoId in wanted)
        {
            if (Build(locoId, template, spawnPoints)) added = true;
        }

        if (added) types.RecalculateCaches();
    }

    // Brings the live world in line with the current settings for the force-respawn button
    internal static void Reconcile()
    {
        var types = GameTypes.Current;
        if (types == null) return;

        var wanted = new HashSet<string>(DesiredLocoIds());
        bool changed = false;

        DemonstratorCars.ReconcileSpawnPointUsage();

        // Removals first to prevent double claims
        foreach (var locoId in _slots.Keys.Where(id => !wanted.Contains(id)).ToList())
        {
            if (Remove(locoId)) changed = true;
        }

        var template = Template();
        if (template != null)
        {
            var spawnPoints = AllSpawnPoints();
            foreach (var locoId in wanted.Where(id => !_slots.ContainsKey(id)))
            {
                if (Build(locoId, template, spawnPoints)) changed = true;
            }
        }
        else if (wanted.Any(id => !_slots.ContainsKey(id)))
        {
            Main.Logger.Warning("No vanilla demonstrator to use as a template; new demonstrator slots were skipped.");
        }

        foreach (var slot in _slots.Values)
        {
            GarageLiveries.ApplySummonPrice(slot.Garage, VanillaGarages.DefaultDemonstratorSummonPrice());
        }

        foreach (var kv in _slots)
        {
            var slot = kv.Value;
            if (!SlotScene.MoveHome(kv.Key, slot.Home, slot.Controller, ref slot.Destination)) continue;
            SlotBoard.Reposition(kv.Key, slot.Board, template, slot.Home);
        }

        if (changed) types.RecalculateCaches();
    }

    // Why a livery can't be given a demonstrator slot of its own, or null if it can
    internal static string? SlotUnavailableReason(string locoId, TrainCarLivery? secondCar)
    {
        var types = GameTypes.Current;
        if (types == null) return "the game's types aren't loaded yet";

        var loco = Livery(locoId);
        if (loco == null) return "no such livery is loaded";

        foreach (var claimed in new[] { loco, secondCar })
        {
            if (claimed == null) continue;

            var owner = types.garages.FirstOrDefault(g => g != null && g.garageCarLiveries?.Contains(claimed) == true);
            GarageCarSpawner.Spawners.TryGetValue(claimed, out var spawner);
            if (owner == null && spawner == null) continue;

            var by = owner != null ? owner.id
                : spawner != null && spawner.garageType != null ? spawner.garageType.id
                : "another garage";
            return $"{claimed.id} is already spawned by garage {by}";
        }

        return null;
    }

    private static bool Build(string locoId, LocoRestorationController template, LocoRestorationSpawnPoint[] spawnPoints)
    {
        var types = GameTypes.Current;
        if (types == null) return false;

        var secondCar = SecondCarFor(locoId);
        if (SlotUnavailableReason(locoId, secondCar) is string reason)
        {
            Main.Logger.Warning($"Additional demonstrator '{locoId}' was skipped: {reason}.");
            return false;
        }

        var loco = Livery(locoId);
        if (loco == null) return false;

        var snapshot = RestorationTemplates.Of(template);
        if (snapshot == null) return false;

        var garage = SlotTypes.GetOrCreateGarage(locoId, loco, secondCar, snapshot.Garage);
        GarageLiveries.ApplySummonPrice(garage, VanillaGarages.DefaultDemonstratorSummonPrice());
        types.garages.Add(garage);
        SlotTypes.AllowSummoning(garage);

        var built = new BuiltSlot { Garage = garage };
        _slots[locoId] = built;

        var home = SlotScene.CreateHome(locoId, template.garageSpawner);
        built.Home = home.Marker;
        built.Register = SlotScene.FindRegister(template.orderPartsModule);
        (built.Order, built.Install) = SlotScene.CreateRegisterModules(locoId, snapshot, template, built.Register);
        built.CargoTemplate = snapshot.PartsCargo;

        var (destination, destinationTrack) = SlotScene.DestinationTrackFor(locoId, home, template.destinationTrackId);
        built.Destination = destinationTrack;

        // The garage spawner and the restoration controller both live on the poster object, or a dummy container
        // if for some reason a poster couldn't be built. Either way it's held inactive until the slot is whole,
        // so nothing Awakes onto a half-built one.
        var pending = SlotBoard.Prepare(locoId, template, home);
        var board = pending?.Board;
        var host = board != null ? board : SlotScene.CreateContainer(locoId, template.transform.parent);

        built.Spawner = SlotScene.CreateSpawner(host, garage, built.Home, snapshot);
        built.Controller = SlotScene.CreateController(
            host, loco, secondCar, snapshot, built.Spawner, built.Order, built.Install, spawnPoints, destination);

        // Installing a board into the museum is what wakes it
        if (pending is SlotBoard.Pending ready)
        {
            built.Board = ready.Install(built.Controller, locoId);
        }
        // A manually created container has to also be awoken manually
        else
        {
            host.SetActive(true);
        }

        DemonstratorRespawner.SettleNewDemonstrator(built.Controller);

        Main.Logger.Log($"Built additional demonstrator slot for {locoId}.");
        return true;
    }

    private static bool Remove(string locoId)
    {
        if (!_slots.TryGetValue(locoId, out var slot)) return false;
        _slots.Remove(locoId);

        Main.Logger.Log($"Removing additional demonstrator slot for {locoId}.");

        // Its restoration no longer counts as done, so the museum shouldn't keep offering the summon.
        GarageUnlocks.Revoke(slot.Garage);

        // A slot's spawner and controller share one object, which is its board when it got one. So
        // SlotBoard.Destroy and has to run first because it is what hands the museum's
        // culling list and our poster textures back before the object dies. Only a slot that never got a
        // board has further cleanup.
        var host = slot.Controller != null ? slot.Controller.gameObject
            : slot.Spawner != null ? slot.Spawner.gameObject
            : null;
        var isSeparate = host != null && host != slot.Board;

        if (slot.Controller != null)
        {
            LocoRestorationController.allLocoRestorationControllers.Remove(slot.Controller);
            DemonstratorCars.Retire(slot.Controller, slot.Spawner);
            slot.Controller.StopAllCoroutines();
        }

        SlotScene.DetachRegisterModules(slot.Register, slot.Order, slot.Install);
        SlotBoard.Destroy(slot.Board);
        if (isSeparate) UnityEngine.Object.Destroy(host);

        if (slot.Home != null) UnityEngine.Object.Destroy(slot.Home);

        var types = GameTypes.Current;
        if (types != null) types.garages.Remove(slot.Garage);
        SlotTypes.RevokeSummoning(slot.Garage);
        if (slot.Cargo != null)
        {
            if (types != null) types.cargos.Remove(slot.Cargo);
            SlotTypes.ForgetCargo(slot.Cargo);
            UnityEngine.Object.Destroy(slot.Cargo);
        }
        PartsWarehouse.Prune();

        MuseumStalls.Release(locoId);
        DemonstratorCars.ReconcileSpawnPointUsage();
        return true;
    }

    private static IEnumerable<string> DesiredLocoIds()
    {
        if (SaveGuard.AllowDemonstratorChanges())
            return Main.Settings.AdditionalSlots.Select(s => s.LocoId).Where(id => !string.IsNullOrEmpty(id));

        var baked = SaveConfig.Demonstrators;
        if (baked == null) return [];
        var vanilla = VanillaGarages.VanillaDemonstratorIds();
        return baked.Keys.Where(id => !vanilla.Contains(id));
    }

    internal static HashSet<string> ClaimedLiveryIds()
    {
        var ids = new HashSet<string>();
        foreach (var locoId in DesiredLocoIds())
        {
            ids.Add(locoId);
            if (GameTypes.Id(SecondCarFor(locoId)) is string secondCarId) ids.Add(secondCarId);
        }
        return ids;
    }

    internal static CargoType_v2? OwnCargoFor(LocoRestorationController controller)
    {
        if (!SlotTypes.IsSlotGarage(GameTypes.GarageOf(controller))) return null;

        var locoId = GameTypes.Id(controller.locoLivery);
        if (locoId == null || !_slots.TryGetValue(locoId, out var slot)) return null;
        if (slot.Cargo != null) return slot.Cargo;

        slot.Cargo = SlotTypes.CloneCargo(slot.CargoTemplate, locoId);
        if (slot.Cargo != null) CustomCarLoaderHelper.SetPartsAmounts(slot.Cargo);
        var model = GameTypes.Current;
        if (slot.Cargo != null && model != null) model.RecalculateCaches();
        return slot.Cargo;
    }

    // Runs ahead of every arrival check in a restoration controller to ensure the correct track is actually used
    internal static void PinDestination(LocoRestorationController controller)
    {
        if (_slots.Count == 0 || GameTypes.Id(controller.locoLivery) is not string locoId) return;
        if (!_slots.TryGetValue(locoId, out var slot) || slot.Controller != controller) return;
        if (slot.Destination != null) SlotScene.PinDestination(controller, slot.Destination);
    }

    internal static LocoRestorationController? Template() =>
        LocoRestorationController.allLocoRestorationControllers
            .Where(c => c != null && c.locoLivery != null && c.garageSpawner != null && c.garageSpawner.garageType != null
                && c.garageSpawner.locoSpawnPoint != null && c.orderPartsModule != null
                && c.installPartsModule != null && !SlotTypes.IsSlotGarage(c.garageSpawner.garageType))
            .OrderBy(c => c.locoLivery.id, StringComparer.Ordinal)
            .FirstOrDefault();

    private static LocoRestorationSpawnPoint[] AllSpawnPoints() =>
        [.. LocoRestorationController.allLocoRestorationControllers
            .Where(c => c != null && c.spawnPoints != null)
            .SelectMany(c => c.spawnPoints)
            .Where(p => p != null)
            .Distinct()];

    internal static IEnumerable<(string LocoId, GarageType_v2 Garage, LocoRestorationController? Controller,
        CargoType_v2? OwnCargo, GameObject? Home, GameObject? Board)> LiveSlots() =>
        _slots.Select(kv =>
            (kv.Key, kv.Value.Garage, kv.Value.Controller, kv.Value.Cargo, kv.Value.Home, kv.Value.Board));

    private static TrainCarLivery? Livery(string id) =>
        GameTypes.Livery(id);

    private static TrainCarLivery? SecondCarFor(string locoId)
    {
        if (!SaveGuard.AllowDemonstratorChanges()
            && SaveConfig.Demonstrators is { } baked && baked.TryGetValue(locoId, out var entry))
        {
            return entry.SecondCarId != null ? Livery(entry.SecondCarId) : null;
        }

        var id = Main.Settings.GetSecondCarId(locoId);
        return string.IsNullOrEmpty(id) ? null : Livery(id!);
    }
}
