using System;
using System.Globalization;

/// <summary>
/// Calendario do reset diario do jogo: vira sempre as 07:00 (horario local)
/// em vez de meia-noite. Controla tanto o contador de recompensas de anuncio
/// quanto o reset diario dos stickers do album.
/// </summary>
public static class DailyResetSchedule
{
    public const int ResetHour = 7;

    /// <summary>Chave do ciclo atual (vira todo dia as 07:00 local).</summary>
    public static string CurrentResetDay() => ResetDayFor(DateTime.Now);

    /// <summary>
    /// Chave do ciclo para um instante local especifico:
    /// ex.: 06:59 pertence ao dia anterior; 07:00 ja pertence ao dia atual.
    /// </summary>
    public static string ResetDayFor(DateTime localTime)
        => localTime.AddHours(-ResetHour).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Tenta descobrir o ciclo do ultimo save gravado (para migrar saves
    /// antigos que ainda nao tinham stickerResetDay).
    /// </summary>
    public static bool TryGetLastSaveResetDay(SaveData data, out string resetDay)
    {
        resetDay = null;
        if (data == null)
            return false;

        if (!string.IsNullOrWhiteSpace(data.lastSaveUtc) &&
            DateTime.TryParse(
                data.lastSaveUtc,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.RoundtripKind,
                out DateTime parsedUtc))
        {
            if (parsedUtc.Kind == DateTimeKind.Unspecified)
                parsedUtc = DateTime.SpecifyKind(parsedUtc, DateTimeKind.Utc);
            resetDay = ResetDayFor(parsedUtc.ToLocalTime());
            return true;
        }

        if (!string.IsNullOrWhiteSpace(data.lastSaveTime) &&
            DateTime.TryParse(
                data.lastSaveTime,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces,
                out DateTime parsedLocal))
        {
            resetDay = ResetDayFor(parsedLocal);
            return true;
        }

        return false;
    }
}
