using System;
using UnityEngine;

public enum FurnitureKind
{
    Bed,
    Wardrobe,
    Dresser,
    // Banheiro / Room (1)
    Vaso,
    Banheira,
    Pia,
    // Cozinha / Room (2)
    Geladeira,
    Microondas,
    Mesa
}

/// <summary>
/// Comodos do jogo. A ordem dos membros casa com a ordem de
/// HorizontalNavegationController.navigationPanels na MainScene:
/// [0] Room (Quarto), [1] Room (Cozinha), [2] Room (Banheiro).
/// </summary>
public enum RoomKind
{
    Quarto,
    Cozinha,
    Banheiro
}

/// <summary>
/// Progressao de Comodos e Moveis conforme o GDD:
/// - Cada comodo (Quarto/Cozinha/Banheiro) tem nivel proprio e evolui
///   custando Gosma (1000 * 2^(alvo-2)). O Quarto nasce liberado; a
///   Cozinha destranca no Quarto Lv.30 e o Banheiro na Cozinha Lv.30.
/// - A Cama desbloqueia no Quarto Lv.2, o Guarda-roupas no Lv.5 e a Comoda
///   no Lv.10 — os demais moveis seguem a mesma tabela no nivel DA SALA.
/// - A cada nivel de um comodo, apenas os moveis DAQUELA comodo resetam
///   para 0; em troca o nivel maximo de cada movel desbloqueado sobe +5
///   (teto 100).
/// - Custo do movel: Teto(base * 1.40^(nivel-1)); bases 5 / 42 / 1185.
/// - Efeitos: moveis de gosma/s (Cama/Vaso/Geladeira) e bonus de clique
///   (Guarda-roupas/Banheira/Microondas) e critico (Comoda/Pia/Mesa) somam
///   entre salas destrancadas; moveis de sala trancada valem 0.
/// - A Cama produz com o jogo aberto e liquida o tempo com o app fechado
///   ao voltar, via relogio AFK em UTC (teto/eficiencia no Inspector).
/// </summary>
public class FurnitureManager : MonoBehaviour
{
    private static FurnitureManager _instance;

