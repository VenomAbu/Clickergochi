
using UnityEngine;

[CreateAssetMenu(
    fileName = "NewSticker",
    menuName = "Game/Items/Sticker"
)]
public class StickerData : ScriptableObject
{
    [Header("Sticker Information")]
    public string stickerName;
    public Sprite stickerImage;

    [Tooltip("Chave estavel no save do album. Vazio = usa o stickerName.")]
    public string stickerId;

    [TextArea(3, 6)]
    public string description;

    [Header("Album")]
    [Tooltip("Posicao do sticker no album (ordenado com os demais).")]
    public int order;

    [Tooltip("Raridade base do sticker.")]
    public StickerRarity rarity;

    [Tooltip("Legado do Inspector: no jogo o estado real vem do save (StickerCollection).")]
    public bool blocked;

    /// <summary>Chave usada no save; assets antigos caem para o nome.</summary>
    public string Key => string.IsNullOrEmpty(stickerId) ? stickerName : stickerId;

    [Header("Efeito (fracao; o valor ativo sai do rarity atual)")]
    [Tooltip("Qual sistema do jogo este sticker melhora. None = sem efeito (ainda).")]
    public StickerEffectKind effectKind = StickerEffectKind.None;

    [Tooltip("Valor no tier Comum (0.15 = +15%).")]
    public float valueComum;
    [Tooltip("Valor no tier Epico (0.15 = +15%).")]
    public float valueEpico;
    [Tooltip("Valor no tier Lendario (0.15 = +15%).")]
    public float valueLendario;

    /// <summary>Valor do efeito no tier atual (rarity do sticker).</summary>
    public float EffectValue => EffectValueFor(rarity);

    /// <summary>Raridade base efetiva (considera override do GameBalanceRuntime).</summary>
    public StickerRarity EffectiveBaseRarity
    {
        get
        {
            if (GameBalanceRuntime.HasOverride &&
                GameBalanceRuntime.TryGetSticker(this, out StickerBalanceEntry entry))
                return (StickerRarity)Mathf.Clamp(entry.baseRarity, 0, 2);
            return rarity;
        }
    }

    /// <summary>
    /// Valor do efeito em um tier explicito. A raridade efetiva vem do save
    /// (StickerCollection), porque um sticker repetido sobe de tier.
    /// </summary>
    public float EffectValueFor(StickerRarity tier)
    {
        StickerRarity baseTier = EffectiveBaseRarity;
        StickerRarity effective = (StickerRarity)Mathf.Max((int)tier, (int)baseTier);

        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetSticker(this, out StickerBalanceEntry entry))
        {
            switch (effective)
            {
                case StickerRarity.Epico: return Mathf.Max(0f, entry.valueEpico);
                case StickerRarity.Lendario: return Mathf.Max(0f, entry.valueLendario);
                default: return Mathf.Max(0f, entry.valueComum);
            }
        }

