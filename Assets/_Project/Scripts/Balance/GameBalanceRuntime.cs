using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fonte unica de balanceamento em runtime.
/// - Carrega automaticamente Resources/Balance/balance.json (se existir) ao iniciar,
///   permitindo que a build Android use o balanceamento exportado do site do GD.
/// - Aceita ApplyJson(json) em tempo real (usado pela ponte WebGL do site) sem
///   mutar nenhum ScriptableObject .asset no disco.
/// - Dispara ConfigChanged para todas as telas e managers atualizarem na hora.
/// </summary>
public static class GameBalanceRuntime
{
    public const string ResourcePath = "Balance/balance";

    public static event Action ConfigChanged;

    private static bool initialized;
    private static bool hasOverride;
    private static GameBalanceConfig activeConfig;

    private static readonly Dictionary<RoomKind, RoomBalanceEntry> roomMap = new();
    private static readonly Dictionary<FurnitureKind, FurnitureBalanceEntry> furnitureMap = new();
    private static readonly Dictionary<string, FoodBalanceEntry> foodMap = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, StickerBalanceEntry> stickerMap = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, int> furnitureSkinPrices = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, int> slimeSkinPrices = new(StringComparer.OrdinalIgnoreCase);

    public static bool HasOverride
    {
        get
        {
            EnsureInitialized();
            return hasOverride;
        }
    }

    public static GameBalanceConfig ActiveConfig
    {
        get
        {
            EnsureInitialized();
            return activeConfig;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoInitialize()
    {
        initialized = false;
        EnsureInitialized();
    }

    public static void EnsureInitialized()
    {
        if (initialized)
            return;

        initialized = true;
        TextAsset jsonAsset = Resources.Load<TextAsset>(ResourcePath);
        if (jsonAsset != null && !string.IsNullOrWhiteSpace(jsonAsset.text))
        {
            if (ApplyJson(jsonAsset.text, false))
                return;
        }

        activeConfig = CaptureDefaults();
        RebuildLookups(activeConfig);
        hasOverride = false;
    }

    /// <summary>Aplica um JSON de balanceamento em tempo real e notifica todos os sistemas.</summary>
    public static bool ApplyJson(string json, bool notify = true)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            GameBalanceConfig parsed = JsonUtility.FromJson<GameBalanceConfig>(json);
            if (parsed == null)
                return false;

            NormalizeConfig(parsed);
            activeConfig = parsed;
            hasOverride = true;
            RebuildLookups(activeConfig);

            if (notify)
            {
                ApplyToSceneManagers();
                ConfigChanged?.Invoke();
            }
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[GameBalanceRuntime] Falha ao aplicar JSON: {ex.Message}");
            return false;
        }
    }

    /// <summary>Volta todos os parametros de balanceamento para os padroes do projeto.</summary>
    public static void ResetToDefaults()
    {
        activeConfig = CaptureDefaults();
        hasOverride = false;
        RebuildLookups(activeConfig);
        ApplyToSceneManagers();
        ConfigChanged?.Invoke();
    }

    /// <summary>Exporta a configuracao atual (ou padrao do jogo) em JSON legivel.</summary>
    public static string ExportJson(bool prettyPrint = true)
    {
        EnsureInitialized();
        if (!hasOverride)
            activeConfig = CaptureDefaults();
        return JsonUtility.ToJson(activeConfig, prettyPrint);
    }

    // =========================================
    // CONSULTAS RAPIDAS POR SISTEMA
    // =========================================

    public static GlobalBalanceEntry Global
    {
        get
        {
            EnsureInitialized();
            return activeConfig != null && activeConfig.global != null
                ? activeConfig.global
                : null;
        }
    }

    public static PackBalanceEntry Packs
    {
        get
        {
            EnsureInitialized();
            return activeConfig != null && activeConfig.packs != null
                ? activeConfig.packs
                : null;
        }
    }

    public static bool TryGetRoom(RoomKind room, out RoomBalanceEntry entry)
    {
        EnsureInitialized();
        return roomMap.TryGetValue(room, out entry);
    }

