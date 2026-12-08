
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Popup de movel da MainScene (UGUI). Adaptado do dummy do colega para os
/// dados reais do FurnitureManager: mostra nivel/maximo, efeito atual e
/// proximo nivel, custo em gosma e estados bloqueado/maximo/sem gosma.
/// O upgrade e direto, sem popup de confirmacao: solta particulas de gosma
/// verde e troca a descricao para o proximo nivel com squash &amp; stretch.
/// </summary>
public class PopupMovelController : MonoBehaviour
{
    [Header("Information")]
    [SerializeField] private TMP_Text nameTMP;
    [SerializeField] private Image itemImage;
    [SerializeField] private TMP_Text levelTMP;
    [SerializeField] private TMP_Text descriptionTMP;
    [SerializeField] private TMP_Text priceTMP;

    [Header("Popup Controller")]
    [SerializeField] private PopupController popupController;

    [Header("Feedback de upgrade")]
    [Tooltip("Duracao do squash & stretch da descricao ao subir de nivel.")]
    [SerializeField, Min(0.05f)] private float punchDuration = 0.34f;
    [Tooltip("Intensidade do squash & stretch (0.18 = 18% de deformacao).")]
    [SerializeField, Range(0f, 0.5f)] private float punchStrength = 0.18f;

    private FurnitureData currentFurniture;
    private FurnitureKind currentKind = FurnitureKind.Bed;

    private Button upgradeButton;
    private Button skinButton;
    private Color priceDefaultColor;
    private bool priceColorCached;
    private Material itemImageDefaultMaterial;
    private Color itemImageDefaultColor = Color.white;
    private bool itemImageMaterialCached;
    private GameObject itemBlockIcon;

    private static readonly Color LockedItemColor = new Color(0.42f, 0.42f, 0.42f, 1f);

    private PurchaseFeedbackFX feedback;
    private Vector3 descriptionBaseScale = Vector3.one;
    private bool descriptionScaleCached;
    private Coroutine punchRoutine;

    /// <summary>Movel que este popup esta exibindo.</summary>
    public FurnitureKind CurrentKind => currentKind;

    private void Awake()
    {
        if (priceTMP != null)
        {
            upgradeButton = priceTMP.GetComponentInParent<Button>();
            priceDefaultColor = priceTMP.color;
            priceColorCached = true;
        }

        Transform skinTransform = transform.Find("SkinBtt");
        if (skinTransform != null)
            skinButton = skinTransform.GetComponent<Button>();

        CacheItemImageMaterial();

        if (descriptionTMP != null)
        {
            descriptionBaseScale = descriptionTMP.transform.localScale;
            descriptionScaleCached = true;
        }

        feedback = GetComponent<PurchaseFeedbackFX>();
        if (feedback == null)
            feedback = gameObject.AddComponent<PurchaseFeedbackFX>();
    }

    private void OnDisable()
    {
        StopDescriptionPunch();
    }

    private void Update()
    {
        FurnitureManager furniture = FurnitureManager.Instance;
        if (furniture == null)
            return;

        float cost = furniture.FurnitureUpgradeCost(currentKind);
        if (cost < 0f)
        {
            SetUpgradeInteractable(false);
            return;
        }

        SlimeManager slime = SlimeManager.Instance;
        SetUpgradeInteractable(slime == null || slime.Goo >= cost);
    }

    // =========================================
    // DATA BINDING
    // =========================================

    /// <summary>Vincula um movel real (dados vem do FurnitureManager).</summary>
    public void SetFurniture(FurnitureKind kind)
    {
        currentKind = kind;
        currentFurniture = null;
        Refresh();
    }

    /// <summary>Compatibilidade com o caminho antigo baseado em FurnitureData.</summary>
    public void SetFurnitureData(FurnitureData furnitureData)
    {
        currentFurniture = furnitureData;
        if (furnitureData != null)
            currentKind = furnitureData.kind;
        Refresh();
    }

