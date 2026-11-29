
using UnityEngine;

public class VerticalNavegationController : MonoBehaviour
{
    [Header("Horizontal Navigation")]
    [SerializeField] private HorizontalNavegationController horizontalNavigation;

    /// <summary>
    /// Sala horizontal ativa no instante em que o primeiro painel vertical
    /// abriu. O BackBtt restaura exatamente esta sala, mesmo que a navegacao
    /// horizontal tenha mudado enquanto o painel estava aberto.
    /// </summary>
    private GameObject horizontalPanelBeforeVertical;

    [Header("Vertical Panels")]
    [SerializeField] private GameObject[] verticalPanels;

    [Header("HUD Panels")]
    [Tooltip("Painéis abertos pelos botões do HUD. Centralizados aqui porque este controlador decide o que abre.")]
    [SerializeField] private GameObject albumPanel;
    [SerializeField] private GameObject shopPanel;
    [SerializeField] private GameObject foodPanel;
    [Header("Shop Sub Panels")]
    [SerializeField] private GameObject slimeSkinPanel;
    [SerializeField] private GameObject packPanel;
    [SerializeField] private GameObject furnitureSkinPanel;
    [SerializeField] private GameObject roomLvlPanel;

    [Header("Transitions")]
    [SerializeField] private UITransitionController transitionController;

    private void Awake()
    {
        CloseAllPanels();
    }

    /// <summary>Algum comodo vertical (Album/Shop/Food/Skins) esta aberto?</summary>
    public bool IsAnyPanelOpen
    {
        get
        {
            if (verticalPanels == null)
                return false;

            foreach (GameObject panel in verticalPanels)
            {
                if (panel != null && panel.activeInHierarchy)
                    return true;
            }
            return false;
        }
    }

    // =========================================
    // OPEN PANEL
    // =========================================

    public void OpenPanel(GameObject panel)
    {
        if (panel == null)
            return;

        // Guarda a sala horizontal onde o jogador estava antes de entrar no
        // painel vertical. So captura na primeira abertura, para que trocas
        // entre paineis verticais nao percam a sala de origem.
        if (horizontalPanelBeforeVertical == null &&
            !IsAnyPanelOpen &&
            horizontalNavigation != null)
        {
            horizontalPanelBeforeVertical = horizontalNavigation.GetCurrentPanel();
        }

        // Musica fica de fora enquanto qualquer ambiente vertical estiver aberto.
        GameAudioManager.Instance?.SetMusicSuppressed(true);

        // Reinicia os efeitos das telas ao abri-las (AlbumUI e SlimeSkinUI).
        AlbumEffectsController.NotifyPanelOpened(panel);
        SlimeSkinEffectsController.NotifyPanelOpened(panel);

        if (transitionController != null)
        {
            transitionController.OpenVerticalPanel(
                panel,
                verticalPanels
            );

            return;
        }

        // Fallback caso o controlador de transi��es n�o esteja configurado.
        CloseAllPanels();
        panel.SetActive(true);
    }

    // =========================================
    // HUD PANEL BUTTONS
    // =========================================

    public void OpenAlbum()
    {
        OpenPanel(albumPanel);
    }

    public void OpenShop()
    {
        OpenPanel(shopPanel);
    }

    public void OpenFood()
    {
        OpenPanel(foodPanel);
    }

    public void OpenSlimeSkinPanel()
    {
        OpenPanel(slimeSkinPanel);
    }

    public void OpenPackPanel()
    {
        OpenPanel(packPanel);
    }

    public void OpenFurnitureSkinPanel()
    {
        OpenPanel(furnitureSkinPanel);
    }

    public void OpenRoomLvlPanel()
    {
        // O controlador dos cards nao existe na cena (so ha os cards);
        // criado em runtime para nada depender de wiring manual no editor.
        if (roomLvlPanel != null &&
            roomLvlPanel.GetComponent<RoomLevelPanelController>() == null)
        {
            roomLvlPanel.AddComponent<RoomLevelPanelController>();
        }

        OpenPanel(roomLvlPanel);
    }

    // =========================================
    // CLOSE ALL PANELS
    // =========================================

    public void CloseAllPanels()
    {
        if (verticalPanels == null)
            return;

        foreach (GameObject panel in verticalPanels)
        {
            if (panel != null)
                panel.SetActive(false);
        }
    }

    // =========================================
    // BACK TO HORIZONTAL PANEL
    // =========================================

    public void BackBtt()
    {
        // Voltou para uma sala horizontal: libera a musica novamente.
        GameAudioManager.Instance?.SetMusicSuppressed(false);

        // Restaura a sala que estava ativa antes da entrada no vertical.
        if (horizontalPanelBeforeVertical != null && horizontalNavigation != null)
            horizontalNavigation.SetCurrentPanel(horizontalPanelBeforeVertical);
        horizontalPanelBeforeVertical = null;

        if (transitionController != null)
        {
            transitionController.ReturnToHorizontal(verticalPanels);
            return;
        }

        CloseAllPanels();

        if (horizontalNavigation == null)
        {
            Debug.LogWarning(
                "VerticalNavegationController: HorizontalNavigation n�o configurado."
            );

            return;
        }

        GameObject currentHorizontalPanel = horizontalNavigation.GetCurrentPanel();

        if (currentHorizontalPanel != null)
            currentHorizontalPanel.SetActive(true);
    }

    /// <summary>
    /// Fecha o painel vertical e volta para uma sala horizontal especifica.
    /// Usado pelo AD_Btt apos o anuncio, para nao ficar no PackUI.
    /// </summary>
    public void ReturnToRoom(GameObject roomPanel)
    {
        if (roomPanel != null && horizontalNavigation != null)
        {
            horizontalNavigation.SetCurrentPanel(roomPanel);
            horizontalPanelBeforeVertical = roomPanel;
        }

        BackBtt();
    }

    // =========================================
    // BACK TO SHOP
    // =========================================

    public void BackBttToShop()
    {
        if (shopPanel != null)
        {
            OpenPanel(shopPanel);
        }
        else
        {
            Debug.LogWarning(
                "VerticalNavegationController: ShopPanel n�o configurado."
            );
        }
    }
}
