using System;
using System.Collections.Generic;

[Serializable]
public class SaveData
{
    public int clickCount;
    public int objectLevel;

    // lastSaveTime e mantido para compatibilidade/visualizacao.
    // As datas com fuso/UTC sao usadas para calcular o tempo de forma confiavel.
    public string lastSaveTime;
    public string lastSaveUtc;
    public string lastCareDecayUtc;

    // Sistemas do slime (Fase 1-2). Saves antigos sem esses campos
    // carregam 0 e as barras sao refeitas jogando.
    public float goo;
    public float hunger;
    public float fun;
    public float hygiene;
    public string euphoriaEndUtc;

    // Progressao por comodo (GDD): cada sala tem nivel proprio. O Quarto
    // nasce no Lv.1; a Cozinha destranca no Quarto Lv.30 e o Banheiro na
    // Cozinha Lv.30 (regra derivada dos niveis — saves antigos ja com o
    // nivel atingido destrancam sozinhos ao carregar). Os moveis da sala
    // resetam quando AQUELA sala sobe de nivel.
    public int quartoLevel;
    public int cozinhaLevel;
    public int banheiroLevel;

    // LEGADO: saves antigos gravavam o nivel do Quarto aqui. Migrado para
    // quartoLevel no Normalize() e mantido em sincronia apenas para
    // leitura de JSON antigo — nenhum codigo novo escreve nele.
    public int comodoLevel;
    public int bedLevel;
    public int wardrobeLevel;
    public int dresserLevel;

    // Banheiro / Room (1) e Cozinha / Room (2). Niveis independentes, no
    // mesmo ordinal dos FurnitureKind (3..8). Saves antigos nao tem o campo.
    public int vasoLevel;
    public int banheiraLevel;
    public int piaLevel;
    public int geladeiraLevel;
    public int microondasLevel;
    public int mesaLevel;

    // Ultima vez em que a producao da Cama foi liquidada (loop rodando ou
    // fixado ao ir para segundo plano). E a base do credito de gosma
    // offline em UTC — no Android/iOS o Update() para ao suspender.
    public string lastAfkUtc;

    // Buffs temporarios de comida (Pizza/Omelete/Macarrao). kind guarda o
    // FoodEffectKind; os buffs de comidas diferentes acumulam entre si e
    // expiram pelo relogio de parede (valiam mesmo com o jogo fechado).
    public List<ActiveFoodBuff> foodBuffs;

    // Descontos de comida (Sanduiche/Milk-shake): apenas UM vale por
    // aprimoramento — mantem o maior desconto comprado e e consumido na
    // compra bem-sucedida. *Tier guarda o indice da raridade ativa (-1 = nenhum).
    public float nextFurnitureDiscount;
    public float nextComodoDiscount;
    public int furnitureDiscountTier;
    public int comodoDiscountTier;

    // Panquecas: +stickers no proximo pacote de stickers.
    public int pendingStickerPackBonus;
    public int stickerPackBonusTier;

    // Skin equipada em cada movel (index na lista de skins do
    // FurnitureData; 0 = padrao). Saves antigos nao tem o campo e abrem
    // com o sprite original, sem desbloqueios automaticos.
    public int[] furnitureSkinIndex;

    // Ids das skins de moveis compradas (FurnitureSkinData.skinId).
    // O padrao (index0) nunca entra: e sempre livre.
    public List<string> ownedSkins;

    // Ids das skins de slime compradas (SlimeSkinData.skinId). O padrao
    // (preco 0) nunca entra: e sempre livre. Saves antigos nao tem o
    // campo e abrem com o slime padrao, sem desbloqueios automaticos.
    public List<string> ownedSlimeSkins;

    // Skin de slime equipada (SlimeSkinData.skinId); vazio = padrao.
    public string slimeSkinId;

    // Album de stickers: ids conquistados ao abrir pacotes. O botao do album
    // apaga esta lista apos confirmacao no PopUpConfirmTV.
    public List<string> ownedStickers;

