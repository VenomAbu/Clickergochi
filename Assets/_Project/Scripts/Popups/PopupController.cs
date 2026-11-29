
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Central dos popups da MainScene (UGUI). Adaptado dos popups dummy do
/// colega para os dados reais do FurnitureManager:
/// - OpenFurniturePopup(FurnitureKind) abre com nivel/preco reais;
/// - OpenFurniturePopup(FurnitureData) continua compativel com o wiring
///   antigo da cena (o SO vira apenas origem de kind/sprites);
/// - no Start() ligamos todos os botoes de movel dos 3 comodos (Cama =
///   bed, Guarda-roupas = closet, Comoda = desk) ao popup;
/// - controla o PopUpConfirm de compra (GDD/TP3: toda compra confirma).
/// </summary>
public class PopupController : MonoBehaviour
{
    public static PopupController Instance { get; private set; }

    [Header("Popup Panels")]
    [SerializeField] private GameObject popupMovel;
    [SerializeField] private GameObject popupSkinMovel;
    [SerializeField] private GameObject popupSticker;

    [Header("Individual Controllers")]
    [SerializeField] private PopupMovelController movelController;
    [SerializeField] private PopupSkinMovelController skinMovelController;
    [SerializeField] private PopupStickerController stickerController;
    [SerializeField] private PopUpConfirmController popupConfirm;

    [Header("Transição")]
    [SerializeField] private UITransitionController transitionController;

    private FurnitureData currentFurniture;
    private FurnitureKind currentKind = FurnitureKind.Bed;

    /// <summary>Sprites dos moveis descobertos nos comodos (para o popup).</summary>
    private readonly Dictionary<FurnitureKind, Sprite> kindSprites = new();

    /// <summary>Imagens dos moveis por kind (todas as instancias nos comodos).</summary>
    private readonly Dictionary<FurnitureKind, List<Image>> kindImages = new();

    /// <summary>Sprite equipado por kind (preview do popup e comodo).</summary>
    private readonly Dictionary<FurnitureKind, Sprite> equippedSprites = new();

    /// <summary>Skins placeholder geradas em runtime ate a arte chegar.</summary>
    private readonly Dictionary<FurnitureKind, List<FurnitureSkinData>> placeholderSkins = new();

    /// <summary>FurnitureData por kind (Resources/Furniture, carregado uma vez).</summary>
    private Dictionary<FurnitureKind, FurnitureData> furnitureByKind;

    /// <summary>Popup aberto agora no modo movel.</summary>
    public FurnitureKind CurrentKind => currentKind;

    /// <summary>Sprite do movel no comodo: a skin equipada, ou o original.</summary>
    public Sprite SpriteFor(FurnitureKind kind)
        => equippedSprites.TryGetValue(kind, out Sprite sprite) ? sprite
        : kindSprites.TryGetValue(kind, out sprite) ? sprite
        : null;

    private void Awake()
    {
        Instance = this;
        if (transitionController == null)
            transitionController = FindFirstObjectByType<UITransitionController>();
        CloseAllInternal(false);
        BindConfirmPopup();
    }

