using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Ferramentas de Editor para levar o balanceamento exportado pelo site do GD
/// direto para a build Android/iOS (Assets/_Project/Resources/Balance/balance.json).
/// </summary>
public static class BalanceJsonImporterMenu
{
    private const string TargetAssetPath = "Assets/_Project/Resources/Balance/balance.json";

    [MenuItem("Tools/Clickergochi/Importar Balanceamento (JSON) para Android")]
    public static void ImportBalanceJson()
    {
        string sourcePath = EditorUtility.OpenFilePanel(
            "Selecionar balance.json exportado pelo site",
            "",
            "json");

        if (string.IsNullOrEmpty(sourcePath))
            return;

        try
        {
            string json = File.ReadAllText(sourcePath);
            GameBalanceConfig parsed = JsonUtility.FromJson<GameBalanceConfig>(json);
            if (parsed == null)
            {
                EditorUtility.DisplayDialog(
                    "Erro ao importar",
                    "O arquivo JSON selecionado não é um GameBalanceConfig válido.",
                    "OK");
                return;
            }

            string dir = Path.GetDirectoryName(TargetAssetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(TargetAssetPath, json);
            AssetDatabase.ImportAsset(TargetAssetPath);
            AssetDatabase.Refresh();

            EditorUtility.DisplayDialog(
                "Balanceamento importado!",
                $"Salvo em {TargetAssetPath}.\n\n" +
                $"Próximas builds Android/iOS e o Play Mode vão carregar automaticamente " +
                $"este balanceamento ({parsed.rooms.Count} cômodos, {parsed.furniture.Count} móveis, " +
                $"{parsed.foods.Count} comidas, {parsed.stickers.Count} stickers).",
                "OK");
        }
        catch (Exception ex)
        {
            EditorUtility.DisplayDialog(
                "Erro ao importar",
                $"Falha ao ler/validar o JSON:\n{ex.Message}",
                "OK");
        }
    }

    [MenuItem("Tools/Clickergochi/Exportar Balanceamento Atual (JSON)")]
    public static void ExportCurrentBalanceJson()
    {
        string savePath = EditorUtility.SaveFilePanel(
            "Exportar balanceamento atual",
            "",
            "balance.json",
            "json");

        if (string.IsNullOrEmpty(savePath))
            return;

        string json = GameBalanceRuntime.ExportJson(true);
        File.WriteAllText(savePath, json);
        EditorUtility.DisplayDialog(
            "Balanceamento exportado!",
            $"Arquivo salvo em:\n{savePath}",
            "OK");
    }

    [MenuItem("Tools/Clickergochi/Remover Override de Balanceamento (Voltar ao Padrão)")]
    public static void RemoveImportedBalance()
    {
        if (!File.Exists(TargetAssetPath))
        {
            EditorUtility.DisplayDialog(
                "Sem override ativo",
                "Não há nenhum balance.json importado em Resources/Balance.",
                "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog(
            "Remover balance.json?",
            "Isso remove o arquivo Resources/Balance/balance.json e volta a usar os valores padrão dos assets.",
            "Remover",
            "Cancelar"))
            return;

        AssetDatabase.DeleteAsset(TargetAssetPath);
        AssetDatabase.Refresh();
    }
}
