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

    /// <summary>Um card da loja: comida, variante vendida e botao.</summary>
    private sealed class FoodCard
    {
        public FoodItemData Food;
        public FoodTier Tier;
        public Transform Root;
        public Image CardImage;
        /// <summary>Cor do prefab, capturada antes de qualquer piscao verde.</summary>
        public Color DefaultColor;
        public Transform BuyTransform;
        public Button Buy;
        public Coroutine FlashRoutine;
    }

    private readonly List<FoodCard> cards = new();
    private RectTransform particleLayer;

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

        // Uma compra interrompida (painel fechado no meio da animacao) pode
        // deixar o card verde. Ao abrir, todos voltam a cor do prefab.
        RestoreCardColors();

        // Atualiza na hora em que o painel abre, antes do primeiro Update.
        RefreshButtons();
    }

    private void OnDisable()
    {
        // Fechar no meio da pulsacao tambem nao pode deixar verde residual.
        RestoreCardColors();
    }

    private void Update()
    {
        // O componente so roda com o painel aberto: reavalia Fome e saldo
        // enquanto o jogador esta na loja (sem depender de eventos).
        RefreshButtons();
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

        // Uma entrada por comida (sem raridade): a variante do meio, ou a
        // unica existente quando a comida so tem uma.
        var entries = new List<(FoodItemData food, FoodTier tier)>();
        FoodItemData[] all = Resources.LoadAll<FoodItemData>("Food");
        System.Array.Sort(all, (a, b) => a.order.CompareTo(b.order));
        foreach (FoodItemData food in all)
        {
            if (food.tiers == null || food.tiers.Length == 0)
                continue;
            FoodTier tier = food.tiers.Length > 1 ? food.tiers[1] : food.tiers[0];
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
        int hungerPercent = Mathf.RoundToInt(tier.hungerRestore * 100f);

        // Campos do FoodCardPrefab atualizado pelo usuario.
        SetDirectText(card, "CardTittle", food.foodName);
        SetDirectText(card, "HungerRestoreText", $"{hungerPercent}%");
        SetDirectText(card, "FoodDescriptionText", tier.Describe());

        Image foodIcon = GetDirectComponent<Image>(card, "FoodImg");
        if (foodIcon != null && food.icon != null)
            foodIcon.sprite = food.icon;

        Transform buyTransform = FindDirect(card, "BuyBtt");
        Button buy = buyTransform != null
            ? buyTransform.GetComponent<Button>()
            : null;
        if (buy != null)
        {
            // O custo e o TMP filho do botao de compra.
            SetDirectText(buyTransform, "Text (TMP)", tier.price.ToString());

            // RemoveAllListeners mantem o Bind re-executavel sem duplicar.
            buy.onClick.RemoveAllListeners();
            buy.onClick.AddListener(() => OnBuy(index));
        }

        Image cardImage = card.GetComponent<Image>();
        cards.Add(new FoodCard
        {
            Food = food,
            Tier = tier,
            Root = card,
            CardImage = cardImage,
            DefaultColor = cardImage != null ? cardImage.color : Color.white,
            BuyTransform = buyTransform,
            Buy = buy
        });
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
        if (bonus == null || !bonus.CanEat)
        {
            // Fome cheia: o botao ja fica desativado, so retranca.
            RefreshButtons();
            return;
        }

        // Sem saldo o botao tambem ja fica desativado. A checagem aqui so
        // protege contra um clique vindo antes do RefreshButtons.
        SaveData save = SaveManager.Instance?.GetSaveData();
        float goo = save != null
            ? save.goo
            : SlimeManager.Instance != null ? SlimeManager.Instance.Goo : 0f;
        if (goo < card.Tier.price)
        {
            RefreshButtons();
            return;
        }

        if (bonus.TryEat(card.Food, card.Tier))
        {
            GameAudioManager.Instance?.PlayPurchase();
            PlayPurchaseFeedback(card);
        }
        else
        {
            GameAudioManager.Instance?.PlayClose();
        }

        RefreshButtons();
    }

    /// <summary>
    /// Habilita o comprar so quando da para comer (TP3: Fome abaixo de
    /// 100%) e para pagar (GDD: so com gosma suficiente).
    /// </summary>
    private void RefreshButtons()
    {
        FoodBonusManager bonus = FoodBonusManager.Instance;
        bool canEat = bonus != null && bonus.CanEat;

        SaveManager manager = SaveManager.Instance;
        SaveData save = manager != null ? manager.GetSaveData() : null;
        float goo = save != null
            ? save.goo
            : SlimeManager.Instance != null ? SlimeManager.Instance.Goo : 0f;

        foreach (FoodCard card in cards)
        {
            if (card.Buy != null)
                card.Buy.interactable = canEat && goo >= card.Tier.price;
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
