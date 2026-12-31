using System.Globalization;
using System.Text.Json;

namespace TwitchTtsApp;

public sealed record TtsMonthlyUsage(
    string Provider,
    string Month,
    long Characters,
    long Requests);

public sealed record TtsUsageSummary(
    string Provider,
    long MonthCharacters,
    long MonthRequests,
    long TotalCharacters,
    long TotalRequests);

public sealed class TtsUsageTracker
{
    private readonly object sync = new();
    private readonly string usagePath;
    private readonly List<TtsMonthlyUsage> monthlyUsage;
    private string? persistenceError;

    public event Action<Exception>? PersistenceFailed;

    public TtsUsageTracker() : this(AppConfig.UsagePath)
    {
    }

    public TtsUsageTracker(string usagePath)
    {
        if (string.IsNullOrWhiteSpace(usagePath))
            throw new ArgumentException("La ruta del registro de consumo es obligatoria.", nameof(usagePath));

        this.usagePath = usagePath;
        monthlyUsage = File.Exists(usagePath)
            ? JsonSerializer.Deserialize<List<TtsMonthlyUsage>>(
                  File.ReadAllText(usagePath))
              ?? throw new JsonException("El registro de consumo está vacío o no es válido.")
            : [];
    }

    public void Record(string provider, string text)
    {
        if (string.IsNullOrWhiteSpace(provider))
            throw new ArgumentException("El proveedor es obligatorio.", nameof(provider));

        var characters = new StringInfo(text).LengthInTextElements;
        var month = DateTime.Now.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        lock (sync)
        {
            var index = monthlyUsage.FindIndex(entry =>
                entry.Month == month &&
                entry.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                var previous = monthlyUsage[index];
                monthlyUsage[index] = previous with
                {
                    Characters = previous.Characters + characters,
                    Requests = previous.Requests + 1
                };
            }
            else
            {
                monthlyUsage.Add(new TtsMonthlyUsage(provider, month, characters, 1));
            }

            try
            {
                var temporaryPath = usagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(monthlyUsage));
                File.Move(temporaryPath, usagePath, overwrite: true);
                persistenceError = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                persistenceError = ex.Message;
                if (PersistenceFailed is null)
                    throw;
                PersistenceFailed.Invoke(ex);
            }
        }
    }

    public IReadOnlyList<TtsUsageSummary> GetSummary()
    {
        var currentMonth = DateTime.Now.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        lock (sync)
        {
            return monthlyUsage
                .GroupBy(entry => entry.Provider, StringComparer.OrdinalIgnoreCase)
                .Select(group =>
                {
                    var month = group.FirstOrDefault(entry => entry.Month == currentMonth);
                    return new TtsUsageSummary(
                        group.Key,
                        month?.Characters ?? 0,
                        month?.Requests ?? 0,
                        group.Sum(entry => entry.Characters),
                        group.Sum(entry => entry.Requests));
                })
                .OrderBy(summary => summary.Provider, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }
}
