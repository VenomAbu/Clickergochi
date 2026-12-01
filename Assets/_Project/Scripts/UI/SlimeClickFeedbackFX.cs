using System;
using System.Collections;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Feels visuais ao clicar no slime para ganhar gosma:
/// 1) SlashIcon cortando no meio do slime com angulo variado;
/// 2) Particulas de circulo (WhiteCircle) nas variacoes de cor do slime ativo
///    (verde, azul ou magenta) com tamanhos variados;
/// 3) Texto flutuante (Matcha Style SDF) com a quantidade de gosma ganha,
///    oscilando suavemente no ar e perdendo opacidade — branco no clique
///    normal e amarelo em acerto critico.
/// </summary>
public class SlimeClickFeedbackFX : MonoBehaviour
{
    private enum SlimeColorTheme
    {
        Green,
        Blue,
        Magenta
    }

    [Header("Slash")]
    [SerializeField] private Vector2 slashBaseSize = new Vector2(460f, 197f);
    [SerializeField, Min(0.05f)] private float slashDuration = 0.18f;

    [Header("Particulas (WhiteCircle)")]
    [SerializeField, Min(1)] private int particleCount = 9;
    [SerializeField, Min(1)] private int critParticleCount = 14;
    [SerializeField, Min(10f)] private float particleSpeedMin = 240f;
    [SerializeField, Min(10f)] private float particleSpeedMax = 560f;
    [SerializeField] private float particleGravity = -980f;
    [SerializeField, Min(0.1f)] private float particleLifeMin = 0.42f;
    [SerializeField, Min(0.1f)] private float particleLifeMax = 0.64f;

    [Header("Texto flutuante")]
    [SerializeField, Min(10f)] private float normalFontSize = 56f;
    [SerializeField, Min(10f)] private float critFontSize = 74f;
    [SerializeField] private Color normalTextColor = Color.white;
    [SerializeField] private Color critTextColor = new Color(1f, 0.90f, 0.12f, 1f);
    [SerializeField, Min(0.2f)] private float floatDuration = 0.85f;
    [SerializeField, Min(20f)] private float floatRiseDistance = 215f;
    [SerializeField, Min(0f)] private float floatSwayAmplitude = 24f;

    // Paletas de variacao por cor de slime (verde, azul, magenta).
    private static readonly Color[] GreenPalette =
    {
        new Color(0.28f, 0.92f, 0.32f, 1f),
        new Color(0.56f, 1.00f, 0.42f, 1f),
        new Color(0.14f, 0.72f, 0.24f, 1f),
        new Color(0.42f, 0.98f, 0.64f, 1f)
    };

    private static readonly Color[] BluePalette =
    {
        new Color(0.20f, 0.68f, 1.00f, 1f),
        new Color(0.46f, 0.86f, 1.00f, 1f),
        new Color(0.12f, 0.44f, 0.88f, 1f),
        new Color(0.32f, 0.94f, 0.96f, 1f)
    };

    private static readonly Color[] MagentaPalette =
    {
        new Color(0.95f, 0.22f, 0.72f, 1f),
        new Color(1.00f, 0.48f, 0.84f, 1f),
        new Color(0.72f, 0.14f, 0.68f, 1f),
        new Color(1.00f, 0.34f, 0.56f, 1f)
    };

    private RectTransform effectLayer;
    private RectTransform slimeCenterRef;
    private Transform slimeRootRef;
    private bool flipNextSlash;

    public void Configure(RectTransform slimeCenter, Transform slimeRoot)
    {
        slimeCenterRef = slimeCenter;
        slimeRootRef = slimeRoot;
    }

    public void Play(float gain, bool isCritical)
    {
        if (!isActiveAndEnabled)
            return;

        SlimeClickVisualsAsset visuals = SlimeClickVisualsAsset.Load();
        RectTransform layer = EnsureEffectLayer();
        if (layer == null)
            return;

        Vector2 center = ResolveSlimeCenter(layer);

        if (visuals != null && visuals.slashIcon != null)
            SpawnSlash(layer, center, visuals.slashIcon, isCritical);

        if (visuals != null && visuals.whiteCircle != null)
            SpawnParticles(layer, center, visuals.whiteCircle, isCritical);

        if (gain > 0f)
            SpawnFloatingText(layer, center, gain, isCritical, visuals != null ? visuals.font : null);
    }

