using UnityEngine;

/// <summary>
/// Fornece o material compartilhado de preto e branco (grayscale) para imagens
/// UGUI (quartos e moveis bloqueados). Carrega o asset em Resources para que o
/// shader nunca seja removido em builds Android/iOS, com fallback por Shader.Find.
/// </summary>
public static class UIGrayscaleMaterial
{
    private const string ResourcePath = "Materials/UIGrayscale";
    private const string ShaderName = "Clickergochi/UIGrayscale";

    private static Material cached;

    public static Material Get()
    {
        if (cached != null)
            return cached;

        cached = Resources.Load<Material>(ResourcePath);
        if (cached != null)
            return cached;

        Shader shader = Shader.Find(ShaderName);
        if (shader == null)
        {
            Debug.LogWarning($"[UIGrayscaleMaterial] Shader '{ShaderName}' nao encontrado.");
            return null;
        }

        cached = new Material(shader) { name = "UIGrayscale (Runtime)" };
        return cached;
    }
}
