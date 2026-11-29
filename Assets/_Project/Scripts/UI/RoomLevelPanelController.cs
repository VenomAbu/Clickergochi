using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Painel de evolucao dos comodos (RoomLvlUI). Os tres cards por sala ja
/// existem na cena (RoomLevelCardPrefab / (1) / (2) = Quarto, Banheiro,
/// Cozinha); este controlador os localiza em runtime, preenche nivel,
/// efeito e custo, e liga cada BuyBtt a compra com confirmacao
/// (PopUpConfirm, regra de toda compra). Sala trancada mostra o requisito
/// e o botao fica inerte. Criado em tempo de execucao pelo
/// VerticalNavegationController.OpenRoomLvlPanel (a cena so tem os cards).
/// </summary>
public class RoomLevelPanelController : MonoBehaviour
{
    // Ordem dos cards na cena (verificado na MainScene):
    // card0 "Bedroom" = Quarto, card1 "Bathroom" = Banheiro, card2 "Kitchen".
    private static readonly RoomKind[] CardRooms =
        { RoomKind.Quarto, RoomKind.Banheiro, RoomKind.Cozinha };

    private TMP_Text[] titleTMP = new TMP_Text[0];
    private TMP_Text[] descriptionTMP = new TMP_Text[0];
    private TMP_Text[] priceTMP = new TMP_Text[0];
    private Button[] buyButtons = new Button[0];

    private FurnitureManager furniture;
    private bool bound;

    private void Awake()
    {
        Bind();
    }

    private void OnEnable()
    {
        Bind();
        if (furniture != null)
            furniture.StateChanged += Refresh;
        HorizontalNavegationController.RoomChanged += HandleRoomChanged;
        Refresh();
    }

    private void OnDisable()
    {
        if (furniture != null)
            furniture.StateChanged -= Refresh;
        HorizontalNavegationController.RoomChanged -= HandleRoomChanged;
    }

    // =========================================
    // BINDING DOS CARDS DA CENA
    // =========================================

    private void Bind()
    {
        if (bound)
            return;

        furniture = FurnitureManager.Instance;

        // Cards na ordem da hierarquia (ja verificada na cena).
        var cardRoots = new System.Collections.Generic.List<Transform>();
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child.name.StartsWith("RoomLevelCardPrefab"))
                cardRoots.Add(child);
        }

        int count = CardRooms.Length;
        if (cardRoots.Count < count)
        {
            Debug.LogWarning(
                $"RoomLevelPanelController: esperava {count} cards, " +
                $"encontrou {cardRoots.Count}."
            );
            return;
        }

        titleTMP = new TMP_Text[count];
        descriptionTMP = new TMP_Text[count];
        priceTMP = new TMP_Text[count];
        buyButtons = new Button[count];

        for (int i = 0; i < count; i++)
        {
            Transform card = cardRoots[i];
            titleTMP[i] = FindTMP(card, "CardTittle");
            descriptionTMP[i] = FindTMP(card, "LevelUpDescriptionText");

            Transform buy = FindChild(card, "BuyBtt");
            if (buy != null)
            {
                buyButtons[i] = buy.GetComponent<Button>();
                priceTMP[i] = FindTMP(buy, "Text (TMP)");
            }

            if (buyButtons[i] != null)
            {
                RoomKind room = CardRooms[i];
                buyButtons[i].onClick.AddListener(() => OnBuyClicked(room));
            }
        }

        bound = true;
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

        SlimeManager slime = SlimeManager.Instance;

        for (int i = 0; i < CardRooms.Length; i++)
        {
            RoomKind room = CardRooms[i];
            int level = furniture.RoomLevel(room);

            if (titleTMP[i] != null)
                titleTMP[i].text =
                    $"{FurnitureManager.RoomName(room)} · Nv {level}";

            if (!furniture.IsRoomUnlocked(room))
            {
                RoomKind requiredRoom = furniture.UnlockRequirementRoom(room);
                int requiredLevel = furniture.UnlockRequirementLevel(room);

                if (descriptionTMP[i] != null)
                {
                    descriptionTMP[i].text =
                        $"Desbloqueia em " +
                        $"{FurnitureManager.RoomName(requiredRoom)} " +
                        $"Nv {requiredLevel}.";
                }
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
                    descriptionTMP[i].text = "Nível máximo do cômodo.";
                if (priceTMP[i] != null)
                    priceTMP[i].text = "Máximo";
                if (buyButtons[i] != null)
                    buyButtons[i].interactable = false;
                continue;
            }

            // Efeito do nivel do comodo (GDD: clique-base = nivel da sala)
            // e o aviso do reset por comodo na compra.
            if (descriptionTMP[i] != null)
            {
                descriptionTMP[i].text =
                    "+1 gosma por clique · moveis do cômodo reiniciam.";
            }
            if (priceTMP[i] != null)
                priceTMP[i].text = FurnitureShopUI.FormatCompact(cost);
            if (buyButtons[i] != null)
                buyButtons[i].interactable =
                    slime == null || slime.Goo >= cost;
        }
    }

    private void HandleRoomChanged(RoomKind room)
    {
        Refresh();
    }

    // =========================================
    // COMPRA DO NIVEL DO COMODO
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

        string name = FurnitureManager.RoomName(room);
        int next = furniture.RoomLevel(room) + 1;
        string message =
            $"Passar para o Nv {next} por {FurnitureShopUI.FormatGoo(cost)} " +
            $"gosma?\nOs moveis do {name} serão zerados.";

        PopupController popup = PopupController.Instance;
        if (popup != null)
        {
            popup.ShowConfirm($"Evoluir {name}?", message, "Evoluir",
                () => ExecuteUpgrade(room));
        }
        else
        {
            ExecuteUpgrade(room);
        }
    }

    private void ExecuteUpgrade(RoomKind room)
    {
        if (FurnitureManager.Instance.TryUpgradeComodo(room))
            GameAudioManager.Instance?.PlayPurchase();

        Refresh();
    }
}