    private void OnDisable()
    {
        ClearEffects();
    }

    // =========================================
    // 1. SLASH ICON NO MEIO DO SLIME
    // =========================================

    private void SpawnSlash(
        RectTransform layer,
        Vector2 center,
        Sprite slashSprite,
        bool isCritical)
    {
        var go = new GameObject("SlimeSlashFX",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(layer, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);

        Vector2 offset = UnityEngine.Random.insideUnitCircle * 18f;
        Vector2 startCenter = center + offset;

        float sizeMult = isCritical ? 1.24f : UnityEngine.Random.Range(0.92f, 1.08f);
        rt.sizeDelta = slashBaseSize * sizeMult;

        // Alterna a direcao de corte entre cliques seguidos para dar sensacao
        // de golpes cruzando o centro do slime.
        flipNextSlash = !flipNextSlash;
        float flipX = flipNextSlash ? 1f : -1f;
        float angleDeg = UnityEngine.Random.Range(-32f, 32f);
        rt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
        rt.anchoredPosition = startCenter;

        Image img = go.GetComponent<Image>();
        img.sprite = slashSprite;
        img.preserveAspect = true;
        img.raycastTarget = false;
        img.color = isCritical
            ? new Color(1f, 0.94f, 0.45f, 1f)
            : new Color(1f, 1f, 1f, 0.95f);

        float rad = angleDeg * Mathf.Deg2Rad;
        Vector2 cutDir = new Vector2(Mathf.Cos(rad) * flipX, Mathf.Sin(rad) * flipX);

        StartCoroutine(SlashRoutine(rt, img, startCenter, cutDir, flipX,
            isCritical ? slashDuration * 1.2f : slashDuration));
    }

    private IEnumerator SlashRoutine(
        RectTransform rt,
        Image img,
        Vector2 center,
        Vector2 cutDir,
        float flipX,
        float duration)
    {
        Color baseColor = img.color;
        float time = 0f;

        while (time < duration && rt != null)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            time += dt;
            float k = Mathf.Clamp01(time / duration);

            // Desliza levemente atravessando o centro como um corte rapido.
            float slide = Mathf.Lerp(-36f, 44f, 1f - (1f - k) * (1f - k));
            rt.anchoredPosition = center + cutDir * slide;

            float scaleX = Mathf.Lerp(0.35f, 1.15f, Mathf.Sin(k * Mathf.PI * 0.5f));
            float scaleY = k < 0.35f
                ? Mathf.Lerp(0.55f, 1.05f, k / 0.35f)
                : Mathf.Lerp(1.05f, 0.12f, (k - 0.35f) / 0.65f);
            rt.localScale = new Vector3(flipX * scaleX, scaleY, 1f);

            float alpha = k < 0.25f ? 1f : 1f - (k - 0.25f) / 0.75f;
            img.color = new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * alpha);

            yield return null;
        }

