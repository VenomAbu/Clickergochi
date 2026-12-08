using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Ponte em tempo real entre o jogo (Unity WebGL) e o site de balanceamento do GD.
/// Auto-instanciada ao carregar a cena sob o GameObject "WebBalanceBridge", permitindo
/// que a pagina web chame unityInstance.SendMessage("WebBalanceBridge", metodo, payload)
/// e receba telemetria/JSON de balanceamento em tempo real via WebBalanceBridge.jslib.
/// </summary>
public sealed class WebBalanceBridge : MonoBehaviour
{
    public const string BridgeObjectName = "WebBalanceBridge";

    public static WebBalanceBridge Instance { get; private set; }

    /// <summary>Ultimo JSON de telemetria montado (util tambem para diagnostico no Editor).</summary>
    public string LastTelemetryJson { get; private set; } = "";

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void CG_NotifyReady(string defaultsJson, string activeJson);
    [DllImport("__Internal")] private static extern void CG_SendTelemetry(string json);
    [DllImport("__Internal")] private static extern void CG_SendBalance(string json);
    [DllImport("__Internal")] private static extern void CG_SendEvent(string kind, string message);
#endif

    private float telemetryTimer;
    private float heartbeatTimer;
    private const float TelemetryIntervalSeconds = 0.35f;
    private const float HeartbeatIntervalSeconds = 2.0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null)
            return;

        WebBalanceBridge existing = FindFirstObjectByType<WebBalanceBridge>(FindObjectsInactive.Include);
        if (existing != null)
        {
            existing.gameObject.name = BridgeObjectName;
            Instance = existing;
            return;
        }

        var go = new GameObject(BridgeObjectName);
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<WebBalanceBridge>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        gameObject.name = BridgeObjectName;
        DontDestroyOnLoad(gameObject);

