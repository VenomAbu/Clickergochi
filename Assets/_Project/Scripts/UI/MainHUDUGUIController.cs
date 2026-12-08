using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD principal da nova cena UGUI (MainScene) - port do MainHUDController
/// (UI Toolkit), mantendo as duas cenas funcionando em paralelo.
///
/// A cena tem 3 painéis (Room, Room (1), Room (2)) com um RawImage da slime
/// cada, mas UM único HUD compartilhado (SlimeConter, LvlTMP, medidores).
/// Este controlador: anexa SlimeClickRelay no ClickButton invisível (ou no
/// RawImage como fallback nos painéis ainda sem botão), alimenta os
/// elementos do HUD e é o dono dos medidores e dos balões de medida.
/// O áudio (SFX, música, volumes e mute) vive no GameAudioManager; aqui só
/// ficam os ícones dos botões de SFX e música, que reagem aos eventos
/// SfxMuteChanged e MusicMuteChanged.
/// Os RoomControllers ficam apenas com a barra de nível do comodo; os painéis
/// Album/Shop/Food são abertos pelo VerticalNavegationController.
/// </summary>
public class MainHUDUGUIController : MonoBehaviour
{
    public static MainHUDUGUIController Instance { get; private set; }

    [Header("Referencias (auto-find quando vazio)")]
    public SlimeManager slimeManager;
    public TMP_Text slimeCounter;   // "x 123"
    public TMP_Text levelLabel;     // "Nv 3"
    public Transform slimeRoot;     // Slimes3D (borda da euforia)

    [Header("Euforia")]
    [Tooltip("Cor da borda (Outline) da slime durante a euforia.")]
    public Color euphoriaColor = new Color(1f, 0.7921569f, 0.2745098f); // rgb(255,202,70)
    [Tooltip("Image do SlimeConter: troca para o fundo dourado na euforia.")]
    [SerializeField] private Image slimeCounterImage;
    [SerializeField] private Sprite slimeBgNormalSprite;
    [SerializeField] private Sprite slimeBgGoldSprite;
    [Tooltip("TMP dentro do SlimeConter que mostra o multiplicador atual.")]
    [SerializeField] private TMP_Text multiplierText;

    [Tooltip("Texto temporario do bonus do presente (ex.: x500). Vazio = sem bonus.")]
    private string _bonusMultiplierText;

    [Header("Measurements")]
    [Tooltip("Ordem: [HapinessFill, HungerFill, HygieneFill]. A cor de cada fill e a do Inspector; so o fillAmount e alterado.")]
    [SerializeField] private Image[] measureImages = new Image[3];
    [SerializeField] private float[] measureValues = new float[3];
    [SerializeField] private float[] measureMaxValues = new float[3] { 100f, 100f, 100f };

    [Header("Measurement Dialog Bubbles")]
    [SerializeField] private GameObject happinessBubble;
    [SerializeField] private GameObject hygieneBubble;
    [SerializeField] private GameObject hungerBubble;
    [SerializeField] private float bubbleDuration = 2f;

    [Header("Hygiene - Baratas")]
    [SerializeField] private HygieneCockroachManager hygieneCockroaches;

    [Header("Audio - Icones dos botoes (visual)")]
    [SerializeField] private GameObject soundIcon;
    [SerializeField] private GameObject noSoundIcon;
    [SerializeField] private GameObject musicIcon;
    [SerializeField] private GameObject noMusicIcon;

    // ---- estado interno ----
    private int _level = 1;
    private bool _euphoriaActive;
    private bool _temporaryEuphoriaVisual;
    private bool _multiplierTextVisible;
    private float _euphoriaCheckTimer;
    private SlimeClickFeedbackFX _slimeClickFX;
    private FoodBonusManager _foodBonus;
    private Image _hungerPurpleOutline;
    private Image _hungerOverfillPizza;
    private Image _hungerOverfillGlow;
    private bool _hungerVisualsBuilt;
    private float _hungerGlowPhase;
    private static Sprite _proceduralRingSprite;
    private static Sprite _proceduralResetIconSprite;
    private Button _resetGameButton;

    private RoomController[] _roomControllers = new RoomController[0];
    private FurnitureManager _furniture;
    private SaveManager _subscribedSaveManager;
    private Coroutine _bubbleCoroutine;

    private Outline[] _outlines;
    private Color[] _outlinesOriginal;

    // =========================================
    // CICLO DE VIDA
    // =========================================

    private void Awake()
    {
        Instance = this;
        ResolveReferences();
        EnsureResetGameButton();
        UpdateAllMensure();
        UpdateSoundVisual();
        UpdateMusicVisual();
        HideAllBubbles();
    }

