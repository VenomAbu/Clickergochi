using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Responsabilidade do comodo: o nivel da SUA sala e a barra de progresso.
/// Cada instancia cuida de um comodo (Quarto/Cozinha/Banheiro, detectado
/// pelo nome do painel na cena) e a barra mostra o progresso da gosma em
/// relacao ao custo do proximo nivel DAQUELA sala — a HUD puxa o valor da
/// sala atual no topo e pede o refresh de cada barra.
///
/// Measurements e baloes de dialogo -> MainHUDUGUIController.
/// Audio/mute -> MainHUDUGUIController.
/// Abertura dos paineis (Album/Shop/Food) -> VerticalNavegationController.
/// </summary>
public class RoomController : MonoBehaviour
{
    [Header("Level Bar")]
    [SerializeField] private Image levelBar;

    private RoomKind room;
    private bool roomResolved;

    // "Number LVL Text" do bloco RoomLvl deste painel (um por sala);
    // resolve no Awake e mostra o nivel DA sala.
    private TMP_Text levelNumberTMP;

    /// <summary>Sala dona deste controlador (pelo nome do painel na cena).</summary>
    public RoomKind Room
    {
        get
        {
            ResolveRoom();
            return room;
        }
    }

    /// <summary>Nivel atual da sala.</summary>
    public int Level => FurnitureManager.Instance.RoomLevel(Room);

    /// <summary>Custo do proximo nivel da sala. -1 se maximo.</summary>
    public float NextUpgradeCost => FurnitureManager.Instance.ComodoUpgradeCost(Room);

    private void Awake()
    {
        // "Number LVL Text" do bloco RoomLvl deste painel (um por sala).
        // GetComponentsInChildren percorre filhos inativos tambem.
        foreach (TMP_Text t in GetComponentsInChildren<TMP_Text>(true))
        {
            if (t.name == "Number LVL Text")
            {
                levelNumberTMP = t;
                break;
            }
        }
    }

    private void OnEnable()
    {
        RefreshLevelBar();
    }

    /// <summary>
    /// Reapreende a barra com o progresso da gosma em relacao ao custo do
    /// proximo nivel DESTA sala. Chamada pela HUD a cada pull (cliques e
    /// mudancas de estado): cada barra deixa de receber o valor global.
    /// </summary>
    public void RefreshLevelBar()
    {
        int level = Level;

        // "Number LVL Text" do painel da sala: mostra o nivel REAL do comodo.
        // Resolvido em Awake, mas re-resolve lazily (sala ainda pode estar
        // inativa quando a HUD faz o primeiro pull).
        if (levelNumberTMP == null)
        {
            foreach (TMP_Text t in GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.name == "Number LVL Text")
                {
                    levelNumberTMP = t;
                    break;
                }
            }
        }
        if (levelNumberTMP != null)
            levelNumberTMP.text = level.ToString();

        if (levelBar == null)
            return;

        FurnitureManager furniture = FurnitureManager.Instance;
        SlimeManager slime = SlimeManager.Instance;
        float cost = furniture.ComodoUpgradeCost(Room);

        levelBar.fillAmount = cost <= 0f || slime == null
            ? 1f
            : Mathf.Clamp01(slime.Goo / cost);
    }

    /// <summary>Buffs que esta sala da sozinha (0 se a sala estiver trancada).</summary>
    public RoomBuffs GetBuffs()
    {
        FurnitureManager furniture = FurnitureManager.Instance;
        return new RoomBuffs
        {
            gooPerSecond = furniture.RoomGooPerSecond(Room),
            clickBonusFraction = furniture.RoomWardrobeBonus(Room),
            critChance = furniture.RoomCritChance(Room)
        };
    }

    private void ResolveRoom()
    {
        if (roomResolved)
            return;

        roomResolved = true;
        room = HorizontalNavegationController.RoomKindFromName(gameObject.name)
            ?? RoomKind.Quarto;
    }
}

/// <summary>Buffs de uma sala (producao/bonus/critico) sem a soma global.</summary>
public struct RoomBuffs
{
    public float gooPerSecond;
    public float clickBonusFraction;
    public float critChance;
}