    public static bool TryGetFurniture(FurnitureKind kind, out FurnitureBalanceEntry entry)
    {
        EnsureInitialized();
        return furnitureMap.TryGetValue(kind, out entry);
    }

    public static bool TryGetFood(string foodName, out FoodBalanceEntry entry)
    {
        EnsureInitialized();
        if (string.IsNullOrEmpty(foodName))
        {
            entry = null;
            return false;
        }
        return foodMap.TryGetValue(foodName, out entry);
    }

    public static bool TryGetSticker(StickerData sticker, out StickerBalanceEntry entry)
    {
        EnsureInitialized();
        entry = null;
        if (sticker == null)
            return false;

        if (!string.IsNullOrEmpty(sticker.Key) && stickerMap.TryGetValue(sticker.Key, out entry))
            return true;
        if (!string.IsNullOrEmpty(sticker.stickerName) && stickerMap.TryGetValue(sticker.stickerName, out entry))
            return true;
        return false;
    }

    public static int GetFurnitureSkinPrice(FurnitureSkinData skin)
    {
        if (skin == null)
            return 0;
        EnsureInitialized();
        if (hasOverride && !string.IsNullOrEmpty(skin.skinId) &&
            furnitureSkinPrices.TryGetValue(skin.skinId, out int price))
            return Mathf.Max(0, price);
        return Mathf.Max(0, skin.skinPrice);
    }

    public static int GetSlimeSkinPrice(SlimeSkinData skin)
    {
        if (skin == null)
            return 0;
        EnsureInitialized();
        if (hasOverride && !string.IsNullOrEmpty(skin.skinId) &&
            slimeSkinPrices.TryGetValue(skin.skinId, out int price))
            return Mathf.Max(0, price);
        return Mathf.Max(0, skin.skinPrice);
    }

    public static bool TryFindManualLevel(List<ManualLevelEntry> list, int level, out ManualLevelEntry found)
    {
        if (list != null)
        {
            for (int i = 0; i < list.Count; i++)
            {
                ManualLevelEntry item = list[i];
                if (item != null && item.level == level)
                {
                    found = item;
                    return true;
                }
            }
        }
        found = null;
        return false;
    }

    /// <summary>
    /// Retorna os tiers efetivos de uma comida (com overrides do GD aplicados sem
    /// modificar o asset original em disco).
    /// </summary>
    public static FoodTier[] ResolveFoodTiers(FoodItemData food)
    {
        if (food == null || food.tiers == null)
            return Array.Empty<FoodTier>();

        EnsureInitialized();
        if (!hasOverride || !TryGetFood(food.foodName, out FoodBalanceEntry entry) ||
            entry.tiers == null || entry.tiers.Count == 0)
            return food.tiers;

        var result = new FoodTier[entry.tiers.Count];
        for (int i = 0; i < entry.tiers.Count; i++)
        {
            FoodTierBalanceEntry src = entry.tiers[i];
            result[i] = new FoodTier
            {
                rarity = (FoodRarity)Mathf.Clamp(src.rarity, 0, 2),
                price = Mathf.Max(0, src.price),
                hungerRestore = Mathf.Clamp01(src.hungerRestore),
                effect = (FoodEffectKind)src.effect,
                effectValue = Mathf.Max(0f, src.effectValue),
                effectDurationMinutes = Mathf.Max(0f, src.effectDurationMinutes)
            };
        }
        return result;
    }

    // =========================================
    // CAPTURA DE DEFAULTS DOS ASSETS/MANAGERS
    // =========================================

