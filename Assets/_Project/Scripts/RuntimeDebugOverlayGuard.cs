#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Desliga o overlay de debug do Render Pipeline (Rendering Debugger /
/// "Display Stats") que a Unity cria automaticamente em builds de
/// desenvolvimento e no Editor. Ele pode ser aberto sem querer em runtime
/// (atalho/gesto de debug no aparelho) e aparece por cima da gameplay
/// mostrando FPS e tempos de frame.
///
/// Nao mexe em nenhum objeto da cena. Roda antes da inicializacao do
/// DebugUpdater para que ele nem crie o "[Debug Updater]" e, por seguranca,
/// roda de novo depois da cena carregada caso algo reative a UI. Em builds
/// de release o DebugUpdater nem e compilado, entao o guarda nao e necessario.
/// </summary>
internal static class RuntimeDebugOverlayGuard
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void DisableBeforeDebugUpdaterInit()
    {
        // Primeiro passo: impede o DebugUpdater.RuntimeInit (AfterSceneLoad)
        // de criar o overlay runtime. Se este metodo rodasse depois dele, o
        // objeto ja teria sido criado e ficaria escutando o atalho/gesto.
        DebugManager debugManager = DebugManager.instance;
        if (debugManager == null)
            return;

        debugManager.enableRuntimeUI = false;
        debugManager.displayRuntimeUI = false;
        debugManager.displayPersistentRuntimeUI = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureOverlayClosed()
    {
        // Segundo passo: fecha a UI caso algum sistema a tenha aberto durante
        // o carregamento da cena.
        DebugManager debugManager = DebugManager.instance;
        if (debugManager == null)
            return;

        debugManager.enableRuntimeUI = false;
        debugManager.displayRuntimeUI = false;
        debugManager.displayPersistentRuntimeUI = false;
    }
}
#endif
