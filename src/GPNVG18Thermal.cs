// ---------------------------------------------------------------
//  L3Harris GPNVG-18 Thermal goggles
//
//  New goggles: look like the GPNVG-18 (model, four tubes,
//  flip mechanism), but show the thermal image of the T-7.
//
//  How it works:
//  Whether the client renders night vision or thermal depends ONLY on the
//  template's parent node (Assembly-CSharp, JsonTypes):
//    5a2c3a9486f774688b05e574 -> NightVision   (GPNVG-18)
//    5d21f59b6dbe99052b54ef83 -> ThermalVision (T-7)
//  So the T-7 is cloned (all thermal values are then automatically
//  correct) and only the looks of the GPNVG-18 are put on top:
//  model, mask "Anvis", weight, conflicts. The mask uses the same
//  enum for both classes (NightVisionComponent.EMask).
//
//  So that they also fit helmets/mounts, the new
//  ID is entered everywhere the GPNVG-18 is listed - once at
//  startup and once on the first client request, so that helmets from
//  other mods (WTT & co.) that only load later are covered too.
// ---------------------------------------------------------------
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers.Http;
using SPTarkov.Server.Core.Services.Modding.Custom;
using SPTarkov.Common.Models.Logging;

using Pfad = System.IO.Path;

namespace GPNVG18Thermal;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.kaan.gpnvg18thermal";
    public string Name { get; init; } = "L3Harris GPNVG-18 Thermal goggles";
    public string Author { get; init; } = "Kaan";
    public List<string>? Contributors { get; init; } = new();
    public SemanticVersioning.Version Version { get; init; } = new(2, 0, 0);
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; } = new();
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; } = new();
    public string? Url { get; init; } = "";
    public string License { get; init; } = "MIT";
}

/// <summary>Settings from config.json next to the DLL.</summary>
public sealed class Einstellungen
{
    public string Haendler { get; set; } = Brille.Jaeger;
    public int Stufe { get; set; } = 4;
    public double Preis { get; set; } = 17388000;
    public bool BeimHaendler { get; set; } = true;
}

public static class Brille
{
    // Fixed IDs - must never change, otherwise bought
    // goggles disappear from the profile.
    public const string NeueId = "66f1c7a2b3d4e5f601a2b3c4";
    public const string AngebotId = "66f1c7a2b3d4e5f601a2b3c5";

    public const string Gpnvg = "5c0558060db834001b735271";
    public const string T7 = "5c110624d174af029e69734c";
    public const string WaermebildBasis = "5d21f59b6dbe99052b54ef83";
    public const string HandbuchSpezial = "5b5f749986f774094242f199";
    public const string Rubel = "5449016a4bdc2d6f028b456f";
    public const string Jaeger = "5c0647fdd443bc2504c2d371";

    private static readonly JsonSerializerOptions Leseweise = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public static Einstellungen EinstellungenLesen(out string quelle)
    {
        var pfad = Pfad.Combine(
            Pfad.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".",
            "config.json");
        if (!File.Exists(pfad))
        {
            quelle = "defaults (no config.json)";
            return new Einstellungen();
        }
        try
        {
            quelle = "config.json";
            return JsonSerializer.Deserialize<Einstellungen>(File.ReadAllText(pfad), Leseweise)
                   ?? new Einstellungen();
        }
        catch (Exception ex)
        {
            quelle = "config.json unreadable (" + ex.Message + ") - defaults";
            return new Einstellungen();
        }
    }

    /// <summary>Enters the new goggles everywhere the GPNVG-18 is listed:
    /// in slot filters (helmets, mounts) and conflict lists.
    /// Returns how many places were newly added.</summary>
    public static (int slots, int konflikte) VerweiseNachziehen(TemplateTable vorlagen)
    {
        var gpnvg = new MongoId(Gpnvg);
        var neu = new MongoId(NeueId);
        int slots = 0, konflikte = 0;

        foreach (var (_, vorlage) in vorlagen.Items)
        {
            var eig = vorlage.Properties;
            if (eig is null) continue;

            if (eig.Slots is not null)
            {
                foreach (var slot in eig.Slots)
                {
                    if (slot.Properties?.Filters is null) continue;
                    foreach (var filter in slot.Properties.Filters)
                    {
                        if (filter.Filter is not null && filter.Filter.Contains(gpnvg)
                            && filter.Filter.Add(neu))
                            slots++;
                    }
                }
            }

            if (eig.ConflictingItems is not null && eig.ConflictingItems.Contains(gpnvg)
                && eig.ConflictingItems.Add(neu))
                konflikte++;
        }

        return (slots, konflikte);
    }
}

