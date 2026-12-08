using System;
using System.IO;
using UnityEngine;

public class SaveManager : MonoBehaviour
{
    [Header("Save")]
    [Min(0f)] public float saveDebounceSeconds = 0.75f;
    [Min(0f)] public float maxSaveWaitSeconds = 3f;

    private static SaveManager _instance;
    private SaveData saveData;
    private string savePath;
    private bool initialized;
    private bool savePending;
    private float saveAt;
    private float firstSaveRequestAt;
    private float nextDailyResetCheckAt;

    private const float DailyResetCheckIntervalSeconds = 5f;

    /// <summary>Notifica quando os dados serão carregados ou criados.</summary>
    public event Action<SaveData> SaveDataLoaded;

    /// <summary>
    /// Permite que sistemas de jogo apliquem alteracoes baseadas no tempo
    /// imediatamente antes de o arquivo ser gravado.
    /// </summary>
    public event Action BeforeSave;

    /// <summary>Notifica qualquer alteração efetivamente persistida.</summary>
    public event Action<SaveData> SaveDataChanged;

    public bool HasPendingSave => savePending;

    public static SaveManager Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindFirstObjectByType<SaveManager>();
            return _instance;
        }
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureInitialized();
    }

    private void Update()
    {
        float now = Time.realtimeSinceStartup;
        if (initialized && now >= nextDailyResetCheckAt)
        {
            nextDailyResetCheckAt = now + DailyResetCheckIntervalSeconds;
            CheckDailyReset();
        }

        if (!savePending || now < saveAt)
            return;

        savePending = false;
        WriteSave();
    }

    public SaveData GetSaveData()
    {
        EnsureInitialized();
        return saveData;
    }

    /// <summary>
    /// Solicita uma gravação sem bloquear o frame. O arquivo será escrito
    /// depois que o jogador parar de alterar os dados por um curto intervalo.
    /// </summary>
    public void RequestSave()
    {
        EnsureInitialized();
        float now = Time.realtimeSinceStartup;
        if (!savePending)
            firstSaveRequestAt = now;

        savePending = true;
        float debounceAt = now + Mathf.Max(0f, saveDebounceSeconds);
        float maximumAt = firstSaveRequestAt + Mathf.Max(saveDebounceSeconds, maxSaveWaitSeconds);
        saveAt = Mathf.Min(debounceAt, maximumAt);
    }

    /// <summary>Grava imediatamente. Use em pause/quit ou testes.</summary>
    public void Save()
    {
        EnsureInitialized();
        savePending = false;
        WriteSave();
    }

    private void WriteSave()
    {
        if (saveData == null)
            saveData = new SaveData();

        // SlimeManager pode usar este evento para aplicar o decaimento que
        // ocorreu ate este instante antes de o arquivo ser escrito.
        BeforeSave?.Invoke();

        DateTime nowUtc = DateTime.UtcNow;
        saveData.lastSaveTime = nowUtc.ToLocalTime().ToString("yyyy-MM-ddTHH:mm:ss");
        saveData.lastSaveUtc = nowUtc.ToString("O");
        if (string.IsNullOrEmpty(saveData.lastCareDecayUtc))
            saveData.lastCareDecayUtc = saveData.lastSaveUtc;

        string json = JsonUtility.ToJson(saveData, true);
        File.WriteAllText(savePath, json);
#if UNITY_WEBGL && !UNITY_EDITOR
        // Garante sync do filesystem IndexedDB no navegador.
        PlayerPrefs.Save();
#endif
        SaveDataChanged?.Invoke(saveData);
        Debug.Log($"Game saved to: {savePath}");
    }

    public void Load()
    {
        if (string.IsNullOrEmpty(savePath))
            savePath = Path.Combine(Application.persistentDataPath, "save.json");

        savePending = false;
        if (File.Exists(savePath))
        {
            try
            {
                string json = File.ReadAllText(savePath);
                saveData = JsonUtility.FromJson<SaveData>(json);
                if (saveData == null)
                    saveData = new SaveData();
                // Saves antigos nao trazem os campos novos (comodo/moveis);
                // Normalize aplica os defaults seguros.
                saveData.Normalize();
                Debug.Log($"Game loaded from: {savePath}");
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Save inválido em {savePath}; criando novos dados. {exception.Message}");
                saveData = new SaveData();
            }
        }
        else
        {
            saveData = new SaveData();
            Debug.Log("No save file found, creating new save data.");
        }

        ApplyDailyResetInternal(saveData, false, out bool resetPersistedNeeded, out bool stickersCleared);
        if (resetPersistedNeeded)
            RequestSave();

        SaveDataLoaded?.Invoke(saveData);
        SaveDataChanged?.Invoke(saveData);
        if (stickersCleared)
            StickerCollection.NotifyExternalChange();
    }

    /// <summary>
    /// Verifica se o relogio cruzou as 07:00 de um novo ciclo diario.
    /// Quando vira o ciclo, zera as recompensas diarias de anuncio e todos
    /// os stickers que o jogador possuia.
    /// </summary>
    public bool CheckDailyReset()
    {
        EnsureInitialized();
        if (saveData == null)
            return false;

        bool changed = ApplyDailyResetInternal(saveData, true, out bool persistNeeded, out bool stickersCleared);
        if (persistNeeded)
            WriteSave();
        else if (changed)
            SaveDataChanged?.Invoke(saveData);

        if (stickersCleared)
            StickerCollection.NotifyExternalChange();

        return changed;
    }

    private static bool ApplyDailyResetInternal(
        SaveData data,
        bool isRuntimeCheck,
        out bool persistNeeded,
        out bool stickersCleared)
    {
        persistNeeded = false;
        stickersCleared = false;
        if (data == null)
            return false;

        string currentDay = DailyResetSchedule.CurrentResetDay();
        bool changed = false;

        // 1. Recompensas de anuncio (vira todo dia as 07:00 local).
        if (!string.IsNullOrEmpty(data.adRewardDay) &&
            !string.Equals(data.adRewardDay, currentDay, StringComparison.Ordinal))
        {
            data.adRewardDay = "";
            data.adRewardWatchedCount = 0;
            changed = true;
            persistNeeded = true;
            Debug.Log($"[DailyReset 07:00] Recompensas diarias de anuncio resetadas para o ciclo {currentDay}.");
        }

        // 2. Stickers do album (todos os stickers conquistados sao resetados as 07:00).
        bool hasAnyStickerData =
            (data.ownedStickers != null && data.ownedStickers.Count > 0) ||
            (data.stickerRarities != null && data.stickerRarities.Count > 0) ||
            (data.seenStickers != null && data.seenStickers.Count > 0);

        if (string.IsNullOrEmpty(data.stickerResetDay))
        {
            bool crossedSinceLastSave = !isRuntimeCheck &&
                DailyResetSchedule.TryGetLastSaveResetDay(data, out string lastSaveDay) &&
                !string.Equals(lastSaveDay, currentDay, StringComparison.Ordinal);

            if (crossedSinceLastSave && hasAnyStickerData)
            {
                ClearStickersOnData(data);
                stickersCleared = true;
                changed = true;
                Debug.Log($"[DailyReset 07:00] Stickers resetados (ultimo save no ciclo anterior -> {currentDay}).");
            }

            data.stickerResetDay = currentDay;
            persistNeeded = true;
        }
        else if (!string.Equals(data.stickerResetDay, currentDay, StringComparison.Ordinal))
        {
            if (hasAnyStickerData)
            {
                ClearStickersOnData(data);
                stickersCleared = true;
                Debug.Log($"[DailyReset 07:00] Todos os stickers foram resetados para o ciclo {currentDay}.");
            }

            data.stickerResetDay = currentDay;
            changed = true;
            persistNeeded = true;
        }

        return changed;
    }

    private static void ClearStickersOnData(SaveData data)
    {
        data.ownedStickers?.Clear();
        data.stickerRarities?.Clear();
        data.seenStickers?.Clear();
    }

    /// <summary>
    /// Simula o reset diario das 07:00 para testes do GD: zera recompensas de
    /// anuncios e todos os stickers do album imediatamente.
    /// </summary>
    public void ForceSimulateDailyReset7h()
    {
        EnsureInitialized();
        if (saveData == null)
            saveData = new SaveData();

        string currentDay = DailyResetSchedule.CurrentResetDay();
        saveData.adRewardDay = "";
        saveData.adRewardWatchedCount = 0;
        saveData.adEuphoriaBoostActive = false;
        ClearStickersOnData(saveData);
        saveData.stickerResetDay = currentDay;
        WriteSave();
        StickerCollection.NotifyExternalChange();
    }

    /// <summary>
    /// Apaga todo o progresso do save (estado de jogador novo) para testes do GD.
    /// </summary>
    public void ResetAllData()
    {
        EnsureInitialized();
        saveData = new SaveData();
        saveData.stickerResetDay = DailyResetSchedule.CurrentResetDay();
        WriteSave();
        SaveDataLoaded?.Invoke(saveData);
        SaveDataChanged?.Invoke(saveData);
        StickerCollection.NotifyExternalChange();
    }

    private void EnsureInitialized()
    {
        if (initialized)
            return;

        savePath = Path.Combine(Application.persistentDataPath, "save.json");
        initialized = true;
        Load();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            if (initialized && savePending)
                Save();
        }
        else if (initialized)
        {
            CheckDailyReset();
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && initialized)
            CheckDailyReset();
    }

    private void OnApplicationQuit()
    {
        if (initialized && saveData != null)
            Save();
    }

    private void OnDisable()
    {
        if (initialized && savePending)
            Save();
    }
}
