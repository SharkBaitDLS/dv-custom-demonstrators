using System.Collections.Generic;
using System.Linq;
using DV;
using DV.Localization;
using DV.ThingTypes;
using UnityEngine;
using UnityModManagerNet;
using CustomDemonstrators.Multiplayer;
using CustomDemonstrators.Slots;
using CustomDemonstrators.Saves;
using CustomDemonstrators.World;
using CustomDemonstrators.World.Parts;
#if DEBUG
using CustomDemonstrators.Diagnostics;
#endif

namespace CustomDemonstrators.Config;

internal static class SettingsGUI
{
    // TODO: localize? We do have Localization Helper in scope but I'm wary of machine translations.
    private const string NoReplacementLabel = "(default — no replacement)";
    private const string DefaultCargoLabel = "(default)";
    private const string GenericCrateLabel = "Generic parts crate";
    private const string DefaultSecondCarLabel = "Default";

    private static List<TrainCarLivery>? _candidateLiveries;
    private static List<CargoType_v2>? _candidateCargos;
    private static List<TrainCarLivery>? _candidateSecondCars;

    // Which picker is currently expanded. Search text and scroll position live in SearchPicker, keyed by
    // the same strings used here.
    private static string? _openPickerFor;
    private static string? _openCargoPickerFor;
    private static string? _openSecondCarPickerFor;
    private static string? _openExtraPickerFor;
    private static bool _openAdditionalPicker;
    private static bool _openAdditionalGaragePicker;

    private static string ReplacementKey(string slotId) => $"replacement:{slotId}";
    private static string CargoKey(string slotId) => $"cargo:{slotId}";
    private static string SecondCarKey(string slotId) => $"secondCar:{slotId}";
    private static string ExtraKey(string garageId) => $"extra:{garageId}";
    private const string AdditionalKey = "additional";
    private const string AdditionalGarageKey = "additionalGarage";

    // Constants to build an actual consistent grid layout
    private const float ArrowWidth = 20f;
    private const float SubIndent = 15f;
    private const float SubLabelWidth = 228f;
    private const float NameWidth = SubIndent + SubLabelWidth - ArrowWidth;
    private const float ControlWidth = 300f;

    // Edit buffers for the price text fields, keyed by "<slotId>:order" / "<slotId>:install"
    private static readonly Dictionary<string, string> _priceText = [];

    private const string IntroText =
        """
        Choose a replacement for each Demonstrator and work train spawn, or add Demonstrators and work trains of your own. The chosen stock spawns in place of the default when a new save is created.

        If you load an existing save and your settings do not match what already exists in it, this mod will do nothing until you either press the apply settings buttons below or adopt the save's own settings.
        """;

    private const string JoinedText =
        "You're playing in a multiplayer session. The host's settings are in effect. "
        + "Your own settings will be restored when you leave.";

    private const string HostingText =
        "This can't be done while hosting a multiplayer session. Load the save in single "
        + "player to do it, save, and then host the session.";

    internal static void OnGUI(UnityModManager.ModEntry entry)
    {
        if (GameTypes.Current == null)
        {
            GUILayout.Label("Waiting for game data to load…");
            return;
        }

        if (MultiplayerSupport.IsJoined)
        {
            GUILayout.Label(JoinedText, GUILayout.ExpandWidth(true));
            return;
        }

        _candidateLiveries ??= [.. Globals.G.Types.Liveries.OrderBy(l => l.id)];
        _candidateCargos ??= [.. Globals.G.Types.cargos
            .Where(c => c != null && !SlotTypes.IsSlotCargo(c)).OrderBy(c => c.id)];
        _candidateSecondCars ??= [.. Globals.G.Types.Liveries.Where(SlotChoices.IsValidSecondCar).OrderBy(l => l.id)];

        GUILayout.Label(IntroText, GUILayout.ExpandWidth(true));
        GUILayout.Space(6);

        DrawSaveGuardNotice(entry);

#if DEBUG
        DebugCheats.Draw();
#endif

        DrawAdvancedToggle();

        var groups = VanillaGarages.Groups;

        DrawSection(Loc("license/museum_cs", "Museum"), groups.Where(g => g.isDemonstrator));
        GUILayout.Space(6);
        DrawAdditionalSlots();
        GUILayout.Space(6);
        DrawSection(Loc("comms/mode_work_train", "Work Trains"), groups.Where(g => !g.isDemonstrator));
        GUILayout.Space(6);
        DrawAdditionalGarages();
    }

