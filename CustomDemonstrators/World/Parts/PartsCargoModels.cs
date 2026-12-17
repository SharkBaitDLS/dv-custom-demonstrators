using System;
using System.Collections.Generic;
using System.Linq;
using DV.ThingTypes;
using DV.ThingTypes.TransitionHelpers;
using UnityEngine;
using CCL.Types;
using CustomDemonstrators.Slots;

namespace CustomDemonstrators.World.Parts;

internal static class PartsCargoModels
{
    private static readonly Dictionary<PartsCargoModel, CargoType> _modelSources = new()
    {
        [PartsCargoModel.GenericBox] = CargoType.TrainPartsDM3,
        [PartsCargoModel.BoilerS060] = CargoType.TrainPartsS060,
        [PartsCargoModel.WheelsS282] = CargoType.TrainPartsS282A,
        [PartsCargoModel.EngineDE6] = CargoType.TrainPartsDE6,
    };

    // The game's own crates as they were before we rewrote any of them
    private static readonly Dictionary<(CargoType Model, TrainCarType_v2 CarType), GameObject[]> _stockModels = [];

    internal static void Refresh()
    {
        CaptureStockModels();

        var cargos = GameTypes.Cargos;
        if (cargos == null) return;
        foreach (var cargo in cargos)
        {
            if (cargo != null) ShareIfSupplied(cargo);
        }
    }

    private static void CaptureStockModels()
    {
        foreach (var model in _modelSources.Values)
        {
            foreach (var li in Carriers(model))
            {
                if (!_stockModels.ContainsKey((model, li.carType)))
                    _stockModels[(model, li.carType)] = li.cargoPrefabVariants;
            }
        }
    }

    private static IEnumerable<CargoType_v2.LoadableInfo> Carriers(CargoType model)
    {
        var cargo = model.ToV2();
        return (cargo != null ? cargo.loadableCarTypes : null)?.Where(li => li != null && li.carType != null) ?? [];
    }

    // If an external mod supplies the cargo that we pick for the controller, that cargo has to be
    // made loadable on every flatcar that could be used for a parts order if it isn't already
    internal static void ShareIfSupplied(CargoType_v2 cargo)
    {
        if (!cargo.id.StartsWith(SlotTypes.CustomCargoIdPrefix, StringComparison.Ordinal)) return;

        var loco = GameTypes.Livery(cargo.id.Substring(SlotTypes.CustomCargoIdPrefix.Length));
        if (loco == null) return;

        CargoPrefabs.Sanitize(cargo);
        var authored = cargo.loadableCarTypes ?? [];
        var shared = Carriers(CargoType.TrainPartsDM3).Select(li => li.carType).Distinct()
            .Where(carType => authored.All(li => li.carType != carType))
            .Select(carType => new CargoType_v2.LoadableInfo(carType, []))
            .ToArray();
        if (shared.Length == 0) return;

        CaptureStockModels();
        cargo.loadableCarTypes = [.. authored, .. shared];
        Apply(cargo, loco, useAuthored: true, shared);
        CustomCarLoaderHelper.SetPartsAmounts(cargo);

        var types = GameTypes.Current;
        if (types != null) types.RecalculateCaches();
    }

    internal static bool HasAuthored(TrainCarLivery? loco) => CustomCarLoaderHelper.PartsModelFor(loco) switch
    {
        null or PartsCargoModel.GenericBox => false,
        PartsCargoModel.Custom => CustomCarLoaderHelper.HasPartsPrefab(loco),
        _ => true,
    };

    internal static void Apply(CargoType_v2 partsCargo, TrainCarLivery loco, bool useAuthored) =>
        Apply(partsCargo, loco, useAuthored, partsCargo.loadableCarTypes);

    private static void Apply(CargoType_v2 partsCargo, TrainCarLivery loco, bool useAuthored,
        CargoType_v2.LoadableInfo[]? carriers)
    {
        if (carriers == null) return;

        var model = useAuthored
            ? CustomCarLoaderHelper.PartsModelFor(loco) ?? PartsCargoModel.GenericBox
            : PartsCargoModel.GenericBox;

        if (model == PartsCargoModel.Custom && UseAuthored(partsCargo, loco, carriers)) return;

        UseStock(partsCargo, carriers,
            _modelSources.TryGetValue(model, out var source) ? source : CargoType.TrainPartsDM3);
    }

    // Loads the author's own crate prefabs, or falls back to the default crate if not provided
    private static bool UseAuthored(CargoType_v2 partsCargo, TrainCarLivery loco,
        CargoType_v2.LoadableInfo[] carriers)
    {
        var (dm1u, flatbed) = CustomCarLoaderHelper.PartsPrefabsFor(loco);
        if (dm1u == null && flatbed == null)
        {
            return false;
        }

        // Default to the stock crate so a carrier the author shipped no prefab for keeps a model that fits it.
        UseStock(partsCargo, carriers, CargoType.TrainPartsDM3);

        foreach (var li in carriers)
        {
            if (li.carType == null) continue;

            var prefab = li.carType.id switch
            {
                "LocoDM1U" => dm1u,
                "FlatbedShort" => flatbed,
                // If this is a modded flatcar, we don't try to guess at whether the DM1U or vanilla flatcar
                // prefabs from the loco mod will fit and let it keep the vanilla crate prefab it offers.
                _ => null
            };

            if (prefab != null) li.cargoPrefabVariants = [prefab];
        }
        CargoPrefabs.InvalidateCache(partsCargo);
        return true;
    }

    private static GameObject[]? StockVariants(CargoType model, TrainCarType_v2 carType) =>
        _stockModels.TryGetValue((model, carType), out var variants) ? variants : null;

    // Swap the parts crate model for one of the game's own, keeping the cargo's loadable car types
    private static void UseStock(CargoType_v2 partsCargo, CargoType_v2.LoadableInfo[] carriers, CargoType model)
    {
        foreach (var li in carriers)
        {
            var variants = StockVariants(model, li.carType) ?? StockVariants(CargoType.TrainPartsDM3, li.carType);
            if (variants == null)
            {
                Main.Logger.Error($"Cargo '{partsCargo.id}' has no parts crate model for '{li.carType.id}'. "
                    + "This is a data error in whichever mod contributed that car type.");
                continue;
            }
            li.cargoPrefabVariants = variants;
        }
        CargoPrefabs.InvalidateCache(partsCargo);
    }
}