    private void OnEnable()
    {
        if (slimeManager != null)
            slimeManager.StateChanged += HandleStateChanged;

        _subscribedSaveManager = SaveManager.Instance;
        if (_subscribedSaveManager != null)
            _subscribedSaveManager.SaveDataChanged += HandleSaveDataChanged;

        if (_furniture != null)
            _furniture.StateChanged += HandleStateChanged;

        _foodBonus = FoodBonusManager.Instance;
        if (_foodBonus != null)
            _foodBonus.StateChanged += HandleStateChanged;

        // Troca de sala muda o nivel/custo mostrados no topo.
        HorizontalNavegationController.RoomChanged += HandleRoomChanged;

        if (GameAudioManager.Instance != null)
        {
            GameAudioManager.Instance.SfxMuteChanged += HandleSfxMuteChanged;
            GameAudioManager.Instance.MusicMuteChanged += HandleMusicMuteChanged;
        }
        UpdateSoundVisual();
        UpdateMusicVisual();

        PullFromManager();
    }

    private void OnDisable()
    {
        if (slimeManager != null)
            slimeManager.StateChanged -= HandleStateChanged;
        if (_subscribedSaveManager != null)
            _subscribedSaveManager.SaveDataChanged -= HandleSaveDataChanged;
        _subscribedSaveManager = null;
        if (_furniture != null)
            _furniture.StateChanged -= HandleStateChanged;
        if (_foodBonus != null)
            _foodBonus.StateChanged -= HandleStateChanged;
        HorizontalNavegationController.RoomChanged -= HandleRoomChanged;
        if (GameAudioManager.Instance != null)
        {
            GameAudioManager.Instance.SfxMuteChanged -= HandleSfxMuteChanged;
            GameAudioManager.Instance.MusicMuteChanged -= HandleMusicMuteChanged;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        AnimateHungerFruitVisuals();

        // Checagem periodica da euforia (borda acompanha o estado).
        _euphoriaCheckTimer += Time.unscaledDeltaTime;
        if (_euphoriaCheckTimer >= 0.5f)
        {
            _euphoriaCheckTimer = 0f;
            RefreshEuphoria();
            RefreshHungerFruitVisuals();
        }
    }

    // =========================================
    // REFERENCIAS (auto-find)
    // =========================================

    private void ResolveReferences()
    {
        if (slimeManager == null)
            slimeManager = SlimeManager.Instance;
        Transform counterRoot = FindTransformByName("SlimeConter");
        if (slimeCounter == null)
        {
            // O TMP do contador esta no filho "text" do SlimeConter (o pai so
            // tem Image) — o GetComponent direto no pai retornava null e o
            // texto ficava sempre vazio.
            if (counterRoot != null)
                slimeCounter = counterRoot.GetComponentInChildren<TMP_Text>(true);
        }
        if (slimeCounterImage == null && counterRoot != null)
            slimeCounterImage = counterRoot.GetComponent<Image>();
        if (slimeBgNormalSprite == null && slimeCounterImage != null)
            slimeBgNormalSprite = slimeCounterImage.sprite;
        if (multiplierText == null && counterRoot != null)
        {
            Transform t = counterRoot.Find("MultiplierText");
            if (t != null)
                multiplierText = t.GetComponent<TMP_Text>();
        }
        if (multiplierText != null)
        {
            // Mantem producao automatica + multiplicador ("1.2K/s | x500") em
            // uma linha legivel dentro da largura do SlimeConter.
            multiplierText.textWrappingMode = TextWrappingModes.NoWrap;
            multiplierText.enableAutoSizing = true;
            multiplierText.fontSizeMin = 14f;
            multiplierText.fontSizeMax = Mathf.Max(14f, multiplierText.fontSize);
        }
        if (slimeBgGoldSprite == null)
        {
            foreach (Sprite sprite in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (sprite.name == "SlimeBG_Gold_0")
                {
                    slimeBgGoldSprite = sprite;
                    break;
                }
            }
        }
        if (levelLabel == null)
        {
            // Busca APENAS dentro do HUD: o "LvlTMP" da cena e o do popup de
            // movel (unico existente) — antes o HUD escrevia "Nv X" dentro do
            // popup, sobrescrevendo o nivel do movel.
            levelLabel = FindInChildrenByName<TMP_Text>("LvlTMP");
        }
        if (slimeRoot == null)
        {
            Transform t = FindTransformByName("Slimes3D");
            if (t != null)
                slimeRoot = t;
        }

        if (soundIcon == null)
            soundIcon = FindTransformByName("SoundIcon")?.gameObject;
        if (noSoundIcon == null)
            noSoundIcon = FindTransformByName("NoSoundIcon")?.gameObject;
        if (musicIcon == null)
            musicIcon = FindTransformByName("MusicIcon")?.gameObject;
        if (noMusicIcon == null)
            noMusicIcon = FindTransformByName("NoMusicIcon")?.gameObject;

        if (hygieneCockroaches == null)
            hygieneCockroaches = FindFirstObjectByType<HygieneCockroachManager>();

        _furniture = FurnitureManager.Instance;
        // Include: as salas 2/3 nascem inativas (navegacao) e tambem precisam
        // de refresh quando a HUD puxar o estado.
        _roomControllers = FindObjectsByType<RoomController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        // Clique na slime: prefere o ClickButton invisível (área menor que a
        // imagem, que é imensa). O RawImage do mesmo painel fica com raycast
        // desligado, senão ele (desenhado por cima) interceptaria o clique.
        // Painéis ainda sem botão mantêm o relay no RawImage (fallback).
        int relays = 0;
        foreach (var t in FindTransformsByName("ClickButton"))
        {
            var relay = t.GetComponent<SlimeClickRelay>();
            if (relay == null)
                relay = t.gameObject.AddComponent<SlimeClickRelay>();
            relay.Init(this);
            // O pop de escala vale para a imagem da slime (irmã do botão).
            relay.popTarget = t.parent != null ? t.parent.Find("RawImage") : null;
            AttachSlimeClickFX(t.parent != null ? t.parent : t, t as RectTransform);
            relays++;
        }

        foreach (var t in FindTransformsByName("RawImage"))
        {
            if (t.parent != null && t.parent.Find("ClickButton") != null)
            {
                var raw = t.GetComponent<UnityEngine.UI.RawImage>();
                if (raw != null && raw.raycastTarget)
                    raw.raycastTarget = false;
                continue;
            }

            var fallback = t.GetComponent<SlimeClickRelay>();
            if (fallback == null)
                fallback = t.gameObject.AddComponent<SlimeClickRelay>();
            fallback.Init(this);
            AttachSlimeClickFX(t.parent != null ? t.parent : t, t as RectTransform);
            relays++;
        }

        if (relays == 0)
            Debug.LogWarning("[MainHUDUGUI] Nenhum ClickButton nem RawImage da slime encontrado.", this);
        if (slimeManager == null)
            Debug.LogWarning("[MainHUDUGUI] SlimeManager nao encontrado na cena.", this);
        if (_roomControllers.Length == 0)
            Debug.LogWarning("[MainHUDUGUI] Nenhum RoomController na cena.", this);
        if (slimeCounter == null)
        {
            Debug.LogWarning(
                "[MainHUDUGUI] SlimeConter do HUD nao encontrado.", this);
        }
        // levelLabel e opcional: a cena ainda nao tem rotulo de nivel no HUD
        // (sem ele o HUD simplesmente nao escreve "Nv X" em lugar nenhum).

        CollectOutlines();
    }

    private static Transform FindTransformByName(string name)
    {
        foreach (var t in FindObjectsByType<Transform>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name == name)
                return t;
        }
        return null;
    }

