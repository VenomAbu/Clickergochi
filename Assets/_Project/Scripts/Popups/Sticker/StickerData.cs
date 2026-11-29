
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

    /// <summary>
    /// Valor do efeito em um tier explicito. A raridade efetiva vem do save
    /// (StickerCollection), porque um sticker repetido sobe de tier.
    /// </summary>
    public float EffectValueFor(StickerRarity tier)
    {
        switch (tier)
        {
            case StickerRarity.Epico:
                return valueEpico;
            case StickerRarity.Lendario:
                return valueLendario;
            default:
                return valueComum;
        }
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
