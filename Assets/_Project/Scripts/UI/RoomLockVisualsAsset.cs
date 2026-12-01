using TMPro;
using UnityEngine;

/// <summary>
/// Referencias compartilhadas para o visual de bloqueio de quartos e moveis
/// (BlockIncon, fonte Matcha Style SDF, material com outline preta e material
/// preto e branco). Vive em Resources/RoomLockVisuals para garantir que todos
/// os assets entrem na build (Android/iOS) sem precisar mover sprites nem
/// editar a cena.
/// </summary>
public class RoomLockVisualsAsset : ScriptableObject
{
    public const string ResourcePath = "RoomLockVisuals";

    [Header("Icone de bloqueio")]
    public Sprite blockIcon;

    [Header("Texto de comodo bloqueado")]
    public TMP_FontAsset lockedRoomFont;
    public Material lockedRoomOutlineMaterial;

    [Header("Material preto e branco")]
    public Material grayscaleMaterial;

    private static RoomLockVisualsAsset cached;

    public static RoomLockVisualsAsset Load()
    {
        if (cached == null)
            cached = Resources.Load<RoomLockVisualsAsset>(ResourcePath);
        return cached;
    }
}
