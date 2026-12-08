using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Loja de comida do MainScene (UGUI), adaptada da versao UI Toolkit do
/// TesteDanillo, SEM raridade: cada comida vende um card so, usando a
/// variante do meio (tiers[1]) de preco/efeito. Monta os cards em runtime
/// a partir do FoodCardPrefab que ja existe na cena (nenhuma edicao de
/// cena), mostra o efeito/fome no Food Description TMP e compra direto
/// no clique, sem popup de confirmacao.
/// </summary>
public class FoodShopUGUIController : MonoBehaviour
{
    [Header("Feedback da compra")]
    [Tooltip("Cor do piscao no Image do card quando a comida e comprada.")]
    [SerializeField] private Color purchaseFlashColor = new Color(0.35f, 1f, 0.4f, 1f);
    [SerializeField, Min(0.05f)] private float purchaseFlashDuration = 0.35f;

    [Tooltip("Sprite das particulas de gosma gasta. Se vazio, usa o SlimeIcon do BuyBtt.")]
    [SerializeField] private Sprite slimeParticleSprite;
    [Tooltip("Tint das particulas: gosma gasta em verde.")]
    [SerializeField] private Color slimeParticleColor = new Color(0.25f, 1f, 0.35f, 1f);
    [SerializeField] private int slimeParticleCount = 10;
    [SerializeField, Min(2f)] private float slimeParticleMinSize = 20f;
    [SerializeField, Min(2f)] private float slimeParticleMaxSize = 56f;
    [SerializeField, Min(1f)] private float slimeParticleSpeed = 260f;
    [SerializeField, Min(0.1f)] private float slimeParticleLife = 0.55f;

    [Header("Visual de Raridade (RarityBG)")]
    [SerializeField] private Color caseiraColor = new Color(0.55f, 0.33f, 0.16f, 1f);
    [SerializeField] private Color artesanalColor = new Color(0.84f, 0.17f, 0.21f, 1f);
    [SerializeField] private Color gourmetOverlayColor = new Color(1f, 0.88f, 0.15f, 0.5f);
    [SerializeField, Min(1f)] private float gourmetFrameRate = 8f;
    [SerializeField, Min(0.05f)] private float gourmetSparkleInterval = 0.22f;

    /// <summary>Um card da loja: comida, variante atual exibida e botao.</summary>
    private sealed class FoodCard
    {
        public FoodItemData Food;
        public FoodTier Tier;
        public Transform Root;
        public TMP_Text TitleText;
        public TMP_Text HungerText;
        public TMP_Text DescriptionText;
        public TMP_Text PriceText;
        public Image RarityBG;
        public TMP_Text RarityText;
        public Sprite DefaultRaritySprite;
        public Image.Type DefaultRarityImageType;
        public Image GourmetOverlay;
        public RectTransform SparkleLayer;
        public float SparkleTimer;
        public Image CardImage;
        /// <summary>Cor do prefab, capturada antes de qualquer piscao verde.</summary>
        public Color DefaultColor;
        public Transform BuyTransform;
        public Button Buy;
        public Coroutine FlashRoutine;
    }

    private sealed class GourmetSparkle
    {
        public RectTransform Rect;
        public Image Image;
        public Vector2 Velocity;
        public float Spin;
        public float Life;
        public float Age;
        public float MaxScale;
        public Color BaseColor;
    }

    private readonly List<FoodCard> cards = new();
    private readonly List<GourmetSparkle> gourmetSparkles = new();
    private RectTransform particleLayer;
    private FoodBonusManager subscribedBonus;
    private FoodRarityVisualsAsset rarityVisuals;
    private float gourmetAnimTime;

    /// <summary>
    /// Liga a loja de comida do scene em runtime. Idempotente: pode ser
    /// chamada a cada Start sem duplicar cards nem listeners.
    /// </summary>
    public static void Install()
    {
        FoodShopUGUIController existing = FindFirstObjectByType<FoodShopUGUIController>(
            FindObjectsInactive.Include);
        if (existing != null)
        {
            existing.Build();
            return;
        }

        VerticalNavegationController nav =
            FindFirstObjectByType<VerticalNavegationController>();
        Transform panel = nav != null ? FindByName(nav.transform, "FoodUI") : null;
        if (panel == null)
        {
            Debug.LogWarning("[FoodShop] Painel FoodUI nao encontrado no scene.");
            return;
        }

        panel.gameObject.AddComponent<FoodShopUGUIController>().Build();
    }

