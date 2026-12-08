using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Feedback visual de compra reaproveitado pelos cards de comodo e pelo
/// popup de movel: o card pisca em verde (duas pulsacoes) e saem particulas
/// de gosma verde a partir do botao, exatamente como na loja de comida.
///
/// Nao depende de prefab: a camada de particulas e criada em runtime sob o
/// painel dono, entao nada precisa ser alterado na cena.
/// </summary>
public class PurchaseFeedbackFX : MonoBehaviour
{
    [Header("Piscada do card")]
    [Tooltip("Cor do piscao no Image do card quando a compra e concluida.")]
    [SerializeField] private Color flashColor = new Color(0.35f, 1f, 0.4f, 1f);
    [SerializeField, Min(0.05f)] private float flashDuration = 0.35f;

    [Header("Particulas de gosma")]
    [Tooltip("Tint das particulas: gosma verde. O sprite vem do SlimeIcon do botao.")]
    [SerializeField] private Color particleColor = new Color(0.25f, 1f, 0.35f, 1f);
    [SerializeField, Min(1)] private int particleCount = 10;
    [SerializeField, Min(2f)] private float particleMinSize = 20f;
    [SerializeField, Min(2f)] private float particleMaxSize = 56f;
    [SerializeField, Min(1f)] private float particleSpeed = 260f;
    [SerializeField, Min(0.1f)] private float particleLife = 0.55f;

    private sealed class ActiveFlash
    {
        public Coroutine Routine;
        public Color DefaultColor;
    }

    private RectTransform particleLayer;
    private readonly Dictionary<Image, ActiveFlash> activeFlashes = new();

    /// <summary>
    /// Pisca o Image informado (card) e solta particulas verdes na origem.
    /// Cada card mantém sua própria rotina: clicar em outro card antes do
    /// piscao terminar nunca deixa o primeiro preso em verde.
    /// </summary>
    public void Play(Image cardImage, Color defaultColor, Transform source)
    {
        // Painel fechado/inativo nao tem como rodar corrotina; evita erro no console.
        if (!isActiveAndEnabled)
            return;

        if (cardImage != null)
        {
            if (activeFlashes.TryGetValue(cardImage, out ActiveFlash existing) &&
                existing.Routine != null)
            {
                StopCoroutine(existing.Routine);
            }

            var flash = new ActiveFlash { DefaultColor = defaultColor };
            activeFlashes[cardImage] = flash;
            flash.Routine = StartCoroutine(FlashRoutine(cardImage, defaultColor));
        }

        SpawnParticles(source);
    }

    /// <summary>
    /// Solta somente as particulas de gosma na origem, sem piscar nenhum
    /// Image. Usado pelo popup de movel, que nao tem card para piscar.
    /// </summary>
    public void PlayParticles(Transform source)
    {
        SpawnParticles(source);
    }

    /// <summary>Devolve todos os cards a cor original (fechar/abrir painel no meio do efeito).</summary>
    public void RestoreCardColor()
    {
        foreach (KeyValuePair<Image, ActiveFlash> entry in activeFlashes)
        {
            if (entry.Value.Routine != null)
                StopCoroutine(entry.Value.Routine);

            if (entry.Key != null)
                entry.Key.color = entry.Value.DefaultColor;
        }

        activeFlashes.Clear();
    }

    private void OnDisable()
    {
        RestoreCardColor();
        ClearParticles();
    }

    // =========================================
    // PISCADA
    // =========================================

    private IEnumerator FlashRoutine(Image image, Color original)
    {
        float time = 0f;

        while (image != null && time < flashDuration)
        {
            // Limita o passo para um travamento do Editor/frame nao encurtar o efeito.
            time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            // Duas pulsacoes verdes antes de voltar a cor original.
            float k = Mathf.PingPong(
                Mathf.Clamp01(time / flashDuration) * 2f, 1f);
            image.color = Color.Lerp(original, flashColor, k);
            yield return null;
        }

        if (image != null)
        {
            image.color = original;
            activeFlashes.Remove(image);
        }
    }