    /// <summary>Atualiza nome, sprite, nivel, efeito e preco com dados reais.</summary>
    public void Refresh()
    {
        FurnitureManager furniture = FurnitureManager.Instance;
        if (nameTMP == null || furniture == null)
            return;

        int level = furniture.FurnitureLevel(currentKind);
        int max = furniture.FurnitureMaxLevel(currentKind);
        int unlock = furniture.UnlockLevel(currentKind);
        SlimeManager slime = SlimeManager.Instance;

        nameTMP.text = FurnitureShopUI.FurnitureName(currentKind);
        RefreshImage();

        // Bloqueado: comodo ou movel ainda nao foi liberado. O popup abre
        // normalmente para informar o requisito, mas sem permitir compra/upgrade.
        if (max <= 0)
        {
            RoomKind room = FurnitureManager.RoomOf(currentKind);
            levelTMP.text = $"lvl. {level}";

            if (!furniture.IsRoomUnlocked(room))
            {
                RoomKind reqRoom = furniture.UnlockRequirementRoom(room);
                int reqLevel = furniture.UnlockRequirementLevel(room);
                descriptionTMP.text =
                    $"Desbloqueia {FurnitureManager.RoomName(room)} com " +
                    $"{FurnitureManager.RoomName(reqRoom)} Nv {reqLevel}.\n" +
                    $"Móvel libera no Nv {unlock}.";
            }
            else
            {
                descriptionTMP.text =
                    $"Desbloqueia em {FurnitureManager.RoomName(room)} Nv {unlock}.";
            }

            if (priceTMP != null)
            {
                priceTMP.text = "Bloqueado";
                if (priceColorCached)
                    priceTMP.color = priceDefaultColor;
            }
            ApplyItemLockVisual(true);
            SetUpgradeInteractable(false);
            SetSkinInteractable(false);
            return;
        }

        ApplyItemLockVisual(false);
        SetSkinInteractable(true);

        // So o nivel atual, no formato original do layout ("lvl. N").
        levelTMP.text = $"lvl. {level}";

        float cost = furniture.FurnitureUpgradeCost(currentKind);

        // Nivel maximo atingido (teto absoluto ou limite do comodo atual).
        if (cost < 0f)
        {
            descriptionTMP.text = level >= furniture.FurnitureLevelCap
                ? $"{FurnitureShopUI.CurrentEffectText(currentKind, level)}\nNível máximo atingido!"
                : $"{FurnitureShopUI.CurrentEffectText(currentKind, level)}\nEvolua o Cômodo para liberar mais níveis.";
            if (priceTMP != null)
                priceTMP.text = "Máximo";
            SetUpgradeInteractable(false);
            return;
        }

        descriptionTMP.text = FurnitureShopUI.BuildEffectText(currentKind, level);

        if (priceTMP != null)
        {
            priceTMP.text = FurnitureShopUI.FormatCompact(cost);
            if (priceColorCached)
                priceTMP.color = priceDefaultColor;
        }

        bool affordable = slime == null || slime.Goo >= cost;
        SetUpgradeInteractable(affordable);
    }

    private void RefreshImage()
    {
        if (itemImage == null)
            return;

        Sprite sprite = popupController != null
            ? popupController.SpriteFor(currentKind)
            : null;

        if (sprite == null && currentFurniture != null)
            sprite = currentFurniture.itemImage;

        if (sprite == null)
        {
            itemImage.enabled = false;
            return;
        }

        // Sprite de cada movel tem proporcao propria: nunca estica a imagem.
        itemImage.preserveAspect = true;
        itemImage.sprite = sprite;
        itemImage.enabled = true;
    }

    private void CacheItemImageMaterial()
    {
        if (itemImageMaterialCached || itemImage == null)
            return;

        itemImageMaterialCached = true;
        itemImageDefaultMaterial = itemImage.material == itemImage.defaultMaterial
            ? null
            : itemImage.material;
        itemImageDefaultColor = itemImage.color;
    }

    private void ApplyItemLockVisual(bool locked)
    {
        if (itemImage == null)
            return;

        CacheItemImageMaterial();
        RoomLockVisualsAsset assets = RoomLockVisualsAsset.Load();
        Material grayscale = assets != null && assets.grayscaleMaterial != null
            ? assets.grayscaleMaterial
            : UIGrayscaleMaterial.Get();

        itemImage.material = locked ? grayscale : itemImageDefaultMaterial;
        itemImage.color = locked ? LockedItemColor : itemImageDefaultColor;

        if (locked)
        {
            Sprite blockIcon = assets != null ? assets.blockIcon : null;
            EnsureItemBlockIcon(blockIcon);
            if (itemBlockIcon != null)
                itemBlockIcon.SetActive(true);
        }
        else if (itemBlockIcon != null)
        {
            itemBlockIcon.SetActive(false);
        }
    }