    private void Start()
    {
        WireFurnitureButtons();
        FoodShopUGUIController.Install();
        SkinShopUGUIController.Install();
        StickerAlbumUGUIController.Install();
        SlimeSkinShopUGUIController.Install();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // =========================================
    // CONFIRMACAO DE COMPRA (GDD / TP3)
    // =========================================

    /// <summary>
    /// Liga o popup de confirmacao que ja existe na cena (PopUpConfirm),
    /// filho deste controller. Nada mais e montado em runtime.
    /// </summary>
    private void BindConfirmPopup()
    {
        if (popupConfirm == null)
            popupConfirm = GetComponentInChildren<PopUpConfirmController>(true);
        if (popupConfirm == null)
            return;

        popupConfirm.Bind(this);
        popupConfirm.Hide(false);
    }

    /// <summary>Abre o popup de confirmacao de compra.</summary>
    public void ShowConfirm(
        string title,
        string message,
        string confirmText,
        Action confirm,
        Sprite icon = null)
    {
        if (popupConfirm == null)
        {
            // Seguranca: se o popup nao estiver referenciado, executa a
            // acao direto para nao travar a compra.
            confirm?.Invoke();
            return;
        }
        popupConfirm.Show(title, message, confirmText, confirm, icon);
    }

    /// <summary>Fecha o popup de confirmacao sem executar a acao.</summary>
    public void CloseConfirm()
    {
        CloseConfirm(true);
    }

    public void CloseConfirm(bool animate)
    {
        popupConfirm?.Hide(animate);
    }

    // =========================================
    // BOTOES DE MOVEIS DOS COMODOS
    // =========================================

    /// <summary>
    /// Liga todos os botoes dos moveis posicionados nos comodos (3 por
    /// comodo) ao popup com o kind real, mapeando pelo nome do sprite.
    /// Assim nenhum botao precisa de wiring manual na cena.
    /// </summary>
    private void WireFurnitureButtons()
    {
        foreach (RoomController room in FindObjectsByType<RoomController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Transform bg = room.transform.Find("BG");
            if (bg == null)
                continue;

            for (int i = 0; i < bg.childCount; i++)
            {
                Transform child = bg.GetChild(i);
                Button button = child.GetComponent<Button>();
                Image image = child.GetComponent<Image>();
                if (button == null || image == null || image.sprite == null)
                    continue;

                if (!TryMapSpriteToKind(image.sprite.name, out FurnitureKind kind))
                {
                    Debug.LogWarning(
                        $"[PopupController] Sprite '{image.sprite.name}' do comodo " +
                        "nao mapeado para um movel.");
                    continue;
                }

                // Garante que o clique chega ao botao (imagem invisivel ao raycast
                // nao dispararia o popup).
                image.raycastTarget = true;

                if (!kindSprites.ContainsKey(kind))
                    kindSprites.Add(kind, image.sprite);

                if (!kindImages.TryGetValue(kind, out List<Image> images))
                {
                    images = new List<Image>();
                    kindImages[kind] = images;
                }
                if (!images.Contains(image))
                    images.Add(image);

                FurnitureKind captured = kind;
                button.onClick.AddListener(() => OpenFurniturePopup(captured));
            }
        }

        // Skin gravada no save aplicada aos moveis dos comodos (0 = o
        // sprite original em saves antigos).
        ApplySavedSkins();
    }

    /// <summary>
    /// Mapeia o nome do sprite do botao da sala para o movel real. Mantem os
    /// termos antigos do quarto e inclui banheiro (Room (1)) e cozinha (Room (2)).
    /// </summary>
    private static bool TryMapSpriteToKind(string spriteName, out FurnitureKind kind)
    {
        kind = FurnitureKind.Bed;
        string n = spriteName == null ? string.Empty : spriteName.ToLowerInvariant();

        if (n.Contains("bed") || n.Contains("cama"))
        {
            kind = FurnitureKind.Bed;
            return true;
        }
        if (n.Contains("closet") || n.Contains("wardrobe") || n.Contains("guarda"))
        {
            kind = FurnitureKind.Wardrobe;
            return true;
        }
        if (n.Contains("desk") || n.Contains("dresser") || n.Contains("comoda") ||
            n.Contains("escrivaninha"))
        {
            kind = FurnitureKind.Dresser;
            return true;
        }
        if (n.Contains("banheira"))
        {
            kind = FurnitureKind.Banheira;
            return true;
        }
        if (n.Contains("vaso"))
        {
            kind = FurnitureKind.Vaso;
            return true;
        }
        if (n.Contains("pia"))
        {
            kind = FurnitureKind.Pia;
            return true;
        }
        if (n.Contains("geladeira"))
        {
            kind = FurnitureKind.Geladeira;
            return true;
        }
        if (n.Contains("microondas"))
        {
            kind = FurnitureKind.Microondas;
            return true;
        }
        if (n.Contains("mesa"))
        {
            kind = FurnitureKind.Mesa;
            return true;
        }
        return false;
    }

    // =========================================
    // OPEN FURNITURE POPUP
    // =========================================

    /// <summary>Compatibilidade com o wiring antigo (argumento FurnitureData).</summary>
    public void OpenFurniturePopup(FurnitureData furnitureData)
    {
        if (furnitureData == null)
            return;

        currentFurniture = furnitureData;
        OpenFurniturePopup(furnitureData.kind);
    }

    /// <summary>Abre o popup de movel com os dados reais do FurnitureManager.</summary>
    public void OpenFurniturePopup(FurnitureKind kind)
    {
        if (popupMovel == null)
            return;

        // Clique duplo (wiring persistente da cena + listener em runtime):
        // nao reabre nem toca o som de novo, so atualiza os dados.
        if (popupMovel.activeSelf && currentKind == kind &&
            (popupSkinMovel == null || !popupSkinMovel.activeSelf))
        {
            movelController?.Refresh();
            return;
        }

        currentKind = kind;
        if (currentFurniture != null && currentFurniture.kind != kind)
            currentFurniture = null;

        CloseAllInternal(false);

        if (movelController != null)
            movelController.SetFurniture(kind);

        OpenPanel(popupMovel);
        PlayOpen();
    }

    // =========================================
    // OPEN SKIN POPUP
    // =========================================

    /// <summary>Compatibilidade com o wiring antigo (argumento FurnitureData).</summary>
    public void OpenSkinPopup(FurnitureData furnitureData)
    {
        currentFurniture = furnitureData;
        OpenSkinPopup();
    }

    /// <summary>Abre o carrossel de skins do ultimo movel selecionado.</summary>
    public void OpenSkinPopup()
    {
        if (popupSkinMovel == null || popupSkinMovel.activeSelf)
            return;

        CloseAllInternal(false);

        if (currentFurniture == null || currentFurniture.kind != currentKind)
            currentFurniture = FurnitureFor(currentKind);

        if (skinMovelController != null)
        {
            List<FurnitureSkinData> skins = ResolveSkins(currentKind);
            skinMovelController.SetSkins(
                currentKind, skins, GetSkinIndex(currentKind, skins.Count));
        }

        OpenPanel(popupSkinMovel);
        PlayOpen();
    }

    // =========================================
    // BACK TO FURNITURE POPUP
    // =========================================

    public void BackToFurniturePopup()
    {
        OpenFurniturePopup(currentKind);
    }

    // =========================================
    // SKINS DOS MOVEIS
    // =========================================

    /// <summary>
    /// Lista de skins do movel: os assets em Resources/Furniture quando
    /// existirem; senao placeholders em runtime (padrao + variantes
    /// tingidas) para o fluxo funcionar antes da arte chegar.
    /// </summary>
    public List<FurnitureSkinData> ResolveSkins(FurnitureKind kind)
    {
        FurnitureData furniture = FurnitureFor(kind);
        if (furniture != null &&
            furniture.skins != null && furniture.skins.Count > 0)
            return furniture.skins;

        return PlaceholdersFor(kind);
    }

    private FurnitureData FurnitureFor(FurnitureKind kind)
    {
        if (furnitureByKind == null)
        {
            furnitureByKind = new Dictionary<FurnitureKind, FurnitureData>();
            foreach (FurnitureData furniture in
                Resources.LoadAll<FurnitureData>("Furniture"))
            {
                if (!furnitureByKind.ContainsKey(furniture.kind))
                    furnitureByKind.Add(furniture.kind, furniture);
            }
        }

        furnitureByKind.TryGetValue(kind, out FurnitureData found);
        return found;
    }

    /// <summary>
    /// Placeholders: padrao + duas variantes tingidas do sprite atual do
    /// movel. Somem sozinhas quando o asset ganhar skins reais.
    /// </summary>
    private List<FurnitureSkinData> PlaceholdersFor(FurnitureKind kind)
    {
        if (placeholderSkins.TryGetValue(kind,
            out List<FurnitureSkinData> cached))
            return cached;

        kindSprites.TryGetValue(kind, out Sprite original);

        var skins = new List<FurnitureSkinData>
        {
            MakeSkin("Padrão", original)
        };

        if (original != null)
        {
            skins.Add(MakeSkin("Verde",
                TintSprite(original, new Color(0.30f, 0.95f, 0.35f), 0.65f)));
            skins.Add(MakeSkin("Azul",
                TintSprite(original, new Color(0.35f, 0.55f, 1f), 0.65f)));
        }

        placeholderSkins[kind] = skins;
        return skins;
    }

    private static FurnitureSkinData MakeSkin(string skinName, Sprite sprite)
    {
        var skin = ScriptableObject.CreateInstance<FurnitureSkinData>();
        skin.skinName = skinName;
        skin.skinImage = sprite;
        return skin;
    }

    /// <summary>Copia o sprite e mistura as cores na cor dada (placeholder).</summary>
    private static Sprite TintSprite(Sprite source, Color tint, float amount)
    {
        Texture2D sourceTexture = source.texture;
        int width = sourceTexture.width;
        int height = sourceTexture.height;

        RenderTexture temporary = RenderTexture.GetTemporary(width, height, 0);
        RenderTexture previous = RenderTexture.active;
        Graphics.Blit(sourceTexture, temporary);
        RenderTexture.active = temporary;

        var readable = new Texture2D(
            width, height, TextureFormat.RGBA32, false);
        readable.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        readable.Apply();

        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(temporary);

        Color[] pixels = readable.GetPixels();
        for (int i = 0; i < pixels.Length; i++)
        {
            Color pixel = pixels[i];
            pixels[i] = new Color(
                Mathf.Lerp(pixel.r, tint.r, amount),
                Mathf.Lerp(pixel.g, tint.g, amount),
                Mathf.Lerp(pixel.b, tint.b, amount),
                pixel.a);
        }
        readable.SetPixels(pixels);
        readable.Apply();

        return Sprite.Create(
            readable,
            new Rect(0, 0, width, height),
            source.pivot,
            source.pixelsPerUnit);
    }

    /// <summary>Index equipado no save, limitado a lista atual (0 = padrao).</summary>
    private int GetSkinIndex(FurnitureKind kind, int skinCount)
    {
        SaveManager manager = SaveManager.Instance;
        SaveData save = manager != null ? manager.GetSaveData() : null;
        if (save == null || save.furnitureSkinIndex == null ||
            (int)kind >= save.furnitureSkinIndex.Length)
            return 0;

        int index = save.furnitureSkinIndex[(int)kind];
        return index >= 0 && index < skinCount ? index : 0;
    }

    // =========================================
    // COMPRA / POSSE DAS SKINS (GDD: toda compra confirma)
    // =========================================

    /// <summary>
    /// Skin comprada? Padrao (preco0 ou sem id) e sempre livre; as demais
    /// precisam do id gravado em SaveData.ownedSkins.
    /// </summary>
    public static bool IsSkinOwned(FurnitureSkinData skin)
    {
        if (skin == null)
            return false;
        if (skin.skinPrice <= 0 || string.IsNullOrEmpty(skin.skinId))
            return true;

        SaveManager manager = SaveManager.Instance;
        SaveData save = manager != null ? manager.GetSaveData() : null;
        return save != null && save.ownedSkins != null &&
               save.ownedSkins.Contains(skin.skinId);
    }

    /// <summary>
    /// Compra a skin com gosma (SlimeManager.SpendGoo valida o saldo e
    /// grava). Retorna false se ja for dono ou nao tiver gosma.
    /// </summary>
    public static bool BuySkin(FurnitureSkinData skin)
    {
        if (skin == null || skin.skinPrice <= 0 ||
            string.IsNullOrEmpty(skin.skinId) || IsSkinOwned(skin))
            return false;

        SlimeManager slime = SlimeManager.Instance;
        if (slime == null || !slime.SpendGoo(skin.skinPrice))
            return false;

        SaveManager manager = SaveManager.Instance;
        SaveData save = manager != null ? manager.GetSaveData() : null;
        if (save == null)
            return false;

        if (save.ownedSkins == null)
            save.ownedSkins = new List<string>();
        save.ownedSkins.Add(skin.skinId);
        manager.RequestSave();
        return true;
    }

    /// <summary>Equipa a skin escolhida no carrossel (grava e aplica).</summary>
    public void EquipSkin(FurnitureKind kind, int index, bool playSound = true)
    {
        List<FurnitureSkinData> skins = ResolveSkins(kind);
        if (skins == null || index < 0 || index >= skins.Count)
            return;

        // Trava: so equipa quem comprou (feedback de bloqueio no popup e
        // na loja — o click em skin comprada cai aqui).
        if (!IsSkinOwned(skins[index]))
        {
            GameAudioManager.Instance?.PlayClose();
            return;
        }

        SaveManager manager = SaveManager.Instance;
        SaveData save = manager != null ? manager.GetSaveData() : null;
        if (save != null)
        {
            if (save.furnitureSkinIndex == null)
                save.furnitureSkinIndex = new int[0];

            int slot = (int)kind;
            if (save.furnitureSkinIndex.Length <= slot)
            {
                var grown = new int[slot + 1];
                for (int i = 0; i < save.furnitureSkinIndex.Length; i++)
                    grown[i] = save.furnitureSkinIndex[i];
                save.furnitureSkinIndex = grown;
            }

            save.furnitureSkinIndex[slot] = index;
            manager.RequestSave();
        }

        ApplySkin(kind);
        if (playSound)
            GameAudioManager.Instance?.PlayBuy();
    }

    private void ApplySavedSkins()
    {
        foreach (FurnitureKind kind in kindImages.Keys)
            ApplySkin(kind);
    }

    private void ApplySkin(FurnitureKind kind)
    {
        if (!kindImages.TryGetValue(kind, out List<Image> images) ||
            images.Count == 0)
            return;

        List<FurnitureSkinData> skins = ResolveSkins(kind);
        int index = GetSkinIndex(kind, skins.Count);

        // Save antigo pode apontar para skin que ainda nao foi comprada
        // (teste anterior): o comodo volta para o padrao ate comprar.
        if (index > 0 && !IsSkinOwned(skins[index]))
            index = 0;

        Sprite sprite = null;
        if (index >= 0 && index < skins.Count && skins[index] != null)
            sprite = skins[index].skinImage;
        if (sprite == null &&
            kindSprites.TryGetValue(kind, out Sprite original))
            sprite = original;

        if (sprite == null)
            return;

        equippedSprites[kind] = sprite;
        foreach (Image image in images)
        {
            if (image != null)
                image.sprite = sprite;
        }
    }

    // =========================================
    // OPEN STICKER POPUP
    // =========================================

    public void OpenStickerPopup(StickerData stickerData)
    {
        if (stickerData == null)
            return;

        // Abrir o popup e o que marca o sticker como visto (card + HUD).
        StickerUnseenTracker.MarkSeen(stickerData);

        CloseAllInternal(false);

        if (stickerController != null)
            stickerController.SetStickerData(stickerData);

        OpenPanel(popupSticker);

        PlayOpen();
    }

    // =========================================
    // CLOSE ALL POPUPS
    // =========================================

    /// <summary>Fecha somente o popup de sticker.</summary>
    public void CloseStickerPopup()
    {
        ClosePanel(popupSticker, true);
        PlayClose();
    }

    public void CloseAllPopups()
    {
        CloseAllInternal(true, true);
    }

    private void OpenPanel(GameObject panel)
    {
        if (panel == null)
            return;

        if (transitionController != null)
        {
            transitionController.OpenPopup(panel);
            return;
        }

        panel.SetActive(true);
        panel.transform.SetAsLastSibling();
    }

    private void ClosePanel(GameObject panel, bool animate)
    {
        if (panel == null || !panel.activeSelf)
            return;

        if (animate && transitionController != null)
        {
            transitionController.ClosePopup(panel);
            return;
        }

        panel.SetActive(false);
    }

    private void CloseAllInternal(bool playSound, bool animate = false)
    {
        bool anyOpen =
            (popupMovel != null && popupMovel.activeSelf) ||
            (popupSkinMovel != null && popupSkinMovel.activeSelf) ||
            (popupSticker != null && popupSticker.activeSelf) ||
            (popupConfirm != null && popupConfirm.IsVisible);

        // Seguranca: nunca deixa o popup de confirmacao aberto "solto" por
        // cima do jogo apos fechar os demais popups.
        CloseConfirm(animate);

        ClosePanel(popupMovel, animate);
        ClosePanel(popupSkinMovel, animate);
        ClosePanel(popupSticker, animate);

        if (playSound && anyOpen)
            PlayClose();
    }

    private static void PlayOpen()
    {
        GameAudioManager.Instance?.PlayOpen();
    }

    private static void PlayClose()
    {
        GameAudioManager.Instance?.PlayClose();
    }

    // =========================================
    // FEEDBACK VISUAL DE PRODUCAO OFFLINE
    // =========================================

    private GameObject offlineGainRoot;
    private TMP_Text offlineGainText;
    private CanvasGroup offlineGainCanvasGroup;
    private bool offlineGainResolved;

    /// <summary>
    /// Mostra o ganho de gosma creditado ao voltar de um periodo offline.
    /// Usa um filho "PopUpOfflineGain" da cena se existir (editavel no
    /// editor); caso contrario cria um em runtime sob o PopupController.
    /// </summary>
    public void ShowOfflineGain(float amount)
    {
        if (amount < 1f)
            return;

        GameAudioManager.Instance?.PlayPurchase();
        ResolveOfflineGain();

        if (offlineGainRoot == null)
            return;

        if (offlineGainText != null)
            offlineGainText.text = $"+{FurnitureShopUI.FormatCompact(amount)} gosma offline!";

        offlineGainRoot.SetActive(true);
        if (offlineGainCanvasGroup != null)
            offlineGainCanvasGroup.alpha = 0f;

        StartCoroutine(ShowOfflineGainRoutine());
    }

    private void ResolveOfflineGain()
    {
        if (offlineGainResolved)
            return;
        offlineGainResolved = true;

        // Procura filho existente na cena (editavel pelo usuario).
        Transform existing = transform.Find("PopUpOfflineGain");
        if (existing != null)
        {
            offlineGainRoot = existing.gameObject;
            offlineGainText = existing.GetComponentInChildren<TMP_Text>(true);
            offlineGainCanvasGroup = existing.GetComponent<CanvasGroup>();
            if (offlineGainCanvasGroup == null)
                offlineGainCanvasGroup = existing.gameObject.AddComponent<CanvasGroup>();
            return;
        }

        // Fallback: cria em runtime sob o PopupController.
        offlineGainRoot = new GameObject("PopUpOfflineGain");
        offlineGainRoot.transform.SetParent(transform, false);

        var rect = offlineGainRoot.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(720, 160);

        offlineGainCanvasGroup = offlineGainRoot.AddComponent<CanvasGroup>();
        offlineGainCanvasGroup.alpha = 0f;

        var bgGo = new GameObject("BG");
        bgGo.transform.SetParent(offlineGainRoot.transform, false);
        var bgRect = bgGo.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = new Vector2(-20, -10);
        bgRect.offsetMax = new Vector2(20, 10);
        var bgImg = bgGo.AddComponent<Image>();
        bgImg.color = new Color(0f, 0f, 0f, 0.55f);

        var textGo = new GameObject("Text");
        textGo.transform.SetParent(offlineGainRoot.transform, false);
        var textRect = textGo.AddComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        offlineGainText = textGo.AddComponent<TextMeshProUGUI>();
        offlineGainText.fontSize = 44;
        offlineGainText.alignment = TextAlignmentOptions.Center;
        offlineGainText.color = Color.white;
        offlineGainText.outlineWidth = 0.2f;
        offlineGainText.outlineColor = Color.black;

        // Reusa a fonte de um TMP existente na cena.
        var anyTmp = FindFirstObjectByType<TextMeshProUGUI>();
        if (anyTmp != null)
            offlineGainText.font = anyTmp.font;
    }

    private System.Collections.IEnumerator ShowOfflineGainRoutine()
    {
        if (offlineGainCanvasGroup == null)
        {
            yield return new UnityEngine.WaitForSecondsRealtime(2.5f);
            if (offlineGainRoot != null)
                offlineGainRoot.SetActive(false);
            yield break;
        }

        float t = 0f;
        while (t < 0.25f)
        {
            t += Time.unscaledDeltaTime;
            offlineGainCanvasGroup.alpha = Mathf.Clamp01(t / 0.25f);
            yield return null;
        }
        offlineGainCanvasGroup.alpha = 1f;

        yield return new UnityEngine.WaitForSecondsRealtime(2.2f);

        t = 0f;
        while (t < 0.5f)
        {
            t += Time.unscaledDeltaTime;
            offlineGainCanvasGroup.alpha = 1f - Mathf.Clamp01(t / 0.5f);
            yield return null;
        }
        offlineGainCanvasGroup.alpha = 0f;
        if (offlineGainRoot != null)
            offlineGainRoot.SetActive(false);
    }
}