#if UNITY_WEBGL && !UNITY_EDITOR
        // Impede que o canvas WebGL capture digitacao dos campos <input> do site GD.
        TryDisableWebGLKeyboardCapture();
        // Mantem o jogo rodando (AFK, presentes, atualizacoes) enquanto o GD mexe no painel lateral.
        Application.runInBackground = true;
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    private static void TryDisableWebGLKeyboardCapture()
    {
        try
        {
            Type t = Type.GetType("UnityEngine.WebGLInput, UnityEngine.CoreModule")
                     ?? Type.GetType("UnityEngine.WebGLInput, UnityEngine.WebGLModule")
                     ?? Type.GetType("UnityEngine.WebGL.WebGLInput, UnityEngine.WebGLModule");
            var prop = t?.GetProperty("captureAllKeyboardInput",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            prop?.SetValue(null, false);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[WebBalanceBridge] WebGLInput.captureAllKeyboardInput indisponível: {ex.Message}");
        }
    }
#endif

    private IEnumerator Start()
    {
        // Aguarda um frame para todos os Start() da cena (SlimeManager, FurnitureManager, lojas) terminarem.
        yield return null;

        GameBalanceRuntime.EnsureInitialized();
        string defaultsJson = JsonUtility.ToJson(GameBalanceRuntime.CaptureDefaults(), false);
        string activeJson = GameBalanceRuntime.ExportJson(false);

        NotifyReadyToWeb(defaultsJson, activeJson);
        PushTelemetry(true);
    }

    private void Update()
    {
        telemetryTimer += Time.unscaledDeltaTime;
        heartbeatTimer += Time.unscaledDeltaTime;
        if (telemetryTimer >= TelemetryIntervalSeconds)
        {
            telemetryTimer = 0f;
            bool force = heartbeatTimer >= HeartbeatIntervalSeconds;
            if (force)
                heartbeatTimer = 0f;
            PushTelemetry(force);
        }
    }

    // =========================================
    // 1. BALANCEAMENTO EM TEMPO REAL
    // =========================================

    public void ApplyBalanceJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            SendEventToWeb("error", "JSON de balanceamento vazio.");
            return;
        }

        bool ok = GameBalanceRuntime.ApplyJson(json);
        if (ok)
        {
            SendBalanceToWeb(GameBalanceRuntime.ExportJson(false));
            SendEventToWeb("balance_applied", "Balanceamento aplicado em tempo real.");
        }
        else
        {
            SendEventToWeb("error", "Falha ao aplicar JSON de balanceamento.");
        }
        PushTelemetry(true);
    }

    public void ResetBalanceToDefaults()
    {
        GameBalanceRuntime.ResetToDefaults();
        SendBalanceToWeb(GameBalanceRuntime.ExportJson(false));
        SendEventToWeb("balance_reset", "Balanceamento restaurado para o padrão do Unity.");
        PushTelemetry(true);
    }

    public void RequestBalanceJson()
    {
        SendBalanceToWeb(GameBalanceRuntime.ExportJson(false));
    }

    public void RequestTelemetry()
    {
        PushTelemetry(true);
    }

    // =========================================
    // 2. CHEATS / PULOS PARA TESTE
    // =========================================

    public void SetGoo(string amountStr)
    {
        if (!TryParseFloat(amountStr, out float amount))
            return;
        SlimeManager slime = SlimeManager.Instance;
        if (slime != null)
            slime.SetGoo(Mathf.Max(0f, amount));
        RefreshAllViews();
        SendEventToWeb("action", $"Gosma definida para {Mathf.Max(0f, amount):0.##}.");
        PushTelemetry(true);
    }

    public void AddGoo(string amountStr)
    {
        if (!TryParseFloat(amountStr, out float amount))
            return;
        SlimeManager slime = SlimeManager.Instance;
        if (slime != null)
            slime.AddGoo(amount);
        RefreshAllViews();
        SendEventToWeb("action", $"Adicionado {amount:+0.##;-0.##;0} de gosma.");
        PushTelemetry(true);
    }

    public void SetRoomLevel(string json)
    {
        RoomJumpPayload payload = ParsePayload<RoomJumpPayload>(json);
        if (payload == null)
            return;

        FurnitureManager fm = FurnitureManager.Instance;
        if (fm == null)
            return;

        RoomKind room = (RoomKind)Mathf.Clamp(payload.roomKind, 0, 2);
        fm.SetRoomLevelForTesting(room, Mathf.Max(1, payload.level), payload.keepFurniture);
        RefreshAllViews();
        SendEventToWeb("action", $"{FurnitureManager.RoomName(room)} definido para Nv.{fm.RoomLevel(room)}.");
        PushTelemetry(true);
    }

    public void SetFurnitureLevel(string json)
    {
        FurnitureJumpPayload payload = ParsePayload<FurnitureJumpPayload>(json);
        if (payload == null)
            return;

        FurnitureManager fm = FurnitureManager.Instance;
        if (fm == null)
            return;

        FurnitureKind kind = (FurnitureKind)Mathf.Clamp(payload.furnitureKind, 0, 8);
        fm.SetFurnitureLevelForTesting(kind, Mathf.Max(0, payload.level));
        RefreshAllViews();
        SendEventToWeb("action", $"{FurnitureShopUI.FurnitureName(kind)} definido para Nv.{fm.FurnitureLevel(kind)}.");
        PushTelemetry(true);
    }

    public void SetCareValues(string json)
    {
        CarePayload payload = ParsePayload<CarePayload>(json);
        if (payload == null)
            return;

        SlimeManager slime = SlimeManager.Instance;
        if (slime == null)
            return;

        slime.SetCare(payload.hunger, payload.fun, payload.hygiene);
        RefreshAllViews();
        SendEventToWeb("action",
            $"Cuidados: Fome {slime.Hunger * 100f:0}% | Diversão {slime.Fun * 100f:0}% | Higiene {slime.Hygiene * 100f:0}%.");
        PushTelemetry(true);
    }

    public void SetEuphoria(string json)
    {
        EuphoriaPayload payload = ParsePayload<EuphoriaPayload>(json);
        if (payload == null)
            return;

        SlimeManager slime = SlimeManager.Instance;
        if (slime == null)
            return;

        slime.SetEuphoriaTesting(payload.active, payload.adBoost, payload.durationHours);
        RefreshAllViews();
        string label = payload.active
            ? (payload.adBoost ? "Euforia ATIVADA (com bônus x4 de anúncio)." : "Euforia ATIVADA.")
            : "Euforia DESATIVADA.";
        SendEventToWeb("action", label);
        PushTelemetry(true);
    }

    public void SetPresentConfig(string json)
    {
        PresentPayload payload = ParsePayload<PresentPayload>(json);
        if (payload == null)
            return;

        ParachutePresentController present =
            FindFirstObjectByType<ParachutePresentController>(FindObjectsInactive.Include);
        if (present != null)
        {
            present.SpawnEnabled = payload.enabled;
            if (payload.intervalSeconds > 0f)
                present.SpawnInterval = payload.intervalSeconds;
        }

        PresentClickBonusController bonus =
            FindFirstObjectByType<PresentClickBonusController>(FindObjectsInactive.Include);
        if (bonus != null && (payload.bonusMultiplier > 0f || payload.bonusDuration > 0f))
        {
            float mult = payload.bonusMultiplier > 0f ? payload.bonusMultiplier : bonus.BonusMultiplier;
            float dur = payload.bonusDuration > 0f ? payload.bonusDuration : bonus.DurationSeconds;
            bonus.ApplyBalance(mult, dur);
        }

        // Espelha tambem no config ativo para manter o Export JSON consistente.
        if (GameBalanceRuntime.ActiveConfig != null && GameBalanceRuntime.ActiveConfig.global != null)
        {
            GameBalanceRuntime.ActiveConfig.global.presentEnabled = payload.enabled;
            if (payload.intervalSeconds > 0f)
                GameBalanceRuntime.ActiveConfig.global.presentSpawnInterval = payload.intervalSeconds;
            if (payload.bonusMultiplier > 0f)
                GameBalanceRuntime.ActiveConfig.global.presentBonusMultiplier = payload.bonusMultiplier;
            if (payload.bonusDuration > 0f)
                GameBalanceRuntime.ActiveConfig.global.presentBonusDuration = payload.bonusDuration;
        }

        SendEventToWeb("action",
            $"Presente: {(payload.enabled ? "Ativado" : "Desativado")} | intervalo {(present != null ? present.SpawnInterval : payload.intervalSeconds):0}s.");
        PushTelemetry(true);
    }

    public void SpawnPresentNow()
    {
        ParachutePresentController present =
            FindFirstObjectByType<ParachutePresentController>(FindObjectsInactive.Include);
        if (present != null)
        {
            present.SpawnNow();
            SendEventToWeb("action", "Presente solto agora!");
        }
        else
        {
            SendEventToWeb("error", "Controlador de presente não encontrado na cena.");
        }
        PushTelemetry(true);
    }

    public void SetAdNextReward(string watchedCountStr)
    {
        if (!int.TryParse(watchedCountStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count))
            return;

        SaveManager manager = SaveManager.Instance;
        SaveData data = manager?.GetSaveData();
        if (data == null)
            return;

        data.adRewardDay = DailyResetSchedule.CurrentResetDay();
        data.adRewardWatchedCount = Mathf.Max(0, count);
        manager.Save();
        SendEventToWeb("action", $"Próxima recompensa de anúncio: {NextAdRewardLabel(data.adRewardWatchedCount)}.");
        PushTelemetry(true);
    }

    public void ClearActiveFoods()
    {
        FoodBonusManager.Instance?.ClearAllEffects();
        RefreshAllViews();
        SendEventToWeb("action", "Buffs e descontos de comida limpos.");
        PushTelemetry(true);
    }

    public void TriggerDailyReset7h()
    {
        SaveManager.Instance?.ForceSimulateDailyReset7h();
        RefreshAllViews();
        SendEventToWeb("action", "Reset diário das 07:00 simulado (anúncios + stickers zerados).");
        PushTelemetry(true);
    }

    // =========================================
    // 3. RESETS GRANULARES
    // =========================================

    public void ResetSlimeSkins()
    {
        SaveManager manager = SaveManager.Instance;
        SaveData data = manager?.GetSaveData();
        if (data != null)
        {
            data.ownedSlimeSkins?.Clear();
            data.slimeSkinId = "";
            manager.Save();
        }

        SlimeSkinShopUGUIController.ApplyEquipped();
        RefreshAllViews();
        SendEventToWeb("reset", "Skins de Slime resetadas para o padrão.");
        PushTelemetry(true);
    }

    public void ResetFurnitureSkins()
    {
        SaveManager manager = SaveManager.Instance;
        SaveData data = manager?.GetSaveData();
        if (data != null)
        {
            data.ownedSkins?.Clear();
            data.furnitureSkinIndex = Array.Empty<int>();
            manager.Save();
        }

        PopupController.Instance?.ApplySavedSkins();
        RefreshAllViews();
        SendEventToWeb("reset", "Skins de Móveis resetadas para o padrão.");
        PushTelemetry(true);
    }

    public void ResetStickers()
    {
        StickerCollection.ResetOwned();
        SaveManager.Instance?.Save();
        RefreshAllViews();
        SendEventToWeb("reset", "Todos os Stickers do álbum foram resetados.");
        PushTelemetry(true);
    }

    public void ResetPacksConfig()
    {
        GameBalanceConfig defaults = GameBalanceRuntime.CaptureDefaults();
        if (GameBalanceRuntime.ActiveConfig != null && defaults.packs != null)
        {
            GameBalanceRuntime.ActiveConfig.packs = defaults.packs;
            GameBalanceRuntime.ApplyJson(JsonUtility.ToJson(GameBalanceRuntime.ActiveConfig, false));
        }
        else
        {
            PackShopUGUIController packShop =
                FindFirstObjectByType<PackShopUGUIController>(FindObjectsInactive.Include);
            if (packShop != null && defaults.packs != null)
                packShop.ApplyBalance(defaults.packs);
        }

        SendBalanceToWeb(GameBalanceRuntime.ExportJson(false));
        SendEventToWeb("reset", "Preços e chances dos Pacotes restaurados para o padrão.");
        PushTelemetry(true);
    }

    public void ResetAdSystem()
    {
        SaveManager manager = SaveManager.Instance;
        SaveData data = manager?.GetSaveData();
        if (data != null)
        {
            data.adRewardDay = "";
            data.adRewardWatchedCount = 0;
            data.adEuphoriaBoostActive = false;
            manager.Save();
        }

        SlimeManager.Instance?.RefreshEuphoriaMultiplier();
        RefreshAllViews();
        SendEventToWeb("reset", "Sistema de anúncios e ordem de recompensas resetados (próximo: 1º Euforia x4).");
        PushTelemetry(true);
    }

    public void ResetCare()
    {
        FoodBonusManager.Instance?.ClearAllEffects();
        SlimeManager slime = SlimeManager.Instance;
        if (slime != null)
        {
            slime.ClearEuphoria(true);
            slime.SetCare(0.5f, 0.5f, 0.5f);
        }
        RefreshAllViews();
        SendEventToWeb("reset", "Cuidados (Fome, Diversão, Higiene) resetados para 50% e Euforia limpa.");
        PushTelemetry(true);
    }

    public void ResetRoomsAndFurniture()
    {
        FurnitureManager.Instance?.ResetAllRoomsAndFurniture();
        RefreshAllViews();
        SendEventToWeb("reset", "Nível dos cômodos (Nv.1) e todos os móveis (Nv.0) resetados.");
        PushTelemetry(true);
    }

    public void ResetAllSave()
    {
        SaveManager.Instance?.ResetAllData();
        SlimeManager.Instance?.ClearEuphoria(true);
        SlimeSkinShopUGUIController.ApplyEquipped();
        PopupController.Instance?.ApplySavedSkins();
        RefreshAllViews();
        SendEventToWeb("reset", "Save completo zerado (estado de jogador novo).");
        PushTelemetry(true);
    }

    // =========================================
    // 4. TELEMETRIA PARA O SITE
    // =========================================

    public string BuildTelemetryJson()
    {
        SlimeManager slime = SlimeManager.Instance;
        FurnitureManager fm = FurnitureManager.Instance;
        SaveData data = SaveManager.Instance != null ? SaveManager.Instance.GetSaveData() : null;
        ParachutePresentController present =
            FindFirstObjectByType<ParachutePresentController>(FindObjectsInactive.Include);
        PresentClickBonusController presentBonus =
            FindFirstObjectByType<PresentClickBonusController>(FindObjectsInactive.Include);

        float normalClick = slime != null ? slime.StandardClickGoo() : 1f;
        float mult = slime != null ? slime.CurrentMultiplier() : 1f;
        float critMult = fm != null ? fm.CritMultiplier : 5f;
        float baseCrit = fm != null ? fm.DresserCritChance : 0f;
        float foodCrit = FoodBonusManager.Instance != null ? FoodBonusManager.Instance.CritChanceBonus : 0f;
        float critChance = Mathf.Clamp01(baseCrit + foodCrit + StickerManager.CritChanceBonusFraction);

        int adsCount = 0;
        if (data != null && string.Equals(data.adRewardDay, DailyResetSchedule.CurrentResetDay(), StringComparison.Ordinal))
            adsCount = Mathf.Max(0, data.adRewardWatchedCount);

        var t = new TelemetrySnapshot
        {
            goo = slime != null ? slime.Goo : 0f,
            clickValue = normalClick * mult,
            critClickValue = normalClick * critMult * mult,
            critChance = critChance,
            gooPerSecond = fm != null ? fm.BedGooPerSecond : 0f,
            effectiveMultiplier = mult,
            hunger = slime != null ? slime.Hunger : 0f,
            maxHunger = slime != null ? slime.MaxHunger : 1f,
            fun = slime != null ? slime.Fun : 0f,
            hygiene = slime != null ? slime.Hygiene : 0f,
            isEuphoriaActive = slime != null && slime.IsEuphoric,
            euphoriaRemainingSec = slime != null ? (float)slime.EuphoriaRemaining().TotalSeconds : 0f,
            isEuphoriaAdBoost = data != null && data.adEuphoriaBoostActive,
            adsWatchedToday = adsCount,
            nextAdRewardLabel = NextAdRewardLabel(adsCount),
            presentEnabled = present == null || present.SpawnEnabled,
            presentInterval = present != null ? present.SpawnInterval : 120f,
            presentBonusMultiplier = presentBonus != null ? presentBonus.BonusMultiplier : 500f,
            presentBonusDuration = presentBonus != null ? presentBonus.DurationSeconds : 7f,
            presentBonusRemainingSec = presentBonus != null ? presentBonus.RemainingSeconds : 0f,
            ownedStickersCount = StickerCollection.OwnedCount,
            ownedFurnitureSkinsCount = data != null && data.ownedSkins != null ? data.ownedSkins.Count : 0,
            ownedSlimeSkinsCount = data != null && data.ownedSlimeSkins != null ? data.ownedSlimeSkins.Count : 0,
            hasBalanceOverride = GameBalanceRuntime.HasOverride
        };

        RoomKind[] allRooms = { RoomKind.Quarto, RoomKind.Cozinha, RoomKind.Banheiro };
        foreach (RoomKind r in allRooms)
        {
            int lvl = fm != null ? fm.RoomLevel(r) : 1;
            t.rooms.Add(new RoomTelemetry
            {
                roomKind = (int)r,
                roomName = FurnitureManager.RoomName(r),
                level = lvl,
                maxLevel = fm != null ? fm.MaxRoomLevel(r) : 100,
                unlocked = fm == null || fm.IsRoomUnlocked(r),
                upgradeCost = fm != null ? fm.ComodoUpgradeCost(r) : -1f,
                baseClick = fm != null ? fm.RoomBaseClick(r, lvl) : 1f
            });
        }

        for (int i = 0; i < 9; i++)
        {
            FurnitureKind k = (FurnitureKind)i;
            int lvl = fm != null ? fm.FurnitureLevel(k) : 0;
            float effect = 0f;
            if (lvl > 0)
            {
                int slot = i % 3;
                if (slot == 0) effect = FurnitureManager.GooRateFor(k, lvl);
                else if (slot == 1) effect = FurnitureManager.ClickBonusFor(k, lvl);
                else effect = FurnitureManager.CritChanceFor(k, lvl);
            }

            t.furniture.Add(new FurnitureTelemetry
            {
                furnitureKind = i,
                furnitureName = FurnitureShopUI.FurnitureName(k),
                roomKind = (int)FurnitureManager.RoomOf(k),
                level = lvl,
                maxLevel = fm != null ? fm.FurnitureMaxLevel(k) : 0,
                unlocked = fm != null && fm.IsUnlocked(k),
                upgradeCost = fm != null ? fm.FurnitureUpgradeCost(k) : -1f,
                currentEffect = effect
            });
        }

        if (FoodBonusManager.Instance != null)
        {
            List<ActiveFoodBuff> buffs = FoodBonusManager.Instance.GetActiveBuffsSnapshot();
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < buffs.Count; i++)
            {
                ActiveFoodBuff b = buffs[i];
                if (b == null) continue;
                float rem = 0f;
                if (DateTime.TryParse(b.endUtc, null, DateTimeStyles.RoundtripKind, out DateTime exp))
                    rem = Mathf.Max(0f, (float)(exp - now).TotalSeconds);
                t.activeFoods.Add(new ActiveFoodTelemetry
                {
                    effectKind = b.kind,
                    tierIndex = b.tierIndex,
                    value = b.amount,
                    remainingSeconds = rem
                });
            }
        }

        return JsonUtility.ToJson(t, false);
    }

    private void PushTelemetry(bool force)
    {
        string json = BuildTelemetryJson();
        if (!force && string.Equals(json, LastTelemetryJson, StringComparison.Ordinal))
            return;

        LastTelemetryJson = json;
        SendTelemetryToWeb(json);
    }

    // =========================================
    // HELPERS
    // =========================================

    private static void RefreshAllViews()
    {
        FurnitureManager.Instance?.NotifyBalanceChanged();
        FoodBonusManager.Instance?.NotifyBalanceChanged();
        MainHUDUGUIController.Instance?.PullFromManager();

        SlimeSkinShopUGUIController slimeShop =
            FindFirstObjectByType<SlimeSkinShopUGUIController>(FindObjectsInactive.Include);
        if (slimeShop != null)
            slimeShop.RefreshButtons();

        SkinShopUGUIController skinShop =
            FindFirstObjectByType<SkinShopUGUIController>(FindObjectsInactive.Include);
        if (skinShop != null)
            skinShop.RefreshButtons();
    }

    private static string NextAdRewardLabel(int watchedToday)
    {
        switch (watchedToday)
        {
            case 0: return "1º: Euforia em dobro (x4)";
            case 1: return "2º: Pacote Golden grátis";
            case 2: return "3º: Pacote Comum grátis";
            case 3: return "4º: Pacote Comum grátis";
            default: return $"{watchedToday + 1}º: Gosma de 300 cliques";
        }
    }

    private static bool TryParseFloat(string s, out float value)
    {
        value = 0f;
        if (string.IsNullOrWhiteSpace(s))
            return false;
        return float.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static T ParsePayload<T>(string json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try { return JsonUtility.FromJson<T>(json); }
        catch (Exception ex)
        {
            Debug.LogWarning($"[WebBalanceBridge] Payload inválido ({typeof(T).Name}): {ex.Message}");
            return null;
        }
    }

    private static void NotifyReadyToWeb(string defaultsJson, string activeJson)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        CG_NotifyReady(defaultsJson, activeJson);
#else
        Debug.Log($"[WebBalanceBridge] Ready (defaults={defaultsJson.Length}B, active={activeJson.Length}B).");
#endif
    }

    private static void SendTelemetryToWeb(string json)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        CG_SendTelemetry(json);