    private void EnsureItemBlockIcon(Sprite blockIcon)
    {
        if (itemBlockIcon != null || itemImage == null || blockIcon == null)
            return;

        Transform existing = itemImage.transform.Find("BlockIncon");
        if (existing != null)
        {
            itemBlockIcon = existing.gameObject;
            return;
        }

        var go = new GameObject("BlockIncon",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(itemImage.transform, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;

        Rect parentRect = itemImage.rectTransform.rect;
        float minSide = Mathf.Min(parentRect.width, parentRect.height);
        float iconSize = minSide > 0f
            ? Mathf.Clamp(minSide * 0.45f, 44f, 110f)
            : 64f;
        rt.sizeDelta = new Vector2(iconSize, iconSize);

        Image img = go.GetComponent<Image>();
        img.sprite = blockIcon;
        img.color = Color.white;
        img.preserveAspect = true;
        img.raycastTarget = false;
        img.material = null;

        itemBlockIcon = go;
    }

    private void SetUpgradeInteractable(bool interactable)
    {
        if (upgradeButton == null && priceTMP != null)
            upgradeButton = priceTMP.GetComponentInParent<Button>();

        if (upgradeButton != null)
            upgradeButton.interactable = interactable;
    }

    private void SetSkinInteractable(bool interactable)
    {
        if (skinButton == null)
        {
            Transform skinTransform = transform.Find("SkinBtt");
            if (skinTransform != null)
                skinButton = skinTransform.GetComponent<Button>();
        }

        if (skinButton != null)
            skinButton.interactable = interactable;
    }

    // =========================================
    // BUTTONS
    // =========================================

    public void ClosePopup()
    {
        // O ClosePopUpBtt silencia o som generico; este popup tem som proprio.
        GameAudioManager.Instance?.PlayPopupMovelClose();
        if (popupController != null)
            popupController.CloseAllPopups();
    }

    public void OpenSkinPopup()
    {
        if (popupController == null)
            return;

        FurnitureManager furniture = FurnitureManager.Instance;
        if (furniture != null && !furniture.IsUnlocked(currentKind))
            return;

        popupController.OpenSkinPopup();
    }

    /// <summary>
    /// Compra o proximo nivel direto, sem popup de confirmacao. O feedback
    /// visual (particulas + descricao em squash &amp; stretch) substitui o
    /// antigo PopUpConfirm.
    /// </summary>
    public void UpgradeButton()
    {
        FurnitureManager furniture = FurnitureManager.Instance;
        if (furniture == null)
            return;

        float cost = furniture.FurnitureUpgradeCost(currentKind);
        if (cost < 0f)
        {
            Refresh();
            return;
        }

        ExecuteUpgrade();
    }

    private void ExecuteUpgrade()
    {
        if (FurnitureManager.Instance.TryUpgradeFurniture(currentKind))
        {
            GameAudioManager.Instance?.PlayPurchase();
            Refresh();
            PlayUpgradeFeedback();
        }
        else if (priceTMP != null)
        {
            // Saldo mudou entre o toque e a compra.
            priceTMP.text = "Sem gosma!";
            if (priceColorCached)
                priceTMP.color = new Color(0.85f, 0.2f, 0.15f);
            SetUpgradeInteractable(false);
        }
    }

    // =========================================
    // FEEDBACK DE UPGRADE
    // =========================================

    /// <summary>
    /// Solta gosma verde a partir do botao de upgrade e anima a descricao
    /// com squash &amp; stretch, igual ao feedback de compra da loja.
    /// </summary>
    private void PlayUpgradeFeedback()
    {
        if (feedback == null)
        {
            feedback = GetComponent<PurchaseFeedbackFX>();
            if (feedback == null)
                feedback = gameObject.AddComponent<PurchaseFeedbackFX>();
        }

        Transform source = upgradeButton != null
            ? upgradeButton.transform
            : transform;
        feedback.PlayParticles(source);
        PlayDescriptionPunch();
    }

    private void PlayDescriptionPunch()
    {
        // Se o popup ja fechou (OnDisable) nao ha corrotina possivel.
        if (descriptionTMP == null || !isActiveAndEnabled)
            return;

        if (!descriptionScaleCached)
        {
            descriptionBaseScale = descriptionTMP.transform.localScale;
            descriptionScaleCached = true;
        }

        StopDescriptionPunch();
        punchRoutine = StartCoroutine(DescriptionPunchRoutine());
    }

    private IEnumerator DescriptionPunchRoutine()
    {
        Transform target = descriptionTMP != null
            ? descriptionTMP.transform
            : null;
        if (target == null)
        {
            punchRoutine = null;
            yield break;
        }

        float time = 0f;
        while (time < punchDuration && target != null)
        {
            // Limita o passo: um travamento do Editor nao encurta o efeito.
            time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float k = Mathf.Clamp01(time / punchDuration);

            // Oscila entre squash (mais largo e baixo) e stretch (mais alto
            // e estreito), perdendo forca ate voltar ao normal.
            float wobble = Mathf.Sin(k * Mathf.PI * 2.5f) * (1f - k);
            target.localScale = new Vector3(
                descriptionBaseScale.x * (1f + punchStrength * wobble),
                descriptionBaseScale.y * (1f - punchStrength * wobble),
                descriptionBaseScale.z);

            yield return null;
        }

        if (target != null)
            target.localScale = descriptionBaseScale;
        punchRoutine = null;
    }

    private void StopDescriptionPunch()
    {
        if (punchRoutine != null)
        {
            StopCoroutine(punchRoutine);
            punchRoutine = null;
        }

        if (descriptionTMP != null && descriptionScaleCached)
            descriptionTMP.transform.localScale = descriptionBaseScale;
    }
}
