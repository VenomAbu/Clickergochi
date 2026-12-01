using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Encaminha o pointer-down na slime para o MainHUDUGUIController e aplica
/// squash &amp; stretch na imagem da slime. Anexado em runtime pelo HUD: prefere o
/// botao invisivel ClickButton (area menor que a imagem da slime); sem botao
/// no painel, cai para o RawImage.
///
/// Conta na pressao (PointerDown), nao no soltar: em rajada rapida o UP
/// podia colapsar cliques. Toque (Android) vem como Left e conta normal.
/// </summary>
public class SlimeClickRelay : MonoBehaviour, IPointerDownHandler
{
    [Tooltip("Objeto que recebe o squash & stretch (a imagem da slime). " +
             "Vazio = este objeto.")]
    public Transform popTarget;

    [Header("Squash & Stretch")]
    [SerializeField, Min(0.05f)] private float squashDuration = 0.24f;
    [SerializeField, Range(0f, 0.5f)] private float squashStrengthX = 0.18f;
    [SerializeField, Range(0f, 0.5f)] private float squashStrengthY = 0.20f;

    private MainHUDUGUIController _hud;
    private float _burstTimer = -1f;
    private float _activeMultiplier = 1f;
    private Vector3 _baseScale = Vector3.one;
    private bool _baseCaptured;

    public void Init(MainHUDUGUIController hud) => _hud = hud;

    private Transform Pop => popTarget != null ? popTarget : transform;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left)
            return;

        if (!_baseCaptured)
        {
            _baseScale = Pop.localScale;
            _baseCaptured = true;
        }

        _hud?.OnSlimePointerDown();

        bool wasCritical = SlimeManager.Instance != null &&
            SlimeManager.Instance.LastClickWasCritical;
        _activeMultiplier = wasCritical ? 1.25f : 1f;
        _burstTimer = 0f;
    }

    private void OnDisable()
    {
        if (_baseCaptured && Pop != null)
            Pop.localScale = _baseScale;
        _burstTimer = -1f;
    }

    private void Update()
    {
        if (_burstTimer < 0f)
            return;

        Transform pop = Pop;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        _burstTimer += dt / Mathf.Max(0.05f, squashDuration);

        if (_burstTimer >= 1f)
        {
            _burstTimer = -1f;
            pop.localScale = _baseScale;
            return;
        }

        // Fase 1: squash (mais largo e achatado); fase 2: stretch no rebote
        // (mais alto e estreito); fase 3: acomoda suavemente na escala base.
        float sx = squashStrengthX * _activeMultiplier;
        float sy = squashStrengthY * _activeMultiplier;

        float scaleX;
        float scaleY;
        if (_burstTimer < 0.32f)
        {
            float t = Mathf.SmoothStep(0f, 1f, _burstTimer / 0.32f);
            scaleX = Mathf.Lerp(1f, 1f + sx, t);
            scaleY = Mathf.Lerp(1f, 1f - sy, t);
        }
        else if (_burstTimer < 0.68f)
        {
            float t = Mathf.SmoothStep(0f, 1f, (_burstTimer - 0.32f) / 0.36f);
            scaleX = Mathf.Lerp(1f + sx, 1f - sx * 0.45f, t);
            scaleY = Mathf.Lerp(1f - sy, 1f + sy * 0.55f, t);
        }
        else
        {
            float t = Mathf.SmoothStep(0f, 1f, (_burstTimer - 0.68f) / 0.32f);
            scaleX = Mathf.Lerp(1f - sx * 0.45f, 1f, t);
            scaleY = Mathf.Lerp(1f + sy * 0.55f, 1f, t);
        }

        pop.localScale = new Vector3(
            _baseScale.x * scaleX,
            _baseScale.y * scaleY,
            _baseScale.z);
    }
}