    public static GameBalanceConfig CaptureDefaults()
    {
        var cfg = new GameBalanceConfig();

        SlimeManager slime = UnityEngine.Object.FindFirstObjectByType<SlimeManager>(FindObjectsInactive.Include);
        FurnitureManager fm = UnityEngine.Object.FindFirstObjectByType<FurnitureManager>(FindObjectsInactive.Include);
        ParachutePresentController present = UnityEngine.Object.FindFirstObjectByType<ParachutePresentController>(FindObjectsInactive.Include);
        PresentClickBonusController presentBonus = UnityEngine.Object.FindFirstObjectByType<PresentClickBonusController>(FindObjectsInactive.Include);
        PackShopUGUIController packShop = UnityEngine.Object.FindFirstObjectByType<PackShopUGUIController>(FindObjectsInactive.Include);

        cfg.global = new GlobalBalanceEntry
        {
            baseGooPerClick = slime != null ? slime.BaseGooPerClick : 1f,
            critMultiplier = fm != null ? fm.DefaultCritMultiplier : 5f,
            maxHungerEatMargin = FoodBonusManager.EatThresholdMargin,
            euphoriaTriggerThreshold = slime != null ? slime.EuphoriaTriggerThreshold : 0.95f,
            euphoriaDurationHours = slime != null ? slime.EuphoriaDurationHours : 2f,
            hungerDecayPerHour = slime != null ? slime.HungerDecayPerHour : 0.08f,
            funDecayPerHour = slime != null ? slime.FunDecayPerHour : 0.12f,
            hygieneDecayPerHour = slime != null ? slime.HygieneDecayPerHour : 0.10f,
            presentEnabled = present != null ? present.SpawnEnabled : true,
            presentSpawnInterval = present != null ? present.SpawnInterval : 120f,
            presentBonusMultiplier = presentBonus != null ? presentBonus.BonusMultiplier : 500f,
            presentBonusDuration = presentBonus != null ? presentBonus.DurationSeconds : 15f
        };

        // 3 Comodos
        int cozinhaReq = fm != null ? fm.DefaultCozinhaUnlockLevel : 30;
        int banheiroReq = fm != null ? fm.DefaultBanheiroUnlockLevel : 30;
        int maxComodo = fm != null ? fm.DefaultMaxComodoLevel : 100;
        float comodoBase = fm != null ? fm.DefaultComodoBaseCost : 1000f;
        int maxGain = fm != null ? fm.DefaultMaxLevelGainPerComodo : 5;

        RoomKind[] allRooms = { RoomKind.Quarto, RoomKind.Cozinha, RoomKind.Banheiro };
        foreach (RoomKind r in allRooms)
        {
            cfg.rooms.Add(new RoomBalanceEntry
            {
                roomKind = (int)r,
                roomName = FurnitureManager.RoomName(r),
                maxLevel = maxComodo,
                unlockRequirementLevel = r == RoomKind.Cozinha ? cozinhaReq : r == RoomKind.Banheiro ? banheiroReq : 0,
                maxLevelGainPerComodo = maxGain,
                useManualTable = false,
                baseCost = comodoBase,
                costGrowth = 2f,
                baseClickPerLevel = cfg.global.baseGooPerClick
            });
        }

        // 9 Moveis
        int[] defaultUnlocks = { 2, 5, 10, 2, 5, 10, 2, 5, 10 };
        float[] defaultCosts = { 5f, 42f, 1185f, 5f, 42f, 1185f, 5f, 42f, 1185f };
        int furnCap = fm != null ? fm.DefaultFurnitureLevelCap : 100;

        foreach (FurnitureKind kind in Enum.GetValues(typeof(FurnitureKind)))
        {
            int idx = (int)kind;
            int family = idx % 3; // 0 = AFK, 1 = Clique, 2 = Critico
            cfg.furniture.Add(new FurnitureBalanceEntry
            {
                furnitureKind = idx,
                furnitureName = FurnitureShopUI.FurnitureName(kind),
                roomKind = (int)FurnitureManager.RoomOf(kind),
                unlockLevel = defaultUnlocks[idx],
                levelCap = furnCap,
                useManualTable = false,
                baseCost = defaultCosts[idx],
                costGrowth = 1.4f,
                effectBase = family == 0 ? 5f : family == 1 ? 1.2f : 0.0035f,
                effectGrowth = family == 0 ? 2f : family == 1 ? 1.2f : 0f
            });
        }

        // 10 Comidas
        FoodItemData[] foods = Resources.LoadAll<FoodItemData>("Food");
        Array.Sort(foods, (a, b) => a.order.CompareTo(b.order));
        foreach (FoodItemData food in foods)
        {
            var entry = new FoodBalanceEntry
            {
                foodName = food.foodName,
                order = food.order
            };
            if (food.tiers != null)
            {
                foreach (FoodTier t in food.tiers)
                {
                    entry.tiers.Add(new FoodTierBalanceEntry
                    {
                        rarity = (int)t.rarity,
                        price = t.price,
                        hungerRestore = t.hungerRestore,
                        effect = (int)t.effect,
                        effectValue = t.effectValue,
                        effectDurationMinutes = t.effectDurationMinutes
                    });
                }
            }
            cfg.foods.Add(entry);
        }

        // 10 Stickers
        StickerData[] stickers = Resources.LoadAll<StickerData>("Stickers");
        Array.Sort(stickers, (a, b) => a.order.CompareTo(b.order));
        foreach (StickerData s in stickers)
        {
            cfg.stickers.Add(new StickerBalanceEntry
            {
                key = s.Key,
                stickerName = s.stickerName,
                order = s.order,
                baseRarity = (int)s.rarity,
                effectKind = (int)s.effectKind,
                valueComum = s.valueComum,
                valueEpico = s.valueEpico,
                valueLendario = s.valueLendario
            });
        }

        // Pacotes
        cfg.packs = new PackBalanceEntry
        {
            comumPrice = packShop != null ? packShop.ComumPackCost : 2000f,
            goldenPrice = packShop != null ? packShop.GoldenPackCost : 10000f,
            comumChances = packShop != null ? (float[])packShop.ComumPackChances.Clone() : new[] { 60f, 30f, 10f },
            goldenChances = packShop != null ? (float[])packShop.GoldenPackChances.Clone() : new[] { 30f, 40f, 30f },
            legendaryDuplicateClicks = packShop != null ? packShop.LegendaryDuplicateClicks : 300
        };

        // Skins de Moveis
        FurnitureData[] furnAssets = Resources.LoadAll<FurnitureData>("Furniture");
        Array.Sort(furnAssets, (a, b) => ((int)a.kind).CompareTo((int)b.kind));
        foreach (FurnitureData fd in furnAssets)
        {
            if (fd.skins == null)
                continue;
            string owner = FurnitureShopUI.FurnitureName(fd.kind);
            foreach (FurnitureSkinData sk in fd.skins)
            {
                if (sk == null || string.IsNullOrEmpty(sk.skinId))
                    continue;
                cfg.furnitureSkins.Add(new SkinPriceEntry
                {
                    skinId = sk.skinId,
                    skinName = sk.skinName,
                    ownerName = owner,
                    price = sk.skinPrice
                });
            }
        }

        // Skins de Slime
        SlimeSkinData[] slimeAssets = Resources.LoadAll<SlimeSkinData>("SlimeSkins");
        Array.Sort(slimeAssets, (a, b) => a.order.CompareTo(b.order));
        foreach (SlimeSkinData sk in slimeAssets)
        {
            if (sk == null || string.IsNullOrEmpty(sk.skinId))
                continue;
            cfg.slimeSkins.Add(new SkinPriceEntry
            {
                skinId = sk.skinId,
                skinName = sk.skinName,
                ownerName = "Slime",
                price = sk.skinPrice
            });
        }

        return cfg;
    }

