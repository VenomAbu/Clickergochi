#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Menu para configurar e gerar a build WebGL pronta para GitHub Pages
/// dentro da pasta do site de balanceamento (WebBalanceSite/webgl).
/// </summary>
public static class WebGLBuildMenu
{
    public const string DefaultOutputRelativePath = @"C:\Users\Daniel Neves\Documents\Repositorio_GitLab\SlimeClickerWeb\SlimeClickerWeb\webgl";

    [MenuItem("Tools/Clickergochi/Configurar WebGL para GitHub Pages", priority = 20)]
    public static void ConfigureWebGLForGitHubPages()
    {
        // GitHub Pages nao serve headers Content-Encoding customizados para Brotli/Gzip puro;
        // Gzip + decompressionFallback = true gera arquivos compactos (.unityweb) que o proprio
        // loader JS da Unity descompacta em qualquer host estatico (incluindo GitHub Pages).
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.template = "APPLICATION:Minimal";
        PlayerSettings.runInBackground = true;

        AssetDatabase.SaveAssets();
        Debug.Log("[WebGL] Configurações aplicadas para GitHub Pages (Gzip + DecompressionFallback=true, RunInBackground=true).");
    }

    [MenuItem("Tools/Clickergochi/Build WebGL para Site GD", priority = 21)]
    public static void BuildWebGLForSiteInteractive()
    {
        string result = BuildWebGLForSite(DefaultOutputRelativePath);
        EditorUtility.DisplayDialog("Build WebGL — Site GD", result, "OK");
    }

    /// <summary>
    /// Executa a build WebGL (pode ser chamada tambem via automacao/MCP).
    /// </summary>
    public static string BuildWebGLForSite(string relativeOutputPath = DefaultOutputRelativePath)
    {
        ConfigureWebGLForGitHubPages();

        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string outputPath = Path.IsPathRooted(relativeOutputPath)
            ? relativeOutputPath
            : Path.Combine(projectRoot, relativeOutputPath);

        Directory.CreateDirectory(outputPath);

        string[] scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled && !string.IsNullOrEmpty(s.path))
            .Select(s => s.path)
            .ToArray();

        if (scenes.Length == 0)
            throw new InvalidOperationException("Nenhuma cena ativa em EditorBuildSettings.");

        // Exporta tambem o balance.json inicial (defaults) ao lado do site, se ainda nao existir.
        string siteRoot = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(siteRoot))
        {
            string balanceJsonPath = Path.Combine(siteRoot, "balance.json");
            if (!File.Exists(balanceJsonPath))
            {
                string json = JsonUtility.ToJson(GameBalanceRuntime.CaptureDefaults(), true);
                File.WriteAllText(balanceJsonPath, json);
                Debug.Log($"[WebGL] balance.json inicial criado em: {balanceJsonPath}");
            }
        }

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            double mb = summary.totalSize / (1024.0 * 1024.0);
            string msg = $"Build WebGL concluída com sucesso!\nDestino: {outputPath}\nTamanho: {mb:0.00} MB\nTempo: {summary.totalTime.TotalSeconds:0.0}s";
            Debug.Log("[WebGL] " + msg);
            return msg;
        }

        string err = $"Build WebGL falhou ({summary.result}) — Erros: {summary.totalErrors}, Warnings: {summary.totalWarnings}.";
        Debug.LogError("[WebGL] " + err);
        return err;
    }
}
#endif