    /// <summary>
    /// Instancia unica. Se a cena nao tiver o componente, cria um GameObject
    /// em runtime para que nenhum sistema dependa de uma referencia manual.
    /// </summary>
    public static FurnitureManager Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindFirstObjectByType<FurnitureManager>();
            if (_instance == null)
            {
                var go = new GameObject("FurnitureManager");
                _instance = go.AddComponent<FurnitureManager>();
            }
            return _instance;
        }
    }

    [Header("Comodo")]
    [Tooltip("Nivel inicial do comodo em saves novos. Antigos iniciam em 1.")]
    [SerializeField, Min(1)] private int startComodoLevel = 1;
    [Tooltip("Nivel maximo de cada comodo (GDD usa tabelas ate o Lv.100).")]
    [SerializeField, Min(1)] private int maxComodoLevel = 100;
    [Tooltip("Custo do avanco para o Comodo Lv.2. Custo = base * 2^(alvo-2).")]
    [SerializeField, Min(1f)] private float comodoBaseCost = 1000f;
    [Tooltip("Nivel do Quarto que destranca a Cozinha (GDD: novo comodo no Lv.30).")]
    [SerializeField, Min(1)] private int cozinhaUnlockLevel = 30;
    [Tooltip("Nivel da Cozinha que destranca o Banheiro (GDD: novo comodo no Lv.30).")]
    [SerializeField, Min(1)] private int banheiroUnlockLevel = 30;

    [Header("Moveis")]
    [Tooltip("Nivel maximo de cada movel (GDD: teto 100).")]
    [SerializeField, Min(1)] private int furnitureLevelCap = 100;
    [Tooltip("Quanto o nivel maximo de cada movel sobe por nivel do comodo.")]
    [SerializeField, Min(1)] private int maxLevelGainPerComodo = 5;

    [Header("Efeitos")]
    [Tooltip("Multiplicador do clique critico sobre o valor do clique normal (padrao 5x).")]
    [SerializeField, Min(1f)] private float critMultiplier = 5f;

    [Header("Producao da Cama (com o jogo aberto)")]
    [Tooltip("Intervalo de credito da producao da Cama.")]
    [SerializeField, Min(0.1f)] private float bedTickSeconds = 1f;
    [Tooltip("Pedir gravacao do save a cada N segundos de producao da Cama.")]
    [SerializeField, Min(1f)] private float passiveSaveIntervalSeconds = 10f;

    [Header("Producao Offline (app fechado / segundo plano)")]
    [Tooltip("Horas maximas de producao creditadas por retorno. 0 = sem teto.")]
    [SerializeField, Min(0f)] private float maxOfflineHours = 8f;
    [Tooltip("Fracao da producao offline creditada (1 = 100%, fiel ao GDD).")]
    [SerializeField, Range(0f, 1f)] private float offlineEfficiency = 1f;

    private SaveManager subscribedSaveManager;
    private float bedAccumulator;
    private float bedSecondsSinceSave;

    /// <summary>Disparado quando nivel do comodo/niveis dos moveis mudam.</summary>
    public event Action StateChanged;

    // Um par por FurnitureKind; nunca reordenar os tres primeiros (save usa o ordinal).
    private static readonly int[] UnlockLevels =
        { 2, 5, 10, 2, 5, 10, 2, 5, 10 };
    private static readonly float[] BaseCosts =
        { 5f, 42f, 1185f, 5f, 42f, 1185f, 5f, 42f, 1185f };

    // Um por RoomKind (ordinal Quarto/Cozinha/Banheiro): o movel que produz
    // gosma/s, o que da bonus de clique e o de critico daquela sala.
    private static readonly FurnitureKind[] RoomGooKinds =
        { FurnitureKind.Bed, FurnitureKind.Geladeira, FurnitureKind.Vaso };
    private static readonly FurnitureKind[] RoomClickKinds =
        { FurnitureKind.Wardrobe, FurnitureKind.Microondas, FurnitureKind.Banheira };
    private static readonly FurnitureKind[] RoomCritKinds =
        { FurnitureKind.Dresser, FurnitureKind.Mesa, FurnitureKind.Pia };

    public int DefaultMaxComodoLevel => maxComodoLevel;
    public float DefaultComodoBaseCost => comodoBaseCost;
    public int DefaultCozinhaUnlockLevel => cozinhaUnlockLevel;
    public int DefaultBanheiroUnlockLevel => banheiroUnlockLevel;
    public int DefaultFurnitureLevelCap => furnitureLevelCap;
    public int DefaultMaxLevelGainPerComodo => maxLevelGainPerComodo;
    public float DefaultCritMultiplier => critMultiplier;

    public int MaxComodoLevel => MaxRoomLevel(RoomKind.Quarto);
    public int FurnitureLevelCap => furnitureLevelCap;
    public int MaxLevelGainPerComodo => maxLevelGainPerComodo;
    public float CritMultiplier =>
        GameBalanceRuntime.HasOverride && GameBalanceRuntime.Global != null
            ? Mathf.Max(1f, GameBalanceRuntime.Global.critMultiplier)
            : critMultiplier;

    public void NotifyBalanceChanged() => StateChanged?.Invoke();

    public int MaxRoomLevel(RoomKind room)
    {
        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetRoom(room, out RoomBalanceEntry entry))
            return Mathf.Max(1, entry.maxLevel);
        return maxComodoLevel;
    }

    public int FurnitureLevelCapFor(FurnitureKind kind)
    {
        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetFurniture(kind, out FurnitureBalanceEntry entry))
            return Mathf.Max(1, entry.levelCap);
        return furnitureLevelCap;
    }

    /// <summary>Clique-base produzido pela sala no nivel dado (suporta Formula e Manual).</summary>
    public float RoomBaseClick(RoomKind room, int level)
    {
        int lv = Mathf.Max(1, level);
        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetRoom(room, out RoomBalanceEntry entry))
        {
            if (entry.useManualTable &&
                GameBalanceRuntime.TryFindManualLevel(entry.manualLevels, lv, out ManualLevelEntry manual))
                return Mathf.Max(0f, (float)manual.value);
            return Mathf.Max(0f, entry.baseClickPerLevel) * lv;
        }

        float baseClick = SlimeManager.Instance != null
            ? SlimeManager.Instance.BaseGooPerClick
            : 1f;
        return baseClick * lv;
    }

    public float RoomBaseClick(RoomKind room) => RoomBaseClick(room, RoomLevel(room));

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
    }

    private void OnEnable()
    {
        SubscribeToSystems();
        // Garante o default do Quarto mesmo antes do primeiro acesso.
        SaveData data = Save();
        if (data != null && data.quartoLevel < 1)
        {
            data.quartoLevel = Mathf.Max(1, startComodoLevel);
            data.comodoLevel = data.quartoLevel;
            SaveManager.Instance?.RequestSave();
        }
    }

    private void OnDisable()
    {
        UnsubscribeFromSystems();
    }

    private void Start()
    {
        // Primeira carga concluida: liquida o tempo com o jogo fechado.
        ApplyOfflineProduction();
    }

    private void OnApplicationPause(bool paused)
    {
        // Ciclo de vida mobile (Android/iOS): o SO pode suspender ou matar o
        // app sem outro aviso. Ida: fixa o relogio AFK e grava o par
        // (gosma + timestamp) na hora. Volta: credita o tempo ausente.
        if (paused)
        {
            FlushPendingProduction();
            SaveManager.Instance?.Save();
        }
        else
        {
            ApplyOfflineProduction();
        }
    }

    private void OnApplicationQuit()
    {
        // Seguranca extra para saida limpa: credita o acumulado pendente e
        // persiste, mesmo que OnApplicationPause nao tenha disparado.
        FlushPendingProduction();
        SaveManager.Instance?.Save();
    }

    private void SubscribeToSystems()
    {
        SaveManager saveManager = SaveManager.Instance;
        if (subscribedSaveManager != saveManager)
        {
            UnsubscribeFromSystems();
            subscribedSaveManager = saveManager;
            if (subscribedSaveManager != null)
                subscribedSaveManager.SaveDataChanged += HandleSaveDataChanged;
        }
    }

    private void UnsubscribeFromSystems()
    {
        if (subscribedSaveManager != null)
            subscribedSaveManager.SaveDataChanged -= HandleSaveDataChanged;
        subscribedSaveManager = null;
    }

    private void HandleSaveDataChanged(SaveData data)
    {
        StateChanged?.Invoke();
    }

    private SaveData Save()
    {
        SaveManager manager = SaveManager.Instance;
        return manager != null ? manager.GetSaveData() : null;
    }

    // ---- Comodos (por sala) ----

    /// <summary>Nivel da sala. Saves antigos usam o campo legado do Quarto.</summary>
    public int RoomLevel(RoomKind room)
    {
        SaveData data = Save();
        if (data == null)
            return startComodoLevel;

        switch (room)
        {
            case RoomKind.Cozinha: return Mathf.Max(1, data.cozinhaLevel);
            case RoomKind.Banheiro: return Mathf.Max(1, data.banheiroLevel);
            default: return Mathf.Max(1, data.quartoLevel);
        }
    }

    /// <summary>
    /// Sala destrancada? O Quarto nasce liberado; a Cozinha abre no Quarto
    /// Lv.30 e o Banheiro na Cozinha Lv.30. A regra e derivada dos niveis,
    /// entao saves antigos que ja atingiram o nivel destrancam sozinhos.
    /// </summary>
    public bool IsRoomUnlocked(RoomKind room)
    {
        switch (room)
        {
            case RoomKind.Cozinha:
                return RoomLevel(RoomKind.Quarto) >= UnlockRequirementLevel(RoomKind.Cozinha);
            case RoomKind.Banheiro:
                return RoomLevel(RoomKind.Cozinha) >= UnlockRequirementLevel(RoomKind.Banheiro);
            default:
                return true;
        }
    }

    /// <summary>Sala que precisa chegar ao nivel exigido para destrancar a dada.</summary>
    public RoomKind UnlockRequirementRoom(RoomKind room)
    {
        switch (room)
        {
            case RoomKind.Cozinha: return RoomKind.Quarto;
            case RoomKind.Banheiro: return RoomKind.Cozinha;
            default: return RoomKind.Quarto;
        }
    }

    /// <summary>Nivel exigido na sala requisito para destrancar (0 se nao tem).</summary>
    public int UnlockRequirementLevel(RoomKind room)
    {
        if (room == RoomKind.Quarto)
            return 0;

        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetRoom(room, out RoomBalanceEntry entry))
            return Mathf.Max(1, entry.unlockRequirementLevel);

        switch (room)
        {
            case RoomKind.Cozinha: return cozinhaUnlockLevel;
            case RoomKind.Banheiro: return banheiroUnlockLevel;
            default: return 0;
        }
    }

    /// <summary>Nome em PT-BR do comodo.</summary>
    public static string RoomName(RoomKind room)
    {
        switch (room)
        {
            case RoomKind.Cozinha: return "Cozinha";
            case RoomKind.Banheiro: return "Banheiro";
            default: return "Quarto";
        }
    }

    /// <summary>Sala dona do movel (os tres primeiros do enum = Quarto).</summary>
    public static RoomKind RoomOf(FurnitureKind kind)
    {
        int index = (int)kind;
        if (index <= (int)FurnitureKind.Dresser)
            return RoomKind.Quarto;
        if (index <= (int)FurnitureKind.Pia)
            return RoomKind.Banheiro;
        return RoomKind.Cozinha;
    }

    /// <summary>Custo para avancar o nivel da sala (sem descontos). -1 se maximo.</summary>
    public float ComodoUpgradeCostBase(RoomKind room)
    {
        int next = RoomLevel(room) + 1;
        if (next > MaxRoomLevel(room))
            return -1f;

        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetRoom(room, out RoomBalanceEntry entry))
        {
            if (entry.useManualTable &&
                GameBalanceRuntime.TryFindManualLevel(entry.manualLevels, next, out ManualLevelEntry manual))
                return Mathf.Max(0f, (float)manual.cost);

            return Mathf.Max(0f, entry.baseCost)
                * Mathf.Pow(Mathf.Max(1f, entry.costGrowth), next - 2);
        }

        return comodoBaseCost * Mathf.Pow(2f, next - 2);
    }

    /// <summary>
    /// Custo para avancar, ja com o desconto pendente do Milk-shake
    /// (descontos nao acumulam; apenas um vale por aprimoramento). -1 se maximo.
    /// </summary>
    public float ComodoUpgradeCost(RoomKind room)
    {
        float baseCost = ComodoUpgradeCostBase(room);
        if (baseCost < 0f)
            return -1f;
        FoodBonusManager food = FoodBonusManager.Instance;
        float cost = food != null
            ? baseCost * (1f - food.PeekComodoDiscount)
            : baseCost;
        // Desconto permanente do sticker Caixa de Papelao com Gatinho,
        // aplicado por cima do desconto de comida.
        return cost * (1f - StickerManager.ComodoDiscountFraction);
    }

    /// <summary>Nivel do comodo que desbloqueia o movel (padrao 2, 5 ou 10).</summary>
    public int UnlockLevel(FurnitureKind kind)
    {
        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetFurniture(kind, out FurnitureBalanceEntry entry))
            return Mathf.Max(1, entry.unlockLevel);
        return UnlockLevels[(int)kind];
    }

    /// <summary>Movel liberado: sala destrancada e nivel da sala no minimo o unlock.</summary>
    public bool IsUnlocked(FurnitureKind kind)
    {
        RoomKind room = RoomOf(kind);
        return IsRoomUnlocked(room) && RoomLevel(room) >= UnlockLevel(kind);
    }

    /// <summary>Proximo nivel do comodo que desbloqueia o movel, ou -1 se ja liberado.</summary>
    public int NextUnlockComodoLevel(FurnitureKind kind)
    {
        int unlock = UnlockLevel(kind);
        return RoomLevel(RoomOf(kind)) < unlock ? unlock : -1;
    }

    /// <summary>
    /// Evolui o nivel da sala. Zera APENAS os moveis daquela sala (reset por
    /// comodo do GDD) e libera os moveis do novo nivel. Retorna false se a
    /// sala estiver trancada, no maximo ou sem saldo.
    /// </summary>
    public bool TryUpgradeComodo(RoomKind room)
    {
        if (!IsRoomUnlocked(room))
            return false;

        float cost = ComodoUpgradeCost(room);
        if (cost < 0f)
            return false;

        SlimeManager slime = SlimeManager.Instance;
        if (slime == null || !slime.SpendGoo(cost))
            return false;

        SaveData data = Save();
        if (data == null)
            return false;

        int roomCap = MaxRoomLevel(room);
        switch (room)
        {
            case RoomKind.Cozinha:
                data.cozinhaLevel = Mathf.Min(roomCap, data.cozinhaLevel + 1);
                break;
            case RoomKind.Banheiro:
                data.banheiroLevel = Mathf.Min(roomCap, data.banheiroLevel + 1);
                break;
            default:
                data.quartoLevel = Mathf.Min(roomCap, data.quartoLevel + 1);
                data.comodoLevel = data.quartoLevel; // mantem o campo legado em dia
                break;
        }

        ResetRoomFurniture(room, data);

        // Desconto do Milk-shake e consumido nesta compra.
        FoodBonusManager.Instance.TakeComodoDiscount();

        SaveManager.Instance?.RequestSave();
        StateChanged?.Invoke();
        return true;
    }

    /// <summary>Reset por comodo: somente os moveis da sala evoluida voltam a 0.</summary>
    private static void ResetRoomFurniture(RoomKind room, SaveData data)
    {
        switch (room)
        {
            case RoomKind.Cozinha:
                data.geladeiraLevel = 0;
                data.microondasLevel = 0;
                data.mesaLevel = 0;
                break;
            case RoomKind.Banheiro:
                data.vasoLevel = 0;
                data.banheiraLevel = 0;
                data.piaLevel = 0;
                break;
            default:
                data.bedLevel = 0;
                data.wardrobeLevel = 0;
                data.dresserLevel = 0;
                break;
        }
    }

    /// <summary>Pula o nivel de um comodo diretamente (painel de testes do GD).</summary>
    public void SetRoomLevelForTesting(RoomKind room, int level, bool keepFurniture = true)
    {
        SaveData data = Save();
        if (data == null)
            return;

        int clamped = Mathf.Clamp(level, 1, MaxRoomLevel(room));
        switch (room)
        {
            case RoomKind.Cozinha:
                if (clamped > 1 && data.quartoLevel < UnlockRequirementLevel(RoomKind.Cozinha))
                {
                    data.quartoLevel = UnlockRequirementLevel(RoomKind.Cozinha);
                    data.comodoLevel = data.quartoLevel;
                }
                data.cozinhaLevel = clamped;
                break;
            case RoomKind.Banheiro:
                if (clamped > 1)
                {
                    if (data.quartoLevel < UnlockRequirementLevel(RoomKind.Cozinha))
                    {
                        data.quartoLevel = UnlockRequirementLevel(RoomKind.Cozinha);
                        data.comodoLevel = data.quartoLevel;
                    }
                    if (data.cozinhaLevel < UnlockRequirementLevel(RoomKind.Banheiro))
                        data.cozinhaLevel = UnlockRequirementLevel(RoomKind.Banheiro);
                }
                data.banheiroLevel = clamped;
                break;
            default:
                data.quartoLevel = clamped;
                data.comodoLevel = clamped;
                break;
        }

        if (!keepFurniture)
            ResetRoomFurniture(room, data);

        SaveManager.Instance?.Save();
        StateChanged?.Invoke();
    }

    /// <summary>Pula o nivel de um movel diretamente (painel de testes do GD).</summary>
    public void SetFurnitureLevelForTesting(FurnitureKind kind, int level)
    {
        SaveData data = Save();
        if (data == null)
            return;

        int clamped = Mathf.Clamp(level, 0, FurnitureLevelCapFor(kind));
        switch (kind)
        {
            case FurnitureKind.Bed: data.bedLevel = clamped; break;
            case FurnitureKind.Wardrobe: data.wardrobeLevel = clamped; break;
            case FurnitureKind.Dresser: data.dresserLevel = clamped; break;
            case FurnitureKind.Vaso: data.vasoLevel = clamped; break;
            case FurnitureKind.Banheira: data.banheiraLevel = clamped; break;
            case FurnitureKind.Pia: data.piaLevel = clamped; break;
            case FurnitureKind.Geladeira: data.geladeiraLevel = clamped; break;
            case FurnitureKind.Microondas: data.microondasLevel = clamped; break;
            case FurnitureKind.Mesa: data.mesaLevel = clamped; break;
        }

        SaveManager.Instance?.Save();
        StateChanged?.Invoke();
    }

    /// <summary>Reseta todos os 3 comodos para Nv.1 e todos os 9 moveis para Nv.0.</summary>
    public void ResetAllRoomsAndFurniture()
    {
        SaveData data = Save();
        if (data == null)
            return;

        data.quartoLevel = 1;
        data.cozinhaLevel = 1;
        data.banheiroLevel = 1;
        data.comodoLevel = 1;
        data.bedLevel = 0;
        data.wardrobeLevel = 0;
        data.dresserLevel = 0;
        data.vasoLevel = 0;
        data.banheiraLevel = 0;
        data.piaLevel = 0;
        data.geladeiraLevel = 0;
        data.microondasLevel = 0;
        data.mesaLevel = 0;

        SaveManager.Instance?.Save();
        StateChanged?.Invoke();
    }

    // ---- Moveis ----

    public int FurnitureLevel(FurnitureKind kind)
    {
        SaveData data = Save();
        if (data == null)
            return 0;
        switch (kind)
        {
            case FurnitureKind.Bed: return data.bedLevel;
            case FurnitureKind.Wardrobe: return data.wardrobeLevel;
            case FurnitureKind.Dresser: return data.dresserLevel;
            case FurnitureKind.Vaso: return data.vasoLevel;
            case FurnitureKind.Banheira: return data.banheiraLevel;
            case FurnitureKind.Pia: return data.piaLevel;
            case FurnitureKind.Geladeira: return data.geladeiraLevel;
            case FurnitureKind.Microondas: return data.microondasLevel;
            case FurnitureKind.Mesa: return data.mesaLevel;
            default: return 0;
        }
    }

    /// <summary>Nivel maximo do movel no nivel da sala dele. 0 se bloqueado.</summary>
    public int FurnitureMaxLevel(FurnitureKind kind)
    {
        if (!IsUnlocked(kind))
            return 0;
        return FurnitureMaxLevelAt(kind, RoomLevel(RoomOf(kind)));
    }

    /// <summary>
    /// Nivel maximo que o movel tera quando a sala dele estiver em roomLevel.
    /// Retorna 0 se o movel ainda nao tiver sido desbloqueado naquele nivel.
    /// </summary>
    public int FurnitureMaxLevelAt(FurnitureKind kind, int roomLevel)
    {
        int unlock = UnlockLevel(kind);
        if (roomLevel < unlock)
            return 0;

        int gainPerComodo = maxLevelGainPerComodo;
        RoomKind room = RoomOf(kind);
        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetRoom(room, out RoomBalanceEntry r))
            gainPerComodo = Mathf.Max(1, r.maxLevelGainPerComodo);

        return Mathf.Min(FurnitureLevelCapFor(kind),
            (roomLevel - unlock + 1) * gainPerComodo);
    }

    /// <summary>Custo do proximo nivel. -1 se bloqueado ou no maximo.</summary>
    public float FurnitureUpgradeCost(FurnitureKind kind)
    {
        int level = FurnitureLevel(kind);
        int max = FurnitureMaxLevel(kind);
        if (max <= 0 || level >= max)
            return -1f;

        float baseCost;
        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetFurniture(kind, out FurnitureBalanceEntry entry))
        {
            if (entry.useManualTable &&
                GameBalanceRuntime.TryFindManualLevel(entry.manualLevels, level + 1, out ManualLevelEntry manual))
            {
                baseCost = Mathf.Max(0f, (float)manual.cost);
            }
            else
            {
                baseCost = Mathf.Ceil(Mathf.Max(0f, entry.baseCost)
                    * Mathf.Pow(Mathf.Max(1f, entry.costGrowth), level));
            }
        }
        else
        {
            baseCost = Mathf.Ceil(BaseCosts[(int)kind]
                * Mathf.Pow(1.4f, level));
        }

        // Desconto do Sanduiche (nao acumula; apenas um por aprimoramento) e
        // desconto permanente do Martelo (sticker), aplicado por cima.
        FoodBonusManager food = FoodBonusManager.Instance;
        float discount = food != null ? food.PeekFurnitureDiscount : 0f;
        float cost = baseCost * (1f - discount)
            * (1f - StickerManager.FurnitureDiscountFraction);
        return Mathf.Max(1f, Mathf.Ceil(cost));
    }

    public bool TryUpgradeFurniture(FurnitureKind kind)
    {
        float cost = FurnitureUpgradeCost(kind);
        if (cost < 0f)
            return false;

        SlimeManager slime = SlimeManager.Instance;
        if (slime == null || !slime.SpendGoo(cost))
            return false;

        SaveData data = Save();
        if (data == null)
            return false;

        switch (kind)
        {
            case FurnitureKind.Bed: data.bedLevel++; break;
            case FurnitureKind.Wardrobe: data.wardrobeLevel++; break;
            case FurnitureKind.Dresser: data.dresserLevel++; break;
            case FurnitureKind.Vaso: data.vasoLevel++; break;
            case FurnitureKind.Banheira: data.banheiraLevel++; break;
            case FurnitureKind.Pia: data.piaLevel++; break;
            case FurnitureKind.Geladeira: data.geladeiraLevel++; break;
            case FurnitureKind.Microondas: data.microondasLevel++; break;
            case FurnitureKind.Mesa: data.mesaLevel++; break;
        }

        // Desconto do Sanduiche e consumido nesta compra.
        FoodBonusManager.Instance.TakeFurnitureDiscount();

        SaveManager.Instance?.RequestSave();
        StateChanged?.Invoke();
        return true;
    }

    // ---- Efeitos ----

    /// <summary>
    /// Taxa AFK base (gosma/s) sem multiplicadores de comida/sticker/euforia,
    /// usada por efeitos como "gosma equivalente a X minutos de AFK".
    /// </summary>
    public float BaseAfkGooPerSecond
    {
        get
        {
            float rate = 0f;
            for (int i = 0; i < RoomGooKinds.Length; i++)
                rate += GooRateFor(RoomGooKinds[i], FurnitureLevelIfRoomUnlocked(RoomGooKinds[i]));
            return rate;
        }
    }

    /// <summary>Gosma por segundo produzida pela Cama no nivel atual (formula padrao).</summary>
    public static float BedGooRate(int level) => level <= 0 ? 0f : 5f * Mathf.Pow(2f, level - 1);

    /// <summary>Gosma por segundo de um movel AFK especifico (suporta Formula e Manual).</summary>
    public static float GooRateFor(FurnitureKind kind, int level)
    {
        if (level <= 0)
            return 0f;

        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetFurniture(kind, out FurnitureBalanceEntry entry))
        {
            if (entry.useManualTable &&
                GameBalanceRuntime.TryFindManualLevel(entry.manualLevels, level, out ManualLevelEntry manual))
                return Mathf.Max(0f, (float)manual.value);

            return Mathf.Max(0f, entry.effectBase)
                * Mathf.Pow(Mathf.Max(1f, entry.effectGrowth), level - 1);
        }

        return BedGooRate(level);
    }

    /// <summary>
    /// Gosma por segundo produzida pela Cama (inclui bônus AFK de comida e
    /// de stickers: Capivara Tranquila sempre, Bolo de Morango durante a
    /// Euforia). Cada bonus entra como fator multiplicativo por cima.
    /// </summary>
    public float BedGooPerSecond
    {
        get
        {
            // Cama do quarto + Vaso/Geladeira tem o mesmo efeito de gosma/s.
            // Moveis de sala trancada valem 0; as salas destrancadas somam.
            float rate = 0f;
            for (int i = 0; i < RoomGooKinds.Length; i++)
                rate += RoomGooPerSecond((RoomKind)i);
            rate *= (1f + FoodBonusManager.Instance.AfkBonusFraction)
                * (1f + StickerManager.AfkGooBonusFraction);

            SlimeManager slime = SlimeManager.Instance;
            if (slime != null && slime.IsEuphoric)
                rate *= 1f + StickerManager.EuforiaAfkBonusFraction;

            return rate;
        }
    }

    /// <summary>Bonus fracionario do Guarda-roupas (0.20 = +20%). GDD: 100*(1.2^n - 1)%.</summary>
    public static float WardrobeBonusAt(int level) => level <= 0 ? 0f : Mathf.Pow(1.2f, level) - 1f;

    /// <summary>Bonus fracionario de clique de um movel especifico (suporta Formula e Manual).</summary>
    public static float ClickBonusFor(FurnitureKind kind, int level)
    {
        if (level <= 0)
            return 0f;

        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetFurniture(kind, out FurnitureBalanceEntry entry))
        {
            if (entry.useManualTable &&
                GameBalanceRuntime.TryFindManualLevel(entry.manualLevels, level, out ManualLevelEntry manual))
                return Mathf.Max(0f, (float)manual.value);

            return Mathf.Pow(Mathf.Max(1f, entry.effectBase), level) - 1f;
        }

        return WardrobeBonusAt(level);
    }

    public float WardrobeBonusFraction
    {
        get
        {
            if (!GameBalanceRuntime.HasOverride)
            {
                return WardrobeBonusAt(
                    FurnitureLevelIfRoomUnlocked(FurnitureKind.Wardrobe) +
                    FurnitureLevelIfRoomUnlocked(FurnitureKind.Banheira) +
                    FurnitureLevelIfRoomUnlocked(FurnitureKind.Microondas));
            }

            // Com overrides individuais por movel: aplica o produto (1 + b) - 1
            // que coincide com 1.2^(n1+n2+n3) - 1 quando todos usam a formula padrao
            // e tambem respeita tabelas manuais/formulas diferentes por sala.
            float combined = 1f;
            for (int i = 0; i < RoomClickKinds.Length; i++)
            {
                FurnitureKind k = RoomClickKinds[i];
                int lvl = FurnitureLevelIfRoomUnlocked(k);
                if (lvl > 0)
                    combined *= 1f + ClickBonusFor(k, lvl);
            }
            return combined - 1f;
        }
    }

    /// <summary>Chance de critico da Comoda (0.35% por nivel; 35% no Lv.100).</summary>
    public static float DresserCritChanceAt(int level) => Mathf.Clamp01(level * 0.0035f);

    /// <summary>Chance critica de um movel especifico (suporta Formula e Manual).</summary>
    public static float CritChanceFor(FurnitureKind kind, int level)
    {
        if (level <= 0)
            return 0f;

        if (GameBalanceRuntime.HasOverride &&
            GameBalanceRuntime.TryGetFurniture(kind, out FurnitureBalanceEntry entry))
        {
            if (entry.useManualTable &&
                GameBalanceRuntime.TryFindManualLevel(entry.manualLevels, level, out ManualLevelEntry manual))
                return Mathf.Clamp01((float)manual.value);

            return Mathf.Clamp01(level * Mathf.Max(0f, entry.effectBase));
        }

        return DresserCritChanceAt(level);
    }

    public float DresserCritChance => Mathf.Clamp01(
        CritChanceFor(FurnitureKind.Dresser, FurnitureLevelIfRoomUnlocked(FurnitureKind.Dresser)) +
        CritChanceFor(FurnitureKind.Pia, FurnitureLevelIfRoomUnlocked(FurnitureKind.Pia)) +
        CritChanceFor(FurnitureKind.Mesa, FurnitureLevelIfRoomUnlocked(FurnitureKind.Mesa)));

    /// <summary>Nivel do movel contando apenas se a sala dele esta destrancada.</summary>
    private int FurnitureLevelIfRoomUnlocked(FurnitureKind kind)
        => IsRoomUnlocked(RoomOf(kind)) ? FurnitureLevel(kind) : 0;

    // ---- Buffs por sala (consultados pelo RoomController) ----

    /// <summary>Gosma/s que a sala produz sozinha (0 se a sala estiver trancada).</summary>
    public float RoomGooPerSecond(RoomKind room)
        => GooRateFor(RoomGooKinds[(int)room], FurnitureLevelIfRoomUnlocked(RoomGooKinds[(int)room]));

    /// <summary>Bonus de clique que a sala da sozinha (0 se trancada).</summary>
    public float RoomWardrobeBonus(RoomKind room)
        => ClickBonusFor(RoomClickKinds[(int)room], FurnitureLevelIfRoomUnlocked(RoomClickKinds[(int)room]));

    /// <summary>Chance de critico que a sala da sozinha (0 se trancada).</summary>
    public float RoomCritChance(RoomKind room)
        => CritChanceFor(RoomCritKinds[(int)room], FurnitureLevelIfRoomUnlocked(RoomCritKinds[(int)room]));

    // ---- Producao da Cama ----

    private void Update()
    {
        bedAccumulator += Time.unscaledDeltaTime;
        if (bedAccumulator < bedTickSeconds)
            return;

        float creditedSeconds = bedAccumulator;
        bedAccumulator = 0f;

        SaveData data = Save();
        if (data == null)
            return;

        // Vazio do relogio: o loop nao rodou (app suspenso/fechado sem
        // callback, editor pausado). Credita como offline e ignora o delta
        // do frame para nao contar o mesmo tempo duas vezes.
        if (TryGetAfkBaselineUtc(data, out DateTime baselineUtc))
        {
            float gapSeconds = (float)(DateTime.UtcNow - baselineUtc).TotalSeconds;
            if (gapSeconds >= OfflineGapThresholdSeconds)
            {
                CreditOffline(data, gapSeconds);
                return;
            }
        }

        float rate = BedGooPerSecond;
        if (rate > 0f)
        {
            // Credita sem gravar a cada tick; a gravacao e pedida em intervalo
            // maior para nao gerar escritas constantes no disco.
            SlimeManager slime = SlimeManager.Instance;
            if (slime != null)
            {
                slime.AddGooPassive(rate * creditedSeconds);
                bedSecondsSinceSave += creditedSeconds;
                if (bedSecondsSinceSave >= passiveSaveIntervalSeconds)
                {
                    bedSecondsSinceSave = 0f;
                    SaveManager.Instance?.RequestSave();
                }
            }
        }

        // Relogio AFK em dia a cada credito (mesmo com a Cama zerada): o
        // proximo lancamento/corrido credita apenas o tempo realmente ausente.
        data.lastAfkUtc = FormatUtc(DateTime.UtcNow);
    }

    // ---- Producao offline (app fechado / segundo plano) ----

    /// <summary>
    /// Vao minimo para tratar um vazio de relogio como ausencia do loop.
    /// Entre credits o intervalo normal e ~bedTickSeconds; qualquer vazio
    /// 3x maior (min. 5s) indica suspensao/fechamento do app.
    /// </summary>
    private float OfflineGapThresholdSeconds => Mathf.Max(bedTickSeconds * 3f, 5f);

    /// <summary>
    /// Liquida a producao da Cama do periodo em que o jogo nao estava
    /// rodando (app fechado, segundo plano ou editor parado). Usa o relogio
    /// AFK persistido em UTC — confiavel no Android/iOS, onde o Update()
    /// para ao suspender e o SO pode matar o processo sem avisar.
    /// Chamado no Start e ao voltar do segundo plano; idempotente.
    /// </summary>
    public void ApplyOfflineProduction()
    {
        SaveData data = Save();
        if (data == null)
            return;

        if (!TryGetAfkBaselineUtc(data, out DateTime baselineUtc))
        {
            // Sem relogio (primeiro uso do save): fixa a referencia sem
            // conceder producao retroativa automatica.
            data.lastAfkUtc = FormatUtc(DateTime.UtcNow);
            return;
        }

        CreditOffline(data, (float)(DateTime.UtcNow - baselineUtc).TotalSeconds, true);
    }

    /// <summary>
    /// Credita o periodo ausente com teto de horas e eficiencia offline, e
    /// realinha o relogio AFK para o instante atual. Cama zerada nao credita
    /// (saves antigos / comodo novo), apenas atualiza o relogio.
    /// </summary>
    private void CreditOffline(SaveData data, float gapSeconds, bool showFeedback = false)
    {
        // Remove buffs expirados antes de calcular a taxa, para nao creditar
        // (mesmo parcialmente) buffs que ja terminaram durante o gap.
        bool pruned = FoodBonusManager.Instance != null
            && FoodBonusManager.Instance.PruneExpired();
        if (pruned)
        {
            SaveManager.Instance?.RequestSave();
            StateChanged?.Invoke();
        }

        float elapsed = Mathf.Max(0f, gapSeconds);
        if (maxOfflineHours > 0f)
            elapsed = Mathf.Min(elapsed, maxOfflineHours * 3600f);

        float amount = BedGooPerSecond * elapsed * offlineEfficiency;

        // Relogio primeiro: mesmo sem credito, o proximo exame comeca do agora.
        data.lastAfkUtc = FormatUtc(DateTime.UtcNow);
        bedAccumulator = 0f;
        bedSecondsSinceSave = 0f;

        if (amount <= 0f)
            return;

        SlimeManager slime = SlimeManager.Instance;
        if (slime == null)
            return;

        slime.AddGooPassive(amount);
        SaveManager.Instance?.RequestSave();
        Debug.Log($"[FurnitureManager] Gosma offline: +{amount:0.##} em {elapsed / 60f:0.#} min (Cama {BedGooPerSecond:0.##} gosma/s).");

        if (showFeedback && amount >= 1f)
            PopupController.Instance?.ShowOfflineGain(amount, elapsed);
    }

    /// <summary>
    /// Credita o acumulado pendente e fixa o relogio AFK no instante atual.
    /// Chamado ao ir para segundo plano para que o par (gosma + timestamp)
    /// gravado seja exato caso o SO mate o app em seguida.
    /// </summary>
    private void FlushPendingProduction()
    {
        SaveData data = Save();
        if (data == null)
            return;

        float pending = bedAccumulator;
        bedAccumulator = 0f;

        float rate = BedGooPerSecond;
        if (rate > 0f && pending > 0f)
        {
            SlimeManager slime = SlimeManager.Instance;
            if (slime != null)
                slime.AddGooPassive(rate * pending);
        }

        data.lastAfkUtc = FormatUtc(DateTime.UtcNow);
    }

    private static string FormatUtc(DateTime value) => value.ToString("O");

    /// <summary>
    /// Baseline do relogio AFK (UTC). Prefere lastAfkUtc; saves antigos
    /// caem para lastSaveUtc, cujo par gravado tambem casa com a gosma.
    /// </summary>
    private static bool TryGetAfkBaselineUtc(SaveData data, out DateTime baselineUtc)
    {
        if (TryParseUtc(data.lastAfkUtc, out baselineUtc))
            return true;
        return TryParseUtc(data.lastSaveUtc, out baselineUtc);
    }

    private static bool TryParseUtc(string value, out DateTime parsed)
    {
        parsed = default;
        if (string.IsNullOrEmpty(value))
            return false;
        if (!DateTime.TryParse(
                value,
                null,
                System.Globalization.DateTimeStyles.AllowWhiteSpaces |
                System.Globalization.DateTimeStyles.RoundtripKind,
                out parsed))
            return false;
        if (parsed.Kind == DateTimeKind.Unspecified)
            parsed = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        return true;
    }
}