    // Ids dos stickers cujo card ja foi aberto no album. Usado pelas bolinhas
    // vermelhas de "novo" no card e no AlbumBtt da HUD.
    public List<string> seenStickers;

    // Raridade atual de cada sticker do album. O sticker repetido sobe de
    // tier (Comum -> Epico -> Lendario); Lendario repetido vira gosma.
    public List<StickerRaritySave> stickerRarities;

    // Ciclo diario (vira as 07:00 local) em que os stickers foram resetados
    // pela ultima vez. Quando o relogio passa das 07:00 de um novo dia, todos
    // os stickers conquistados sao limpos automaticamente.
    public string stickerResetDay;

    // Recompensas por anuncio no ciclo diario (vira as 07:00 local):
    // 1º Euforia em dobro, 2º Golden Pack, 3º/4º Pacote Comum e,
    // a partir do 5º, gosma equivalente a 300 cliques.
    public string adRewardDay;
    public int adRewardWatchedCount;

    // Bonus do 1º anuncio: while ativo, multiplica por 2 o multiplicador da
    // Euforia (x2 -> x4). E consumido quando a euforia termina.
    public bool adEuphoriaBoostActive;

    public SaveData()
    {
        clickCount = 0;
        objectLevel = 1;
        lastSaveTime = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
        lastSaveUtc = "";
        lastCareDecayUtc = "";
        goo = 0f;
        hunger = 0.5f;
        fun = 0.5f;
        hygiene = 0.5f;
        euphoriaEndUtc = "";
        quartoLevel = 1;
        cozinhaLevel = 1;
        banheiroLevel = 1;
        comodoLevel = 1;
        bedLevel = 0;
        wardrobeLevel = 0;
        dresserLevel = 0;
        vasoLevel = 0;
        banheiraLevel = 0;
        piaLevel = 0;
        geladeiraLevel = 0;
        microondasLevel = 0;
        mesaLevel = 0;
        lastAfkUtc = "";
        foodBuffs = new List<ActiveFoodBuff>();
        nextFurnitureDiscount = 0f;
        nextComodoDiscount = 0f;
        furnitureDiscountTier = -1;
        comodoDiscountTier = -1;
        pendingStickerPackBonus = 0;
        stickerPackBonusTier = -1;
        furnitureSkinIndex = Array.Empty<int>();
        ownedSkins = new List<string>();
        ownedSlimeSkins = new List<string>();
        slimeSkinId = "";
        ownedStickers = new List<string>();
        seenStickers = new List<string>();
        stickerRarities = new List<StickerRaritySave>();
        stickerResetDay = "";
        adRewardDay = "";
        adRewardWatchedCount = 0;
        adEuphoriaBoostActive = false;
    }

