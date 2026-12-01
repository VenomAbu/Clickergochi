using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Painel de evolucao dos comodos (RoomLvlUI). Os tres cards por sala ja
/// existem na cena (RoomLevelCardPrefab / (1) / (2)); este controlador os
/// localiza em runtime, descobre a sala pelo titulo do card e preenche
/// titulo, descricao completa (o que aumenta, o que reseta, moveis/salas
/// desbloqueados e niveis de desbloqueio) e custo.
///
/// A compra e direta, sem popup: o card pisca em verde e solta particulas
/// de gosma, igual ao card de comida. Sala trancada mostra o requisito e o
/// botao fica inerte. Criado em tempo de execucao pelo
/// VerticalNavegationController.OpenRoomLvlPanel (a cena so tem os cards).
/// </summary>
public class RoomLevelPanelController : MonoBehaviour
{
    private TMP_Text[] titleTMP = new TMP_Text[0];
    private TMP_Text[] descriptionTMP = new TMP_Text[0];
    private TMP_Text[] priceTMP = new TMP_Text[0];
    private Button[] buyButtons = new Button[0];
    private Image[] cardImages = new Image[0];
    private Color[] cardDefaultColors = new Color[0];
    private RoomKind[] cardRooms = new RoomKind[0];

    private FurnitureManager furniture;
    private PurchaseFeedbackFX feedback;
    private bool bound;

    private void Awake()
    {
        Bind();
    }

    private void OnEnable()
    {
        Bind();
        furniture = FurnitureManager.Instance;
        if (furniture != null)
            furniture.StateChanged += Refresh;
        HorizontalNavegationController.RoomChanged += HandleRoomChanged;

        // Uma compra interrompida (painel fechado no meio do piscao) nao pode
        // deixar o card verde ao reabrir.
        RestoreCardColors();
        Refresh();
    }

    private void OnDisable()
    {
        if (furniture != null)
            furniture.StateChanged -= Refresh;
        HorizontalNavegationController.RoomChanged -= HandleRoomChanged;

        RestoreCardColors();
    }

    private void Update()
    {
        if (!bound)
            return;

        RefreshButtonStates();
    }

    // =========================================
    // BINDING DOS CARDS DA CENA
    // =========================================