    private void OnEnable()
    {
        // Se um reload de dominio tiver perdido o binding, remonta os cards
        // ao abrir o painel. Build e idempotente.
        if (cards.Count == 0)
            Build();

        subscribedBonus = FoodBonusManager.Instance;
        if (subscribedBonus != null)
            subscribedBonus.StateChanged += RefreshCardDisplays;

        // Uma compra interrompida (painel fechado no meio da animacao) pode
        // deixar o card verde. Ao abrir, todos voltam a cor do prefab.
        RestoreCardColors();

        // Atualiza textos de raridade/preco e estado dos botoes ao abrir.
        RefreshCardDisplays();
        RefreshButtons();
    }

    private void OnDisable()
    {
        if (subscribedBonus != null)
            subscribedBonus.StateChanged -= RefreshCardDisplays;
        subscribedBonus = null;

        ClearGourmetSparkles();

        // Fechar no meio da pulsacao tambem nao pode deixar verde residual.
        RestoreCardColors();
    }

    private void Update()
    {
        // O componente so roda com o painel aberto: reavalia Fome e saldo
        // enquanto o jogador esta na loja (sem depender de eventos).
        RefreshButtons();
        UpdateGourmetRarityEffects();
    }

    // =========================================
    // BUILD (cards em runtime)
    // =========================================

    private void Build()
    {
        Transform container = FindCardContainer();
        if (container == null)
        {
            Debug.LogWarning("[FoodShop] Container de cards (FoodCardPainel/StickerCardPainel) nao encontrado.");
            return;
        }

        // Uma entrada por comida: o tier exibido comeca na raridade base e
        // progride automaticamente (Caseira -> Artesanal -> Gourmet) ao repetir.
        var entries = new List<(FoodItemData food, FoodTier tier)>();
        FoodItemData[] all = Resources.LoadAll<FoodItemData>("Food");
        System.Array.Sort(all, (a, b) => a.order.CompareTo(b.order));
        FoodBonusManager bonus = FoodBonusManager.Instance;
        foreach (FoodItemData food in all)
        {
            FoodTier[] resolved = GameBalanceRuntime.ResolveFoodTiers(food);
            if (resolved == null || resolved.Length == 0)
                continue;
            FoodTier tier = bonus != null
                ? bonus.PeekNextTier(food, out _)
                : resolved[0];
            entries.Add((food, tier));
        }

        if (entries.Count == 0)
        {
            Debug.LogWarning("[FoodShop] Nenhuma comida em Resources/Food.");
            return;
        }

        // Reaproveita os cards que a cena ja traz (7 slots) e clona o
        // primeiro quando faltam (10 comidas). O GridLayoutGroup do
        // container reposiciona tudo sozinho.
        var cardTransforms = new List<Transform>();
        for (int i = 0; i < container.childCount; i++)
        {
            Transform child = container.GetChild(i);
            if (child.name.StartsWith("FoodCardPrefab"))
                cardTransforms.Add(child);
        }

        if (cardTransforms.Count == 0)
        {
            Debug.LogWarning("[FoodShop] FoodCardPrefab nao encontrado no container.");
            return;
        }

        Transform template = cardTransforms[0];
        while (cardTransforms.Count < entries.Count)
        {
            Transform clone = Instantiate(template, container);
            clone.name = $"FoodCardPrefab ({cardTransforms.Count})";
            cardTransforms.Add(clone);
        }
        while (cardTransforms.Count > entries.Count)
        {
            Transform extra = cardTransforms[cardTransforms.Count - 1];
            cardTransforms.RemoveAt(cardTransforms.Count - 1);
            Destroy(extra.gameObject);
        }

        cards.Clear();
        for (int i = 0; i < entries.Count; i++)
            Bind(cardTransforms[i], entries[i].food, entries[i].tier, i);

        RefreshButtons();
    }