    /// <summary>
    /// Corrige valores invalidos vindos de saves antigos ou editados a mao.
    /// O JsonUtility nao roda o construtor ao carregar campos ausentes, entao
    /// os niveis podem vir 0 e precisam ser normalizados para 1. Migra tambem
    /// o nivel legado do Quarto (comodoLevel) para quartoLevel.
    /// </summary>
    public void Normalize()
    {
        // Migracao do save legado: o nivel do Quarto vivia em comodoLevel.
        if (quartoLevel < 1)
            quartoLevel = comodoLevel;
        quartoLevel = Math.Max(1, quartoLevel);
        cozinhaLevel = Math.Max(1, cozinhaLevel);
        banheiroLevel = Math.Max(1, banheiroLevel);
        comodoLevel = quartoLevel;
        bedLevel = Math.Max(0, bedLevel);
        wardrobeLevel = Math.Max(0, wardrobeLevel);
        dresserLevel = Math.Max(0, dresserLevel);
        vasoLevel = Math.Max(0, vasoLevel);
        banheiraLevel = Math.Max(0, banheiraLevel);
        piaLevel = Math.Max(0, piaLevel);
        geladeiraLevel = Math.Max(0, geladeiraLevel);
        microondasLevel = Math.Max(0, microondasLevel);
        mesaLevel = Math.Max(0, mesaLevel);
        goo = Math.Max(0f, goo);
        // Campos string ausentes em saves antigos vem null (o JsonUtility
        // nao roda o construtor).
        if (lastAfkUtc == null)
            lastAfkUtc = "";
        if (foodBuffs == null)
            foodBuffs = new List<ActiveFoodBuff>();
        nextFurnitureDiscount = Math.Min(1f, Math.Max(0f, nextFurnitureDiscount));
        nextComodoDiscount = Math.Min(1f, Math.Max(0f, nextComodoDiscount));
        if (nextFurnitureDiscount <= 0f)
            furnitureDiscountTier = -1;
        if (nextComodoDiscount <= 0f)
            comodoDiscountTier = -1;
        pendingStickerPackBonus = Math.Max(0, pendingStickerPackBonus);
        if (pendingStickerPackBonus <= 0)
            stickerPackBonusTier = -1;
        if (furnitureSkinIndex == null)
            furnitureSkinIndex = Array.Empty<int>();
        else
        {
            for (int i = 0; i < furnitureSkinIndex.Length; i++)
                furnitureSkinIndex[i] = Math.Max(0, furnitureSkinIndex[i]);
        }
        if (ownedSkins == null)
            ownedSkins = new List<string>();
        else
        {
            // Remove ids nulos/duplicados vindos de save editado a mao.
            for (int i = ownedSkins.Count - 1; i >= 0; i--)
            {
                if (string.IsNullOrEmpty(ownedSkins[i]) ||
                    ownedSkins.IndexOf(ownedSkins[i]) != i)
                    ownedSkins.RemoveAt(i);
            }
        }
        if (slimeSkinId == null)
            slimeSkinId = "";
        if (ownedSlimeSkins == null)
            ownedSlimeSkins = new List<string>();
        else
        {
            for (int i = ownedSlimeSkins.Count - 1; i >= 0; i--)
            {
                if (string.IsNullOrEmpty(ownedSlimeSkins[i]) ||
                    ownedSlimeSkins.IndexOf(ownedSlimeSkins[i]) != i)
                    ownedSlimeSkins.RemoveAt(i);
            }
        }
        if (ownedStickers == null)
            ownedStickers = new List<string>();
        else
        {
            for (int i = ownedStickers.Count - 1; i >= 0; i--)
            {
                if (string.IsNullOrEmpty(ownedStickers[i]) ||
                    ownedStickers.IndexOf(ownedStickers[i]) != i)
                    ownedStickers.RemoveAt(i);
            }
        }
        if (seenStickers == null)
            seenStickers = new List<string>();
        else
        {
            for (int i = seenStickers.Count - 1; i >= 0; i--)
            {
                if (string.IsNullOrEmpty(seenStickers[i]) ||
                    seenStickers.IndexOf(seenStickers[i]) != i)
                    seenStickers.RemoveAt(i);
            }
        }
        if (stickerRarities == null)
            stickerRarities = new List<StickerRaritySave>();
        else
        {
            for (int i = stickerRarities.Count - 1; i >= 0; i--)
            {
                StickerRaritySave entry = stickerRarities[i];
                if (entry == null || string.IsNullOrEmpty(entry.key) ||
                    stickerRarities.FindIndex(e => e != null && e.key == entry.key) != i)
                {
                    stickerRarities.RemoveAt(i);
                    continue;
                }
                entry.rarity = Math.Max(0, Math.Min(2, entry.rarity));
            }
        }
        if (stickerResetDay == null)
            stickerResetDay = "";
        if (adRewardDay == null)
            adRewardDay = "";
        adRewardWatchedCount = Math.Max(0, adRewardWatchedCount);
    }
}

/// <summary>Raridade persistida por sticker (chave estavel do StickerData).</summary>
[Serializable]
public class StickerRaritySave
{
    public string key;
    public int rarity;
}

/// <summary>Buff temporario de comida ativo (expira por relogio UTC).</summary>
[Serializable]
public class ActiveFoodBuff
{
    public int kind;
    public float amount;
    public string endUtc;
    public int tierIndex;
}
