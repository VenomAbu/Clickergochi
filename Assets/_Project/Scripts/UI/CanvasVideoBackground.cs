using UnityEngine;
using UnityEngine.Video;

/// <summary>
/// Toca/pausa um VideoPlayer de acordo com a visibilidade do painel de UI.
/// Necessario porque playOnAwake nao dispara enquanto o GameObject esta
/// desativado (e os paineis de navegacao ficam desativados fora da aba atual).
///
/// Em WebGL, o Unity nao reproduz VideoSource.VideoClip: trocamos
/// automaticamente para VideoSource.Url apontando para
/// StreamingAssets/Videos/&lt;nome&gt;.mp4 com audio desligado (autoplay garantido).
/// </summary>
[RequireComponent(typeof(VideoPlayer))]
public class CanvasVideoBackground : MonoBehaviour
{
    [Tooltip("Nome opcional do arquivo .mp4 dentro de StreamingAssets/Videos (usado em WebGL).")]
    [SerializeField] private string webglFileName;

    private VideoPlayer player;
    private bool wantsPlay;
    private bool webglUrlConfigured;

    private void Awake()
    {
        player = GetComponent<VideoPlayer>();
        if (player != null)
        {
            player.prepareCompleted += OnPrepared;
            ConfigureForWebGLIfNeeded();
        }
    }

    private void OnEnable()
    {
        if (player == null)
            player = GetComponent<VideoPlayer>();
        if (player == null)
            return;

        ConfigureForWebGLIfNeeded();

#if UNITY_WEBGL && !UNITY_EDITOR
        if (string.IsNullOrEmpty(player.url))
            return;
#else
        if (player.clip == null && string.IsNullOrEmpty(player.url))
            return;
#endif

        wantsPlay = true;
        if (player.isPrepared)
            player.Play();
        else
            player.Prepare();
    }

    private void OnDisable()
    {
        wantsPlay = false;
        if (player != null && player.isPlaying)
            player.Pause();
    }

    private void OnDestroy()
    {
        if (player != null)
            player.prepareCompleted -= OnPrepared;
    }

    private void OnPrepared(VideoPlayer source)
    {
        if (wantsPlay && source != null && source.gameObject.activeInHierarchy)
            source.Play();
    }

    private void ConfigureForWebGLIfNeeded()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (webglUrlConfigured || player == null)
            return;

        string fileName = ResolveWebGLFileName();
        if (string.IsNullOrEmpty(fileName))
            return;

        player.source = VideoSource.Url;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.isLooping = true;
        player.url = $"{Application.streamingAssetsPath.TrimEnd('/')}/Videos/{fileName}";
        webglUrlConfigured = true;
#endif
    }

    private string ResolveWebGLFileName()
    {
        if (!string.IsNullOrEmpty(webglFileName))
            return webglFileName.EndsWith(".mp4") ? webglFileName : webglFileName + ".mp4";

        if (player != null && player.clip != null && !string.IsNullOrEmpty(player.clip.name))
            return player.clip.name + ".mp4";

        if (gameObject.name.IndexOf("RoomLvl", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return "BananaBG.mp4";
        if (gameObject.name.IndexOf("PackBG", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return "PackBGVideo.mp4";

        return null;
    }
}
