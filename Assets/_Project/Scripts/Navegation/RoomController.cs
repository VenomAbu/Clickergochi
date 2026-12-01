using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Responsabilidade do comodo: o nivel da SUA sala, a barra de progresso e o
/// estado visual de bloqueio (preto e branco para quartos e moveis bloqueados).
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

    [Header("Locked Visuals")]
    [Tooltip("Tint aplicado aos moveis bloqueados (alem do preto e branco) para deixa-los mais escuros.")]
    [SerializeField] private Color lockedFurnitureColor = new Color(0.42f, 0.42f, 0.42f, 1f);
    [Tooltip("Tint aplicado ao fundo de um quarto bloqueado (em preto e branco).")]
    [SerializeField] private Color lockedRoomBgColor = new Color(0.75f, 0.75f, 0.75f, 1f);
    [SerializeField, Min(10f)] private float lockedRoomFontSize = 50f;
    [SerializeField, Range(0f, 1f)] private float lockedRoomOutlineWidth = 0.22f;
    [SerializeField] private Sprite blockIconOverride;
    [SerializeField] private TMP_FontAsset lockedRoomFontOverride;

    private sealed class FurnitureVisual
    {
        public Image Image;
        public FurnitureKind Kind;
        public Material DefaultMaterial;
        public Color DefaultColor;
        public GameObject BlockIcon;
    }

    private struct ImageVisual
    {
        public Image Image;
        public Material DefaultMaterial;
        public Color DefaultColor;
    }

    private RoomKind room;
    private bool roomResolved;

    // "Number LVL Text" do bloco RoomLvl deste painel (um por sala);
    // resolve no Awake e mostra o nivel DA sala.
    private TMP_Text levelNumberTMP;

    private bool visualsCached;
    private ImageVisual bgVisual;
    private readonly List<ImageVisual> badgeVisuals = new();
    private readonly List<FurnitureVisual> furnitureVisuals = new();
    private TMP_Text lockedRoomLabel;
    private Material runtimeOutlineMaterial;
    private FurnitureManager subscribedFurniture;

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
        CacheVisuals();
    }

    private void OnEnable()
    {
        CacheVisuals();
        subscribedFurniture = FurnitureManager.Instance;
        if (subscribedFurniture != null)
            subscribedFurniture.StateChanged += HandleFurnitureStateChanged;

        RefreshLevelBar();
    }

    private void OnDisable()
    {
        if (subscribedFurniture != null)
            subscribedFurniture.StateChanged -= HandleFurnitureStateChanged;
        subscribedFurniture = null;
    }

    private void OnDestroy()
    {
        if (runtimeOutlineMaterial != null)
        {
            Destroy(runtimeOutlineMaterial);
            runtimeOutlineMaterial = null;
        }
    }

    private void HandleFurnitureStateChanged()
    {
        RefreshLevelBar();
    }

    private void CacheVisuals()
    {
        if (visualsCached)
            return;

        visualsCached = true;

        foreach (TMP_Text t in GetComponentsInChildren<TMP_Text>(true))
        {
            if (t.name == "Number LVL Text")
            {
                levelNumberTMP = t;
                break;
            }
        }

        Transform bg = transform.Find("BG");
        if (bg != null)
        {
            Image bgImg = bg.GetComponent<Image>();
            if (bgImg != null)
            {
                bgVisual = new ImageVisual
                {
                    Image = bgImg,
                    DefaultMaterial = bgImg.material == bgImg.defaultMaterial
                        ? null
                        : bgImg.material,
                    DefaultColor = bgImg.color
                };
            }

            for (int i = 0; i < bg.childCount; i++)
            {
                Transform child = bg.GetChild(i);
                Image img = child.GetComponent<Image>();
                if (img == null)
                    continue;

                FurnitureKind kind = default;
                bool mapped = img.sprite != null &&
                    PopupController.TryMapSpriteToKind(img.sprite.name, out kind);
                if (!mapped)
                    mapped = PopupController.TryMapSpriteToKind(child.name, out kind);

                if (!mapped)
                    continue;

                furnitureVisuals.Add(new FurnitureVisual
                {
                    Image = img,
                    Kind = kind,
                    DefaultMaterial = img.material == img.defaultMaterial
                        ? null
                        : img.material,
                    DefaultColor = img.color
                });
            }
        }

        Transform roomLvl = transform.Find("RoomLvl");
        if (roomLvl != null)
        {
            foreach (Image img in roomLvl.GetComponentsInChildren<Image>(true))
            {
                badgeVisuals.Add(new ImageVisual
                {
                    Image = img,
                    DefaultMaterial = img.material == img.defaultMaterial
                        ? null
                        : img.material,
                    DefaultColor = img.color
                });
            }
        }
    }

    /// <summary>
    /// Reapreende a barra com o progresso da gosma em relacao ao custo do
    /// proximo nivel DESTA sala e atualiza o estado preto e branco do quarto
    /// e de cada movel conforme o desbloqueio.
    /// </summary>
    public void RefreshLevelBar()
    {
        CacheVisuals();

        FurnitureManager furniture = FurnitureManager.Instance;
        bool roomUnlocked = furniture == null || furniture.IsRoomUnlocked(Room);
        int level = Level;

        if (levelNumberTMP != null)
            levelNumberTMP.text = roomUnlocked ? level.ToString() : "-";

        RefreshLockVisuals(furniture, roomUnlocked);

        if (levelBar == null)
            return;

        if (!roomUnlocked)
        {
            levelBar.fillAmount = 0f;
            return;
        }

        SlimeManager slime = SlimeManager.Instance;
        float cost = furniture.ComodoUpgradeCost(Room);

        levelBar.fillAmount = cost <= 0f || slime == null
            ? 1f
            : Mathf.Clamp01(slime.Goo / cost);
    }

    /// <summary>
    /// Aplica preto e branco (UIGrayscale) ao fundo e selo quando o quarto
    /// esta bloqueado, e individualmente a cada movel bloqueado (mesmo em
    /// quarto ja desbloqueado). Botoes continuam clicaveis para abrir o popup.
    /// </summary>
    public void RefreshLockVisuals()
    {
        CacheVisuals();
        FurnitureManager furniture = FurnitureManager.Instance;
        bool roomUnlocked = furniture == null || furniture.IsRoomUnlocked(Room);
        RefreshLockVisuals(furniture, roomUnlocked);
    }

    private void RefreshLockVisuals(FurnitureManager furniture, bool roomUnlocked)
    {
        RoomLockVisualsAsset assets = RoomLockVisualsAsset.Load();
        Material grayscale = assets != null && assets.grayscaleMaterial != null
            ? assets.grayscaleMaterial
            : UIGrayscaleMaterial.Get();
        Sprite blockIcon = blockIconOverride != null
            ? blockIconOverride
            : assets != null ? assets.blockIcon : null;

        if (bgVisual.Image != null)
        {
            bgVisual.Image.material = roomUnlocked ? bgVisual.DefaultMaterial : grayscale;
            bgVisual.Image.color = roomUnlocked ? bgVisual.DefaultColor : lockedRoomBgColor;
        }

        for (int i = 0; i < badgeVisuals.Count; i++)
        {
            ImageVisual badge = badgeVisuals[i];
            if (badge.Image != null)
                badge.Image.material = roomUnlocked ? badge.DefaultMaterial : grayscale;
        }

        for (int i = 0; i < furnitureVisuals.Count; i++)
        {
            FurnitureVisual entry = furnitureVisuals[i];
            if (entry.Image == null)
                continue;

            bool unlocked = roomUnlocked &&
                (furniture == null || furniture.IsUnlocked(entry.Kind));

            entry.Image.material = unlocked ? entry.DefaultMaterial : grayscale;
            entry.Image.color = unlocked ? entry.DefaultColor : lockedFurnitureColor;

            if (!unlocked)
            {
                EnsureBlockIcon(entry, blockIcon);
                if (entry.BlockIcon != null)
                    entry.BlockIcon.SetActive(true);
            }
            else if (entry.BlockIcon != null)
            {
                entry.BlockIcon.SetActive(false);
            }
        }

        RefreshLockedRoomOverlay(furniture, assets, roomUnlocked);
    }

    private static void EnsureBlockIcon(FurnitureVisual entry, Sprite blockIcon)
    {
        if (entry.BlockIcon != null || entry.Image == null || blockIcon == null)
            return;

        Transform existing = entry.Image.transform.Find("BlockIncon");
        if (existing != null)
        {
            entry.BlockIcon = existing.gameObject;
            Image existingImg = existing.GetComponent<Image>();
            if (existingImg != null)
            {
                existingImg.sprite = blockIcon;
                existingImg.color = Color.white;
                existingImg.preserveAspect = true;
                existingImg.raycastTarget = false;
                existingImg.material = null;
            }
            return;
        }

        var go = new GameObject("BlockIncon",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(entry.Image.transform, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one;

        Rect parentRect = entry.Image.rectTransform.rect;
        float minSide = Mathf.Min(parentRect.width, parentRect.height);
        float iconSize = minSide > 0f
            ? Mathf.Clamp(minSide * 0.45f, 72f, 150f)
            : 110f;
        rt.sizeDelta = new Vector2(iconSize, iconSize);

        Image img = go.GetComponent<Image>();
        img.sprite = blockIcon;
        img.color = Color.white;
        img.preserveAspect = true;
        img.raycastTarget = false;
        img.material = null;

        entry.BlockIcon = go;
    }

    private void RefreshLockedRoomOverlay(
        FurnitureManager furniture,
        RoomLockVisualsAsset assets,
        bool roomUnlocked)
    {
        if (roomUnlocked)
        {
            if (lockedRoomLabel != null)
                lockedRoomLabel.gameObject.SetActive(false);
            return;
        }

        EnsureLockedRoomLabel(assets);
        if (lockedRoomLabel == null)
            return;

        lockedRoomLabel.text = BuildLockedRoomMessage(furniture);
        lockedRoomLabel.gameObject.SetActive(true);
        lockedRoomLabel.transform.SetAsLastSibling();
    }

    private void EnsureLockedRoomLabel(RoomLockVisualsAsset assets)
    {
        if (lockedRoomLabel != null)
            return;

        Transform existing = transform.Find("LockedRoomText");
        if (existing != null)
        {
            lockedRoomLabel = existing.GetComponent<TMP_Text>();
            if (lockedRoomLabel != null)
                return;
        }

        var go = new GameObject("LockedRoomText",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(transform, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(980f, 420f);
        rt.localScale = Vector3.one;

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        TMP_FontAsset font = lockedRoomFontOverride != null
            ? lockedRoomFontOverride
            : assets != null ? assets.lockedRoomFont : null;
        if (font != null)
            tmp.font = font;

        Material outlineMat = ResolveOutlineMaterial(assets, font);
        if (outlineMat != null)
            tmp.fontSharedMaterial = outlineMat;

        tmp.fontSize = lockedRoomFontSize;
        tmp.enableAutoSizing = false;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;

        lockedRoomLabel = tmp;
    }

    private Material ResolveOutlineMaterial(
        RoomLockVisualsAsset assets,
        TMP_FontAsset font)
    {
        if (assets != null && assets.lockedRoomOutlineMaterial != null)
            return assets.lockedRoomOutlineMaterial;

        if (runtimeOutlineMaterial != null)
            return runtimeOutlineMaterial;

        if (font == null || font.material == null)
            return null;

        runtimeOutlineMaterial = new Material(font.material)
        {
            name = "Matcha Style SDF - Black Outline (Runtime)"
        };
        runtimeOutlineMaterial.EnableKeyword("OUTLINE_ON");
        runtimeOutlineMaterial.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
        runtimeOutlineMaterial.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
        runtimeOutlineMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, lockedRoomOutlineWidth);
        return runtimeOutlineMaterial;
    }

    private string BuildLockedRoomMessage(FurnitureManager furniture)
    {
        if (furniture == null)
            return $"{FurnitureManager.RoomName(Room)} bloqueado!";

        RoomKind reqRoom = furniture.UnlockRequirementRoom(Room);
        int reqLevel = furniture.UnlockRequirementLevel(Room);

        if (Room == RoomKind.Cozinha)
        {
            return $"Cozinha bloqueada!\n" +
                   $"Será liberada quando o {FurnitureManager.RoomName(reqRoom)} alcançar o level {reqLevel}.";
        }

        if (Room == RoomKind.Banheiro)
        {
            return $"Banheiro bloqueado!\n" +
                   $"Será liberado quando a {FurnitureManager.RoomName(reqRoom)} alcançar o level {reqLevel}.";
        }

        return $"{FurnitureManager.RoomName(Room)} bloqueado!\n" +
               $"Será liberado quando {FurnitureManager.RoomName(reqRoom)} alcançar o level {reqLevel}.";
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
