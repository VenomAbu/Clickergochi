using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Tela de carregamento exibida na abertura do jogo.
///
/// O objeto fica direto no Canvas da MainScene (assim a arte e a barra podem
/// ser ajustadas visualmente no Editor). Ao iniciar a cena, ele cobre a
/// interface, enche a barra por <see cref="fillDuration"/> segundos, some com
/// um fade curto e libera o jogo. Os tempos usam tempo nao escalonado, entao
/// a tela continua funcionando mesmo se o jogo pausar.
///
/// Responsividade: herda o CanvasScaler 1080x1920 do Canvas principal. A arte
/// de fundo usa AspectRatioFitter em EnvelopeParent, ou seja, cresce pelo eixo
/// que falta (na tela 9:16, pela altura) e corta as sobras nas laterais, sem
/// distorcer a imagem.
///
/// Audio: a musica e os SFX do jogo ficam bloqueados no GameAudioManager
/// enquanto esta tela existe. Ao abrir, toca apenas o SFX OpenScreen; quando o
/// fade termina, o audio de gameplay e liberado.
/// </summary>
[DefaultExecutionOrder(-900)]
[DisallowMultipleComponent]
public sealed class LoadingScreenController : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private Image progressFill;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("Tempos")]
    [Tooltip("Tempo enchendo a barra, em segundos.")]
    [SerializeField, Min(0f)] private float fillDuration = 2f;
    [Tooltip("Pausa com a barra cheia antes do fade.")]
    [SerializeField, Min(0f)] private float holdAtFull = 0.08f;
    [Tooltip("Duracao do fade final.")]
    [SerializeField, Min(0f)] private float fadeDuration = 0.2f;

    [Header("Texto e som")]
    [SerializeField] private string loadingText = "Carregando...";
    [Tooltip("Toca o SFX OpenScreen quando a tela de carregamento aparece.")]
    [SerializeField] private bool playOpenScreenSound = true;
    [Tooltip("Atraso antes de tocar o SFX OpenScreen, em segundos.")]
    [SerializeField, Min(0f)] private float openScreenSoundDelay = 0.8f;

    private bool _finished;

    private void Awake()
    {
        if (progressFill == null)
            progressFill = FindProgressFill();
        if (statusText == null)
            statusText = GetComponentInChildren<TMP_Text>(true);
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();

        if (progressFill != null)
            progressFill.fillAmount = 0f;

        if (statusText != null && !string.IsNullOrEmpty(loadingText))
            statusText.text = loadingText;

        // Bloqueia cliques/toques no jogo por tras enquanto a tela estiver ativa.
        canvasGroup.alpha = 1f;
        canvasGroup.interactable = true;
        canvasGroup.blocksRaycasts = true;

        // Popups podem se abrir por tras e virar o ultimo irmao do Canvas;
        // garante que a tela continue na frente.
        EnsureOnTop();
    }

    private void Start()
    {
        StartCoroutine(PlayRoutine());

        if (playOpenScreenSound)
            StartCoroutine(PlayOpenScreenSoundRoutine());
    }

    private void LateUpdate()
    {
        // Mantem a tela acima de qualquer painel/popup criado durante o load.
        EnsureOnTop();
    }

    private void EnsureOnTop()
    {
        Transform parent = transform.parent;
        if (parent == null)
            return;

        if (transform.GetSiblingIndex() != parent.childCount - 1)
            transform.SetAsLastSibling();
    }

    private IEnumerator PlayRoutine()
    {
        float elapsed = 0f;
        while (elapsed < fillDuration)
        {
            // Limita o passo para um travamento de frame nao encurtar a tela.
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float progress = fillDuration > 0f
                ? Mathf.Clamp01(elapsed / fillDuration)
                : 1f;
            SetProgress(progress);
            yield return null;
        }

        SetProgress(1f);

        if (holdAtFull > 0f)
            yield return new WaitForSecondsRealtime(holdAtFull);

        if (fadeDuration > 0f)
        {
            float faded = 0f;
            while (faded < fadeDuration)
            {
                faded += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                canvasGroup.alpha = 1f - Mathf.Clamp01(faded / fadeDuration);
                yield return null;
            }
        }

        _finished = true;
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;

        // A tela ja sumiu: libera musica e SFX do jogo.
        GameAudioManager.Instance?.BeginGameplayAudio();
        Destroy(gameObject);
    }

    private IEnumerator PlayOpenScreenSoundRoutine()
    {
        // Pequeno atraso para o SFX nao competir com o primeiro frame da tela.
        if (openScreenSoundDelay > 0f)
            yield return new WaitForSecondsRealtime(openScreenSoundDelay);

        // A tela pode ter sido destruida/desativada antes do atraso terminar.
        if (this == null || !isActiveAndEnabled)
            yield break;

        GameAudioManager.Instance?.PlayOpenScreen();
    }

    private void OnDisable()
    {
        // Se a tela for desativada manualmente antes do fim, libera o audio.
        if (!_finished)
            GameAudioManager.Instance?.BeginGameplayAudio();
    }

    private void OnDestroy()
    {
        // Seguranca: se a tela for removida antes do fim, nao deixa o jogo mudo.
        if (!_finished)
            GameAudioManager.Instance?.BeginGameplayAudio();
    }

    private void SetProgress(float value)
    {
        if (progressFill != null)
            progressFill.fillAmount = Mathf.Clamp01(value);
    }

    private Image FindProgressFill()
    {
        Transform fill = transform.Find("LoadingBar/Fill");
        return fill != null ? fill.GetComponent<Image>() : null;
    }
}
