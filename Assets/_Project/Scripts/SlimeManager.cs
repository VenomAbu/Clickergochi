using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Sistema central do slime. Os valores de gosma e cuidados vivem no
/// SaveManager; este componente emite StateChanged após cada alteração para
/// que a HUD e os objetos de Barsatas remainham sincronizados.
/// </summary>
public class SlimeManager : MonoBehaviour
{
    [Header("Produção ativa")]
    [SerializeField] private float baseGooPerClick = 1f;

    [Header("Decaimento dos cuidados (por hora)")]
    [Tooltip("Quantidade de pontos (0 a 1) que a Diversão perde a cada hora real.")]
    [SerializeField, Min(0f)] private float funDecayPerHour = 0.1f;
    [Tooltip("Quantidade de pontos (0 a 1) que a Fome perde a cada hora real. Deve ser menor que a diversão.")]
    [SerializeField, Min(0f)] private float hungerDecayPerHour = 0.7f;
    [Tooltip("Quantidade de pontos (0 a 1) que a Higiene perde a cada hora real. Deve ser o menor valor.")]
    [SerializeField, Min(0f)] private float hygieneDecayPerHour = 0.5f;
    [Tooltip("Intervalo de atualização do decaimento durante a partida.")]
    [SerializeField, Min(0.1f)] private float decayUpdateIntervalSeconds = 1f;
    [Tooltip("Intervalo para solicitar uma gravação dos valores que mudaram apenas por decaimento.")]
    [SerializeField, Min(1f)] private float decaySaveIntervalSeconds = 30f;

    [Header("Diversão")]
    [SerializeField] private int requiredFunClicks = 200;
    [SerializeField] private int funBonusClickCount = 20;
    [SerializeField] private float funBonusClickMultiplier = 2f;
    [SerializeField] private float funBonusDurationSeconds = 30f;

    [Header("Euforia (carga 100->0% em 4h; bonus x1.00-x2.00 por tier, x4 com ADS)")]
    [SerializeField] private float euphoriaDurationHours = 4f;
    [Tooltip("Menor cuidado para a Euforia disparar automaticamente. 0.95 = todos os medidores acima de 95%.")]
    [SerializeField, Range(0.9f, 1f)] private float euphoriaTriggerThreshold = 0.95f;

    [Header("Humor dos cuidados")]
    [Tooltip("Menor cuidado necessario para o slime ficar muito feliz (:)).")]
    [SerializeField, Range(0f, 1f)] private float moodExcellentThreshold = 0.75f;
    [Tooltip("Menor cuidado necessario para ficar feliz (:P).")]
    [SerializeField, Range(0f, 1f)] private float moodGoodThreshold = 0.50f;
    [Tooltip("Menor cuidado necessario para ficar neutro (:0).")]
    [SerializeField, Range(0f, 1f)] private float moodOkayThreshold = 0.25f;

    private readonly Dictionary<string, float> gooMultipliers = new();
    private const string FunBonusId = "fun_bonus";
    private const string EuphoriaId = "euphoria";
    /// <summary>Recompensa do 1º anuncio: dobra o multiplicador da euforia.</summary>
    private const float AdEuphoriaBoostFactor = 2f;

    private int funBonusClicksLeft;
    private float funBonusTimer;
    private SaveData fallback = new SaveData();
    private SaveManager subscribedSaveManager;
    private DateTime lastDecayReferenceUtc;
    private bool decayReferenceReady;
    private float decayCheckTimer;
    private float decaySaveTimer;

    /// <summary>
    /// Quando o painel de debug assume o controle, o gatilho automatico por
    /// cuidados fica desligado para que desmarcar a euforia nao seja revertido
    /// pelo proximo Update.
    /// </summary>
    private bool? manualEuphoriaOverride;

    /// <summary>Usado para consumir o boost de anuncio quando a euforia acabar.</summary>
    private bool lastEuphoriaForBoost;

