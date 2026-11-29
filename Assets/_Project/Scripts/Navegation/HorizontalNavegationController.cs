
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class HorizontalNavegationController : MonoBehaviour,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler
{
    [Header("Navigation")]
    [SerializeField] private RectTransform panelsViewport;
    [SerializeField] private RectTransform[] navigationPanels;
    [SerializeField] private RectTransform navigationArrows;

    [SerializeField] private int initialPanelIndex = 0;
    [SerializeField] private float transitionDuration = 0.35f;

    [Header("Swipe Settings")]
    [SerializeField, Range(0.1f, 0.8f)] private float dragCommitThreshold = 0.25f;
    [Tooltip("Boost aplicado quando o deslize comeca no terco central da tela.")]
    [SerializeField, Range(1f, 2f)] private float centerDragMultiplier = 1.35f;
    [SerializeField] private HorizontalEdgeFadeController edgeFadeController;

    [Header("Slime na transicao")]
    [Tooltip("Raiz Slimes3D. Se vazia, procurada pelo nome ou pelo MainHUD.")]
    [SerializeField] private Transform slimeRoot;
    [Tooltip("Estado do Animator tocado ao trocar de como.")]
    [SerializeField] private string castSpellStateName = "Cast Spell";

    [Header("Viewport Clipping")]
    [Tooltip("Recorta o BG quadrado de cada sala na largura real do Canvas/dispositivo. " +
             "Sem isso o BG de 2048px invade a tela de 1536px e a proxima sala aparece antes do swipe.")]
    [SerializeField] private bool clipRoomBackgrounds = true;
    [SerializeField] private RectMask2D viewportMask;

    private int currentPanelIndex;

    /// <summary>Instancia unica (permite ler a sala atual sem referencia na cena).</summary>
    public static HorizontalNavegationController Instance { get; private set; }

    /// <summary>Sala em que o jogador esta. Sem instancia ativa, assume Quarto.</summary>
    public static RoomKind CurrentRoom =>
        Instance != null ? Instance.currentRoom : RoomKind.Quarto;

    /// <summary>Dispara quando o jogador entra em outra sala (troca de comodo).</summary>
    public static event Action<RoomKind> RoomChanged;

    private RoomKind currentRoom = RoomKind.Quarto;
    private RoomKind[] rooms = new RoomKind[0];

    // Setas de navegacao: so aparecem quando ha sala alem do Quarto.
    private Transform leftArrow;
    private Transform rightArrow;
    private bool arrowsResolved;
    private FurnitureManager subscribedFurniture;

    private Vector2[] originalPanelPositions;

    private bool isTransitioning;
    private bool isDragging;

    private float dragStartX;
    private float currentDragX;
    private bool dragStartedInCenter;

    private int dragDirection;
    private int dragNextIndex;

    private Coroutine transitionCoroutine;

    private float lastViewportWidth = -1f;

    /// <summary>
    /// Largura visivel em unidades do Canvas. O Canvas acompanha o
    /// dispositivo, entao este valor ja e a largura real da tela.
    /// </summary>
    private float PanelWidth =>
        panelsViewport != null
            ? panelsViewport.rect.width
            : Screen.width;

    private void Awake()
    {
        Instance = this;
        InitializeNavigation();
    }

    private void OnEnable()
    {
        // Setas reagem a destravamento de sala (Quarto Lv.30 etc.).
        subscribedFurniture = FurnitureManager.Instance;
        if (subscribedFurniture != null)
            subscribedFurniture.StateChanged += RefreshArrowVisibility;
        RefreshArrowVisibility();
    }

    private void OnDisable()
    {
        if (subscribedFurniture != null)
            subscribedFurniture.StateChanged -= RefreshArrowVisibility;
        subscribedFurniture = null;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        // Rotacao ou mudanca de resolucao: recalcula o recorte.
        if (!clipRoomBackgrounds || panelsViewport == null)
            return;

        if (Mathf.Abs(PanelWidth - lastViewportWidth) > 0.5f)
            ApplyViewportClipping();
    }

    private void InitializeNavigation()
    {
        if (panelsViewport == null ||
            navigationPanels == null ||
            navigationPanels.Length == 0)
        {
            Debug.LogError(
                "HorizontalNavegationController: Configure os pain�is e o Viewport."
            );
            return;
        }

        currentPanelIndex = Mathf.Clamp(
            initialPanelIndex,
            0,
            navigationPanels.Length - 1
        );

        // Mapeia cada painel para a sala que ele representa (nome na cena,
        // ex.: "Room (Cozinha)"). Fallback pela ordem conhecida da MainScene.
        rooms = new RoomKind[navigationPanels.Length];
        for (int i = 0; i < navigationPanels.Length; i++)
        {
            string panelName = navigationPanels[i] != null
                ? navigationPanels[i].name
                : null;
            rooms[i] = RoomKindFromName(panelName) ?? FallbackRoom(i);
        }
        currentRoom = RoomAt(currentPanelIndex);

        originalPanelPositions =
            new Vector2[navigationPanels.Length];

        for (int i = 0; i < navigationPanels.Length; i++)
        {
            if (navigationPanels[i] == null)
                continue;

            originalPanelPositions[i] =
                navigationPanels[i].anchoredPosition;

            navigationPanels[i].gameObject.SetActive(
                i == currentPanelIndex
            );
        }

        // Mant�m as setas na frente do Viewport.
        if (navigationArrows != null)
            navigationArrows.SetAsLastSibling();

        ApplyViewportClipping();
    }

    // =========================================
    // VIEWPORT CLIPPING
    // =========================================

    /// <summary>
    /// Usa a largura real do Canvas para recortar o BG quadrado de cada
    /// sala. O viewport ganha um RectMask2D e cada sala outro, limitando o
    /// BG (2048px) a area visivel (ex.: 1536px). Assim, ao deslocar a
    /// proxima sala por PanelWidth, ela comeca totalmente fora da tela.
    /// </summary>
    private void ApplyViewportClipping()
    {
        if (!clipRoomBackgrounds || panelsViewport == null ||
            navigationPanels == null)
            return;

        float width = PanelWidth;
        if (width <= 0f)
            return;

        lastViewportWidth = width;

        if (viewportMask == null)
            viewportMask = panelsViewport.GetComponent<RectMask2D>();
        if (viewportMask == null)
            viewportMask = panelsViewport.gameObject.AddComponent<RectMask2D>();
        viewportMask.padding = Vector4.zero;
        viewportMask.enabled = true;

        foreach (RectTransform panel in navigationPanels)
        {
            if (panel == null)
                continue;

            RectMask2D mask = panel.GetComponent<RectMask2D>();
            if (mask == null)
                mask = panel.gameObject.AddComponent<RectMask2D>();

            // Se o painel for maior que a tela, remove o excedente
            // simetricamente. Se for menor, nao faz nada.
            float overflow = Mathf.Max(0f, panel.rect.width - width) * 0.5f;
            mask.padding = new Vector4(overflow, 0f, overflow, 0f);
            mask.enabled = true;
        }
    }

    /// <summary>Largura atual do viewport/Canvas (util para debug e testes).</summary>
    public float GetViewportWidth() => PanelWidth;

    /// <summary>Deslocamento efetivo do ultimo drag (util para debug e testes).</summary>
    public float GetCurrentDragX() => currentDragX;

    /// <summary>O drag atual comecou no terco central da tela?</summary>
    public bool IsDraggingFromCenter() => dragStartedInCenter;

    /// <summary>Forca o recorte apos alterar o Canvas em tempo de execucao.</summary>
    public void RefreshViewportClipping() => ApplyViewportClipping();

    // =========================================
    // ARROW NAVIGATION
    // =========================================

    public void LeftArrow()
    {
        Navigate(-1);
    }

    public void RightArrow()
    {
        Navigate(1);
    }

    private void Navigate(int direction)
    {
        if (isTransitioning || isDragging ||
            navigationPanels == null ||
            navigationPanels.Length <= 1)
            return;

        // Sala trancada e pulada: a seta so leva a uma sala destrancada.
        if (!TryGetTargetIndex(direction, out int nextIndex))
            return;

        if (navigationPanels[currentPanelIndex] == null ||
            navigationPanels[nextIndex] == null)
            return;

        PlayActiveSlimeCastSpell();

        transitionCoroutine = StartCoroutine(
            AnimatePanelTransition(nextIndex, direction)
        );
    }

    private IEnumerator AnimatePanelTransition(
        int nextIndex,
        int direction
    )
    {
        isTransitioning = true;

        RectTransform currentPanel =
            navigationPanels[currentPanelIndex];

        RectTransform nextPanel =
            navigationPanels[nextIndex];

        Vector2 currentStart =
            originalPanelPositions[currentPanelIndex];

        Vector2 nextStart =
            originalPanelPositions[nextIndex];

        Vector2 currentTarget =
            currentStart + Vector2.left * direction * PanelWidth;

        Vector2 nextInitial =
            nextStart + Vector2.right * direction * PanelWidth;

        nextPanel.anchoredPosition = nextInitial;
        nextPanel.gameObject.SetActive(true);

        if (edgeFadeController != null)
            edgeFadeController.ShowFades(currentPanelIndex, nextIndex, direction);

        float elapsed = 0f;

        while (elapsed < transitionDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            float t = transitionDuration > 0f
                ? Mathf.Clamp01(elapsed / transitionDuration)
                : 1f;

            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            if (edgeFadeController != null)
                edgeFadeController.SetProgress(t);

            currentPanel.anchoredPosition = Vector2.Lerp(
                currentStart,
                currentTarget,
                smoothT
            );

            nextPanel.anchoredPosition = Vector2.Lerp(
                nextInitial,
                nextStart,
                smoothT
            );

            yield return null;
        }

        currentPanel.anchoredPosition = currentStart;
        currentPanel.gameObject.SetActive(false);

        nextPanel.anchoredPosition = nextStart;

        currentPanelIndex = nextIndex;
        NotifyRoomChanged();

        if (edgeFadeController != null)
            edgeFadeController.HideAll();

        isTransitioning = false;
        transitionCoroutine = null;
    }

    // =========================================
    // SWIPE INPUT
    // =========================================

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (isTransitioning ||
            navigationPanels == null ||
            navigationPanels.Length <= 1)
            return;

        if (!GetLocalPointerPosition(
            eventData,
            out Vector2 localPosition))
            return;

        dragStartX = localPosition.x;
        dragStartedInCenter = IsInCenterThird(localPosition);
        currentDragX = 0f;
        dragDirection = 0;

        isDragging = true;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging || isTransitioning)
            return;

        if (!GetLocalPointerPosition(
            eventData,
            out Vector2 localPosition))
            return;

        float rawDragX = localPosition.x - dragStartX;
        float multiplier = dragStartedInCenter ? centerDragMultiplier : 1f;

        currentDragX = Mathf.Clamp(
            rawDragX * multiplier,
            -PanelWidth,
            PanelWidth
        );

        if (Mathf.Abs(currentDragX) < 1f)
        {
            if (edgeFadeController != null)
                edgeFadeController.SetProgress(0f);
            return;
        }

        // Esquerda = pr�ximo.
        // Direita = anterior.
        int newDirection = currentDragX < 0f ? 1 : -1;

        if (newDirection != dragDirection)
        {
            // Sala trancada nessa direcao: solta o arrasto sem preparar
            // nem mover nada (o commit nem chega a ser oferecido).
            if (!TryGetTargetIndex(newDirection, out int targetIndex))
            {
                CancelDragPreparation();
                dragDirection = 0;
                return;
            }

            PrepareDrag(newDirection, targetIndex);
        }

        if (dragDirection == 0)
            return;

        UpdateDragPositions();
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!isDragging)
            return;

        isDragging = false;

        if (dragDirection == 0)
            return;

        float requiredDistance =
            PanelWidth * dragCommitThreshold;

        bool shouldCommit =
            Mathf.Abs(currentDragX) >= requiredDistance;

        if (shouldCommit &&
            dragNextIndex >= 0 &&
            dragNextIndex < navigationPanels.Length &&
            navigationPanels[dragNextIndex] != null)
        {
            PlayActiveSlimeCastSpell();
        }

        transitionCoroutine = StartCoroutine(
            FinishDrag(shouldCommit)
        );
    }

    // =========================================
    // DRAG PREPARATION
    // =========================================

    private void PrepareDrag(int direction, int targetIndex)
    {
        // Esconde o painel preparado no sentido anterior.
        if (dragDirection != 0 &&
            navigationPanels[dragNextIndex] != null)
        {
            RectTransform previousNext =
                navigationPanels[dragNextIndex];

            previousNext.anchoredPosition =
                originalPanelPositions[dragNextIndex];

            previousNext.gameObject.SetActive(false);
        }

        dragDirection = direction;

        dragNextIndex = targetIndex;

        RectTransform nextPanel =
            navigationPanels[dragNextIndex];

        Vector2 nextInitialPosition =
            originalPanelPositions[dragNextIndex] +
            Vector2.right * direction * PanelWidth;

        nextPanel.anchoredPosition = nextInitialPosition;
        nextPanel.gameObject.SetActive(true);

        if (edgeFadeController != null)
        {
            edgeFadeController.ShowFades(
                currentPanelIndex,
                dragNextIndex,
                direction
            );
        }
    }

    // =========================================
    // DRAG POSITION UPDATE
    // =========================================

    private void UpdateDragPositions()
    {
        RectTransform currentPanel =
            navigationPanels[currentPanelIndex];

        RectTransform nextPanel =
            navigationPanels[dragNextIndex];

        Vector2 currentStart =
            originalPanelPositions[currentPanelIndex];

        Vector2 nextStart =
            originalPanelPositions[dragNextIndex];

        currentPanel.anchoredPosition =
            currentStart + Vector2.right * currentDragX;

        nextPanel.anchoredPosition =
            nextStart + Vector2.right *
            (dragDirection * PanelWidth + currentDragX);

        if (edgeFadeController != null)
        {
            float progress = PanelWidth > 0f
                ? Mathf.Clamp01(Mathf.Abs(currentDragX) / PanelWidth)
                : 0f;
            edgeFadeController.SetProgress(progress);
        }
    }

    // =========================================
    // DRAG COMPLETION
    // =========================================

    private IEnumerator FinishDrag(bool shouldCommit)
    {
        isTransitioning = true;

        RectTransform currentPanel =
            navigationPanels[currentPanelIndex];

        RectTransform nextPanel =
            navigationPanels[dragNextIndex];

        Vector2 currentPosition =
            currentPanel.anchoredPosition;

        Vector2 nextPosition =
            nextPanel.anchoredPosition;

        Vector2 currentTarget;
        Vector2 nextTarget;

        if (shouldCommit)
        {
            currentTarget =
                originalPanelPositions[currentPanelIndex] +
                Vector2.left * dragDirection * PanelWidth;

            nextTarget =
                originalPanelPositions[dragNextIndex];
        }
        else
        {
            currentTarget =
                originalPanelPositions[currentPanelIndex];

            nextTarget =
                originalPanelPositions[dragNextIndex] +
                Vector2.right * dragDirection * PanelWidth;
        }

        float elapsed = 0f;
        float startProgress = PanelWidth > 0f
            ? Mathf.Clamp01(Mathf.Abs(currentDragX) / PanelWidth)
            : 0f;
        float targetProgress = shouldCommit ? 1f : 0f;

        while (elapsed < transitionDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            float t = transitionDuration > 0f
                ? Mathf.Clamp01(elapsed / transitionDuration)
                : 1f;

            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            if (edgeFadeController != null)
            {
                edgeFadeController.SetProgress(
                    Mathf.Lerp(startProgress, targetProgress, t)
                );
            }

            currentPanel.anchoredPosition = Vector2.Lerp(
                currentPosition,
                currentTarget,
                smoothT
            );

            nextPanel.anchoredPosition = Vector2.Lerp(
                nextPosition,
                nextTarget,
                smoothT
            );

            yield return null;
        }

        currentPanel.anchoredPosition =
            originalPanelPositions[currentPanelIndex];

        nextPanel.anchoredPosition =
            originalPanelPositions[dragNextIndex];

        if (shouldCommit)
        {
            currentPanel.gameObject.SetActive(false);
            currentPanelIndex = dragNextIndex;
            NotifyRoomChanged();
        }
        else
        {
            nextPanel.gameObject.SetActive(false);
        }

        dragDirection = 0;
        currentDragX = 0f;
        dragStartedInCenter = false;

        if (edgeFadeController != null)
        {
            edgeFadeController.HideAll();
        }

        isTransitioning = false;
        transitionCoroutine = null;
    }

    // =========================================
    // SLIME CAST SPELL
    // =========================================

    private void PlayActiveSlimeCastSpell()
    {
        Animator animator = GetActiveSlimeAnimator();
        if (animator == null || string.IsNullOrEmpty(castSpellStateName))
            return;

        // Estado exato do controller de skins (Slime.controller).
        animator.Play(castSpellStateName, 0, 0f);
    }

    private Animator GetActiveSlimeAnimator()
    {
        Transform root = slimeRoot;
        if (root == null && MainHUDUGUIController.Instance != null)
            root = MainHUDUGUIController.Instance.slimeRoot;
        if (root == null)
            root = FindTransformByName("Slimes3D");
        if (root == null)
            return null;

        Animator[] animators = root.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            Animator animator = animators[i];
            if (animator != null &&
                animator.gameObject.activeInHierarchy &&
                animator.isActiveAndEnabled)
                return animator;
        }
        return null;
    }

    private static Transform FindTransformByName(string name)
    {
        Transform[] all = FindObjectsByType<Transform>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name == name)
                return all[i];
        }
        return null;
    }

    // =========================================
    // POINTER POSITION
    // =========================================

    private bool GetLocalPointerPosition(
        PointerEventData eventData,
        out Vector2 localPosition)
    {
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(
            panelsViewport,
            eventData.position,
            eventData.pressEventCamera,
            out localPosition
        );
    }

    /// <summary>
    /// Divide a largura do viewport em tres partes e identifica o terco do
    /// meio. Usa o retango do viewport (nao o pivot) para funcionar com
    /// qualquer ancoragem do Canvas.
    /// </summary>
    private bool IsInCenterThird(Vector2 localPosition)
    {
        if (panelsViewport == null)
            return false;

        Rect rect = panelsViewport.rect;
        if (rect.width <= 0f)
            return false;

        float normalized = (localPosition.x - rect.xMin) / rect.width;
        return normalized >= 1f / 3f && normalized <= 2f / 3f;
    }

    public GameObject GetCurrentPanel()
    {
        if (navigationPanels == null ||
            currentPanelIndex < 0 ||
            currentPanelIndex >= navigationPanels.Length)
            return null;

        if (navigationPanels[currentPanelIndex] == null)
            return null;

        return navigationPanels[currentPanelIndex].gameObject;
    }

    /// <summary>Indice da sala horizontal atual (usado pelo fluxo de anuncio).</summary>
    public int GetCurrentPanelIndex() => currentPanelIndex;

    /// <summary>
    /// Restaura uma sala horizontal especifica sem animacao. Usado ao voltar
    /// de um anuncio, para garantir que o jogador caia exatamente na sala em
    /// que estava quando pediu o comercial.
    /// </summary>
    public void SetCurrentPanel(GameObject panel)
    {
        if (panel == null || navigationPanels == null ||
            originalPanelPositions == null)
            return;

        RectTransform target = panel.GetComponent<RectTransform>();
        int index = Array.IndexOf(navigationPanels, target);
        if (index < 0 || index >= navigationPanels.Length)
            return;

        // Sala trancada nao e restaurada (fluxo de anuncio): mantem a atual.
        if (!IsRoomUnlockedIndex(index))
            return;

        // Cancela qualquer transicao/swipe em andamento antes de restaurar.
        if (transitionCoroutine != null)
        {
            StopCoroutine(transitionCoroutine);
            transitionCoroutine = null;
        }
        isTransitioning = false;
        isDragging = false;
        dragDirection = 0;
        currentDragX = 0f;
        dragStartedInCenter = false;

        if (index == currentPanelIndex)
        {
            if (navigationPanels[index] != null)
                navigationPanels[index].gameObject.SetActive(true);
            return;
        }

        RectTransform current = navigationPanels[currentPanelIndex];
        if (current != null)
        {
            current.anchoredPosition = originalPanelPositions[currentPanelIndex];
            current.gameObject.SetActive(false);
        }

        currentPanelIndex = index;
        NotifyRoomChanged();
        if (target != null)
        {
            target.anchoredPosition = originalPanelPositions[index];
            target.gameObject.SetActive(true);
        }

        if (edgeFadeController != null)
            edgeFadeController.HideAll();
    }

    // =========================================
    // SALAS (COMODOS) E PORTAS TRANCADAS
    // =========================================

    /// <summary>
    /// Mapeia o nome do painel ("Room (Quarto)", "Room (Cozinha)",
    /// "Room (Banheiro)") para a sala. Null quando o nome nao casa.
    /// </summary>
    public static RoomKind? RoomKindFromName(string panelName)
    {
        if (string.IsNullOrEmpty(panelName))
            return null;
        if (panelName.Contains("Cozinha"))
            return RoomKind.Cozinha;
        if (panelName.Contains("Banheiro"))
            return RoomKind.Banheiro;
        if (panelName.Contains("Quarto"))
            return RoomKind.Quarto;
        return null;
    }

    /// <summary>Ordem conhecida da MainScene quando o nome nao ajuda.</summary>
    private static RoomKind FallbackRoom(int index)
    {
        if (index == 1)
            return (RoomKind)1;
        if (index == 2)
            return (RoomKind)2;
        return RoomKind.Quarto;
    }

    private RoomKind RoomAt(int index)
    {
        if (rooms == null || index < 0 || index >= rooms.Length)
            return RoomKind.Quarto;
        return rooms[index];
    }

    /// <summary>
    /// Procura, na direcao pedida, a proxima sala destrancada (a atual
    /// sempre conta como acessivel). Retorna false quando nenhuma outra
    /// sala da direcao esta liberada — seta e arrasto ficam sem efeito.
    /// </summary>
    private bool TryGetTargetIndex(int direction, out int index)
    {
        index = currentPanelIndex;

        if (navigationPanels == null || navigationPanels.Length <= 1)
            return false;

        int candidate = currentPanelIndex;
        for (int steps = 0; steps < navigationPanels.Length - 1; steps++)
        {
            candidate += direction;
            if (candidate >= navigationPanels.Length)
                candidate = 0;
            if (candidate < 0)
                candidate = navigationPanels.Length - 1;

            if (IsRoomUnlockedIndex(candidate))
            {
                index = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>O indice aponta para uma sala destrancada?</summary>
    private bool IsRoomUnlockedIndex(int index)
    {
        if (navigationPanels == null ||
            index < 0 ||
            index >= navigationPanels.Length ||
            navigationPanels[index] == null)
            return false;

        // A sala em que o jogador esta sempre conta como acessivel.
        if (index == currentPanelIndex)
            return true;

        return FurnitureManager.Instance.IsRoomUnlocked(RoomAt(index));
    }

    /// <summary>Confirma a troca de sala para a HUD e o clique-base.</summary>
    private void NotifyRoomChanged()
    {
        RoomKind room = RoomAt(currentPanelIndex);
        if (room == currentRoom)
            return;
        currentRoom = room;
        RoomChanged?.Invoke(room);
    }

    /// <summary>
    /// LeftArrowBtt/RightArrowBtt so aparecem quando ha uma sala alem do
    /// Quarto para trocar (Cozinha/Banheiro destrancados). Com apenas o
    /// Quarto nao ha para onde navegar e os dois botoes somem.
    /// </summary>
    private void RefreshArrowVisibility()
    {
        if (navigationArrows == null)
            return;

        if (!arrowsResolved)
        {
            arrowsResolved = true;
            // As setas sao filhas diretas do HUD (navigationArrows).
            leftArrow = navigationArrows.Find("LeftArrowBtt");
            rightArrow = navigationArrows.Find("RightArrowBtt");
        }

        FurnitureManager furniture = FurnitureManager.Instance;
        bool anyRoomBeyondQuarto = furniture != null &&
            (furniture.IsRoomUnlocked(RoomKind.Cozinha) ||
             furniture.IsRoomUnlocked(RoomKind.Banheiro));

        if (leftArrow != null)
            leftArrow.gameObject.SetActive(anyRoomBeyondQuarto);
        if (rightArrow != null)
            rightArrow.gameObject.SetActive(anyRoomBeyondQuarto);
    }

    /// <summary>Devolve tudo ao lugar quando a sala da direcao esta trancada.</summary>
    private void CancelDragPreparation()
    {
        if (dragDirection != 0 &&
            dragNextIndex >= 0 &&
            dragNextIndex < navigationPanels.Length &&
            navigationPanels[dragNextIndex] != null)
        {
            RectTransform prepared = navigationPanels[dragNextIndex];
            prepared.anchoredPosition = originalPanelPositions[dragNextIndex];
            prepared.gameObject.SetActive(false);
        }

        if (navigationPanels != null &&
            currentPanelIndex >= 0 &&
            currentPanelIndex < navigationPanels.Length &&
            navigationPanels[currentPanelIndex] != null)
        {
            navigationPanels[currentPanelIndex].anchoredPosition =
                originalPanelPositions[currentPanelIndex];
        }

        if (edgeFadeController != null)
            edgeFadeController.HideAll();
    }
}