        switch (effective)
        {
            case StickerRarity.Epico:
                return valueEpico;
            case StickerRarity.Lendario:
                return valueLendario;
            default:
                return valueComum;
        }
    }

    /// <summary>
    /// Descricao do sticker com o valor de efeito correspondente a raridade
    /// atual (Comum / Epico / Lendario), preservando o conceito configurado.
    /// </summary>
    public string GetDescriptionFor(StickerRarity tier)
    {
        string effectLine = BuildEffectLineFor(tier);
        if (string.IsNullOrEmpty(effectLine))
            return description;

        string concept = ExtractConcept(description);
        return string.IsNullOrEmpty(concept)
            ? effectLine
            : $"{concept}\n\n{effectLine}";
    }

    private string BuildEffectLineFor(StickerRarity tier)
    {
        int pct = Mathf.RoundToInt(EffectValueFor(tier) * 100f);
        if (pct <= 0)
            return null;

        switch (effectKind)
        {
            case StickerEffectKind.AfkGoo:
                return $"Efeito (Bônus AFK da Cama): +{pct}% de Gosma AFK.";
            case StickerEffectKind.ClickGoo:
                return $"Efeito (Gosma por Clique): +{pct}% de Gosma por Clique.";
            case StickerEffectKind.FurnitureDiscount:
                return $"Efeito (Desconto no Upgrade dos Móveis): {pct}% de desconto em upgrades de móveis.";
            case StickerEffectKind.CritChance:
                return $"Efeito (Chance Crítica da Cômoda): +{pct}% de Chance Crítica.";
            case StickerEffectKind.FunDuration:
                return $"Efeito (Tempo do Bônus de Diversão): +{pct}% do tempo.";
            case StickerEffectKind.EventChance:
                return $"Efeito (Eventos Aleatórios): +{pct}% de chance de eventos aleatórios ocorrerem.";
            case StickerEffectKind.FoodDuration:
                return $"Efeito (Tempo de Efeito da Comida): +{pct}% do tempo.";
            case StickerEffectKind.ComodoDiscount:
                return $"Efeito (Desconto no Custo do Cômodo): -{pct}% no custo de avanço do nível do Cômodo.";
            case StickerEffectKind.ClickBase:
                return $"Efeito (Clique-Base Fixo): Adiciona ao Clique-Base do Cômodo e +{pct}% de Gosma por Clique.";
            case StickerEffectKind.EuforiaAfk:
                return $"Efeito (AFK Supremo): Aumenta a geração AFK de gosma em +{pct}% enquanto o bônus de Euforia estiver ativo.";
            default:
                return null;
        }
    }

    private static string ExtractConcept(string fullDescription)
    {
        if (string.IsNullOrEmpty(fullDescription))
            return string.Empty;

        int idx = fullDescription.IndexOf("\n\nEfeito", System.StringComparison.Ordinal);
        if (idx < 0)
            idx = fullDescription.IndexOf("\nEfeito", System.StringComparison.Ordinal);
        return idx >= 0
            ? fullDescription.Substring(0, idx).TrimEnd()
            : fullDescription.Trim();
    }

    /// <summary>Cores das raridades usadas no selo do popup.</summary>
    /// <remarks>Comum usa a mesma cor do backgroundTittle do card.</remarks>
    public static Color RarityComumColor => CardComumColor;    // azul claro #ADD8E6

    public static Color RarityEpicoColor =>
        new Color(138f / 255f, 43f / 255f, 226f / 255f, 1f);  // roxo #8A2BE2

    public static Color RarityLendarioColor =>
        new Color(255f / 255f, 215f / 255f, 0f / 255f, 1f);   // amarelo #FFD700

    /// <summary>Cores do backgroundTittle no card do album.</summary>
    public static Color CardComumColor =>
        new Color(0f / 255f, 192f / 255f, 255f / 255f, 1f); // azul claro #00C0FF

    public static Color CardEpicoColor => RarityEpicoColor;     // roxo #8A2BE2

    public static Color CardLendarioColor => RarityLendarioColor; // amarelo #FFD700

    /// <summary>Cor da raridade atual para o backgroundTittle do card.</summary>
    public Color GetCardRarityColor() => GetCardRarityColorFor(rarity);

    public Color GetCardRarityColorFor(StickerRarity tier)
    {
        switch (tier)
        {
            case StickerRarity.Epico:
                return CardEpicoColor;
            case StickerRarity.Lendario:
                return CardLendarioColor;
            default:
                return CardComumColor;
        }
    }

    /// <summary>Cor da raridade atual do selo no popup.</summary>
    public Color GetRarityColor() => GetRarityColorFor(rarity);

    public Color GetRarityColorFor(StickerRarity tier)
    {
        switch (tier)
        {
            case StickerRarity.Epico:
                return RarityEpicoColor;
            case StickerRarity.Lendario:
                return RarityLendarioColor;
            default:
                return RarityComumColor;
        }
    }

    /// <summary>Raridade em PT-BR para o popup do sticker.</summary>
    public string GetRarityLabel() => GetRarityLabelFor(rarity);

    public string GetRarityLabelFor(StickerRarity tier)
    {
        switch (tier)
        {
            case StickerRarity.Epico:
                return "\u00c9pico";
            case StickerRarity.Lendario:
                return "Lend\u00e1rio";
            default:
                return "Comum";
        }
    }
}

/// <summary>Raridade base do sticker (doc de stickers).</summary>
public enum StickerRarity
{
    Comum,
    Epico,
    Lendario
}

/// <summary>Sistema do jogo afetado pelo efeito do sticker.</summary>
public enum StickerEffectKind
{
    None,
    AfkGoo,             // Capivara: +gosma AFK da Cama
    ClickGoo,           // Controle Retro: +gosma por clique
    ClickBase,          // Walkman: +no clique-base do Comodo
    FurnitureDiscount,  // Martelo: -custo de upgrade de moveis
    ComodoDiscount,     // Caixa com Gatinho: -custo de avanco do Comodo
    CritChance,         // Dino: +chance critica da Comoda
    FunDuration,        // Bichinho Virtual: +tempo do Bonus de Diversao
    FoodDuration,       // Rato Chef: +tempo do efeito de comida
    EuforiaAfk,         // Bolo de Morango: +AFK durante a Euforia
    EventChance         // Trevo da Sorte: pendente (sem sistema de eventos)
}