        if (rt != null)
            Destroy(rt.gameObject);
    }

    // =========================================
    // 2. PARTICULAS WHITECIRCLE DA COR DO SLIME
    // =========================================

    private void SpawnParticles(
        RectTransform layer,
        Vector2 center,
        Sprite circleSprite,
        bool isCritical)
    {
        SlimeColorTheme theme = ResolveSlimeColorTheme();
        Color[] palette = PaletteFor(theme);
        int count = isCritical ? critParticleCount : particleCount;

        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("SlimeDropParticle",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(layer, false);

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = center + UnityEngine.Random.insideUnitCircle * 55f;

            // Mistura tamanhos pequenos, medios e gotas maiores para variedade.
            float roll = UnityEngine.Random.value;
            float size = roll < 0.45f
                ? UnityEngine.Random.Range(16f, 30f)
                : roll < 0.82f
                    ? UnityEngine.Random.Range(32f, 52f)
                    : UnityEngine.Random.Range(54f, 76f);
            if (isCritical)
                size *= 1.15f;
            rt.sizeDelta = new Vector2(size, size);

            Image img = go.GetComponent<Image>();
            img.sprite = circleSprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.color = PickVariedColor(palette);

            // Direcao radial com leve impulso para cima (respingo de gosma).
            float angle = Mathf.PI * 2f * i / count + UnityEngine.Random.Range(-0.35f, 0.35f);
            float speed = UnityEngine.Random.Range(particleSpeedMin, particleSpeedMax)
                * (isCritical ? 1.2f : 1f);
            Vector2 velocity = new Vector2(
                Mathf.Cos(angle) * speed,
                Mathf.Sin(angle) * speed + UnityEngine.Random.Range(90f, 210f));

            float life = UnityEngine.Random.Range(particleLifeMin, particleLifeMax);
            StartCoroutine(ParticleRoutine(rt, img, velocity, life));
        }
    }

    private IEnumerator ParticleRoutine(
        RectTransform rt,
        Image img,
        Vector2 velocity,
        float life)
    {
        Color startColor = img.color;
        float time = 0f;

        while (time < life && rt != null)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            time += dt;
            float k = Mathf.Clamp01(time / life);

            velocity.y += particleGravity * dt;
            rt.anchoredPosition += velocity * dt;

            float scale = 1f + 0.2f * Mathf.Sin(k * Mathf.PI) - 0.65f * k;
            rt.localScale = Vector3.one * Mathf.Max(0.15f, scale);

            float alpha = k < 0.4f ? 1f : 1f - (k - 0.4f) / 0.6f;
            img.color = new Color(startColor.r, startColor.g, startColor.b, startColor.a * alpha);

            yield return null;
        }

        if (rt != null)
            Destroy(rt.gameObject);
    }

    private SlimeColorTheme ResolveSlimeColorTheme()
    {
        // 1. Checa qual modelo 3D de slime esta ativo sob Slimes3D.
        Transform root = slimeRootRef;
        if (root == null && MainHUDUGUIController.Instance != null)
            root = MainHUDUGUIController.Instance.slimeRoot;

        if (root != null)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (!child.gameObject.activeInHierarchy)
                    continue;
                if (TryThemeFromName(child.name, out SlimeColorTheme theme))
                    return theme;
            }
        }

        // 2. Fallback pelo id da skin equipada no save.
        SaveData save = SaveManager.Instance != null
            ? SaveManager.Instance.GetSaveData()
            : null;
        if (save != null && TryThemeFromName(save.slimeSkinId, out SlimeColorTheme savedTheme))
            return savedTheme;

        return SlimeColorTheme.Blue;
    }

    private static bool TryThemeFromName(string value, out SlimeColorTheme theme)
    {
        theme = SlimeColorTheme.Blue;
        if (string.IsNullOrEmpty(value))
            return false;

        if (value.IndexOf("green", StringComparison.OrdinalIgnoreCase) >= 0 ||
            value.IndexOf("verde", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            theme = SlimeColorTheme.Green;
            return true;
        }

        if (value.IndexOf("magenta", StringComparison.OrdinalIgnoreCase) >= 0 ||
            value.IndexOf("pink", StringComparison.OrdinalIgnoreCase) >= 0 ||
            value.IndexOf("rosa", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            theme = SlimeColorTheme.Magenta;
            return true;
        }

        if (value.IndexOf("blue", StringComparison.OrdinalIgnoreCase) >= 0 ||
            value.IndexOf("azul", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            theme = SlimeColorTheme.Blue;
            return true;
        }

        return false;
    }

    private static Color[] PaletteFor(SlimeColorTheme theme)
    {
        switch (theme)
        {
            case SlimeColorTheme.Green: return GreenPalette;
            case SlimeColorTheme.Magenta: return MagentaPalette;
            default: return BluePalette;
        }
    }

    private static Color PickVariedColor(Color[] palette)
    {
        Color chosen = palette[UnityEngine.Random.Range(0, palette.Length)];
        Color.RGBToHSV(chosen, out float h, out float s, out float v);
        h = Mathf.Repeat(h + UnityEngine.Random.Range(-0.025f, 0.025f), 1f);
        s = Mathf.Clamp01(s + UnityEngine.Random.Range(-0.08f, 0.08f));
        v = Mathf.Clamp01(v + UnityEngine.Random.Range(-0.08f, 0.08f));
        return Color.HSVToRGB(h, s, v);
    }

    // =========================================
    // 3. TEXTO FLUTUANTE DE GANHO (+GOSMA)
    // =========================================

    private void SpawnFloatingText(
        RectTransform layer,
        Vector2 center,
        float gain,
        bool isCritical,
        TMP_FontAsset font)
    {
        var go = new GameObject("GooGainTextFX",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(layer, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(360f, 110f);

        Vector2 startPos = center + new Vector2(
            UnityEngine.Random.Range(-75f, 75f),
            UnityEngine.Random.Range(65f, 130f));
        rt.anchoredPosition = startPos;

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null)
            tmp.font = font;
        tmp.text = $"+{FormatGain(gain)}";
        tmp.fontSize = isCritical ? critFontSize : normalFontSize;
        tmp.color = isCritical ? critTextColor : normalTextColor;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;

        Shadow shadow = go.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
        shadow.effectDistance = new Vector2(2.5f, -2.5f);

        float duration = isCritical ? floatDuration * 1.15f : floatDuration;
        float rise = isCritical ? floatRiseDistance * 1.15f : floatRiseDistance;
        float swayAmp = UnityEngine.Random.Range(floatSwayAmplitude * 0.7f, floatSwayAmplitude * 1.3f);
        float swayFreq = UnityEngine.Random.Range(4.5f, 7.5f);
        float swayPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        float driftX = UnityEngine.Random.Range(-35f, 35f);

        StartCoroutine(FloatingTextRoutine(
            rt, tmp, startPos, duration, rise, driftX, swayAmp, swayFreq, swayPhase, isCritical));
    }

    private IEnumerator FloatingTextRoutine(
        RectTransform rt,
        TMP_Text tmp,
        Vector2 startPos,
        float duration,
        float rise,
        float driftX,
        float swayAmp,
        float swayFreq,
        float swayPhase,
        bool isCritical)
    {
        Color baseColor = tmp.color;
        float time = 0f;

        while (time < duration && rt != null)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            time += dt;
            float k = Mathf.Clamp01(time / duration);

            // Sobe com desaceleracao suave e balanca no ar.
            float easeOut = 1f - (1f - k) * (1f - k);
            float sway = Mathf.Sin(time * swayFreq + swayPhase) * swayAmp * (1f - 0.35f * k);
            rt.anchoredPosition = new Vector2(
                startPos.x + driftX * k + sway,
                startPos.y + rise * easeOut);

            float tilt = Mathf.Cos(time * swayFreq + swayPhase) * 6f * (1f - k);
            rt.localRotation = Quaternion.Euler(0f, 0f, tilt);

            // Pop inicial mais forte no critico.
            float peakScale = isCritical ? 1.32f : 1.14f;
            float settleScale = isCritical ? 1.05f : 0.96f;
            float scale = k < 0.16f
                ? Mathf.Lerp(0.65f, peakScale, k / 0.16f)
                : Mathf.Lerp(peakScale, settleScale, (k - 0.16f) / 0.84f);
            rt.localScale = Vector3.one * scale;

            // Perde opacidade gradualmente na segunda metade ate sumir.
            float alpha = k < 0.42f
                ? 1f
                : 1f - (k - 0.42f) / 0.58f;
            tmp.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);

            yield return null;
        }

        if (rt != null)
            Destroy(rt.gameObject);
    }

    private static string FormatGain(float gain)
    {
        if (gain < 1000f)
        {
            float rounded = Mathf.Round(gain);
            return Mathf.Abs(gain - rounded) < 0.05f
                ? ((long)rounded).ToString()
                : gain.ToString("0.#", CultureInfo.InvariantCulture);
        }

        return FurnitureShopUI.FormatCompact(gain);
    }

    // =========================================
    // LAYER E COORDENADAS
    // =========================================

    private RectTransform EnsureEffectLayer()
    {
        if (effectLayer == null)
        {
            var go = new GameObject("SlimeClickEffects", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            effectLayer = go.GetComponent<RectTransform>();
            effectLayer.anchorMin = Vector2.zero;
            effectLayer.anchorMax = Vector2.one;
            effectLayer.offsetMin = Vector2.zero;
            effectLayer.offsetMax = Vector2.zero;
        }

        effectLayer.SetAsLastSibling();
        return effectLayer;
    }

    private Vector2 ResolveSlimeCenter(RectTransform layer)
    {
        if (slimeCenterRef != null)
        {
            Vector3 world = slimeCenterRef.TransformPoint(slimeCenterRef.rect.center);
            Vector3 local = layer.InverseTransformPoint(world);
            return new Vector2(local.x, local.y);
        }

        return Vector2.zero;
    }

    private void ClearEffects()
    {
        if (effectLayer == null)
            return;

        for (int i = effectLayer.childCount - 1; i >= 0; i--)
            Destroy(effectLayer.GetChild(i).gameObject);
    }
}
