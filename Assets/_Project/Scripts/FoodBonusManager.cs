using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gerencia os efeitos dos alimentos:
/// - Comer exige Fome abaixo do limite atual (&lt; 96% normal, ou &lt; 146% durante
///   o efeito da Fruta Estranha de 4 horas).
/// - Progressao de raridade ao repetir a mesma comida enquanto o efeito ainda
///   esta ativo: Caseira -&gt; Artesanal -&gt; Gourmet. Se ja estiver em Gourmet,
///   comer de novo apenas preenche a fome sem reaplicar o efeito.
/// - Fruta Estranha nao preenche fome: aumenta a fome maxima para 150% por 4h
///   (e pode ser comprada mesmo com a fome cheia enquanto nao estiver ativa).
/// - Efeitos temporarios expiram pelo relogio de parede (UTC).
/// - Descontos (Sanduiche/Milk-shake) ficam no maior tier atingido e sao
///   consumidos no proximo aprimoramento bem-sucedido.
/// </summary>
public class FoodBonusManager : MonoBehaviour
{
    private static FoodBonusManager _instance;

    /// <summary>
    /// Instancia unica. Se a cena nao tiver o componente, cria um
    /// GameObject em runtime (mesmo padrao do FurnitureManager).
    /// </summary>
    public static FoodBonusManager Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindFirstObjectByType<FoodBonusManager>();
            if (_instance == null)
            {
                var go = new GameObject("FoodBonusManager");
                _instance = go.AddComponent<FoodBonusManager>();
            }
            return _instance;
        }
    }

    [Tooltip("Intervalo de limpeza dos buffs expirados.")]
    [SerializeField, Min(0.2f)] private float pruneIntervalSeconds = 1f;

    /// <summary>Margem abaixo do teto de fome para liberar compra (4% -> 96% ou 146%).</summary>
    public const float EatThresholdMargin = 0.04f;
    /// <summary>Duracao padrao da Fruta Estranha (4 horas = 240 minutos).</summary>
    public const float DefaultFruitDurationMinutes = 240f;
    /// <summary>Janela de repeticao para comidas instantaneas (Cookie/Pudim/Bolo).</summary>
    public const float DefaultInstantRepeatWindowMinutes = 15f;

    private float pruneTimer;

    /// <summary>Disparado quando buffs expiram ou um alimento e consumido.</summary>
    public event Action StateChanged;

    public void NotifyBalanceChanged() => StateChanged?.Invoke();

    /// <summary>Limpa todos os efeitos e descontos ativos de comida (painel do GD).</summary>
    public void ClearAllEffects()
    {
        SaveData data = Save();
        if (data == null)
            return;

        data.foodBuffs?.Clear();
        data.nextFurnitureDiscount = 0f;
        data.nextComodoDiscount = 0f;
        data.furnitureDiscountTier = -1;
        data.comodoDiscountTier = -1;
        data.pendingStickerPackBonus = 0;
        data.stickerPackBonusTier = -1;

        SlimeManager.Instance?.ClampHungerToMax();
        SaveManager.Instance?.Save();
        StateChanged?.Invoke();
    }

    /// <summary>Snapshot dos buffs ativos de comida para telemetria do site GD.</summary>
    public List<ActiveFoodBuff> GetActiveBuffsSnapshot()
    {
        PruneExpired();
        SaveData data = Save();
        if (data == null || data.foodBuffs == null)
            return new List<ActiveFoodBuff>();
        return new List<ActiveFoodBuff>(data.foodBuffs);
    }

    /// <summary>Bonus de teto de fome ativo da Fruta Estranha (0.50 = +50% -> 150%).</summary>
    public float HungerCapBonusFraction => SumActive(FoodEffectKind.HungerFill);

    /// <summary>O efeito da Fruta Estranha (fome ate 150%) esta ativo agora?</summary>
    public bool HasHungerCapBoost => HungerCapBonusFraction > 0f;

    /// <summary>
    /// Limite maximo de fome para comprar comida comum: 96% normalmente,
    /// subindo para 146% enquanto a Fruta Estranha estiver ativa.
    /// </summary>
    public float MaxHungerToEat
    {
        get
        {
            SlimeManager slime = SlimeManager.Instance;
            float max = slime != null ? slime.MaxHunger : 1f;
            float margin = GameBalanceRuntime.HasOverride && GameBalanceRuntime.Global != null
                ? Mathf.Clamp(GameBalanceRuntime.Global.maxHungerEatMargin, 0f, 0.5f)
                : EatThresholdMargin;
            return Mathf.Max(0f, max - margin);
        }
    }

    /// <summary>Pode comer comidas normais? Apenas com Fome abaixo de 96% (ou 146% com Fruta).</summary>
    public bool CanEat
    {
        get
        {
            SlimeManager slime = SlimeManager.Instance;
            return slime != null && slime.Hunger < MaxHungerToEat;
        }
    }

    /// <summary>Bonus fracionario de Gosma AFK ativo (0.15 = +15%).</summary>
    public float AfkBonusFraction => SumActive(FoodEffectKind.AfkGooBonus);

    /// <summary>Bonus fracionario de chance de critico ativo (0.02 = +2%).</summary>
    public float CritChanceBonus => SumActive(FoodEffectKind.CritChanceBonus);

    /// <summary>Bonus fracionario de chance de evento aleatorio ativo.</summary>
    public float EventChanceBonus => SumActive(FoodEffectKind.EventChanceBonus);

    /// <summary>Stickers extras ja acumulados para o proximo pacote.</summary>
    public int PendingStickerPackBonus
    {
        get
        {
            SaveData data = Save();
            return data != null ? data.pendingStickerPackBonus : 0;
        }
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
    }

    private void Update()
    {
        pruneTimer -= Time.unscaledDeltaTime;
        if (pruneTimer > 0f)
            return;
        pruneTimer = pruneIntervalSeconds;

        if (PruneExpired())
        {
            SaveManager.Instance?.RequestSave();
            StateChanged?.Invoke();
        }
    }

    private void OnApplicationPause(bool paused)
    {
        // Buffs expiram pelo relogio de parede; ao voltar, limpa antes da
        // UI mostrar efeitos que ja terminaram.
        if (!paused)
            return;
        if (PruneExpired())
        {
            SaveManager.Instance?.RequestSave();
            StateChanged?.Invoke();
        }
    }

    // ---- Progressao de raridade e elegibilidade ----

    /// <summary>
    /// Indica qual variante (Caseira / Artesanal / Gourmet) sera aplicada na
    /// proxima compra desta comida. Quando alreadyAtMaxEffect = true, a comida
    /// ja esta no nivel Gourmet ativo e a proxima compra apenas preenche fome.
    /// </summary>
    public FoodTier PeekNextTier(FoodItemData food, out bool alreadyAtMaxEffect)
    {
        alreadyAtMaxEffect = false;
        FoodTier[] tiers = GameBalanceRuntime.ResolveFoodTiers(food);
        if (tiers.Length == 0)
            return null;

        int activeIdx = FindActiveTierIndex(food, tiers);
        if (activeIdx < 0)
            return tiers[0];

        int lastIdx = tiers.Length - 1;
        if (activeIdx >= lastIdx)
        {
            alreadyAtMaxEffect = true;
            return tiers[lastIdx];
        }

        return tiers[activeIdx + 1];
    }

    /// <summary>
    /// Verifica se esta comida especifica pode ser comprada agora (considerando
    /// limite de fome de 96%/146% e a regra especial da Fruta Estranha).
    /// </summary>
    public bool CanBuyFood(FoodItemData food)
    {
        FoodTier next = PeekNextTier(food, out bool alreadyAtMax);
        if (next == null)
            return false;

        // Fruta Estranha aumenta a barra para 150% sem preencher fome:
        // pode ser comprada mesmo com a fome cheia, mas nao enquanto ja ativa.
        if (next.effect == FoodEffectKind.HungerFill)
            return !alreadyAtMax && !HasHungerCapBoost;

        return CanEat;
    }

    private int FindActiveTierIndex(FoodItemData food, FoodTier[] tiers)
    {
        if (food == null || tiers == null || tiers.Length == 0)
            return -1;

        SaveData data = Save();
        if (data == null)
            return -1;

        FoodEffectKind effect = tiers[0].effect;
        switch (effect)
        {
            case FoodEffectKind.FurnitureDiscount:
                return data.nextFurnitureDiscount > 0f
                    ? Mathf.Clamp(data.furnitureDiscountTier, 0, tiers.Length - 1)
                    : -1;

            case FoodEffectKind.ComodoDiscount:
                return data.nextComodoDiscount > 0f
                    ? Mathf.Clamp(data.comodoDiscountTier, 0, tiers.Length - 1)
                    : -1;

            case FoodEffectKind.StickerPackBonus:
                return data.pendingStickerPackBonus > 0
                    ? Mathf.Clamp(data.stickerPackBonusTier, 0, tiers.Length - 1)
                    : -1;

            default:
                ActiveFoodBuff active = FindActiveBuff(data, effect);
                return active != null
                    ? Mathf.Clamp(active.tierIndex, 0, tiers.Length - 1)
                    : -1;
        }
    }

    // ---- Consumo ----

    /// <summary>
    /// Come a comida na proxima raridade disponivel (Caseira -> Artesanal -> Gourmet).
    /// Se ja estiver em Gourmet ativo, preenche apenas a fome sem repetir o efeito.
    /// </summary>
    public bool TryEat(FoodItemData food)
    {
        FoodTier next = PeekNextTier(food, out _);
        return TryEat(food, next);
    }

    /// <summary>
    /// Compatibilidade com chamadores antigos: resolve sempre o tier real pela
    /// progressao de repeticao da comida.
    /// </summary>
    public bool TryEat(FoodItemData food, FoodTier requestedTier)
    {
        FoodTier[] tiers = GameBalanceRuntime.ResolveFoodTiers(food);
        if (tiers.Length == 0)
            return false;

        PruneExpired();

        SlimeManager slime = SlimeManager.Instance;
        if (slime == null || !CanBuyFood(food))
            return false;

        int activeIdx = FindActiveTierIndex(food, tiers);
        int lastIdx = tiers.Length - 1;
        bool alreadyAtMax = activeIdx >= lastIdx;
        int nextIdx = alreadyAtMax ? lastIdx : activeIdx + 1;
        FoodTier tier = tiers[nextIdx];

        if (!slime.SpendGoo(tier.price))
            return false;

        // Fruta Estranha tem hungerRestore = 0 (nao preenche nada de fome).
        if (tier.hungerRestore > 0f)
            slime.AddHunger(tier.hungerRestore);

        if (!alreadyAtMax)
        {
            ApplyEffect(tier, nextIdx);
            Debug.Log($"[Food] {food.foodName} ({tier.rarity}): {tier.Describe()}");
        }
        else
        {
            Debug.Log($"[Food] {food.foodName} (ja Gourmet): apenas preencheu fome (+{tier.hungerRestore * 100f:0}%).");
        }

        SaveManager.Instance?.RequestSave();
        StateChanged?.Invoke();
        return true;
    }

    private void ApplyEffect(FoodTier tier, int tierIndex)
    {
        SaveData data = Save();
        SlimeManager slime = SlimeManager.Instance;
        if (data == null || slime == null)
            return;

        switch (tier.effect)
        {
            case FoodEffectKind.AfkGooBonus:
            case FoodEffectKind.CritChanceBonus:
            case FoodEffectKind.EventChanceBonus:
                UpsertTimedBuff(data, tier.effect, tier.effectValue, tier.effectDurationMinutes, tierIndex);
                break;

            case FoodEffectKind.HungerFill:
                // Fruta Estranha: aumenta o teto de fome para 150% (+0.50) por 4 horas.
                float fruitMinutes = tier.effectDurationMinutes > 0f
                    ? tier.effectDurationMinutes
                    : DefaultFruitDurationMinutes;
                UpsertTimedBuff(data, FoodEffectKind.HungerFill, tier.effectValue, fruitMinutes, tierIndex);
                break;

            case FoodEffectKind.InstantClickGoo:
                slime.AddGooPassive(slime.StandardClickGoo() * tier.effectValue);
                UpsertTimedBuff(data, tier.effect, 0f, DefaultInstantRepeatWindowMinutes, tierIndex);
                break;

            case FoodEffectKind.InstantAfkMinutes:
                slime.AddGooPassive(
                    FurnitureManager.Instance.BaseAfkGooPerSecond
                    * tier.effectValue * 60f);
                UpsertTimedBuff(data, tier.effect, 0f, DefaultInstantRepeatWindowMinutes, tierIndex);
                break;

            case FoodEffectKind.ComodoCostGoo:
                slime.AddGooPassive(
                    FurnitureManager.Instance.ComodoUpgradeCostBase(
                        HorizontalNavegationController.CurrentRoom)
                    * tier.effectValue);
                UpsertTimedBuff(data, tier.effect, 0f, DefaultInstantRepeatWindowMinutes, tierIndex);
                break;

            case FoodEffectKind.FurnitureDiscount:
                // Sobe o desconto conforme a raridade (Caseira -> Artesanal -> Gourmet).
                data.nextFurnitureDiscount = Mathf.Max(data.nextFurnitureDiscount, tier.effectValue);
                data.furnitureDiscountTier = tierIndex;
                break;

            case FoodEffectKind.ComodoDiscount:
                data.nextComodoDiscount = Mathf.Max(data.nextComodoDiscount, tier.effectValue);
                data.comodoDiscountTier = tierIndex;
                break;

            case FoodEffectKind.StickerPackBonus:
                data.pendingStickerPackBonus = Mathf.Max(data.pendingStickerPackBonus, Mathf.RoundToInt(tier.effectValue));
                data.stickerPackBonusTier = tierIndex;
                break;
        }
    }

    private static void UpsertTimedBuff(
        SaveData data,
        FoodEffectKind kind,
        float amount,
        float durationMinutes,
        int tierIndex)
    {
        // Rato Chef (sticker): estende o tempo de todos os efeitos de comida.
        float seconds = Mathf.Max(0f, durationMinutes) * 60f
            * (1f + StickerManager.FoodDurationFraction);
        string endUtc = DateTime.UtcNow
            .AddSeconds(seconds)
            .ToString("O");

        if (data.foodBuffs == null)
            data.foodBuffs = new List<ActiveFoodBuff>();

        int target = (int)kind;
        // Substitui o buff anterior do mesmo alimento (upgrade de raridade sem empilhar).
        for (int i = data.foodBuffs.Count - 1; i >= 0; i--)
        {
            if (data.foodBuffs[i] != null && data.foodBuffs[i].kind == target)
                data.foodBuffs.RemoveAt(i);
        }

        data.foodBuffs.Add(new ActiveFoodBuff
        {
            kind = target,
            amount = amount,
            endUtc = endUtc,
            tierIndex = tierIndex
        });
    }

    // ---- Descontos (consumidos pelo FurnitureManager na compra) ----

    /// <summary>Desconto pendente do proximo aprimoramento de movel (0 = nenhum).</summary>
    public float PeekFurnitureDiscount
    {
        get
        {
            SaveData data = Save();
            return data != null ? data.nextFurnitureDiscount : 0f;
        }
    }

    /// <summary>Consome o desconto de movel (chamar so apos compra bem-sucedida).</summary>
    public void TakeFurnitureDiscount()
    {
        SaveData data = Save();
        if (data != null)
        {
            data.nextFurnitureDiscount = 0f;
            data.furnitureDiscountTier = -1;
        }
    }

    /// <summary>Desconto pendente do proximo nivel do cômodo (0 = nenhum).</summary>
    public float PeekComodoDiscount
    {
        get
        {
            SaveData data = Save();
            return data != null ? data.nextComodoDiscount : 0f;
        }
    }

    /// <summary>Consome o desconto do cômodo (chamar so apos compra bem-sucedida).</summary>
    public void TakeComodoDiscount()
    {
        SaveData data = Save();
        if (data != null)
        {
            data.nextComodoDiscount = 0f;
            data.comodoDiscountTier = -1;
        }
    }

    /// <summary>
    /// Consome o bonus da comida Panquecas com Mel (total de 2 stickers se Artesanal
    /// ou 3 se Gourmet) ao abrir um pacote de stickers.
    /// </summary>
    public int TakeStickerPackBonus()
    {
        SaveData data = Save();
        if (data == null || data.pendingStickerPackBonus <= 0)
            return 0;

        int bonus = data.pendingStickerPackBonus;
        data.pendingStickerPackBonus = 0;
        data.stickerPackBonusTier = -1;
        SaveManager.Instance?.Save();
        StateChanged?.Invoke();
        return bonus;
    }

    // ---- Internos ----

    private static ActiveFoodBuff FindActiveBuff(SaveData data, FoodEffectKind kind)
    {
        if (data == null || data.foodBuffs == null)
            return null;

        DateTime nowUtc = DateTime.UtcNow;
        int target = (int)kind;
        for (int i = 0; i < data.foodBuffs.Count; i++)
        {
            ActiveFoodBuff buff = data.foodBuffs[i];
            if (buff == null || buff.kind != target)
                continue;
            if (IsExpired(buff, nowUtc))
                continue;
            return buff;
        }
        return null;
    }

    private float SumActive(FoodEffectKind kind)
    {
        SaveData data = Save();
        if (data == null || data.foodBuffs == null)
            return 0f;

        DateTime nowUtc = DateTime.UtcNow;
        float total = 0f;
        int target = (int)kind;
        for (int i = 0; i < data.foodBuffs.Count; i++)
        {
            ActiveFoodBuff buff = data.foodBuffs[i];
            if (buff != null && buff.kind == target && !IsExpired(buff, nowUtc))
                total += buff.amount;
        }
        return total;
    }

    public bool PruneExpired()
    {
        SaveData data = Save();
        if (data == null || data.foodBuffs == null || data.foodBuffs.Count == 0)
            return false;

        DateTime nowUtc = DateTime.UtcNow;
        bool removedAny = false;
        bool removedHungerBoost = false;
        for (int i = data.foodBuffs.Count - 1; i >= 0; i--)
        {
            ActiveFoodBuff buff = data.foodBuffs[i];
            if (IsExpired(buff, nowUtc))
            {
                if (buff != null && buff.kind == (int)FoodEffectKind.HungerFill)
                    removedHungerBoost = true;
                data.foodBuffs.RemoveAt(i);
                removedAny = true;
            }
        }

        if (removedHungerBoost)
            SlimeManager.Instance?.ClampHungerToMax();

        return removedAny;
    }

    private static bool IsExpired(ActiveFoodBuff buff, DateTime nowUtc)
    {
        return buff == null
            || string.IsNullOrEmpty(buff.endUtc)
            || !DateTime.TryParse(buff.endUtc, null,
                System.Globalization.DateTimeStyles.RoundtripKind, out DateTime endUtc)
            || nowUtc >= endUtc;
    }

    private SaveData Save()
    {
        SaveManager manager = SaveManager.Instance;
        return manager != null ? manager.GetSaveData() : null;
    }
}