#endif
    }

    private static void SendBalanceToWeb(string json)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        CG_SendBalance(json);
#else
        Debug.Log($"[WebBalanceBridge] Balance JSON ({json.Length}B) pronto.");
#endif
    }

    private static void SendEventToWeb(string kind, string message)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        CG_SendEvent(kind ?? "info", message ?? "");
#else
        Debug.Log($"[WebBalanceBridge][{kind}] {message}");
#endif
    }

    // =========================================
    // DTOs DE COMANDOS E TELEMETRIA
    // =========================================

    [Serializable] private class RoomJumpPayload { public int roomKind; public int level = 1; public bool keepFurniture = true; }
    [Serializable] private class FurnitureJumpPayload { public int furnitureKind; public int level; }
    [Serializable] private class CarePayload { public float hunger = 0.5f; public float fun = 0.5f; public float hygiene = 0.5f; }
    [Serializable] private class EuphoriaPayload { public bool active; public bool adBoost; public float durationHours = -1f; }
    [Serializable] private class PresentPayload { public bool enabled = true; public float intervalSeconds = 120f; public float bonusMultiplier = 500f; public float bonusDuration = 7f; }

    [Serializable]
    private class TelemetrySnapshot
    {
        public float goo;
        public float clickValue;
        public float critClickValue;
        public float critChance;
        public float gooPerSecond;
        public float effectiveMultiplier;
        public float hunger;
        public float maxHunger;
        public float fun;
        public float hygiene;
        public bool isEuphoriaActive;
        public float euphoriaRemainingSec;
        public bool isEuphoriaAdBoost;
        public int adsWatchedToday;
        public string nextAdRewardLabel;
        public bool presentEnabled;
        public float presentInterval;
        public float presentBonusMultiplier;
        public float presentBonusDuration;
        public float presentBonusRemainingSec;
        public int ownedStickersCount;
        public int ownedFurnitureSkinsCount;
        public int ownedSlimeSkinsCount;
        public bool hasBalanceOverride;
        public List<RoomTelemetry> rooms = new List<RoomTelemetry>();
        public List<FurnitureTelemetry> furniture = new List<FurnitureTelemetry>();
        public List<ActiveFoodTelemetry> activeFoods = new List<ActiveFoodTelemetry>();
    }

    [Serializable]
    private class RoomTelemetry
    {
        public int roomKind;
        public string roomName;
        public int level;
        public int maxLevel;
        public bool unlocked;
        public float upgradeCost;
        public float baseClick;
    }

    [Serializable]
    private class FurnitureTelemetry
    {
        public int furnitureKind;
        public string furnitureName;
        public int roomKind;
        public int level;
        public int maxLevel;
        public bool unlocked;
        public float upgradeCost;
        public float currentEffect;
    }

    [Serializable]
    private class ActiveFoodTelemetry
    {
        public int effectKind;
        public int tierIndex;
        public float value;
        public float remainingSeconds;
    }
}
