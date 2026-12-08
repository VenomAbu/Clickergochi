using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Configuracao completa de balanceamento do Clickergochi, serializavel em JSON.
/// Usada tanto em tempo real pelo site do Game Designer (WebGL) quanto na build
/// Android/iOS quando importada em Resources/Balance/balance.json.
/// </summary>
[Serializable]
public class GameBalanceConfig
{
    public int schemaVersion = 1;
    public GlobalBalanceEntry global = new GlobalBalanceEntry();
    public List<RoomBalanceEntry> rooms = new List<RoomBalanceEntry>();
    public List<FurnitureBalanceEntry> furniture = new List<FurnitureBalanceEntry>();
    public List<FoodBalanceEntry> foods = new List<FoodBalanceEntry>();
    public List<StickerBalanceEntry> stickers = new List<StickerBalanceEntry>();
    public PackBalanceEntry packs = new PackBalanceEntry();
    public List<SkinPriceEntry> furnitureSkins = new List<SkinPriceEntry>();
    public List<SkinPriceEntry> slimeSkins = new List<SkinPriceEntry>();
}

[Serializable]
public class GlobalBalanceEntry
{
    public float baseGooPerClick = 1f;
    public float critMultiplier = 5f;
    public float maxHungerEatMargin = 0.04f;
    public float euphoriaTriggerThreshold = 0.95f;
    public float euphoriaDurationHours = 2f;
    public float hungerDecayPerHour = 0.08f;
    public float funDecayPerHour = 0.12f;
    public float hygieneDecayPerHour = 0.10f;
    public bool presentEnabled = true;
    public float presentSpawnInterval = 120f;
    public float presentBonusMultiplier = 500f;
    public float presentBonusDuration = 15f;
}

/// <summary>Entrada manual por nivel (usada quando useManualTable = true).</summary>
[Serializable]
public class ManualLevelEntry
{
    public int level;
    public double cost;
    public double value;
}

[Serializable]
public class RoomBalanceEntry
{
    public int roomKind;
    public string roomName;
    public int maxLevel = 100;
    public int unlockRequirementLevel;
    public int maxLevelGainPerComodo = 5;

    /// <summary>False = calcula por formula; True = usa manualLevels com fallback na formula.</summary>
    public bool useManualTable;

    // Formula
    public float baseCost = 1000f;
    public float costGrowth = 2f;
    public float baseClickPerLevel = 1f;

    // Tabela manual (level -> cost para chegar nesse nivel, value = clique-base)
    public List<ManualLevelEntry> manualLevels = new List<ManualLevelEntry>();
}

[Serializable]
public class FurnitureBalanceEntry
{
    public int furnitureKind;
    public string furnitureName;
    public int roomKind;
    public int unlockLevel = 2;
    public int levelCap = 100;

    /// <summary>False = calcula por formula; True = usa manualLevels com fallback na formula.</summary>
    public bool useManualTable;

    // Formula
    public float baseCost = 5f;
    public float costGrowth = 1.4f;
    /// <summary>
    /// Base do efeito:
    /// - AFK (Bed/Vaso/Geladeira): gosma/s no Lv.1 (padrao 5);
    /// - Clique (Wardrobe/Banheira/Microondas): base exponencial (padrao 1.2 -> 1.2^nv - 1);
    /// - Critico (Dresser/Pia/Mesa): chance por nivel em fracao (padrao 0.0035 = 0.35%).
    /// </summary>
    public float effectBase = 5f;
    /// <summary>Fator de crescimento do efeito AFK (padrao 2.0).</summary>
    public float effectGrowth = 2f;

    // Tabela manual (level -> cost para chegar nesse nivel, value = efeito no nivel)
    public List<ManualLevelEntry> manualLevels = new List<ManualLevelEntry>();
}

[Serializable]
public class FoodBalanceEntry
{
    public string foodName;
    public int order;
    public List<FoodTierBalanceEntry> tiers = new List<FoodTierBalanceEntry>();
}

[Serializable]
public class FoodTierBalanceEntry
{
    public int rarity;
    public int price;
    public float hungerRestore;
    public int effect;
    public float effectValue;
    public float effectDurationMinutes;
}

[Serializable]
public class StickerBalanceEntry
{
    public string key;
    public string stickerName;
    public int order;
    public int baseRarity;
    public int effectKind;
    public float valueComum;
    public float valueEpico;
    public float valueLendario;
}

[Serializable]
public class PackBalanceEntry
{
    public float comumPrice = 2000f;
    public float goldenPrice = 10000f;
    public float[] comumChances = { 60f, 30f, 10f };
    public float[] goldenChances = { 30f, 40f, 30f };
    public int legendaryDuplicateClicks = 300;
}

[Serializable]
public class SkinPriceEntry
{
    public string skinId;
    public string skinName;
    public string ownerName;
    public int price;
}