    private void Bind()
    {
        if (bound)
            return;

        furniture = FurnitureManager.Instance;

        // Cards na ordem da hierarquia da cena.
        var cardRoots = new List<Transform>();
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child.name.StartsWith("RoomLevelCardPrefab"))
                cardRoots.Add(child);
        }

        int count = 3;
        if (cardRoots.Count < count)
        {
            Debug.LogWarning(
                $"RoomLevelPanelController: esperava {count} cards, " +
                $"encontrou {cardRoots.Count}."
            );
            return;
        }

        feedback = GetComponent<PurchaseFeedbackFX>();
        if (feedback == null)
            feedback = gameObject.AddComponent<PurchaseFeedbackFX>();

        titleTMP = new TMP_Text[count];
        descriptionTMP = new TMP_Text[count];
        priceTMP = new TMP_Text[count];
        buyButtons = new Button[count];
        cardImages = new Image[count];
        cardDefaultColors = new Color[count];
        cardRooms = new RoomKind[count];

        for (int i = 0; i < count; i++)
        {
            Transform card = cardRoots[i];
            titleTMP[i] = FindTMP(card, "CardTittle");
            descriptionTMP[i] = FindTMP(card, "LevelUpDescriptionText");

            // A sala e identificada pelo titulo original do card ("Bedroom",
            // "Bathroom", "Kitchen"). Nao confiar na ordem da hierarquia: ela
            // pode variar sem quebrar o vinculo com a sala certa.
            cardRooms[i] = RoomFromTitle(
                titleTMP[i] != null ? titleTMP[i].text : null);

            if (descriptionTMP[i] != null)
            {
                // A descricao concentra todas as informacoes do upgrade; o
                // auto-size garante leitura dentro da area do card.
                descriptionTMP[i].enableAutoSizing = true;
                descriptionTMP[i].fontSizeMin = 8f;
                descriptionTMP[i].fontSizeMax = 20f;
                descriptionTMP[i].textWrappingMode = TextWrappingModes.Normal;
            }

            cardImages[i] = card.GetComponent<Image>();
            cardDefaultColors[i] = cardImages[i] != null
                ? cardImages[i].color
                : Color.white;

            Transform buy = FindChild(card, "BuyBtt");
            if (buy != null)
            {
                buyButtons[i] = buy.GetComponent<Button>();
                priceTMP[i] = FindTMP(buy, "Text (TMP)");
            }

            if (buyButtons[i] != null)
            {
                RoomKind room = cardRooms[i];
                buyButtons[i].onClick.AddListener(() => OnBuyClicked(room));
            }
        }

        bound = true;
    }

    private static RoomKind RoomFromTitle(string title)
    {
        string value = string.IsNullOrEmpty(title)
            ? string.Empty
            : title.ToLowerInvariant();

        if (value.Contains("bath") || value.Contains("banh"))
            return RoomKind.Banheiro;
        if (value.Contains("kitchen") || value.Contains("cozinh"))
            return RoomKind.Cozinha;
        return RoomKind.Quarto;
    }

    private static Transform FindChild(Transform root, string childName)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == childName)
                return t;
        }
        return null;
    }

    private static TMP_Text FindTMP(Transform root, string childName)
    {
        Transform child = FindChild(root, childName);
        return child != null ? child.GetComponent<TMP_Text>() : null;
    }

    // =========================================
    // REFRESH (dados do FurnitureManager)
    // =========================================

    /// <summary>Reaproveitado como callback do FurnitureManager.StateChanged.</summary>
    public void Refresh()
    {
        if (!bound)
            Bind();
        if (!bound)
            return;

        furniture = FurnitureManager.Instance;
        if (furniture == null)
            return;

        SlimeManager slime = SlimeManager.Instance;

        for (int i = 0; i < cardRooms.Length; i++)
        {
            RoomKind room = cardRooms[i];
            int level = furniture.RoomLevel(room);

            if (titleTMP[i] != null)
                titleTMP[i].text = $"{FurnitureManager.RoomName(room)} - Nv {level}";

            // Sala ainda trancada: mostra o requisito e os moveis que virao.
            if (!furniture.IsRoomUnlocked(room))
            {
                if (descriptionTMP[i] != null)
                    descriptionTMP[i].text = BuildLockedDescription(room);

                if (priceTMP[i] != null)
                    priceTMP[i].text = "Bloqueado";
                if (buyButtons[i] != null)
                    buyButtons[i].interactable = false;
                continue;
            }

            float cost = furniture.ComodoUpgradeCost(room);

            if (cost < 0f)
            {
                if (descriptionTMP[i] != null)
                    descriptionTMP[i].text = BuildMaxDescription(room, level);
                if (priceTMP[i] != null)
                    priceTMP[i].text = "Máximo";
                if (buyButtons[i] != null)
                    buyButtons[i].interactable = false;
                continue;
            }

            if (descriptionTMP[i] != null)
                descriptionTMP[i].text = BuildRoomDescription(room, level);
            if (priceTMP[i] != null)
                priceTMP[i].text = FurnitureShopUI.FormatCompact(cost);
            if (buyButtons[i] != null)
                buyButtons[i].interactable =
                    slime == null || slime.Goo >= cost;
        }
    }

    /// <summary>
    /// Reavalia apenas o estado interactable dos botoes enquanto o painel esta
    /// aberto (ex.: gosma passiva da Cama atingindo o custo do upgrade).
    /// </summary>
    private void RefreshButtonStates()
    {
        if (furniture == null)
            furniture = FurnitureManager.Instance;
        if (furniture == null)
            return;

        SlimeManager slime = SlimeManager.Instance;
        for (int i = 0; i < cardRooms.Length; i++)
        {
            if (buyButtons[i] == null)
                continue;

            RoomKind room = cardRooms[i];
            if (!furniture.IsRoomUnlocked(room))
            {
                buyButtons[i].interactable = false;
                continue;
            }

            float cost = furniture.ComodoUpgradeCost(room);
            buyButtons[i].interactable =
                cost >= 0f && (slime == null || slime.Goo >= cost);
        }
    }

    /// <summary>
    /// Descricao completa do proximo nivel: o que aumenta, o que reseta, os
    /// niveis maximos liberados em cada movel e os moveis/salas desbloqueados.
    /// Evita glifos ausentes na fonte Matcha Style SDF.
    /// </summary>
    private string BuildRoomDescription(RoomKind room, int level)
    {
        int next = level + 1;
        var sb = new StringBuilder();

        float baseClick = SlimeManager.Instance != null
            ? SlimeManager.Instance.BaseGooPerClick
            : 1f;
        float stickerBonus = 1f + StickerManager.ClickBaseBonusFraction;
        double current = baseClick * level * stickerBonus;
        double upgraded = baseClick * next * stickerBonus;

        sb.Append("Clique-base: ")
            .Append(FurnitureShopUI.FormatCompact(current))
            .Append(" para ")
            .Append(FurnitureShopUI.FormatCompact(upgraded))
            .Append(" gosma");

        sb.Append("\nReset: ")
            .Append(FurnitureList(room, false))
            .Append(" voltam ao Nv 0");

        sb.Append("\nLimites: ")
            .Append(FurnitureLevelProgress(room, level, next));

        string unlockedNow = UnlocksAtLevel(room, level, next);
        if (!string.IsNullOrEmpty(unlockedNow))
        {
            sb.Append("\nDesbloqueia no Nv ").Append(next)
                .Append(": ").Append(unlockedNow);
        }

        string nextRoomHint = NextRoomUnlockHint(room, next);
        if (!string.IsNullOrEmpty(nextRoomHint))
            sb.Append('\n').Append(nextRoomHint);

        return sb.ToString();
    }

    private string BuildMaxDescription(RoomKind room, int level)
    {
        float baseClick = SlimeManager.Instance != null
            ? SlimeManager.Instance.BaseGooPerClick
            : 1f;
        double current = baseClick * level
            * (1f + StickerManager.ClickBaseBonusFraction);

        return $"Máximo (Nv {level})\n" +
               $"Clique-base: {FurnitureShopUI.FormatCompact(current)} gosma\n" +
               $"Limites: {FurnitureLevelProgress(room, level, level)}";
    }

    private string BuildLockedDescription(RoomKind room)
    {
        RoomKind requiredRoom = furniture.UnlockRequirementRoom(room);
        int requiredLevel = furniture.UnlockRequirementLevel(room);

        var sb = new StringBuilder();
        sb.Append("Desbloqueia com ")
            .Append(FurnitureManager.RoomName(requiredRoom))
            .Append(" Nv ").Append(requiredLevel).Append('.');
        sb.Append("\nMóveis: ").Append(FurnitureList(room, true));

        string nextRoomHint = NextRoomUnlockHint(room, 1);
        if (!string.IsNullOrEmpty(nextRoomHint))
            sb.Append('\n').Append(nextRoomHint);

        return sb.ToString();
    }

    /// <summary>
    /// Para cada movel da sala, mostra os niveis maximos liberados ao evoluir
    /// do nivel atual para o proximo (ou em qual nivel da sala ele libera).
    /// </summary>
    private string FurnitureLevelProgress(RoomKind room, int currentLevel, int nextLevel)
    {
        var parts = new List<string>();
        foreach (FurnitureKind kind in System.Enum.GetValues(typeof(FurnitureKind)))
        {
            if (FurnitureManager.RoomOf(kind) != room)
                continue;

            string name = FurnitureShopUI.FurnitureName(kind);
            int curMax = furniture.FurnitureMaxLevelAt(kind, currentLevel);
            int nextMax = furniture.FurnitureMaxLevelAt(kind, nextLevel);

            if (nextMax <= 0)
            {
                parts.Add($"{name} (Nv {furniture.UnlockLevel(kind)})");
            }
            else if (nextMax > curMax)
            {
                int gain = nextMax - curMax;
                parts.Add(curMax == 0
                    ? $"{name} até Nv {nextMax}"
                    : $"{name} até Nv {nextMax} (+{gain})");
            }
            else
            {
                parts.Add($"{name} Nv {nextMax}");
            }
        }
        return string.Join(", ", parts);
    }

    /// <summary>Indica qual comodo futuro esta sala libera (quando ainda trancado).</summary>
    private string NextRoomUnlockHint(RoomKind room, int nextLevel)
    {
        if (room == RoomKind.Quarto)
        {
            int req = furniture.UnlockRequirementLevel(RoomKind.Cozinha);
            if (req > nextLevel)
                return $"Libera {FurnitureManager.RoomName(RoomKind.Cozinha)} no Nv {req}";
        }

        if (room == RoomKind.Cozinha)
        {
            int req = furniture.UnlockRequirementLevel(RoomKind.Banheiro);
            if (req > nextLevel)
                return $"Libera {FurnitureManager.RoomName(RoomKind.Banheiro)} no Nv {req}";
        }

        return string.Empty;
    }

    /// <summary>Moveis da sala, opcionalmente com o nivel de desbloqueio.</summary>
    private string FurnitureList(RoomKind room, bool withUnlockLevel)
    {
        var parts = new List<string>();
        foreach (FurnitureKind kind in System.Enum.GetValues(typeof(FurnitureKind)))
        {
            if (FurnitureManager.RoomOf(kind) != room)
                continue;

            string name = FurnitureShopUI.FurnitureName(kind);
            parts.Add(withUnlockLevel
                ? $"{name} Lv.{furniture.UnlockLevel(kind)}"
                : name);
        }
        return JoinWithE(parts);
    }

    /// <summary>Moveis (e salas) que sao liberados exatamente no proximo nivel.</summary>
    private string UnlocksAtLevel(RoomKind room, int currentLevel, int nextLevel)
    {
        var parts = new List<string>();

        foreach (FurnitureKind kind in System.Enum.GetValues(typeof(FurnitureKind)))
        {
            if (FurnitureManager.RoomOf(kind) == room &&
                furniture.UnlockLevel(kind) == nextLevel)
            {
                parts.Add(FurnitureShopUI.FurnitureName(kind));
            }
        }

        if (room == RoomKind.Quarto &&
            currentLevel < furniture.UnlockRequirementLevel(RoomKind.Cozinha) &&
            furniture.UnlockRequirementLevel(RoomKind.Cozinha) == nextLevel)
        {
            parts.Add(FurnitureManager.RoomName(RoomKind.Cozinha));
        }

        if (room == RoomKind.Cozinha &&
            currentLevel < furniture.UnlockRequirementLevel(RoomKind.Banheiro) &&
            furniture.UnlockRequirementLevel(RoomKind.Banheiro) == nextLevel)
        {
            parts.Add(FurnitureManager.RoomName(RoomKind.Banheiro));
        }

        return JoinWithE(parts);
    }

    private static string JoinWithE(List<string> parts)
    {
        if (parts.Count == 0)
            return string.Empty;
        if (parts.Count == 1)
            return parts[0];
        if (parts.Count == 2)
            return $"{parts[0]} e {parts[1]}";

        return string.Join(", ", parts.GetRange(0, parts.Count - 1)) +
               $" e {parts[parts.Count - 1]}";
    }

    private void HandleRoomChanged(RoomKind room)
    {
        Refresh();
    }

    // =========================================
    // COMPRA DIRETA (sem popup)
    // =========================================

    private void OnBuyClicked(RoomKind room)
    {
        if (furniture == null)
            return;

        float cost = furniture.ComodoUpgradeCost(room);
        if (cost < 0f || !furniture.IsRoomUnlocked(room))
        {
            Refresh();
            return;
        }

        if (!furniture.TryUpgradeComodo(room))
        {
            GameAudioManager.Instance?.PlayClose();
            Refresh();
            return;
        }

        GameAudioManager.Instance?.PlayPurchase();
        PlayPurchaseFeedback(room);
        Refresh();
    }

    private void PlayPurchaseFeedback(RoomKind room)
    {
        if (feedback == null)
            return;

        int index = IndexOf(room);
        if (index < 0)
            return;

        Transform source = buyButtons[index] != null
            ? buyButtons[index].transform
            : transform;

        feedback.Play(
            cardImages[index],
            cardDefaultColors[index],
            source);
    }

    private int IndexOf(RoomKind room)
    {
        for (int i = 0; i < cardRooms.Length; i++)
        {
            if (cardRooms[i] == room)
                return i;
        }
        return -1;
    }

    private void RestoreCardColors()
    {
        feedback?.RestoreCardColor();

        for (int i = 0; i < cardImages.Length; i++)
        {
            if (cardImages[i] != null)
                cardImages[i].color = cardDefaultColors[i];
        }
    }
}