    private static void DrawSaveGuardNotice(UnityModManager.ModEntry entry)
    {
        if (SaveGuard.IsDemonstratorOutOfSync)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("Demonstrator changes are not in effect for this save because its demonstrator "
                + "settings differ from the ones it was created with.");
            if (MultiplayerSupport.IsHosting)
            {
                GUILayout.Label(HostingText);
            }
            else
            {
                DrawDemonstratorFixes(entry);
            }
            GUILayout.EndVertical();
            GUILayout.Space(6);
        }

        if (SaveGuard.IsGarageOutOfSync)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("Garage changes are not in effect for this save because its garage settings differ "
                + "from the ones it was created with.");
            if (MultiplayerSupport.IsHosting)
            {
                GUILayout.Label(HostingText);
            }
            else
            {
                DrawGarageFixes(entry);
            }
            GUILayout.EndVertical();
            GUILayout.Space(6);
        }
    }

    private static void DrawDemonstratorFixes(UnityModManager.ModEntry entry)
    {
        if (GUILayout.Button("Adopt this save's settings", GUILayout.Width(360)))
            Adopt(entry, SaveGuard.AdoptDemonstrators);
        GUILayout.Label("Your demonstrator settings will be changed to match what this save was configured "
            + "with. Nothing in the world moves or respawns.");
        GUILayout.Space(4);
        if (GUILayout.Button("Apply settings to this save", GUILayout.Width(360)))
            SaveGuard.ForceApplyDemonstrators();
        GUILayout.Label("Moving a demonstrator changes where it is delivered for restoration and where it "
            + "respawns when cleared, but does not move the actual locomotive. "
            + "Demonstrator slots whose locomotive or second car changed will respawn as a fresh wreck at "
            + "a new location, and any demonstrators in those slots are removed. Removed demonstrators that are "
            + "unrestored will be deleted, while any restored locmotives stays in the world but will no longer be "
            + "summonable from the comms radio or respawn when cleared. If a demonstrator only moves between slots "
            + "it will remain unchanged in the world even if unrestored.");
    }

    private static void DrawGarageFixes(UnityModManager.ModEntry entry)
    {
        if (GUILayout.Button("Adopt this save's settings", GUILayout.Width(360)))
            Adopt(entry, SaveGuard.AdoptGarages);
        GUILayout.Label("Your garage settings will be changed to match what this save was configured with.");
        GUILayout.Space(4);
        if (GUILayout.Button("Apply settings to this save", GUILayout.Width(360)))
            SaveGuard.ForceApplyGarages();
        GUILayout.Label("Each opened garage respawns your chosen replacement. Cars you've already removed from an "
            + "unlocked garage are kept as owned by your player but will no longer be summonable by the comms radio. "
            + "Garages you have added are built, moved or removed in the same way. A car one of them "
            + "already spawned stays where it is until it is summoned or cleared.");
    }

    private static void Adopt(UnityModManager.ModEntry entry, System.Action adopt)
    {
        adopt();
        _priceText.Clear();
        _openPickerFor = _openCargoPickerFor = _openSecondCarPickerFor = _openExtraPickerFor = null;
        _openAdditionalPicker = _openAdditionalGaragePicker = false;
        Main.Settings.Save(entry);
    }

    private static void DrawAdvancedToggle()
    {
        GUILayout.BeginHorizontal();
        bool advanced = GUILayout.Toggle(Main.Settings.ShowAdvanced,
            " Show advanced settings", GUILayout.Width(200));
        if (advanced != Main.Settings.ShowAdvanced)
        {
            Main.Settings.ShowAdvanced = advanced;
            if (!advanced)
                _openCargoPickerFor = null;
        }
        GUILayout.Label("Shows settings to override CCL mod author-provided demonstrator quest values.");
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.Space(6);
    }

    private static string Loc(string? key, string fallback) =>
        string.IsNullOrEmpty(key) ? fallback : LocalizationAPI.L(key);

    private static TrainCarLivery? GetLiveryById(string id) =>
        GameTypes.Livery(id);

    private static void DrawSection(
        string heading,
        IEnumerable<(GarageType_v2 garage, bool isDemonstrator, List<TrainCarLivery> liveries)> groups)
    {
        GUILayout.Label(heading, new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold });

        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Space(2);
        foreach (var (garage, isDemonstrator, liveries) in groups)
        {
            var kind = SlotChoices.KindFor(garage, isDemonstrator);
            foreach (var livery in liveries)
            {
                DrawReplacementRow(livery, kind);
                if (kind == SlotKind.Demonstrator)
                {
                    var replacement = Main.Settings.GetReplacement(livery);
                    DrawDemonstratorRows(livery.id, replacement != null ? replacement : livery,
                        VanillaGarages.OriginalSecondCar(garage),
                        garage.id, VanillaGarages.OriginalSummonPrice(garage));
                }
            }
            if (!isDemonstrator)
            {
                DrawGarageExtras(garage.id);
                DrawSummonPriceRow(garage.id, GarageLiveries.PrimaryFor(garage),
                    VanillaGarages.OriginalSummonPrice(garage));
            }
        }
        GUILayout.Space(2);
        GUILayout.EndVertical();
        GUILayout.Space(2);
    }

    private static void RowHeader(string name, string separator = "→")
    {
        GUILayout.Label(name, GUILayout.Width(NameWidth));
        GUILayout.Label(separator, GUILayout.Width(ArrowWidth));
    }

    private static void SubRowHeader(string label)
    {
        GUILayout.Label("", GUILayout.Width(SubIndent));
        GUILayout.Label(label, GUILayout.Width(SubLabelWidth));
    }

    private static void DrawReplacementRow(TrainCarLivery livery, SlotKind kind)
    {
        bool pickerOpen = _openPickerFor == livery.id;
        string displayName = Loc(livery.localizationKey, livery.id);

        Main.Settings.LiveryReplacements.TryGetValue(livery.id, out var replacementId);
        string replacementLabel = string.IsNullOrEmpty(replacementId)
            ? NoReplacementLabel
            : GetLiveryById(replacementId) is TrainCarLivery rep
                ? Loc(rep.localizationKey, rep.id)
                : $"? {replacementId}";

        GUILayout.BeginHorizontal();
        RowHeader(displayName);
        if (GUILayout.Button($"{replacementLabel} ▼", GUILayout.Width(ControlWidth)))
        {
            _openPickerFor = pickerOpen ? null : livery.id;
            SearchPicker.Reset(ReplacementKey(livery.id));
        }
        if (!string.IsNullOrEmpty(replacementId) && GUILayout.Button("Clear", GUILayout.Width(50)))
        {
            SlotChoices.Select(livery, null);
            if (_openPickerFor == livery.id) _openPickerFor = null;
        }
        GUILayout.EndHorizontal();

        if (pickerOpen)
            SearchPicker.Draw(ReplacementKey(livery.id), ReplacementOptions(livery, kind));
    }

    private static void DrawDemonstratorRows(string slotId, TrainCarLivery effectiveLoco,
        TrainCarLivery? originalSecondCar, string garageId, float fallbackSummonPrice)
    {
        DrawSecondCarRow(slotId, originalSecondCar);
        if (Main.Settings.ShowAdvanced)
            DrawDemonstratorExtras(slotId, effectiveLoco, garageId, fallbackSummonPrice);
        GUILayout.Space(4);
    }

    private static void DrawSecondCarRow(string slotId, TrainCarLivery? originalSecondCar)
    {
        GUILayout.BeginHorizontal();
        SubRowHeader("Secondary car (tender, B-unit, etc.):");
        bool secondCarOpen = _openSecondCarPickerFor == slotId;
        if (GUILayout.Button($"{SecondCarLabel(slotId, originalSecondCar)} ▼", GUILayout.Width(ControlWidth)))
        {
            _openSecondCarPickerFor = secondCarOpen ? null : slotId;
            SearchPicker.Reset(SecondCarKey(slotId));
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        if (secondCarOpen)
            SearchPicker.Draw(SecondCarKey(slotId), SecondCarOptions(slotId, originalSecondCar));
    }

    private static void DrawDemonstratorExtras(string slotId, TrainCarLivery effectiveLoco,
        string garageId, float fallbackSummonPrice)
    {
        GUILayout.BeginHorizontal();
        SubRowHeader("Parts cargo:");
        bool open = _openCargoPickerFor == slotId;
        if (GUILayout.Button($"{CargoChoiceLabel(slotId, effectiveLoco)} ▼", GUILayout.Width(ControlWidth)))
        {
            _openCargoPickerFor = open ? null : slotId;
            SearchPicker.Reset(CargoKey(slotId));
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        if (open) SearchPicker.Draw(CargoKey(slotId), CargoOptions(slotId));

        var authoredOrder = CustomCarLoaderHelper.PartsOrderPriceFor(effectiveLoco);
        var authoredInstall = CustomCarLoaderHelper.PartsInstallPriceFor(effectiveLoco);
        var original = DemonstratorSetup.OriginalPartsPrices(slotId);

        GUILayout.BeginHorizontal();
        SubRowHeader("Order price:");
        DrawPriceField($"{slotId}:order", Main.Settings.GetOrderPrice(slotId),
            v => Main.Settings.SetOrderPrice(slotId, v));
        GUILayout.Label(DefaultPriceNote(authoredOrder, original?.Order));
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        SubRowHeader("Install price:");
        DrawPriceField($"{slotId}:install", Main.Settings.GetInstallPrice(slotId),
            v => Main.Settings.SetInstallPrice(slotId, v));
        GUILayout.Label(DefaultPriceNote(authoredInstall, original?.Install));
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        // What the radio charges once the restoration is finished and the loco can be summoned.
        DrawSummonPriceRow(garageId, effectiveLoco, fallbackSummonPrice);
    }

    // Extra cars appended to the spawned consist beyond the default car.
    private static void DrawGarageExtras(string garageId)
    {
        foreach (var id in Main.Settings.GetExtraCars(garageId).ToList())
        {
            var lv = GetLiveryById(id);
            string name = lv != null ? Loc(lv.localizationKey, lv.id) : $"? {id}";
            GUILayout.BeginHorizontal();
            SubRowHeader($"+ {name}");
            GUILayout.Label($"[{id}]", GUILayout.Width(ControlWidth));
            if (GUILayout.Button("Remove", GUILayout.Width(70)))
                Main.Settings.RemoveExtraCar(garageId, id);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        bool open = _openExtraPickerFor == garageId;
        GUILayout.BeginHorizontal();
        SubRowHeader("");
        if (GUILayout.Button(open ? "Add car ▲" : "Add car ▼", GUILayout.Width(140)))
        {
            _openExtraPickerFor = open ? null : garageId;
            SearchPicker.Reset(ExtraKey(garageId));
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        if (open)
            SearchPicker.Draw(ExtraKey(garageId), ExtraCarOptions(garageId));
        GUILayout.Space(4);
    }

    private const string AdditionalSlotsText =
        "Extra museum demonstrators, each restored and unlocked on its own. They are written into a save "
        + "on creation. Adding, removing or changing one afterwards does nothing to an existing save "
        + "until you press the apply button above.\n\n"
        + "Each slot is given one of the museum's empty roundhouse stalls, which caps how many you can add.";

    private static void DrawAdditionalSlots()
    {
        GUILayout.Label("Additional demonstrators", new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold });
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label(AdditionalSlotsText);
        GUILayout.Space(4);

        int stallsLeft = MuseumStalls.All.Count;

        foreach (var slot in Main.Settings.AdditionalSlots.ToList())
        {
            var loco = GetLiveryById(slot.LocoId);
            string name = loco != null ? Loc(loco.localizationKey, loco.id) : $"? {slot.LocoId}";
            bool hasStall = !slot.Home.HasValue && stallsLeft-- > 0;

            GUILayout.BeginHorizontal();
            RowHeader(name, "");
            GUILayout.Label($"[{slot.LocoId}]", GUILayout.Width(ControlWidth));
            bool remove = GUILayout.Button("Remove", GUILayout.Width(70));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (remove)
            {
                Main.Settings.RemoveAdditionalSlot(slot.LocoId);
                continue;
            }

            if (!hasStall) DrawHomeRow(slot);
            if (loco != null)
                DrawDemonstratorRows(slot.LocoId, loco, null,
                    SlotTypes.SlotGarageId(slot.LocoId), VanillaGarages.DefaultDemonstratorSummonPrice());
        }

        DrawAddSlotRow();

        GUILayout.EndVertical();
    }

    private static void DrawAddSlotRow()
    {
        int free = MuseumStalls.FreeCount();
        bool unlocked = free > 0 || Main.Settings.OverrideSlotLimit;

        GUILayout.BeginHorizontal();
        bool open = _openAdditionalPicker;
        GUI.enabled = unlocked;
        if (GUILayout.Button(open ? "Add demonstrator ▲" : "Add demonstrator ▼", GUILayout.Width(180)))
        {
            _openAdditionalPicker = !open;
            SearchPicker.Reset(AdditionalKey);
        }
        GUI.enabled = true;
        GUILayout.Label($"{free} of {MuseumStalls.All.Count} museum stall(s) free", GUILayout.Width(220));
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        // Only worth showing once it's the thing standing in the way, or while it's still switched on.
        if (free == 0 || Main.Settings.OverrideSlotLimit)
        {
            GUILayout.BeginHorizontal();
            bool overridden = GUILayout.Toggle(Main.Settings.OverrideSlotLimit,
                " Override the stall limit", GUILayout.Width(200));
            if (overridden != Main.Settings.OverrideSlotLimit)
            {
                Main.Settings.OverrideSlotLimit = overridden;
                if (!overridden) _openAdditionalPicker = false;
            }
            GUILayout.Label("Slots added past the museum's free stalls have to be given a track by hand, "
                + "standing on it in game. Be aware that this can cause spawn collisions if the track you "
                + "assign the demonstrator to has other spawns assigned to it.");
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        if (_openAdditionalPicker && unlocked)
            SearchPicker.Draw(AdditionalKey, AdditionalSlotOptions());
    }

    private static void DrawHomeRow(Settings.AdditionalSlot slot) =>
        DrawPlacementRow($"slot:{slot.LocoId}", TemplateSpawnPoint(),
            slot.Home, "No stall left in the musuem, place the home by hand to progress the restoration",
            home => Main.Settings.SetAdditionalSlotHome(slot.LocoId, home));

    private static Transform? TemplateSpawnPoint()
    {
        var template = DemonstratorSlots.Template();
        var spawner = template != null ? template.garageSpawner : null;
        var point = spawner != null ? spawner.locoSpawnPoint : null;
        return point != null ? point.transform : null;
    }

    private static void DrawPlacementRow(
        string key, Transform? anchor, Placement? home, string unplacedLabel, System.Action<Placement?> set)
    {
        var player = PlayerManager.PlayerTransform;

        GUILayout.BeginHorizontal();
        SubRowHeader("Placement:");
        GUILayout.Label(PlacementLabel(key, home, anchor, unplacedLabel), GUILayout.Width(ControlWidth));

        if (anchor != null && player != null
            && GUILayout.Button("Set to where I'm standing", GUILayout.Width(190)))
        {
            set(new Placement(anchor.InverseTransformPoint(player.position),
                Quaternion.Inverse(anchor.rotation).eulerAngles.y + player.eulerAngles.y));
        }

        if (home.HasValue && GUILayout.Button("Clear", GUILayout.Width(50)))
            set(null);

        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
    }

    private static string PlacementLabel(string key, Placement? home, Transform? anchor, string unplacedLabel)
    {
        if (home is not Placement placement) return unplacedLabel;
        if (anchor == null) return "Placed by hand";
        return PlacedTrack(key, placement.Offset, anchor) ?? "Placed by hand but no track nearby";
    }

    // Resolving a placement searches every track in the world, so we cache after it is placed
    private static readonly Dictionary<string, (Vector3 home, string? track)> _placedTracks = [];

    private static string? PlacedTrack(string key, Vector3 home, Transform anchor)
    {
        if (_placedTracks.TryGetValue(key, out var cached) && cached.home == home) return cached.track;

        var track = SlotScene.TrackNameAt(anchor.TransformPoint(home));
        _placedTracks[key] = (home, track);
        return track;
    }

    private const string AdditionalGaragesText =
        "Hand-placed work train \"garages\", each spawning its consist wherever you place it in the world and "
        + "\"opening\" when the license its first car needs is bought. They are written into a save "
        + "on creation. Adding, removing or changing one afterwards does nothing to an existing save "
        + "until you press the apply button above.";

    private static void DrawAdditionalGarages()
    {
        GUILayout.Label("Additional garages", new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold });
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label(AdditionalGaragesText);
        GUILayout.Space(4);

        DrawAllowGaragesToggle();

        foreach (var garage in Main.Settings.AdditionalGarages.ToList())
        {
            var primary = GetLiveryById(garage.PrimaryId);
            string name = primary != null ? Loc(primary.localizationKey, primary.id) : $"? {garage.PrimaryId}";

            GUILayout.BeginHorizontal();
            RowHeader(name, "");
            GUILayout.Label($"[{garage.PrimaryId}]", GUILayout.Width(ControlWidth));
            bool remove = GUILayout.Button("Remove", GUILayout.Width(70));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (remove)
            {
                Main.Settings.RemoveAdditionalGarage(garage.PrimaryId);
                continue;
            }

            var chosen = garage;
            DrawPlacementRow($"garage:{chosen.PrimaryId}", GarageHomes.Anchor(), chosen.Home,
                "Not yet placed",
                home => Main.Settings.SetAdditionalGarageHome(chosen.PrimaryId, home));
            DrawGarageExtras(SlotTypes.WorkGarageId(chosen.PrimaryId));
            DrawSummonPriceRow(SlotTypes.WorkGarageId(chosen.PrimaryId), primary,
                VanillaGarages.DefaultSummonPrice());
            GUILayout.Space(4);
        }

        DrawAddGarageRow();

        GUILayout.EndVertical();
    }

    private static void DrawAllowGaragesToggle()
    {
        GUILayout.BeginHorizontal();
        bool allowed = GUILayout.Toggle(Main.Settings.AllowAdditionalGarages,
            " Add garages of my own", GUILayout.Width(200));
        if (allowed != Main.Settings.AllowAdditionalGarages)
        {
            Main.Settings.AllowAdditionalGarages = allowed;
            if (!allowed) _openAdditionalGaragePicker = false;
        }
        GUILayout.Label("A garage you add has no building to live in, so you have to give it a spot by hand, "
            + "standing where you want it in game. Be aware that this can cause spawn collisions if the "
            + "track you put it on has other spawns assigned to it.");
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.Space(4);
    }

    private static void DrawAddGarageRow()
    {
        GUILayout.BeginHorizontal();
        bool open = _openAdditionalGaragePicker;
        GUI.enabled = Main.Settings.AllowAdditionalGarages;
        if (GUILayout.Button(open ? "Add garage ▲" : "Add garage ▼", GUILayout.Width(180)))
        {
            _openAdditionalGaragePicker = !open;
            SearchPicker.Reset(AdditionalGarageKey);
        }
        GUI.enabled = true;
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        if (_openAdditionalGaragePicker && Main.Settings.AllowAdditionalGarages)
            SearchPicker.Draw(AdditionalGarageKey, AdditionalGarageOptions());
    }

    private static IEnumerable<SearchPicker.Option> AdditionalGarageOptions()
    {
        foreach (var candidate in _candidateLiveries!)
        {
            if (!SlotChoices.CanBeAdditionalGarage(candidate)) continue;

            var chosen = candidate;
            yield return new(Loc(chosen.localizationKey, chosen.id), chosen.id, () =>
            {
                SlotChoices.AddAdditionalGarage(chosen.id);
                _openAdditionalGaragePicker = false;
            });
        }
    }

    private static IEnumerable<SearchPicker.Option> AdditionalSlotOptions()
    {
        foreach (var candidate in _candidateLiveries!)
        {
            if (!SlotChoices.CanBeAdditionalSlot(candidate)) continue;

            var chosen = candidate;
            yield return new(Loc(chosen.localizationKey, chosen.id), chosen.id, () =>
            {
                SlotChoices.AddAdditionalSlot(chosen.id);
                _openAdditionalPicker = false;
            });
        }
    }

    private static IEnumerable<SearchPicker.Option> ExtraCarOptions(string garageId)
    {
        foreach (var candidate in _candidateLiveries!)
        {
            if (!SlotChoices.CanAddExtraCar(candidate)) continue;

            var chosen = candidate;
            yield return new(Loc(chosen.localizationKey, chosen.id), chosen.id, () =>
            {
                Main.Settings.AddExtraCar(garageId, chosen.id);
                _openExtraPickerFor = null;
            });
        }
    }

    private static string SecondCarLabel(string slotId, TrainCarLivery? originalSecondCar)
    {
        var resolved = SlotChoices.ResolveSecondCar(slotId, originalSecondCar);
        bool isDefault = string.IsNullOrEmpty(Main.Settings.GetSecondCarId(slotId));
        if (resolved == null)
            return $"{DefaultSecondCarLabel} → (none)";
        string name = Loc(resolved.localizationKey, resolved.id);
        return isDefault ? $"{DefaultSecondCarLabel} → {name}" : name;
    }

    private static IEnumerable<SearchPicker.Option> SecondCarOptions(string slotId, TrainCarLivery? originalSecondCar)
    {
        yield return new(DefaultSecondCarLabel, null, () =>
        {
            Main.Settings.SetSecondCarId(slotId, null);
            _openSecondCarPickerFor = null;
        });

        foreach (var candidate in _candidateSecondCars!)
        {
            if (!SlotChoices.CanSelectSecondCar(slotId, originalSecondCar, candidate)) continue;

            var chosen = candidate;
            yield return new(Loc(chosen.localizationKey, chosen.id), chosen.id, () =>
            {
                Main.Settings.SetSecondCarId(slotId, chosen.id);
                _openSecondCarPickerFor = null;
            });
        }
    }

    private static string CargoChoiceLabel(string slotId, TrainCarLivery effectiveLoco)
    {
        var choice = Main.Settings.GetPartsCargoId(slotId);
        if (string.IsNullOrEmpty(choice))
        {
            if (RestorationPartsCustomizer.SuppliedCargo(effectiveLoco) != null)
                return $"{DefaultCargoLabel} → supplied by a flatcar's mod";
            return RestorationPartsCustomizer.HasAuthoredParts(effectiveLoco)
                ? $"{DefaultCargoLabel} → set by the mod's author"
                : $"{DefaultCargoLabel} → generic crate";
        }
        if (choice == RestorationPartsCustomizer.GenericCrateSentinel)
            return GenericCrateLabel;
        var cargo = GameTypes.Cargo(choice);
        return cargo != null ? Loc(cargo.localizationKeyFull, cargo.id) : $"? {choice}";
    }

    private static IEnumerable<SearchPicker.Option> CargoOptions(string slotId)
    {
        yield return new(DefaultCargoLabel, null, () =>
        {
            Main.Settings.SetPartsCargoId(slotId, null);
            _openCargoPickerFor = null;
        });
        yield return new(GenericCrateLabel, null, () =>
        {
            Main.Settings.SetPartsCargoId(slotId, RestorationPartsCustomizer.GenericCrateSentinel);
            _openCargoPickerFor = null;
        });

        var currentChoice = Main.Settings.GetPartsCargoId(slotId);
        foreach (var cargo in _candidateCargos!)
        {
            // Only offer cargos the parts flatcar can actually load, but never hide an existing choice.
            if (cargo.id != currentChoice && !SlotChoices.CanBeRestorationParts(cargo)) continue;

            var chosen = cargo;
            yield return new(Loc(chosen.localizationKeyFull, chosen.id), chosen.id, () =>
            {
                Main.Settings.SetPartsCargoId(slotId, chosen.id);
                _openCargoPickerFor = null;
            });
        }
    }

    // What the comms radio charges to summon a car.
    private static void DrawSummonPriceRow(string garageId, TrainCarLivery? primary, float fallback)
    {
        if (!Main.Settings.ShowAdvanced) return;

        var authored = CustomCarLoaderHelper.SummonPriceFor(primary);
        float defaultPrice = GarageLiveries.DefaultSummonPrice(primary, fallback);
        string source = authored.HasValue ? " (set by the mod's author)" : "";

        GUILayout.BeginHorizontal();
        SubRowHeader("Summon price:");
        DrawPriceField($"{garageId}:summon", Main.Settings.GetSummonPrice(garageId), v =>
        {
            Main.Settings.SetSummonPrice(garageId, v);
            GarageLiveries.ApplySummonPrice(garageId, primary, fallback);
        });
        GUILayout.Label($"default: ${defaultPrice:0}{source}{SummonCapNote()}");
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.Space(4);
    }

    // What the field will charge if left blank. Any CCL car answers from its own metadata, so the module
    // price is only consulted for a slot still on its vanilla loco.
    private static string DefaultPriceNote(float? authored, float? original) =>
        authored.HasValue ? $"default: ${authored.Value:0} (set by the mod's author)"
        : original.HasValue ? $"default: ${original.Value:0}"
        : "default: set by the game";

    private static string SummonCapNote()
    {
        var globals = Globals.G;
        var gameParams = globals != null ? globals.GameParams : null;
        var cap = gameParams != null ? gameParams.WorkTrainSummonMaxPrice : (float?)null;
        return cap is float max ? $", capped at ${max:0} by your difficulty" : "";
    }

    private static void DrawPriceField(string fieldKey, float? current, System.Action<float?> set)
    {
        if (!_priceText.TryGetValue(fieldKey, out var text))
            text = current.HasValue ? current.Value.ToString("0") : "";

        var newText = GUILayout.TextField(text, GUILayout.Width(90));
        _priceText[fieldKey] = newText;
        if (newText != text)
        {
            if (string.IsNullOrWhiteSpace(newText))
                set(null);
            else if (float.TryParse(newText, out var v) && v >= 0f)
                set(v);
        }
    }

    private static IEnumerable<SearchPicker.Option> ReplacementOptions(TrainCarLivery slot, SlotKind kind)
    {
        yield return new(NoReplacementLabel, null, () =>
        {
            SlotChoices.Select(slot, null);
            _openPickerFor = null;
        });

        foreach (var candidate in _candidateLiveries!)
        {
            if (candidate.id == slot.id) continue;
            if (!SlotChoices.CanSelect(slot, kind, candidate)) continue;

            var chosen = candidate;
            yield return new(
                Loc(chosen.localizationKey, chosen.id),
                chosen.id,
                () =>
                {
                    SlotChoices.Select(slot, chosen.id);
                    _openPickerFor = null;
                },
                // Flag candidates another garage already spawns so the player knows clicking swaps them.
                SlotChoices.IsClaimedByOther(slot, chosen.id) ? "  ↔ swaps" : "");
        }
    }
}
