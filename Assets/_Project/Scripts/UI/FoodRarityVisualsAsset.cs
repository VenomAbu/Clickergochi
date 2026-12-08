using UnityEngine;

/// <summary>
/// Referencias diretas de sprites usadas pelo badge de raridade dos cards de comida
/// (garante inclusao nas builds Android e WebGL sem depender de Resources/UI).
/// </summary>
[CreateAssetMenu(fileName = "FoodRarityVisuals", menuName = "Clickergochi/Food Rarity Visuals")]
public sealed class FoodRarityVisualsAsset : ScriptableObject
{
    [Tooltip("4 frames da animacao dourada (spritesheet_dourado_4_frames_1024_0..3).")]
    public Sprite[] gourmetFrames;

    [Tooltip("Sprite de brilho/estrela das particulas douradas da raridade Gourmet.")]
    public Sprite sparkleSprite;

    private static FoodRarityVisualsAsset cached;

    public static FoodRarityVisualsAsset Load()
    {
        if (cached == null)
            cached = Resources.Load<FoodRarityVisualsAsset>("FoodRarityVisuals");
        return cached;
    }
}