    /// <summary>Taxa de decaimento da Diversão por hora real.</summary>
    public float FunDecayPerHour
    {
        get => funDecayPerHour;
        set => funDecayPerHour = Mathf.Max(0f, value);
    }

    /// <summary>Taxa de decaimento da Fome por hora real.</summary>
    public float HungerDecayPerHour
    {
        get => hungerDecayPerHour;
        set => hungerDecayPerHour = Mathf.Max(0f, value);
    }

    /// <summary>Taxa de decaimento da Higiene por hora real.</summary>
    public float HygieneDecayPerHour
    {
        get => hygieneDecayPerHour;
        set => hygieneDecayPerHour = Mathf.Max(0f, value);
    }

    /// <summary>Disparado quando goo, fome, diversão, higiene ou humor mudam.</summary>
    public event Action StateChanged;

    private static SlimeManager _instance;

    /// <summary>Instancia encontrada na cena (sem criar GameObjects).</summary>
    public static SlimeManager Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindFirstObjectByType<SlimeManager>();
            return _instance;
        }
    }

    public float Goo => Save().goo;
    public float Hunger => Save().hunger;
    public float MaxHunger => 1f + (FoodBonusManager.Instance != null
        ? FoodBonusManager.Instance.HungerCapBonusFraction
        : 0f);
    public float Fun => Save().fun;
    public float Hygiene => Save().hygiene;
    /// <summary>Gosma base por clique do Inspector (1 = cliques simples).</summary>
    public float BaseGooPerClick => baseGooPerClick;
    public float EuphoriaTriggerThreshold => euphoriaTriggerThreshold;
    public float EuphoriaDurationHours => euphoriaDurationHours;
    public bool FunBonusActive => funBonusClicksLeft > 0 && funBonusTimer > 0f;
    public int FunBonusClicksLeft => funBonusClicksLeft;

    /// <summary>Aplica parametros globais vindos do GameBalanceRuntime (site ou JSON).</summary>
    public void ApplyBalanceGlobal(GlobalBalanceEntry g)
    {
        if (g == null)
            return;

        baseGooPerClick = Mathf.Max(0.01f, g.baseGooPerClick);
        euphoriaTriggerThreshold = Mathf.Clamp(g.euphoriaTriggerThreshold, 0.1f, 1f);
        euphoriaDurationHours = Mathf.Max(0.05f, g.euphoriaDurationHours);
        hungerDecayPerHour = Mathf.Max(0f, g.hungerDecayPerHour);
        funDecayPerHour = Mathf.Max(0f, g.funDecayPerHour);
        hygieneDecayPerHour = Mathf.Max(0f, g.hygieneDecayPerHour);
        NotifyStateChanged();
    }

    private SaveData Save()
    {
        SaveManager manager = SaveManager.Instance;
        if (manager != null)
        {
            SaveData data = manager.GetSaveData();
            if (data != null)
                return data;
        }
        return fallback;
    }

    private void Persist()
    {
        SaveManager manager = SaveManager.Instance;
        if (manager != null && manager.GetSaveData() != null)
            manager.RequestSave();
    }

    private void Commit()
    {
        Persist();
        NotifyStateChanged();
    }

    private void NotifyStateChanged()
    {
        StateChanged?.Invoke();
    }

    private void OnEnable()
    {
        _instance = this;
        if (GameBalanceRuntime.HasOverride && GameBalanceRuntime.Global != null)
            ApplyBalanceGlobal(GameBalanceRuntime.Global);
        SubscribeToSaveManager();
        InitializeCareDecay();
        lastEuphoriaForBoost = IsEuphoric;
        RefreshEuphoriaMultiplier();
        NotifyStateChanged();
    }

    private void OnDisable()
    {
        // Atualiza a referência de tempo antes de trocar de cena ou sair do Play Mode.
        ApplyTimeDecay(DateTime.UtcNow, true);
        UnsubscribeFromSaveManager();
    }

    private void SubscribeToSaveManager()
    {
        SaveManager manager = SaveManager.Instance;
        if (subscribedSaveManager == manager)
            return;

        UnsubscribeFromSaveManager();
        subscribedSaveManager = manager;
        if (subscribedSaveManager != null)
        {
            subscribedSaveManager.BeforeSave += HandleBeforeSave;
            subscribedSaveManager.SaveDataChanged += HandleSaveDataChanged;
        }
    }

    private void UnsubscribeFromSaveManager()
    {
        if (subscribedSaveManager == null)
            return;
        subscribedSaveManager.BeforeSave -= HandleBeforeSave;
        subscribedSaveManager.SaveDataChanged -= HandleSaveDataChanged;
        subscribedSaveManager = null;
    }

    private void HandleBeforeSave()
    {
        // O SaveManager grava o arquivo de forma sincrona; aplica o tempo
        // decorrido antes disso para que o proximo carregamento nao conte a
        // mesma janela novamente.
        ApplyTimeDecay(DateTime.UtcNow, false);
    }

    private void HandleSaveDataChanged(SaveData data)
    {
        RefreshEuphoriaMultiplier();
        NotifyStateChanged();
    }

    private void Update()
    {
        decayCheckTimer -= Time.unscaledDeltaTime;
        if (decayCheckTimer <= 0f)
        {
            decayCheckTimer = Mathf.Max(0.1f, decayUpdateIntervalSeconds);
            ApplyTimeDecay(DateTime.UtcNow, true);
            // Rede de seguranca: dispara a Euforia em ate ~1s apos os tres
            // cuidados chegarem a ~100%, mesmo que o caminho que encheu a
            // ultima barra nao chame CheckEuphoriaTrigger explicitamente.
            CheckEuphoriaTrigger();
        }

        // O boost do anuncio vale para a euforia atual (ou para a proxima) e
        // e gasto quando ela termina. Nao some enquanto o jogador ainda nao
        // ativou a euforia.
        bool euphoricNow = IsEuphoric;
        if (lastEuphoriaForBoost && !euphoricNow &&
            Save().adEuphoriaBoostActive)
        {
            Save().adEuphoriaBoostActive = false;
            Commit();
            Debug.Log("[Slime] Boost de euforia do anuncio consumido.");
        }
        lastEuphoriaForBoost = euphoricNow;

        if (funBonusClicksLeft > 0)
        {
            funBonusTimer -= Time.deltaTime;
            if (funBonusTimer <= 0f)
                ClearFunBonus();
        }
        RefreshEuphoriaMultiplier();
    }

    private void InitializeCareDecay()
    {
        SaveData data = Save();
        DateTime nowUtc = DateTime.UtcNow;
        bool hasBaseline = TryGetDecayBaselineUtc(data, out DateTime baselineUtc);
        bool changed = false;

        if (hasBaseline)
        {
            double elapsedHours = (nowUtc - baselineUtc).TotalHours;
            if (elapsedHours > 0d)
                changed = ApplyDecay(data, elapsedHours);
        }

        // A referencia e sempre UTC para que uma mudanca de fuso horario ou
        // horario de verão nao altere a duracao calculada.
        data.lastCareDecayUtc = FormatUtc(nowUtc);
        lastDecayReferenceUtc = nowUtc;
        decayReferenceReady = true;
        decayCheckTimer = Mathf.Max(0.1f, decayUpdateIntervalSeconds);
        decaySaveTimer = 0f;

        // Um save antigo pode nao ter o novo campo. Persistimos a migracao
        // junto com a aplicacao do tempo offline.
        if (changed || !hasBaseline)
        {
            NotifyStateChanged();
            Persist();
        }
    }

    private void ApplyPendingCareDecay()
    {
        if (decayReferenceReady)
            ApplyTimeDecay(DateTime.UtcNow, false);
    }

    private void ApplyTimeDecay(DateTime nowUtc, bool requestSave)
    {
        SaveData data = Save();
        if (!decayReferenceReady)
        {
            lastDecayReferenceUtc = nowUtc;
            decayReferenceReady = true;
            data.lastCareDecayUtc = FormatUtc(nowUtc);
            return;
        }

        double elapsedSeconds = (nowUtc - lastDecayReferenceUtc).TotalSeconds;
        if (elapsedSeconds <= 0d)
            return;

        lastDecayReferenceUtc = nowUtc;
        bool changed = ApplyDecay(data, elapsedSeconds / 3600d);
        data.lastCareDecayUtc = FormatUtc(nowUtc);

        if (!changed)
        {
            decaySaveTimer = 0f;
            return;
        }

        decaySaveTimer += (float)elapsedSeconds;
        NotifyStateChanged();

        // Durante uma partida longa, nao e necessario escrever no disco a
        // cada segundo. O SaveManager ainda garante esse flush no pause/quit.
        if (requestSave && decaySaveTimer >= Mathf.Max(1f, decaySaveIntervalSeconds))
        {
            decaySaveTimer = 0f;
            Persist();
        }
    }

    private bool ApplyDecay(SaveData data, double elapsedHours)
    {
        if (data == null || elapsedHours <= 0d)
            return false;

        float oldFun = data.fun;
        float oldHunger = data.hunger;
        float oldHygiene = data.hygiene;

        float funRate = Mathf.Max(0f, funDecayPerHour);
        float hungerRate = Mathf.Max(0f, hungerDecayPerHour);
        float hygieneRate = Mathf.Max(0f, hygieneDecayPerHour);

        data.fun = Mathf.Clamp01(data.fun - (float)(elapsedHours * funRate));
        data.hunger = Mathf.Clamp(data.hunger - (float)(elapsedHours * hungerRate), 0f, MaxHunger);
        data.hygiene = Mathf.Clamp01(data.hygiene - (float)(elapsedHours * hygieneRate));

        return !Mathf.Approximately(oldFun, data.fun)
            || !Mathf.Approximately(oldHunger, data.hunger)
            || !Mathf.Approximately(oldHygiene, data.hygiene);
    }

    private static string FormatUtc(DateTime value)
    {
        return value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
    }

    private static bool TryGetDecayBaselineUtc(SaveData data, out DateTime baselineUtc)
    {
        baselineUtc = default;
        if (data == null)
            return false;

        string value = data.lastCareDecayUtc;
        if (string.IsNullOrWhiteSpace(value))
            value = data.lastSaveUtc;
        if (string.IsNullOrWhiteSpace(value))
            value = data.lastSaveTime;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        if (!DateTime.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.RoundtripKind,
                out DateTime parsed))
            return false;

        if (parsed.Kind == DateTimeKind.Unspecified)
            parsed = DateTime.SpecifyKind(parsed, DateTimeKind.Local);

        baselineUtc = parsed.ToUniversalTime();
        return true;
    }

    /// <summary>
    /// Clique na slime. Segue as regras do GDD:
    /// clique-base = baseGooPerClick x nivel da sala atual;
    /// clique normal = clique-base x (1 + bonus do Guarda-roupas);
    /// clique critico = clique-base x multiplicador critico (5x, sem o bonus
    /// do Guarda-roupas). Multiplicadores globais (euforia, diversao) valem
    /// nos dois casos.
    /// </summary>
    /// <summary>Indica se o ultimo clique registrado em RegisterClick() foi critico.</summary>
    public bool LastClickWasCritical { get; private set; }

    public float RegisterClick()
    {
        ApplyPendingCareDecay();
        SaveData data = Save();

        float roomBaseClick = baseGooPerClick;
        float wardrobeBonus = 0f;
        float critChance = 0f;
        float critMultiplier = 5f;
        FurnitureManager furniture = FurnitureManager.Instance;
        if (furniture != null)
        {
            roomBaseClick = EffectiveClickRoomBase(furniture);
            wardrobeBonus = furniture.WardrobeBonusFraction;
            critChance = furniture.DresserCritChance;
            critMultiplier = furniture.CritMultiplier;
        }

        // Omelete: +chance de critico temporaria somada a da Comoda.
        // Dino (sticker): +chance critica permanente, somada a mesma.
        FoodBonusManager foodBonus = FoodBonusManager.Instance;
        if (foodBonus != null)
            critChance = Mathf.Clamp01(critChance + foodBonus.CritChanceBonus);
        critChance = Mathf.Clamp01(critChance + StickerManager.CritChanceBonusFraction);

        // Walkman (sticker): adiciona +10 fixos ao clique-base do Comodo e
        // +100% de gosma por clique (somado em ClickGooBonusFraction junto ao Controle Retro).
        float cliqueBase = roomBaseClick + StickerManager.ClickBaseFlatBonus;
        bool critical = critChance > 0f && UnityEngine.Random.value < critChance;
        LastClickWasCritical = critical;
        float gain = cliqueBase * (1f + wardrobeBonus);
        if (critical)
            gain *= critMultiplier;
        gain *= 1f + StickerManager.ClickGooBonusFraction;
        gain *= CurrentMultiplier();

        data.goo += gain;

        if (data.fun < 1f)
        {
            data.fun = Mathf.Min(1f, data.fun + 1f / Mathf.Max(1, requiredFunClicks));
            if (data.fun >= 1f && !FunBonusActive)
                ActivateFunBonus();
        }

        if (FunBonusActive && funBonusClicksLeft > 0)
        {
            funBonusClicksLeft--;
            if (funBonusClicksLeft <= 0)
                ClearFunBonus();
        }

        CheckEuphoriaTrigger();
        Commit();
        return gain;
    }

    public void AddHunger(float amount)
    {
        ApplyPendingCareDecay();
        SaveData data = Save();
        data.hunger = Mathf.Clamp(data.hunger + amount, 0f, MaxHunger);
        CheckEuphoriaTrigger();
        Commit();
    }

    /// <summary>
    /// Reduz a fome para o teto atual (100%) quando o efeito da Fruta Estranha
    /// (150% por 4h) expira.
    /// </summary>
    public void ClampHungerToMax()
    {
        SaveData data = Save();
        float max = MaxHunger;
        if (data.hunger > max)
        {
            data.hunger = max;
            Commit();
        }
    }

    /// <summary>
    /// Valor de um clique normal sem critico e sem multiplicadores globais
    /// (euforia/diversao). Usado pelo Cookie ("gosma equivalente a X
    /// cliques").
    /// </summary>
    public float StandardClickGoo()
    {
        float roomBaseClick = baseGooPerClick;
        float wardrobeBonus = 0f;
        FurnitureManager furniture = FurnitureManager.Instance;
        if (furniture != null)
        {
            roomBaseClick = EffectiveClickRoomBase(furniture);
            wardrobeBonus = furniture.WardrobeBonusFraction;
        }
        return (roomBaseClick + StickerManager.ClickBaseFlatBonus)
            * (1f + wardrobeBonus)
            * (1f + StickerManager.ClickGooBonusFraction);
    }

    /// <summary>
    /// Clique-base do comodo atual (suporta formula ou tabela manual por sala).
    /// Se o jogador estiver visualizando um comodo bloqueado, usa o Quarto.
    /// </summary>
    private static float EffectiveClickRoomBase(FurnitureManager furniture)
    {
        RoomKind room = HorizontalNavegationController.CurrentRoom;
        if (!furniture.IsRoomUnlocked(room))
            room = RoomKind.Quarto;
        return furniture.RoomBaseClick(room);
    }

    /// <summary>
    /// Gosma equivalente a N cliques normais no valor atual de producao/clique.
    /// Usado pelo Cookie (ADS) e por stickers Lendarios repetidos.
    /// </summary>
    public float ClickGooRewardAmount(int clicks)
        => StandardClickGoo() * Mathf.Max(0, clicks);

    public void AddHygiene(float amount)
    {
        ApplyPendingCareDecay();
        SaveData data = Save();
        data.hygiene = Mathf.Clamp01(data.hygiene + amount);
        CheckEuphoriaTrigger();
        Commit();
    }

    /// <summary>Define a higiene diretamente (usado quando a ultima barata e esmagada).</summary>
    public void SetHygiene(float value)
    {
        ApplyPendingCareDecay();
        SaveData data = Save();
        data.hygiene = Mathf.Clamp01(value);
        CheckEuphoriaTrigger();
        Commit();
    }

    public void AddFun(float amount)
    {
        ApplyPendingCareDecay();
        SaveData data = Save();
        data.fun = Mathf.Clamp01(data.fun + amount);
        if (data.fun >= 1f && !FunBonusActive)
            ActivateFunBonus();
        CheckEuphoriaTrigger();
        Commit();
    }

    /// <summary>Define os cuidados e solicita a persistência com debounce.</summary>
    public void SetCare(float hunger, float fun, float hygiene)
    {
        ApplyPendingCareDecay();
        SaveData data = Save();
        data.hunger = Mathf.Clamp(hunger, 0f, MaxHunger);
        data.fun = Mathf.Clamp01(fun);
        if (data.fun >= 1f && !FunBonusActive)
            ActivateFunBonus();
        data.hygiene = Mathf.Clamp01(hygiene);
        CheckEuphoriaTrigger();
        Commit();
    }

    /// <summary>Define a quantidade de gosma diretamente (usado pelo painel do GD).</summary>
    public void SetGoo(float amount)
    {
        SaveData data = Save();
        data.goo = Mathf.Max(0f, amount);
        Commit();
    }

    /// <summary>Controle completo da euforia para o painel de testes do GD.</summary>
    public void SetEuphoriaTesting(bool active, bool adBoost, float durationHours = -1f)
    {
        SaveData data = Save();
        data.adEuphoriaBoostActive = active && adBoost;
        bool wasEuphoric = IsEuphoric;
        manualEuphoriaOverride = active;
        if (active)
        {
            float hours = durationHours > 0f ? durationHours : Mathf.Max(0.01f, euphoriaDurationHours);
            data.euphoriaEndUtc = DateTime.UtcNow.AddHours(hours).ToString("o");
            lastEuphoriaForBoost = true;
            RefreshEuphoriaMultiplier();
            if (!wasEuphoric)
                GameAudioManager.Instance?.PlayEuforiaStart();
        }
        else
        {
            data.euphoriaEndUtc = string.Empty;
            lastEuphoriaForBoost = false;
            UnregisterMultiplier(EuphoriaId);
        }
        Commit();
    }

    /// <summary>
    /// Encerra a euforia. Use resetManualOverride ao limpar o estado inicial
    /// do Play Mode para que o gatilho automatico por cuidados volte a valer.
    /// </summary>
    public void ClearEuphoria(bool resetManualOverride = false)
    {
        if (resetManualOverride)
            manualEuphoriaOverride = null;
        Save().euphoriaEndUtc = "";
        UnregisterMultiplier(EuphoriaId);
        Commit();
    }

    /// <summary>
    /// Liga/desliga a euforia manualmente (usado pelo SlimeDebugPanel).
    /// Enquanto existir override, CheckEuphoriaTrigger nao dispara sozinho,
    /// mesmo com os tres cuidados em 100%.
    /// </summary>
    public void SetEuphoriaManual(bool active)
    {
        bool wasEuphoric = IsEuphoric;
        manualEuphoriaOverride = active;
        if (active)
        {
            Save().euphoriaEndUtc = DateTime.UtcNow
                .AddHours(Mathf.Max(0.01f, euphoriaDurationHours))
                .ToString("o");
            RefreshEuphoriaMultiplier();
            if (!wasEuphoric)
                GameAudioManager.Instance?.PlayEuforiaStart();
        }
        else
        {
            Save().euphoriaEndUtc = string.Empty;
            UnregisterMultiplier(EuphoriaId);
        }
        Commit();
    }

    /// <summary>
    /// Libera o bonus do 1º anuncio: a euforia atual (ou a proxima) tera o
    /// dobro do multiplicador. Se ja estiver euforico, aplica na hora.
    /// </summary>
    public void GrantAdEuphoriaBoost()
    {
        SaveData data = Save();
        data.adEuphoriaBoostActive = true;
        lastEuphoriaForBoost = IsEuphoric;
        RefreshEuphoriaMultiplier();
        Commit();
        Debug.Log($"[Slime] Boost de euforia do anuncio ativo " +
                  $"(x{EuphoriaMultiplier():0.00}).");
    }

    public void AddGoo(float amount)
    {
        SaveData data = Save();
        data.goo = Mathf.Max(0f, data.goo + amount);
        Commit();
    }

    /// <summary>
    /// Credita gosma passiva (producao da Cama) sem gravar no disco a cada
    /// chamada. A UI recebe StateChanged na hora; o chamador pede a
    /// persistencia em um intervalo maior para nao saturar o disco.
    /// </summary>
    public void AddGooPassive(float amount)
    {
        if (amount <= 0f)
            return;
        SaveData data = Save();
        data.goo = Mathf.Max(0f, data.goo + amount);
        NotifyStateChanged();
    }

    /// <summary>Tenta gastar gosma. Retorna false se não houver saldo.</summary>
    public bool SpendGoo(float amount)
    {
        SaveData data = Save();
        if (data.goo < amount)
            return false;
        data.goo -= amount;
        Commit();
        return true;
    }

    public void RegisterMultiplier(string id, float multiplier)
    {
        gooMultipliers[id] = multiplier;
    }

    public void UnregisterMultiplier(string id)
    {
        gooMultipliers.Remove(id);
    }

    public float CurrentMultiplier()
    {
        float result = 1f;
        foreach (float multiplier in gooMultipliers.Values)
            result *= multiplier;
        return result;
    }

    /// <summary>
    /// Multiplicador gerado somente pela euforia (x1.00 a x2.00 por tier),
    /// sem incluir bonus de clique, presente ou outros efeitos temporarios.
    /// </summary>
    public float EuphoriaMultiplier()
    {
        if (!IsEuphoric)
            return 1f;
        if (gooMultipliers.TryGetValue(EuphoriaId, out float multiplier))
            return multiplier;

        float baseMultiplier = 1f + 0.25f * GetEuphoriaMoodTier();
        return Save().adEuphoriaBoostActive
            ? baseMultiplier * AdEuphoriaBoostFactor
            : baseMultiplier;
    }

    public bool IsEuphoric
    {
        get
        {
            string end = Save().euphoriaEndUtc;
            if (string.IsNullOrEmpty(end))
                return false;
            if (!DateTime.TryParse(end, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime endTime))
                return false;
            return DateTime.UtcNow < endTime;
        }
    }

    public TimeSpan EuphoriaRemaining()
    {
        string end = Save().euphoriaEndUtc;
        if (string.IsNullOrEmpty(end))
            return TimeSpan.Zero;
        if (!DateTime.TryParse(end, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime endTime))
            return TimeSpan.Zero;
        TimeSpan remaining = endTime - DateTime.UtcNow;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    public float EuphoriaCharge()
    {
        if (!IsEuphoric)
            return 0f;
        double total = TimeSpan.FromHours(Mathf.Max(0.01f, euphoriaDurationHours)).TotalSeconds;
        return Mathf.Clamp01((float)(EuphoriaRemaining().TotalSeconds / total));
    }

    /// <summary>
    /// Retorna o humor visual dos cuidados. O pior entre fome, diversao e
    /// higiene define o humor, para que o slime nao fique feliz enquanto ainda
    /// existe uma necessidade basica em zero.
    /// </summary>
    public int GetCareMoodTier()
    {
        float lowestCare = Mathf.Min(
            Mathf.Clamp01(Hunger),
            Mathf.Min(Mathf.Clamp01(Fun), Mathf.Clamp01(Hygiene)));

        float excellent = Mathf.Clamp01(moodExcellentThreshold);
        float good = Mathf.Clamp01(moodGoodThreshold);
        float okay = Mathf.Clamp01(moodOkayThreshold);

        // Mantem a ordem dos limiares mesmo se o Inspector for editado com
        // valores invertidos.
        excellent = Mathf.Max(excellent, good);
        excellent = Mathf.Max(excellent, okay);
        good = Mathf.Max(good, okay);

        if (lowestCare >= excellent) return 4;
        if (lowestCare >= good) return 3;
        if (lowestCare >= okay) return 2;
        return lowestCare > 0f ? 1 : 0;
    }

    public int GetEuphoriaMoodTier()
    {
        float charge = EuphoriaCharge();
        if (charge >= 0.75f) return 4;
        if (charge >= 0.50f) return 3;
        if (charge >= 0.25f) return 2;
        return charge > 0f ? 1 : 0;
    }

    public static readonly string[] MoodTexts = { ":(", ":|", ":0", ":P", ":)" };
    public static readonly Color[] MoodColors =
    {
        new Color(0.12f, 0.23f, 0.55f),
        new Color(0.25f, 0.25f, 0.28f),
        new Color(0.51f, 0.51f, 0.55f),
        new Color(0.51f, 0.71f, 0.55f),
        new Color(0.31f, 0.78f, 0.47f),
    };

    public void RefreshEuphoriaMultiplier()
    {
        if (!IsEuphoric)
        {
            UnregisterMultiplier(EuphoriaId);
            return;
        }
        float multiplier = 1f + 0.25f * GetEuphoriaMoodTier();
        if (Save().adEuphoriaBoostActive)
            multiplier *= AdEuphoriaBoostFactor;
        RegisterMultiplier(EuphoriaId, multiplier);
    }

    private void CheckEuphoriaTrigger()
    {
        // O debug assume o controle: nao interfere mais no gatilho automatico.
        if (manualEuphoriaOverride.HasValue)
            return;

        SaveData data = Save();
        if (IsEuphoric)
            return;
        // Gatilho automatico: os tres cuidados precisam estar acima de 95%.
        float threshold = Mathf.Clamp(euphoriaTriggerThreshold, 0.9f, 1f);
        if (data.hunger < threshold || data.fun < threshold || data.hygiene < threshold)
            return;
        data.euphoriaEndUtc = DateTime.UtcNow.AddHours(euphoriaDurationHours).ToString("o");
        RefreshEuphoriaMultiplier();
        GameAudioManager.Instance?.PlayEuforiaStart();
        Debug.Log("[Slime] Euforia iniciada automaticamente (3 cuidados acima de 95%).");
        Commit();
    }

    private void ActivateFunBonus()
    {
        funBonusClicksLeft = funBonusClickCount;
        // Bichinho Virtual (sticker): estende o tempo do bônus.
        funBonusTimer = funBonusDurationSeconds
            * (1f + StickerManager.FunBonusDurationFraction);
        RegisterMultiplier(FunBonusId, funBonusClickMultiplier);
    }

    private void ClearFunBonus()
    {
        funBonusClicksLeft = 0;
        funBonusTimer = 0f;
        UnregisterMultiplier(FunBonusId);
    }
}