/// <summary>At server start: create goggles, trader offer, references.
/// Runs before trader registration, as item mods do under 4.1.6.</summary>
[Injectable(TypePriority = OnLoadOrder.GameCallbacks + 1)]
public class BeimStart(
    ISptLogger<BeimStart> logger,
    TemplateTable vorlagen,
    TradersTable haendler,
    CustomItemService itemDienst) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken abbruch)
    {
        try
        {
            if (!vorlagen.Items.TryGetValue(new MongoId(Brille.Gpnvg), out var gpnvg)
                || gpnvg.Properties is null)
            {
                logger.Error("[GPNVG-18 Thermal] GPNVG-18 not found in the database.");
                return Task.CompletedTask;
            }
            var g = gpnvg.Properties;

            var ergebnis = itemDienst.CreateItemFromClone(new NewItemFromCloneDetails
            {
                ItemTplToClone = new MongoId(Brille.T7),
                ParentId = new MongoId(Brille.WaermebildBasis),
                NewId = new MongoId(Brille.NeueId),
                NewItemName = "thermal_l3_gpnvg-18",
                OverrideProperties = new TemplateItemProperties
                {
                    // Looks and handling of the GPNVG-18
                    Prefab = new Prefab { Path = g.Prefab?.Path ?? "", Rcid = "" },
                    Mask = g.Mask,             // "Anvis" - four tubes
                    MaskSize = g.MaskSize,
                    Weight = g.Weight,
                    Width = g.Width,
                    Height = g.Height,
                    ItemSound = g.ItemSound,
                    ConflictingItems = new HashSet<MongoId>(g.ConflictingItems ?? new HashSet<MongoId>()),
                    CanSellOnRagfair = true
                },
                HandbookParentId = Brille.HandbuchSpezial,
                HandbookPriceRoubles = 480000,     // like T-7
                FleaPriceRoubles = 15546666,       // like T-7
                Locales = new Dictionary<string, LocaleDetails>
                {
                    ["en"] = new LocaleDetails
                    {
                        Name = "L3Harris GPNVG-18 Thermal goggles",
                        ShortName = "GPNVG-18 T",
                        Description = "A GPNVG-18 panoramic housing fitted with thermal imaging "
                                      + "modules taken from the Trijicon REAP-IR / T-7 line. "
                                      + "Four tubes, no night vision - pure thermal."
                    },
                    ["ge"] = new LocaleDetails
                    {
                        Name = "L3Harris GPNVG-18 Wärmebildbrille",
                        ShortName = "GPNVG-18 T",
                        Description = "Das Panorama-Gehäuse der GPNVG-18 mit den Wärmebildmodulen "
                                      + "der T-7. Vier Röhren, keine Restlichtverstärkung - "
                                      + "reines Wärmebild."
                    }
                }
            }, Assembly.GetExecutingAssembly());

            if (!ergebnis.Success)
            {
                logger.Error("[GPNVG-18 Thermal] Goggles not created: "
                             + string.Join("; ", ergebnis.Errors ?? new List<string>()));
                return Task.CompletedTask;
            }

            var cfg = Brille.EinstellungenLesen(out var quelle);
            var angebot = "no trader";
            if (cfg.BeimHaendler)
                angebot = Anbieten(cfg);

            var (slots, konflikte) = Brille.VerweiseNachziehen(vorlagen);
            logger.Success($"[GPNVG-18 Thermal] Created ({Brille.NeueId}). "
                           + $"Fits {slots} mounts, {konflikte} conflicts. "
                           + $"Offer: {angebot}. Source: {quelle}");
        }
        catch (Exception ex)
        {
            logger.Error("[GPNVG-18 Thermal] " + ex);
        }

        return Task.CompletedTask;
    }

    private string Anbieten(Einstellungen cfg)
    {
        var trader = haendler.GetTrader(new MongoId(cfg.Haendler));
        if (trader?.Assort is null)
            return $"Trader {cfg.Haendler} not found";

        var angebotId = new MongoId(Brille.AngebotId);
        trader.Assort.Items.Add(new Item
        {
            Id = angebotId,
            Template = new MongoId(Brille.NeueId),
            ParentId = "hideout",
            SlotId = "hideout",
            Upd = new Upd { UnlimitedCount = true, StackObjectsCount = 9999999 }
        });
        trader.Assort.BarterScheme[angebotId] = new List<List<BarterScheme>>
        {
            new() { new BarterScheme { Template = new MongoId(Brille.Rubel), Count = cfg.Preis } }
        };
        trader.Assort.LoyalLevelItems[angebotId] = cfg.Stufe;

        return $"{trader.Base?.Nickname ?? cfg.Haendler} level {cfg.Stufe}, {cfg.Preis:N0} roubles";
    }
}

/// <summary>Once on the first client request: catch up on helmets and
/// mounts that other mods only added after us.
/// Never answers a request itself.</summary>
[Injectable(InjectionType.Singleton)]
public class Nachziehen(
    ISptLogger<Nachziehen> logger,
    TemplateTable vorlagen) : IHttpListener
{
    private int _erledigt;

    public bool CanHandle(HttpContext context)
    {
        if (Interlocked.Exchange(ref _erledigt, 1) == 0)
        {
            try
            {
                var (slots, konflikte) = Brille.VerweiseNachziehen(vorlagen);
                if (slots + konflikte > 0)
                    logger.Success($"[GPNVG-18 Thermal] Caught up: {slots} more mounts, "
                                   + $"{konflikte} conflicts from mods loaded later.");
            }
            catch (Exception ex)
            {
                logger.Error("[GPNVG-18 Thermal] Catch-up failed: " + ex.Message);
            }
        }

        return false;   // always: this mod answers no requests
    }

    public Task HandleAsync(MongoId sessionId, HttpContext context,
                            CancellationToken abbruch = default)
        => Task.CompletedTask;
}