    private T FindInChildrenByName<T>(string name) where T : Component
    {
        foreach (var c in GetComponentsInChildren<T>(true))
        {
            if (c.name == name)
                return c;
        }
        return null;
    }

    private static List<Transform> FindTransformsByName(string name)
    {
        var result = new List<Transform>();
        foreach (var t in FindObjectsByType<Transform>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name == name)
                result.Add(t);
        }
        return result;
    }

    private void CollectOutlines()
    {
        var all = FindObjectsByType<Outline>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        var list = new List<Outline>();

        // Prefere os Outlines dentro de Slimes3D (a slime principal).
        if (slimeRoot != null)
        {
            foreach (var o in all)
            {
                if (o != null && o.transform.IsChildOf(slimeRoot))
                    list.Add(o);
            }
        }
        if (list.Count == 0)
            list.AddRange(all);

        _outlines = list.ToArray();
        _outlinesOriginal = new Color[_outlines.Length];
        for (int i = 0; i < _outlines.Length; i++)
            _outlinesOriginal[i] = _outlines[i] != null
                ? _outlines[i].outlineColor
                : Color.white;
    }

    // =========================================
    // EVENTOS DOS MANAGERS
    // =========================================

    private void HandleStateChanged()
    {
        if (isActiveAndEnabled)
            PullFromManager();
    }

    private void HandleRoomChanged(RoomKind room)
    {
        // O topo passa a mostrar o nivel/custo da sala recem-aberta.
        if (isActiveAndEnabled)
            PullFromManager();
    }

    private void HandleSaveDataChanged(SaveData data)
    {
        if (isActiveAndEnabled)
            PullFromManager();
    }

    private void HandleSfxMuteChanged(bool muted)
    {
        UpdateSoundVisual();
    }

    private void HandleMusicMuteChanged(bool muted)
    {
        UpdateMusicVisual();
    }

    // =========================================
    // PUXAR ESTADO -> UI
    // =========================================

    /// <summary>Puxa gosma, nivel e cuidados do SlimeManager para a UI.</summary>
    public void PullFromManager()
    {
        if (slimeManager == null)
            return;

        SaveManager saveManager = SaveManager.Instance;
        SaveData save = saveManager != null ? saveManager.GetSaveData() : null;

        if (_furniture != null)
        {
            // A barra do topo acompanha o nivel da sala ATUAL em que o
            // jogador esta (GDD: clique-base = nivel do comodo).
            RoomKind room = HorizontalNavegationController.CurrentRoom;
            _level = _furniture.RoomLevel(room);
        }
        else if (save != null)
        {
            _level = Mathf.Max(1, save.objectLevel);
        }

        if (slimeCounter != null)
        {
            // Numeracao compacta de clicker (1.23K, 45.6M...) direto do saldo
            // em float, sem estourar int em valores gigantes.
            slimeCounter.text = FurnitureShopUI.FormatCompact(
                save != null ? save.goo : slimeManager.Goo);
        }
        if (levelLabel != null)
            levelLabel.text = $"Nv {_level}";

        // Medidores e baloes pertencem a este HUD; as salas apenas mantem
        // a barra de nivel do comodo.
        SetMeasures(
            slimeManager.Hunger, slimeManager.Fun, slimeManager.Hygiene);

        if (hygieneCockroaches != null)
            hygieneCockroaches.Refresh();

        // Cada sala reaprende a propria barra com o progresso do SEU comodo.
        foreach (var rc in _roomControllers)
        {
            if (rc == null)
                continue;
            rc.RefreshLevelBar();
        }

        RefreshEuphoria();
    }

    /// <summary>
    /// Borda dourada temporaria do bonus do presente. Nao altera o estado da
    /// euforia real: se ela estiver ativa, a borda continua dourada ao final.
    /// </summary>
    public void SetTemporaryEuphoriaVisual(bool active)
    {
        _temporaryEuphoriaVisual = active;
        RefreshEuphoria(true);
    }

    /// <summary>
    /// Multiplicador do bonus do presente no TMP do SlimeConter. Enquanto o
    /// texto nao e vazio, ele tem prioridade sobre o multiplicador da euforia.
    /// Passe null/empty ao terminar o bonus.
    /// </summary>
    public void SetBonusMultiplierText(string text)
    {
        _bonusMultiplierText = string.IsNullOrEmpty(text) ? null : text;
        RefreshEuphoria(true);
    }

    private void RefreshEuphoria(bool force = false)
    {
        if (slimeManager == null)
            return;

        bool realEuphoria = slimeManager.IsEuphoric;
        // O visual dourado vale para a euforia real e o bonus do presente.
        bool euphoric = _temporaryEuphoriaVisual || realEuphoria;
        bool hasBonusMultiplier = !string.IsNullOrEmpty(_bonusMultiplierText);
        bool hasBonus = hasBonusMultiplier || realEuphoria;

        FurnitureManager furniture = _furniture != null
            ? _furniture
            : FurnitureManager.Instance;
        float autoRate = furniture != null ? furniture.BedGooPerSecond : 0f;
        bool hasAutoProduction = autoRate > 0f;

        bool showMultiplier = hasAutoProduction || hasBonus;
        bool stateChanged = force || euphoric != _euphoriaActive ||
            showMultiplier != _multiplierTextVisible;

        if (stateChanged)
        {
            _euphoriaActive = euphoric;
            _multiplierTextVisible = showMultiplier;
            if (_outlines != null)
            {
                for (int i = 0; i < _outlines.Length; i++)
                {
                    if (_outlines[i] == null)
                        continue;
                    _outlines[i].outlineColor = euphoric
                        ? euphoriaColor
                        : _outlinesOriginal[i];
                }
            }

            if (slimeCounterImage != null)
            {
                slimeCounterImage.sprite = euphoric && slimeBgGoldSprite != null
                    ? slimeBgGoldSprite
                    : slimeBgNormalSprite;
            }
            if (multiplierText != null)
                multiplierText.gameObject.SetActive(showMultiplier);
        }

        // Atualiza mesmo sem troca de estado: o tier da euforia e a taxa
        // automatica (com buffs de comida/sticker/euforia) mudam com o tempo.
        if (showMultiplier && multiplierText != null)
        {
            string autoPart = hasAutoProduction
                ? FormatAutoProduction(autoRate)
                : null;
            string bonusPart = hasBonusMultiplier
                ? _bonusMultiplierText
                : realEuphoria
                    ? "x" + slimeManager.EuphoriaMultiplier()
                        .ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                    : null;

            if (autoPart != null && bonusPart != null)
                multiplierText.text = $"{autoPart} | {bonusPart}";
            else
                multiplierText.text = autoPart ?? bonusPart;
        }
    }

    private static string FormatAutoProduction(float rate)
    {
        string value = rate < 1000f
            ? rate.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
            : FurnitureShopUI.FormatCompact(rate);
        return $"{value}/s";
    }

    // =========================================
    // CLIQUE NA SLIME (chamado pelo SlimeClickRelay)
    // =========================================

    private void AttachSlimeClickFX(Transform host, RectTransform centerRef)
    {
        if (host == null)
            return;

        SlimeClickFeedbackFX fx = host.GetComponent<SlimeClickFeedbackFX>();
        if (fx == null)
            fx = host.gameObject.AddComponent<SlimeClickFeedbackFX>();
        fx.Configure(centerRef, slimeRoot);
        if (_slimeClickFX == null)
            _slimeClickFX = fx;
    }

    public void OnSlimePointerDown()
    {
        float gain = 0f;
        bool wasCritical = false;
        if (slimeManager != null)
        {
            gain = slimeManager.RegisterClick();
            wasCritical = slimeManager.LastClickWasCritical;
            PullFromManager();
        }
        _slimeClickFX?.Play(gain, wasCritical);
        PlaySlimeHit();
        GameAudioManager.Instance?.PlaySlime();
    }

    /// <summary>
    /// Toca a animacao de hit do slime a cada clique. O graph nao tem
    /// parametros, entao o Play e feito pelo hash do nome do estado
    /// ("Take Damage"), com normalizeTime 0 para reiniciar mesmo se ja
    /// estiver tocando. A transicao de saida do estado vai para o Idle
    /// de descanso (corrigido no Slime.controller), nunca para a cadeia
    /// que leva ao Die.
    /// </summary>
    private void PlaySlimeHit()
    {
        if (slimeRoot == null)
            return;
        Animator animator = slimeRoot.GetComponentInChildren<Animator>();
        if (animator == null)
            return;
        animator.Play(Animator.StringToHash("Take Damage"), 0, 0f);
    }

    // =========================================
    // MEASUREMENTS
    // =========================================

    /// <summary>
    /// Alimenta os medidores com os cuidados do slime (0-1).
    /// Ordem interna de measureImages: [HapinessFill, HungerFill, HygieneFill].
    /// O fill mostra a necessidade pendente: quanto mais atendido o cuidado,
    /// menor o fillAmount. A cor vem configurada na cena e nao e alterada.
    /// </summary>
    public void SetMeasures(float hunger, float fun, float hygiene)
    {
        if (measureValues == null || measureValues.Length < 3)
            return;

        measureValues[0] = Mathf.Clamp01(fun) * 100f;
        measureValues[1] = Mathf.Clamp01(hunger) * 100f;
        measureValues[2] = Mathf.Clamp01(hygiene) * 100f;
        UpdateAllMensure();
        RefreshHungerFruitVisuals();
    }

    // =========================================
    // FRUTA ESTRANHA: OUTLINE ROXA + PIZZA DOURADA (>100% FOME)
    // =========================================

    private void EnsureHungerFruitVisuals()
    {
        if (_hungerVisualsBuilt)
            return;

        if (measureImages == null || measureImages.Length < 2 || measureImages[1] == null)
            return;

        Image hungerFill = measureImages[1];
        Transform hungerRoot = hungerFill.transform.parent;
        if (hungerRoot == null)
            return;

        _hungerVisualsBuilt = true;
        Sprite circleSprite = hungerFill.sprite;
        int insertIndex = hungerFill.transform.GetSiblingIndex() + 1;

        // 1. Brilho externo dourado em forma de pizza (atras do wedge principal).
        _hungerOverfillGlow = CreateRadialOverlay(
            hungerRoot,
            "HungerOverfillGlow",
            circleSprite,
            new Vector2(142f, 142f),
            insertIndex);
        _hungerOverfillGlow.gameObject.SetActive(false);

        // 2. Barrinha de saciedade em forma de pizza dourada (>100% ate 150%).
        _hungerOverfillPizza = CreateRadialOverlay(
            hungerRoot,
            "HungerOverfillPizza",
            circleSprite,
            hungerFill.rectTransform.rect.size,
            insertIndex + 1);
        _hungerOverfillPizza.gameObject.SetActive(false);

        // 3. Outline circular roxa em volta do HungerMeasurer durante a Fruta Estranha.
        var outlineGo = new GameObject("HungerFruitPurpleOutline",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        outlineGo.transform.SetParent(hungerRoot, false);
        outlineGo.transform.SetSiblingIndex(insertIndex + 2);

        RectTransform ort = outlineGo.GetComponent<RectTransform>();
        ort.anchorMin = new Vector2(0.5f, 0.5f);
        ort.anchorMax = new Vector2(0.5f, 0.5f);
        ort.pivot = new Vector2(0.5f, 0.5f);
        ort.anchoredPosition = Vector2.zero;
        ort.sizeDelta = hungerFill.rectTransform.rect.size + new Vector2(18f, 18f);

        _hungerPurpleOutline = outlineGo.GetComponent<Image>();
        _hungerPurpleOutline.sprite = GetOrCreateRingSprite();
        _hungerPurpleOutline.color = new Color(0.68f, 0.18f, 1f, 0.95f);
        _hungerPurpleOutline.preserveAspect = true;
        _hungerPurpleOutline.raycastTarget = false;
        outlineGo.SetActive(false);
    }

    private static Image CreateRadialOverlay(
        Transform parent,
        string name,
        Sprite sprite,
        Vector2 size,
        int siblingIndex)
    {
        var go = new GameObject(name,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        go.transform.SetSiblingIndex(siblingIndex);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;

        Image img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Radial360;
        img.fillOrigin = (int)Image.Origin360.Top;
        img.fillClockwise = true;
        img.fillAmount = 0f;
        img.raycastTarget = false;
        return img;
    }

    private void RefreshHungerFruitVisuals()
    {
        EnsureHungerFruitVisuals();
        if (!_hungerVisualsBuilt)
            return;

        FoodBonusManager bonus = _foodBonus != null ? _foodBonus : FoodBonusManager.Instance;
        bool hasFruitBoost = bonus != null && bonus.HasHungerCapBoost;

        if (_hungerPurpleOutline != null)
            _hungerPurpleOutline.gameObject.SetActive(hasFruitBoost);

        float hunger = slimeManager != null ? slimeManager.Hunger : 0f;
        float extraCap = bonus != null ? bonus.HungerCapBonusFraction : 0f;
        float overfill = extraCap > 0f
            ? Mathf.Clamp01((hunger - 1f) / extraCap)
            : 0f;
        bool showPizza = overfill > 0.001f;

        if (_hungerOverfillPizza != null)
        {
            _hungerOverfillPizza.gameObject.SetActive(showPizza);
            if (showPizza)
                _hungerOverfillPizza.fillAmount = overfill;
        }

        if (_hungerOverfillGlow != null)
        {
            _hungerOverfillGlow.gameObject.SetActive(showPizza);
            if (showPizza)
                _hungerOverfillGlow.fillAmount = overfill;
        }
    }

    private void AnimateHungerFruitVisuals()
    {
        if (!_hungerVisualsBuilt)
            return;

        bool purpleActive = _hungerPurpleOutline != null && _hungerPurpleOutline.gameObject.activeSelf;
        bool pizzaActive = _hungerOverfillPizza != null && _hungerOverfillPizza.gameObject.activeSelf;
        if (!purpleActive && !pizzaActive)
            return;

        _hungerGlowPhase += Time.unscaledDeltaTime * 5f;
        float pulse = 0.5f + 0.5f * Mathf.Sin(_hungerGlowPhase);

        if (purpleActive)
        {
            _hungerPurpleOutline.color = Color.Lerp(
                new Color(0.58f, 0.14f, 0.92f, 0.88f),
                new Color(0.84f, 0.42f, 1f, 1f),
                pulse);
        }

        if (pizzaActive)
        {
            _hungerOverfillPizza.color = Color.Lerp(
                new Color(1f, 0.78f, 0.10f, 0.80f),
                new Color(1f, 0.97f, 0.58f, 0.98f),
                pulse);
            float scale = Mathf.Lerp(1f, 1.045f, pulse);
            _hungerOverfillPizza.rectTransform.localScale = Vector3.one * scale;

            if (_hungerOverfillGlow != null)
            {
                _hungerOverfillGlow.color = Color.Lerp(
                    new Color(1f, 0.86f, 0.20f, 0.22f),
                    new Color(1f, 0.98f, 0.65f, 0.55f),
                    pulse);
                _hungerOverfillGlow.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.02f, 1.09f, pulse);
            }
        }
    }

    private static Sprite GetOrCreateRingSprite()
    {
        if (_proceduralRingSprite != null)
            return _proceduralRingSprite;

        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        float half = (size - 1) * 0.5f;
        const float innerR = 0.84f;
        const float outerR = 0.98f;
        const float feather = 0.03f;

        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            float dy = (y - half) / half;
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float aIn = Mathf.Clamp01((r - (innerR - feather)) / feather);
                float aOut = Mathf.Clamp01(((outerR + feather) - r) / feather);
                byte alpha = (byte)Mathf.RoundToInt(aIn * aOut * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        _proceduralRingSprite = Sprite.Create(
            tex,
            new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f),
            100f);
        return _proceduralRingSprite;
    }

    public void UpdateAllMensure()
    {
        if (measureImages == null || measureValues == null)
            return;

        int count = Mathf.Min(measureImages.Length, measureValues.Length);
        for (int i = 0; i < count; i++)
        {
            if (measureImages[i] == null)
                continue;

            float maxValue =
                measureMaxValues != null && i < measureMaxValues.Length
                    ? measureMaxValues[i]
                    : 100f;

            float percentage = maxValue > 0f
                ? measureValues[i] / maxValue
                : 0f;

            // Necessidade pendente: 0% atendido = anel cheio;
            // 100% atendido = anel vazio. A cor permanece a da cena.
            measureImages[i].fillAmount = Mathf.Clamp01(1f - percentage);
        }
    }

    // =========================================
    // MEASUREMENT DIALOG BUBBLES
    // =========================================

    public void MensureHappinessBtt() => ToggleBubble(happinessBubble);

    public void MensureHygieneBtt() => ToggleBubble(hygieneBubble);

    public void MensureHungerBtt() => ToggleBubble(hungerBubble);

    /// <summary>Clique no proprio dialogo tambem fecha o balao.</summary>
    public void HideBubbles()
    {
        if (_bubbleCoroutine != null)
        {
            StopCoroutine(_bubbleCoroutine);
            _bubbleCoroutine = null;
        }
        HideAllBubbles();
    }

    private void ToggleBubble(GameObject bubble)
    {
        if (bubble == null)
            return;

        // Clique repetido no mesmo botao/dialogo esconde o balao.
        if (bubble.activeSelf)
        {
            HideBubbles();
            return;
        }

        ShowBubble(bubble);
    }

    private void ShowBubble(GameObject bubble)
    {
        // StartCoroutine falha em MonoBehaviour de GameObject inativo.
        if (bubble == null || !isActiveAndEnabled)
            return;

        if (_bubbleCoroutine != null)
        {
            StopCoroutine(_bubbleCoroutine);
            _bubbleCoroutine = null;
        }

        HideAllBubbles();
        bubble.SetActive(true);
        _bubbleCoroutine = StartCoroutine(HideBubbleAfterDelay(bubble));
    }

    private IEnumerator HideBubbleAfterDelay(GameObject bubble)
    {
        yield return new WaitForSeconds(bubbleDuration);

        if (bubble != null)
            bubble.SetActive(false);

        _bubbleCoroutine = null;
    }

    private void HideAllBubbles()
    {
        if (happinessBubble != null)
            happinessBubble.SetActive(false);
        if (hungerBubble != null)
            hungerBubble.SetActive(false);
        if (hygieneBubble != null)
            hygieneBubble.SetActive(false);
    }

    // =========================================
    // AUDIO - APENAS VISUAL DOS BOTOES
    // =========================================

    private void UpdateSoundVisual()
    {
        bool muted = GameAudioManager.Instance == null ||
                     GameAudioManager.Instance.IsSfxMuted;

        if (soundIcon != null)
            soundIcon.SetActive(!muted);
        if (noSoundIcon != null)
            noSoundIcon.SetActive(muted);
    }

    private void UpdateMusicVisual()
    {
        bool muted = GameAudioManager.Instance == null ||
                     GameAudioManager.Instance.IsMusicMuted;

        if (musicIcon != null)
            musicIcon.SetActive(!muted);
        if (noMusicIcon != null)
            noMusicIcon.SetActive(muted);
    }

    // =========================================
    // BOTAO DE REINICIAR O JOGO DO ZERO (HUD)
    // =========================================

    private void EnsureResetGameButton()
    {
        if (_resetGameButton != null)
            return;

        // Usa o ResetAllBtt da cena (HUD) se existir, preservando arte e posicao.
        Transform sceneReset = FindInSceneByName("ResetAllBtt");
        if (sceneReset != null)
        {
            Button btn = sceneReset.GetComponent<Button>();
            if (btn == null)
                btn = sceneReset.gameObject.AddComponent<Button>();

            UIFeelGeral feel = sceneReset.GetComponent<UIFeelGeral>();
            if (feel == null)
                feel = sceneReset.gameObject.AddComponent<UIFeelGeral>();

            _resetGameButton = btn;
            _resetGameButton.onClick.AddListener(() =>
            {
                GameAudioManager.Instance?.PlayClick();
                feel.PlayStretchAndSquash();
                RequestResetGameConfirmation();
            });
            return;
        }

        Transform musicBtt = FindInSceneByName("MusicBtt");
        if (musicBtt == null || musicBtt.parent == null)
            return;

        Transform existing = musicBtt.parent.Find("ResetGameBtt");
        GameObject resetObj;
        if (existing != null)
        {
            resetObj = existing.gameObject;
        }
        else
        {
            resetObj = Instantiate(musicBtt.gameObject, musicBtt.parent);
            resetObj.name = "ResetGameBtt";

            RectTransform musicRt = musicBtt as RectTransform;
            RectTransform resetRt = resetObj.GetComponent<RectTransform>();
            if (musicRt != null && resetRt != null)
            {
                float spacing = 180f;
                Transform soundBtt = musicBtt.parent.Find("SoundBtt");
                if (soundBtt is RectTransform soundRt)
                {
                    float delta = Mathf.Abs(soundRt.anchoredPosition.y - musicRt.anchoredPosition.y);
                    if (delta > 10f)
                        spacing = delta;
                }
                resetRt.anchoredPosition = new Vector2(
                    musicRt.anchoredPosition.x,
                    musicRt.anchoredPosition.y - spacing);
            }

            for (int i = resetObj.transform.childCount - 1; i >= 0; i--)
                Destroy(resetObj.transform.GetChild(i).gameObject);

            Image bg = resetObj.GetComponent<Image>();
            if (bg != null)
                bg.color = new Color(0.95f, 0.34f, 0.34f, 1f);

            GameObject iconGo = new GameObject("ResetIcon",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconGo.transform.SetParent(resetObj.transform, false);
            RectTransform iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0.5f, 0.5f);
            iconRt.anchorMax = new Vector2(0.5f, 0.5f);
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = Vector2.zero;
            iconRt.sizeDelta = new Vector2(74f, 74f);

            Image iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = GetOrCreateResetIconSprite();
            iconImg.color = Color.white;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
        }

        Button oldBtn = resetObj.GetComponent<Button>();
        ColorBlock colors = oldBtn != null ? oldBtn.colors : ColorBlock.defaultColorBlock;
        Graphic targetGraphic = oldBtn != null ? oldBtn.targetGraphic : resetObj.GetComponent<Image>();
        if (oldBtn != null)
            DestroyImmediate(oldBtn);

        _resetGameButton = resetObj.AddComponent<Button>();
        _resetGameButton.targetGraphic = targetGraphic;
        _resetGameButton.colors = colors;

        UIFeelGeral fallbackFeel = resetObj.GetComponent<UIFeelGeral>();
        if (fallbackFeel == null)
            fallbackFeel = resetObj.AddComponent<UIFeelGeral>();

        _resetGameButton.onClick.AddListener(() =>
        {
            GameAudioManager.Instance?.PlayClick();
            fallbackFeel.PlayStretchAndSquash();
            RequestResetGameConfirmation();
        });
    }

    private static Transform FindInSceneByName(string objectName)
    {
        foreach (Transform t in FindObjectsByType<Transform>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name == objectName)
                return t;
        }
        return null;
    }

    private void RequestResetGameConfirmation()
    {
        PopUpConfirmController confirm2 = PopUpConfirmController.FindPopUpConfirm2();
        if (confirm2 != null)
        {
            confirm2.Show(
                "Reiniciar Jogo?",
                "Todo o seu progresso será apagado e o jogo vai começar do zero.",
                "Reiniciar",
                ExecuteFullGameReset);
            return;
        }

        PopupController popup = PopupController.Instance;
        if (popup != null)
        {
            popup.ShowConfirm(
                "Reiniciar Jogo?",
                "Todo o seu progresso será apagado e o jogo vai começar do zero.",
                "Reiniciar",
                ExecuteFullGameReset);
            return;
        }

        ExecuteFullGameReset();
    }

    /// <summary>Reinicia completamente o jogo do zero (save, comodos, moveis, skins, stickers, anuncios, cuidados).</summary>
    public void ExecuteFullGameReset()
    {
        SaveManager.Instance?.ResetAllData();
        FoodBonusManager.Instance?.ClearAllEffects();
        SlimeManager.Instance?.ClearEuphoria(true);
        SlimeSkinShopUGUIController.ApplyEquipped();
        PopupController.Instance?.ApplySavedSkins();

        FurnitureManager.Instance?.NotifyBalanceChanged();
        FoodBonusManager.Instance?.NotifyBalanceChanged();

        SlimeSkinShopUGUIController slimeShop =
            FindFirstObjectByType<SlimeSkinShopUGUIController>(FindObjectsInactive.Include);
        if (slimeShop != null)
            slimeShop.RefreshButtons();

        SkinShopUGUIController skinShop =
            FindFirstObjectByType<SkinShopUGUIController>(FindObjectsInactive.Include);
        if (skinShop != null)
            skinShop.RefreshButtons();

        HorizontalNavegationController nav =
            FindFirstObjectByType<HorizontalNavegationController>(FindObjectsInactive.Include);
        if (nav != null && _roomControllers != null)
        {
            for (int i = 0; i < _roomControllers.Length; i++)
            {
                if (_roomControllers[i] != null && _roomControllers[i].Room == RoomKind.Quarto)
                {
                    nav.SetCurrentPanel(_roomControllers[i].gameObject);
                    break;
                }
            }
        }

        PullFromManager();
        Debug.Log("[HUD] Jogo reiniciado do zero pelo jogador.");
    }

    /// <summary>Gera um icone vetorial nitido de seta circular (reiniciar) em 128x128.</summary>
    private static Sprite GetOrCreateResetIconSprite()
    {
        if (_proceduralResetIconSprite != null)
            return _proceduralResetIconSprite;

        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "HUDResetIconSprite",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color32[] pixels = new Color32[size * size];
        float c = (size - 1) * 0.5f;
        float rOuter = size * 0.39f;
        float rInner = size * 0.255f;

        // Pontos do triangulo da ponta da seta (no topo-direita do arco)
        Vector2 tip = new Vector2(c + size * 0.34f, c + size * 0.14f);
        Vector2 p1 = new Vector2(c + size * 0.12f, c + size * 0.27f);
        Vector2 p2 = new Vector2(c + size * 0.37f, c + size * 0.37f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - c;
                float dy = y - c;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float angleDeg = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                if (angleDeg < 0f) angleDeg += 360f;

                float alpha = 0f;

                // Arco circular de ~285 graus (de 45 deg ate 330 deg no sentido anti-horario)
                bool inArcAngle = angleDeg >= 42f && angleDeg <= 332f;
                if (inArcAngle)
                {
                    float aOuter = Mathf.Clamp01((rOuter - dist) * 0.9f + 0.5f);
                    float aInner = Mathf.Clamp01((dist - rInner) * 0.9f + 0.5f);
                    alpha = Mathf.Max(alpha, Mathf.Min(aOuter, aInner));
                }

                // Ponta da seta (triangulo preenchido)
                Vector2 pt = new Vector2(x, y);
                if (PointInTriangle(pt, tip, p1, p2))
                    alpha = 1f;

                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);

        _proceduralResetIconSprite = Sprite.Create(
            tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return _proceduralResetIconSprite;
    }

    private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
        float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
        bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
        bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
        return !(hasNeg && hasPos);
    }

}