    // =========================================
    // PARTICULAS
    // =========================================

    private void SpawnParticles(Transform source)
    {
        // Sem o componente ativo o StartCoroutine falha ("game object is
        // inactive") e as particulas ficariam presas na cena.
        if (!isActiveAndEnabled || source == null)
            return;

        Sprite sprite = ResolveSlimeSprite(source);
        if (sprite == null)
            return;

        RectTransform layer = EnsureParticleLayer();
        if (layer == null)
            return;

        Vector2 origin = Vector2.zero;
        if (source is RectTransform sourceRect)
        {
            Vector3 world = sourceRect.TransformPoint(sourceRect.rect.center);
            Vector3 local = layer.InverseTransformPoint(world);
            origin = new Vector2(local.x, local.y);
        }

        float minSize = Mathf.Min(particleMinSize, particleMaxSize);
        float maxSize = Mathf.Max(particleMinSize, particleMaxSize);

        for (int i = 0; i < particleCount; i++)
        {
            GameObject go = new GameObject("GosmaPurchaseParticle",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(layer, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = origin + UnityEngine.Random.insideUnitCircle * 18f;

            float size = UnityEngine.Random.Range(minSize, maxSize);
            rect.sizeDelta = new Vector2(size, size);
            rect.localRotation = Quaternion.Euler(
                0f, 0f, UnityEngine.Random.Range(-180f, 180f));

            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = particleColor;
            image.preserveAspect = true;
            image.raycastTarget = false;

            float angle = Mathf.PI * 2f * i / particleCount
                + UnityEngine.Random.Range(-0.35f, 0.35f);
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float spin = UnityEngine.Random.Range(-540f, 540f);

            StartCoroutine(ParticleRoutine(rect, direction, spin));
        }
    }

    private IEnumerator ParticleRoutine(
        RectTransform rect, Vector2 direction, float spin)
    {
        if (rect == null)
            yield break;

        Image image = rect.GetComponent<Image>();
        Color start = image.color;
        float speed = particleSpeed * UnityEngine.Random.Range(0.7f, 1.3f);
        float time = 0f;

        while (time < particleLife && rect != null)
        {
            // Mesmo limite do flash: um frame longo nao pode matar as particulas.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            time += dt;
            float k = Mathf.Clamp01(time / particleLife);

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

    private RectTransform EnsureParticleLayer()
    {
        if (particleLayer == null)
        {
            GameObject layer = new GameObject("PurchaseParticles",
                typeof(RectTransform));
            layer.transform.SetParent(transform, false);
            particleLayer = layer.GetComponent<RectTransform>();
            particleLayer.anchorMin = Vector2.zero;
            particleLayer.anchorMax = Vector2.one;
            particleLayer.offsetMin = Vector2.zero;
            particleLayer.offsetMax = Vector2.zero;
        }

        particleLayer.SetAsLastSibling();
        return particleLayer;
    }

    private void ClearParticles()
    {
        if (particleLayer == null)
            return;

        for (int i = particleLayer.childCount - 1; i >= 0; i--)
            Destroy(particleLayer.GetChild(i).gameObject);
    }

    /// <summary>
    /// Procura o sprite do GosmaIcon (SlimeIcon) no botao de compra. A busca
    /// no painel inteiro e apenas um fallback caso o botao nao tenha o icone.
    /// </summary>
    private Sprite ResolveSlimeSprite(Transform source)
    {
        Sprite sprite = FindSlimeSprite(source);
        if (sprite == null)
            sprite = FindSlimeSprite(transform);
        return sprite;
    }

    private static Sprite FindSlimeSprite(Transform root)
    {
        if (root == null)
            return null;

        foreach (Image image in root.GetComponentsInChildren<Image>(true))
        {
            if (image.sprite == null)
                continue;
            if (image.sprite.name.IndexOf("SlimeIcon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                image.sprite.name.IndexOf("GosmaIcon", StringComparison.OrdinalIgnoreCase) >= 0)
                return image.sprite;
        }

        return null;
    }
}