    private static void NormalizeConfig(GameBalanceConfig cfg)
    {
        if (cfg.global == null) cfg.global = new GlobalBalanceEntry();
        if (cfg.rooms == null) cfg.rooms = new List<RoomBalanceEntry>();
        if (cfg.furniture == null) cfg.furniture = new List<FurnitureBalanceEntry>();
        if (cfg.foods == null) cfg.foods = new List<FoodBalanceEntry>();
        if (cfg.stickers == null) cfg.stickers = new List<StickerBalanceEntry>();
        if (cfg.packs == null) cfg.packs = new PackBalanceEntry();
        if (cfg.furnitureSkins == null) cfg.furnitureSkins = new List<SkinPriceEntry>();
        if (cfg.slimeSkins == null) cfg.slimeSkins = new List<SkinPriceEntry>();
    }

    private static void RebuildLookups(GameBalanceConfig cfg)
    {
        roomMap.Clear();
        foreach (RoomBalanceEntry r in cfg.rooms)
        {
            if (r != null)
                roomMap[(RoomKind)r.roomKind] = r;
        }

        furnitureMap.Clear();
        foreach (FurnitureBalanceEntry f in cfg.furniture)
        {
            if (f != null)
                furnitureMap[(FurnitureKind)f.furnitureKind] = f;
        }

        foodMap.Clear();
        foreach (FoodBalanceEntry f in cfg.foods)
        {
            if (f != null && !string.IsNullOrEmpty(f.foodName))
                foodMap[f.foodName] = f;
        }

        stickerMap.Clear();
        foreach (StickerBalanceEntry s in cfg.stickers)
        {
            if (s == null) continue;
            if (!string.IsNullOrEmpty(s.key))
                stickerMap[s.key] = s;
            if (!string.IsNullOrEmpty(s.stickerName))
                stickerMap[s.stickerName] = s;
        }

        furnitureSkinPrices.Clear();
        foreach (SkinPriceEntry sk in cfg.furnitureSkins)
        {
            if (sk != null && !string.IsNullOrEmpty(sk.skinId))
                furnitureSkinPrices[sk.skinId] = sk.price;
        }

        slimeSkinPrices.Clear();
        foreach (SkinPriceEntry sk in cfg.slimeSkins)
        {
            if (sk != null && !string.IsNullOrEmpty(sk.skinId))
                slimeSkinPrices[sk.skinId] = sk.price;
        }
    }

