using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Estado do album de stickers baseado no save (nao nos assets). O sorteado
/// ao abrir um pacote entra em ownedStickers; o album, os efeitos e o gacha
/// consultam a mesma fonte. O botao do Album chama ResetOwned() depois da
/// confirmacao no PopUpConfirmTV.
///
/// O sticker pode vir repetido: Comum repetido vira Epico, Epico repetido
/// vira Lendario e Lendario repetido vira gosma (ver PackShopUGUIController).
/// A raridade atual de cada sticker vive em stickerRarities, nunca no asset.
/// </summary>
public static class StickerCollection
{
    /// <summary>Disparado quando a colecao muda.</summary>
    public static event Action Changed;

    private static SaveData fallback;

    /// <summary>Quantidade de stickers ja conquistados no save atual.</summary>
    public static int OwnedCount => Data().ownedStickers.Count;

    private static SaveData Data()
    {
        SaveManager manager = SaveManager.Instance;
        if (manager != null)
        {
            SaveData data = manager.GetSaveData();
            if (data != null)
                return data;
        }
        return fallback ??= new SaveData();
    }

    private static void Persist()
        => SaveManager.Instance?.RequestSave();

    private static void Notify()
        => Changed?.Invoke();

    /// <summary>Notifica ouvintes (album e bolinhas de "novo") apos reset diario no SaveManager.</summary>
    public static void NotifyExternalChange()
        => Notify();

    public static bool IsOwned(StickerData sticker)
    {
        if (sticker == null)
            return false;
        string key = sticker.Key;
        return !string.IsNullOrEmpty(key) && Data().ownedStickers.Contains(key);
    }

    /// <summary>
    /// Raridade efetiva do sticker no save. Stickers antigos sem entrada
    /// continuam usando a raridade base do asset.
    /// </summary>
    public static StickerRarity EffectiveRarity(StickerData sticker)
    {
        if (sticker == null)
            return StickerRarity.Comum;

        string key = sticker.Key;
        if (string.IsNullOrEmpty(key))
            return sticker.EffectiveBaseRarity;

        int minTier = (int)sticker.EffectiveBaseRarity;
        List<StickerRaritySave> rarities = Data().stickerRarities ??=
            new List<StickerRaritySave>();
        for (int i = 0; i < rarities.Count; i++)
        {
            StickerRaritySave entry = rarities[i];
            if (entry != null && string.Equals(entry.key, key, StringComparison.Ordinal))
            {
                return (StickerRarity)Mathf.Clamp(entry.rarity, minTier, 2);
            }
        }
        return sticker.EffectiveBaseRarity;
    }

    private static void SaveRarity(string key, StickerRarity rarity)
    {
        List<StickerRaritySave> rarities = Data().stickerRarities ??=
            new List<StickerRaritySave>();
        for (int i = 0; i < rarities.Count; i++)
        {
            StickerRaritySave entry = rarities[i];
            if (entry != null && string.Equals(entry.key, key, StringComparison.Ordinal))
            {
                entry.rarity = (int)rarity;
                return;
            }
        }
        rarities.Add(new StickerRaritySave { key = key, rarity = (int)rarity });
    }

    /// <summary>
    /// Registra o sticker ganho no pacote e avisa o album. Se ja era dono,
    /// sobe a raridade (ou avisa que e Lendario repetido).
    /// </summary>
    public static StickerDuplicateResult Unlock(StickerData sticker)
    {
        if (sticker == null)
            return StickerDuplicateResult.NewSticker;

        string key = sticker.Key;
        if (string.IsNullOrEmpty(key))
            return StickerDuplicateResult.NewSticker;

        List<string> owned = Data().ownedStickers ??= new List<string>();
        if (!owned.Contains(key))
        {
            owned.Add(key);
            SaveRarity(key, sticker.EffectiveBaseRarity);
            Persist();
            Notify();
            return StickerDuplicateResult.NewSticker;
        }

        StickerRarity current = EffectiveRarity(sticker);
        if (current == StickerRarity.Comum)
        {
            SaveRarity(key, StickerRarity.Epico);
            Persist();
            Notify();
            return StickerDuplicateResult.UpgradedToEpico;
        }
        if (current == StickerRarity.Epico)
        {
            SaveRarity(key, StickerRarity.Lendario);
            Persist();
            Notify();
            return StickerDuplicateResult.UpgradedToLendario;
        }

        // Lendario repetido nao upa: o chamador credita 300 cliques.
        return StickerDuplicateResult.LegendaryDuplicate;
    }

    /// <summary>Zera todos os stickers do album (acao do botao apos confirmar).</summary>
    public static void ResetOwned()
    {
        List<string> owned = Data().ownedStickers ??= new List<string>();
        if (owned.Count > 0)
        {
            owned.Clear();
            Persist();
        }

        List<StickerRaritySave> rarities = Data().stickerRarities ??=
            new List<StickerRaritySave>();
        if (rarities.Count > 0)
        {
            rarities.Clear();
            Persist();
        }

        // Zera tambem os "vistos": ao ganhar de novo o sticker volta a ser novo.
        StickerUnseenTracker.ClearSeen();
        Notify();
    }
}

/// <summary>Resultado de abrir um sticker que ja estava na colecao.</summary>
public enum StickerDuplicateResult
{
    NewSticker,
    UpgradedToEpico,
    UpgradedToLendario,
    LegendaryDuplicate
}
