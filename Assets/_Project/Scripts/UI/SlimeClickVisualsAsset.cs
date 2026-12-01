using TMPro;
using UnityEngine;

/// <summary>
/// Referencias compartilhadas para os feels de clique no slime (SlashIcon,
/// WhiteCircle e fonte Matcha Style SDF). Vive em Resources/SlimeClickVisuals
/// para garantir inclusao automatica em builds Android/iOS sem editar a cena.
/// </summary>
public class SlimeClickVisualsAsset : ScriptableObject
{
    public const string ResourcePath = "SlimeClickVisuals";

    public Sprite slashIcon;
    public Sprite whiteCircle;
    public TMP_FontAsset font;

    private static SlimeClickVisualsAsset cached;

    public static SlimeClickVisualsAsset Load()
    {
        if (cached == null)
            cached = Resources.Load<SlimeClickVisualsAsset>(ResourcePath);
        return cached;
    }
}