    /// <summary>Empurra os valores globais/packs/presente para os MonoBehaviours ativos na cena.</summary>
    public static void ApplyToSceneManagers()
    {
        if (activeConfig == null)
            return;

        GlobalBalanceEntry g = activeConfig.global;
        if (g != null)
        {
            SlimeManager slime = SlimeManager.Instance;
            if (slime != null)
                slime.ApplyBalanceGlobal(g);

            ParachutePresentController present =
                UnityEngine.Object.FindFirstObjectByType<ParachutePresentController>(FindObjectsInactive.Include);
            if (present != null)
            {
                present.SpawnEnabled = g.presentEnabled;
                present.SpawnInterval = g.presentSpawnInterval;
            }

            PresentClickBonusController presentBonus =
                UnityEngine.Object.FindFirstObjectByType<PresentClickBonusController>(FindObjectsInactive.Include);
            if (presentBonus != null)
                presentBonus.ApplyBalance(g.presentBonusMultiplier, g.presentBonusDuration);
        }

        PackBalanceEntry p = activeConfig.packs;
        if (p != null)
        {
            PackShopUGUIController packShop =
                UnityEngine.Object.FindFirstObjectByType<PackShopUGUIController>(FindObjectsInactive.Include);
            if (packShop != null)
                packShop.ApplyBalance(p);
        }

        FurnitureManager fm = FurnitureManager.Instance;
        if (fm != null)
            fm.NotifyBalanceChanged();

        FoodBonusManager fb = FoodBonusManager.Instance;
        if (fb != null)
            fb.NotifyBalanceChanged();

        MainHUDUGUIController hud = MainHUDUGUIController.Instance;
        if (hud != null)
            hud.PullFromManager();

        SlimeSkinShopUGUIController slimeShop =
            UnityEngine.Object.FindFirstObjectByType<SlimeSkinShopUGUIController>(FindObjectsInactive.Include);
        if (slimeShop != null)
            slimeShop.RefreshButtons();

        SkinShopUGUIController skinShop =
            UnityEngine.Object.FindFirstObjectByType<SkinShopUGUIController>(FindObjectsInactive.Include);
        if (skinShop != null)
            skinShop.RefreshButtons();
    }
}