    /// <summary>
    /// Localiza o grid de cards. A cena atual usa FoodScrollPainel/FoodCardPainel,
    /// mas versoes antigas usavam StickerScrollPainel/StickerCardPainel.
    /// </summary>
    private Transform FindCardContainer()
    {
        Transform container = transform.Find("StickerScrollPainel/StickerCardPainel");
        if (container != null)
            return container;

        container = transform.Find("FoodScrollPainel/FoodCardPainel");
        if (container != null)
            return container;

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t.GetComponent<GridLayoutGroup>() == null)
                continue;
            for (int i = 0; i < t.childCount; i++)
            {
                if (t.GetChild(i).name.StartsWith("FoodCardPrefab"))
                    return t;
            }
        }

        return null;
    }

    private void Bind(Transform card, FoodItemData food, FoodTier tier, int index)
    {
        TMP_Text titleText = GetDirectComponent<TMP_Text>(card, "CardTittle");
        TMP_Text hungerText = GetDirectComponent<TMP_Text>(card, "HungerRestoreText");
        TMP_Text descText = GetDirectComponent<TMP_Text>(card, "FoodDescriptionText");

        Image foodIcon = GetDirectComponent<Image>(card, "FoodImg");
        if (foodIcon != null && food.icon != null)
            foodIcon.sprite = food.icon;

        Transform buyTransform = FindDirect(card, "BuyBtt");
        Button buy = buyTransform != null
            ? buyTransform.GetComponent<Button>()
            : null;
        TMP_Text priceText = buyTransform != null
            ? GetDirectComponent<TMP_Text>(buyTransform, "Text (TMP)")
            : null;
        if (buy != null)
        {
            // RemoveAllListeners mantem o Bind re-executavel sem duplicar.
            buy.onClick.RemoveAllListeners();
            buy.onClick.AddListener(() => OnBuy(index));
        }

        Image cardImage = card.GetComponent<Image>();
        Transform rarityTransform = FindDirect(card, "RarityBG");
        Image rarityBg = rarityTransform != null ? rarityTransform.GetComponent<Image>() : null;
        TMP_Text rarityText = rarityTransform != null
            ? rarityTransform.GetComponentInChildren<TMP_Text>(true)
            : null;

        var entry = new FoodCard
        {
            Food = food,
            Tier = tier,
            Root = card,
            TitleText = titleText,
            HungerText = hungerText,
            DescriptionText = descText,
            PriceText = priceText,
            RarityBG = rarityBg,
            RarityText = rarityText,
            DefaultRaritySprite = rarityBg != null ? rarityBg.sprite : null,
            DefaultRarityImageType = rarityBg != null ? rarityBg.type : Image.Type.Simple,
            SparkleTimer = Random.Range(0f, gourmetSparkleInterval),
            CardImage = cardImage,
            DefaultColor = cardImage != null ? cardImage.color : Color.white,
            BuyTransform = buyTransform,
            Buy = buy
        };
        cards.Add(entry);
        RefreshCardDisplay(entry);
    }

    private void RefreshCardDisplays()
    {
        for (int i = 0; i < cards.Count; i++)
            RefreshCardDisplay(cards[i]);
    }

    private void RefreshCardDisplay(FoodCard card)
    {
        if (card == null || card.Food == null)
            return;

        FoodBonusManager bonus = FoodBonusManager.Instance;
        FoodTier[] resolvedTiers = GameBalanceRuntime.ResolveFoodTiers(card.Food);
        bool alreadyMaxed = false;
        FoodTier tier = bonus != null
            ? bonus.PeekNextTier(card.Food, out alreadyMaxed)
            : (resolvedTiers != null && resolvedTiers.Length > 0 ? resolvedTiers[0] : null);

        if (tier == null)
            return;

        card.Tier = tier;
        int hungerPercent = Mathf.RoundToInt(tier.hungerRestore * 100f);

        // Titulo mostra somente o nome da comida; a raridade aparece no RarityBG.
        if (card.TitleText != null)
            card.TitleText.text = card.Food.foodName;

        ApplyRarityBadge(card, tier.rarity);

        if (card.HungerText != null)
            card.HungerText.text = $"{hungerPercent}%";

        if (card.DescriptionText != null)
        {
            if (alreadyMaxed)
            {
                card.DescriptionText.text = tier.effect == FoodEffectKind.HungerFill
                    ? "Ativo: fome máx. 150%"
                    : "Efeito Gourmet já ativo (só preenche fome)";
            }
            else
            {
                card.DescriptionText.text = tier.Describe();
            }
        }

        if (card.PriceText != null)
        {
            card.PriceText.text = alreadyMaxed && tier.effect == FoodEffectKind.HungerFill
                ? "Ativo"
                : tier.price.ToString();
        }
    }

    // =========================================
    // COMPRA DIRETA (sem popup de confirmacao)
    // =========================================

    private void OnBuy(int index)
    {
        if (index < 0 || index >= cards.Count)
            return;

        FoodCard card = cards[index];

        FoodBonusManager bonus = FoodBonusManager.Instance;
        if (bonus == null || !bonus.CanBuyFood(card.Food))
        {
            RefreshCardDisplays();
            RefreshButtons();
            return;
        }

        FoodTier nextTier = bonus.PeekNextTier(card.Food, out _);
        if (nextTier == null)
            return;
        card.Tier = nextTier;

        // Sem saldo o botao tambem ja fica desativado. A checagem aqui so
        // protege contra um clique vindo antes do RefreshButtons.
        SaveData save = SaveManager.Instance?.GetSaveData();
        float goo = save != null
            ? save.goo
            : SlimeManager.Instance != null ? SlimeManager.Instance.Goo : 0f;
        if (goo < nextTier.price)
        {
            RefreshButtons();
            return;
        }

        if (bonus.TryEat(card.Food))
        {
            GameAudioManager.Instance?.PlayPurchase();
            PlayPurchaseFeedback(card);
        }
        else
        {
            GameAudioManager.Instance?.PlayClose();
        }

        RefreshCardDisplays();
        RefreshButtons();
    }

    /// <summary>
    /// Habilita o comprar so quando da para comer (Fome abaixo de 96%, ou 146%
    /// com Fruta Estranha; Fruta Estranha liberada enquanto nao estiver ativa)
    /// e para pagar (GDD: so com gosma suficiente).
    /// </summary>
    private void RefreshButtons()
    {
        FoodBonusManager bonus = FoodBonusManager.Instance;

        SaveManager manager = SaveManager.Instance;
        SaveData save = manager != null ? manager.GetSaveData() : null;
        float goo = save != null
            ? save.goo
            : SlimeManager.Instance != null ? SlimeManager.Instance.Goo : 0f;

        foreach (FoodCard card in cards)
        {
            if (card.Buy == null)
                continue;

            bool canBuy = bonus != null && bonus.CanBuyFood(card.Food);
            int price = card.Tier != null ? card.Tier.price : int.MaxValue;
            card.Buy.interactable = canBuy && goo >= price;
        }
    }

    // =========================================
    // FEEDBACK DE COMPRA
    // =========================================

    /// <summary>
    /// Cancela qualquer piscao em andamento e devolve a cor original do prefab
    /// a todos os cards. Chamado ao abrir e ao fechar a loja.
    /// </summary>
    private void RestoreCardColors()
    {
        foreach (FoodCard card in cards)
        {
            if (card.FlashRoutine != null)
            {
                StopCoroutine(card.FlashRoutine);
                card.FlashRoutine = null;
            }
            if (card.CardImage != null)
                card.CardImage.color = card.DefaultColor;
        }
    }

    /// <summary>Pisca o Image do card e solta particulas de gosma gasta.</summary>
    private void PlayPurchaseFeedback(FoodCard card)
    {
        if (card == null)
            return;

        if (card.CardImage != null)
        {
            if (card.FlashRoutine != null)
                StopCoroutine(card.FlashRoutine);
            card.FlashRoutine = StartCoroutine(FlashCardRoutine(card));
        }

        SpawnSlimeParticles(card.BuyTransform != null ? card.BuyTransform : card.Root);
    }

    private IEnumerator FlashCardRoutine(FoodCard card)
    {
        Image image = card.CardImage;
        if (image == null)
        {
            card.FlashRoutine = null;
            yield break;
        }

        // Nunca usar a cor atual como "original": uma animacao interrompida
        // poderia ter deixado o card verde e isso viraria o novo padrao.
        Color original = card.DefaultColor;
        float time = 0f;

        while (time < purchaseFlashDuration)
        {
            // Limita o passo para um travamento do Editor/frame nao encurtar o efeito.
            time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            // Duas pulsacoes verdes antes de voltar a cor original.
            float k = Mathf.PingPong(
                Mathf.Clamp01(time / purchaseFlashDuration) * 2f, 1f);
            image.color = Color.Lerp(original, purchaseFlashColor, k);
            yield return null;
        }

        image.color = original;
        card.FlashRoutine = null;
    }

    private void SpawnSlimeParticles(Transform source)
    {
        Sprite sprite = slimeParticleSprite;
        if (sprite == null && source != null)
        {
            // O BuyBtt do prefab ja traz o SlimeIcon no filho "Image (3)".
            Transform icon = FindDirect(source, "Image (3)");
            Image iconImage = icon != null ? icon.GetComponent<Image>() : null;
            if (iconImage != null)
                sprite = iconImage.sprite;
        }
        if (sprite == null)
            return;

        // Layer direto no FoodUI: nao e recortada pelo ScrollRect dos cards.
        if (particleLayer == null)
        {
            GameObject layer = new GameObject("FoodPurchaseParticles",
                typeof(RectTransform));
            layer.transform.SetParent(transform, false);
            particleLayer = layer.GetComponent<RectTransform>();
            particleLayer.anchorMin = Vector2.zero;
            particleLayer.anchorMax = Vector2.one;
            particleLayer.offsetMin = Vector2.zero;
            particleLayer.offsetMax = Vector2.zero;
            particleLayer.SetAsLastSibling();
        }

        Vector2 origin = Vector2.zero;
        if (source is RectTransform sourceRect)
        {
            Vector3 world = sourceRect.TransformPoint(sourceRect.rect.center);
            Vector3 local = particleLayer.InverseTransformPoint(world);
            origin = new Vector2(local.x, local.y);
        }

        float minSize = Mathf.Min(slimeParticleMinSize, slimeParticleMaxSize);
        float maxSize = Mathf.Max(slimeParticleMinSize, slimeParticleMaxSize);

        for (int i = 0; i < slimeParticleCount; i++)
        {
            GameObject go = new GameObject("SlimeSpendParticle",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(particleLayer, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = origin + Random.insideUnitCircle * 18f;

            float size = Random.Range(minSize, maxSize);
            rect.sizeDelta = new Vector2(size, size);
            rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-180f, 180f));

            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = slimeParticleColor;
            image.preserveAspect = true;
            image.raycastTarget = false;

            float angle = Mathf.PI * 2f * i / slimeParticleCount
                + Random.Range(-0.35f, 0.35f);
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float spin = Random.Range(-540f, 540f);

            StartCoroutine(SlimeParticleRoutine(rect, direction, spin));
        }
    }

    private IEnumerator SlimeParticleRoutine(
        RectTransform rect, Vector2 direction, float spin)
    {
        float speed = slimeParticleSpeed * Random.Range(0.7f, 1.3f);
        Image image = rect.GetComponent<Image>();
        Color start = image.color;
        float time = 0f;

        while (time < slimeParticleLife && rect != null)
        {
            // Mesmo limite do flash: um frame longo nao pode matar as particulas.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            time += dt;
            float k = Mathf.Clamp01(time / slimeParticleLife);

            rect.anchoredPosition += direction * speed * dt;
            rect.localRotation *= Quaternion.Euler(0f, 0f, spin * dt);
            rect.localScale = Vector3.one *
                (1f + 0.35f * Mathf.Sin(k * Mathf.PI) - 0.55f * k);
            image.color = new Color(start.r, start.g, start.b, start.a * (1f - k));

            yield return null;
        }

        if (rect != null)
            Destroy(rect.gameObject);
    }

    // =========================================
    // RARITY BG (Caseira / Artesanal / Gourmet)
    // =========================================

    private FoodRarityVisualsAsset ResolveRarityVisuals()
    {
        if (rarityVisuals == null)
            rarityVisuals = FoodRarityVisualsAsset.Load();
        return rarityVisuals;
    }

    private void ApplyRarityBadge(FoodCard card, FoodRarity rarity)
    {
        if (card.RarityText != null)
            card.RarityText.text = rarity.ToString();

        if (card.RarityBG == null)
            return;

        FoodRarityVisualsAsset visuals = ResolveRarityVisuals();
        if (rarity == FoodRarity.Gourmet)
        {
            bool hasFrames = visuals != null && visuals.gourmetFrames != null && visuals.gourmetFrames.Length > 0;
            if (hasFrames)
            {
                int frame = Mathf.FloorToInt(gourmetAnimTime * gourmetFrameRate) % visuals.gourmetFrames.Length;
                card.RarityBG.sprite = visuals.gourmetFrames[frame];
                card.RarityBG.type = Image.Type.Simple;
                card.RarityBG.color = Color.white;
            }
            else
            {
                card.RarityBG.sprite = card.DefaultRaritySprite;
                card.RarityBG.type = card.DefaultRarityImageType;
                card.RarityBG.color = new Color(1f, 0.82f, 0.22f, 1f);
            }

            SetGourmetOverlayActive(card, hasFrames);
        }
        else
        {
            SetGourmetOverlayActive(card, false);
            card.RarityBG.sprite = card.DefaultRaritySprite;
            card.RarityBG.type = card.DefaultRarityImageType;
            card.RarityBG.color = rarity == FoodRarity.Artesanal
                ? artesanalColor
                : caseiraColor;
        }
    }

    /// <summary>
    /// Overlay amarelo 50% por cima do spritesheet dourado (e abaixo do texto)
    /// para suavizar a variacao de cor dos frames e manter "Gourmet" sempre legivel.
    /// </summary>
    private void SetGourmetOverlayActive(FoodCard card, bool active)
    {
        if (card == null || card.RarityBG == null)
            return;

        if (!active)
        {
            if (card.GourmetOverlay != null)
                card.GourmetOverlay.gameObject.SetActive(false);
            return;
        }

        if (card.GourmetOverlay == null)
        {
            Transform existing = FindDirect(card.RarityBG.transform, "GourmetYellowOverlay");
            if (existing != null)
            {
                card.GourmetOverlay = existing.GetComponent<Image>();
            }
            else
            {
                GameObject go = new GameObject("GourmetYellowOverlay",
                    typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(card.RarityBG.transform, false);
                RectTransform rt = go.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                // Primeiro filho: desenha acima do RarityBG animado e abaixo do Text (TMP).
                rt.SetAsFirstSibling();

                Image img = go.GetComponent<Image>();
                img.sprite = card.DefaultRaritySprite;
                img.type = card.DefaultRarityImageType;
                img.raycastTarget = false;
                card.GourmetOverlay = img;
            }
        }

        if (card.GourmetOverlay != null)
        {
            card.GourmetOverlay.color = gourmetOverlayColor;
            card.GourmetOverlay.transform.SetAsFirstSibling();
            card.GourmetOverlay.gameObject.SetActive(true);
        }
    }

    private void UpdateGourmetRarityEffects()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        gourmetAnimTime += dt;

        FoodRarityVisualsAsset visuals = ResolveRarityVisuals();
        Sprite[] frames = visuals != null ? visuals.gourmetFrames : null;
        int frameIdx = (frames != null && frames.Length > 0)
            ? Mathf.FloorToInt(gourmetAnimTime * gourmetFrameRate) % frames.Length
            : -1;

        for (int i = 0; i < cards.Count; i++)
        {
            FoodCard card = cards[i];
            if (card == null || card.Tier == null || card.Tier.rarity != FoodRarity.Gourmet || card.RarityBG == null)
                continue;

            if (frameIdx >= 0 && frames[frameIdx] != null)
            {
                card.RarityBG.sprite = frames[frameIdx];
                card.RarityBG.type = Image.Type.Simple;
                card.RarityBG.color = Color.white;
            }

            card.SparkleTimer -= dt;
            if (card.SparkleTimer <= 0f)
            {
                card.SparkleTimer = gourmetSparkleInterval * Random.Range(0.7f, 1.35f);
                SpawnGourmetSparkle(card, visuals != null ? visuals.sparkleSprite : null);
            }
        }

        // Atualiza particulas de brilho dourado existentes.
        for (int i = gourmetSparkles.Count - 1; i >= 0; i--)
        {
            GourmetSparkle sp = gourmetSparkles[i];
            if (sp == null || sp.Rect == null || sp.Image == null)
            {
                gourmetSparkles.RemoveAt(i);
                continue;
            }

            sp.Age += dt;
            if (sp.Age >= sp.Life)
            {
                Destroy(sp.Rect.gameObject);
                gourmetSparkles.RemoveAt(i);
                continue;
            }

            float t = sp.Age / sp.Life;
            sp.Rect.anchoredPosition += sp.Velocity * dt;
            sp.Rect.localRotation *= Quaternion.Euler(0f, 0f, sp.Spin * dt);
            float scale = sp.MaxScale * Mathf.Sin(t * Mathf.PI);
            sp.Rect.localScale = Vector3.one * Mathf.Max(0.05f, scale);
            Color c = sp.BaseColor;
            c.a = Mathf.Sin(t * Mathf.PI) * 0.95f;
            sp.Image.color = c;
        }
    }

    private void SpawnGourmetSparkle(FoodCard card, Sprite sparkleSprite)
    {
        if (card == null || card.RarityBG == null)
            return;

        if (card.SparkleLayer == null)
        {
            GameObject layerObj = new GameObject("GourmetSparkleLayer", typeof(RectTransform));
            layerObj.transform.SetParent(card.RarityBG.transform, false);
            RectTransform layerRt = layerObj.GetComponent<RectTransform>();
            layerRt.anchorMin = Vector2.zero;
            layerRt.anchorMax = Vector2.one;
            layerRt.offsetMin = Vector2.zero;
            layerRt.offsetMax = Vector2.zero;
            layerRt.SetAsLastSibling();
            card.SparkleLayer = layerRt;
        }

        Rect bgRect = card.RarityBG.rectTransform.rect;
        float halfW = bgRect.width * 0.5f;
        float halfH = bgRect.height * 0.5f;

        // Nasce ao redor/borda do RarityBG e irradia para fora com brilho dourado.
        float spawnX = Random.Range(-halfW * 0.95f, halfW * 0.95f);
        float spawnY = Random.Range(-halfH * 0.85f, halfH * 0.85f);
        Vector2 dir = new Vector2(spawnX, spawnY);
        if (dir.sqrMagnitude < 0.01f)
            dir = Random.insideUnitCircle.normalized;
        else
            dir.Normalize();

        GameObject go = new GameObject("GoldSparkle",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(card.SparkleLayer, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(spawnX, spawnY);
        float size = Random.Range(14f, 26f);
        rt.sizeDelta = new Vector2(size, size);
        rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-180f, 180f));
        rt.localScale = Vector3.zero;

        Image img = go.GetComponent<Image>();
        img.sprite = sparkleSprite;
        img.preserveAspect = true;
        img.raycastTarget = false;

        // Variacoes de dourado brilhante (ouro quente ate amarelo claro cintilante).
        Color gold = Color.Lerp(
            new Color(1f, 0.78f, 0.12f, 1f),
            new Color(1f, 0.97f, 0.65f, 1f),
            Random.value);
        img.color = new Color(gold.r, gold.g, gold.b, 0f);

        gourmetSparkles.Add(new GourmetSparkle
        {
            Rect = rt,
            Image = img,
            Velocity = dir * Random.Range(18f, 44f) + Vector2.up * Random.Range(10f, 26f),
            Spin = Random.Range(-180f, 180f),
            Life = Random.Range(0.55f, 0.95f),
            Age = 0f,
            MaxScale = Random.Range(0.85f, 1.35f),
            BaseColor = gold
        });
    }

    private void ClearGourmetSparkles()
    {
        for (int i = 0; i < gourmetSparkles.Count; i++)
        {
            if (gourmetSparkles[i] != null && gourmetSparkles[i].Rect != null)
                Destroy(gourmetSparkles[i].Rect.gameObject);
        }
        gourmetSparkles.Clear();
    }

    // =========================================
    // HELPERS
    // =========================================

    /// <summary>Texto em filho direto, para nao confundir TMPs de outros cards.</summary>
    private static void SetDirectText(Transform root, string childName, string value)
    {
        TMP_Text label = GetDirectComponent<TMP_Text>(root, childName);
        if (label != null)
            label.text = value;
    }

    private static T GetDirectComponent<T>(Transform root, string childName)
        where T : Component
    {
        Transform child = FindDirect(root, childName);
        return child != null ? child.GetComponent<T>() : null;
    }

    private static Transform FindDirect(Transform root, string name)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == name)
                return child;
        }
        return null;
    }

    private static Transform FindByName(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == name)
                return t;
        }
        return null;
    }
}
