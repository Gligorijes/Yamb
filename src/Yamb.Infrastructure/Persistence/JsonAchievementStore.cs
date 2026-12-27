using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Yamb.Application.Interfaces;

namespace Yamb.Infrastructure.Persistence;

public sealed class JsonAchievementStore : IAchievementStore
{
    private readonly string _filePath;
    private readonly ILogger<JsonAchievementStore> _logger;
    private readonly object _sync = new();
    private Dictionary<string, DateTime>? _entries;
    private bool _primaryValid = true;

    public JsonAchievementStore(
        string? filePath = null,
        ILogger<JsonAchievementStore>? logger = null)
    {
        _filePath = filePath ?? Path.Combine(
            InfrastructureDataPaths.DataDirectory,
            "achievements.json");
        _logger = logger ?? NullLogger<JsonAchievementStore>.Instance;
    }

    private string BackupPath => _filePath + ".bak";

    public Task<IReadOnlyDictionary<string, DateTime>> GetAllAsync()
    {
        lock (_sync)
        {
            var snapshot = new Dictionary<string, DateTime>(EnsureLoaded(), StringComparer.Ordinal);
            return Task.FromResult<IReadOnlyDictionary<string, DateTime>>(snapshot);
        }
    }

    public Task<bool> UnlockAsync(string achievementId, DateTime unlockedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(achievementId)) return Task.FromResult(false);

        lock (_sync)
        {
            var entries = EnsureLoaded();
            if (entries.ContainsKey(achievementId)) return Task.FromResult(false);

            entries[achievementId] = unlockedAtUtc;
            if (Save(entries)) return Task.FromResult(true);

            // Keep the in-memory cache consistent with what is actually on disk.
            entries.Remove(achievementId);
            return Task.FromResult(false);
        }
    }

    private Dictionary<string, DateTime> EnsureLoaded()
    {
        if (_entries is not null) return _entries;

        _primaryValid = true;
        if (!File.Exists(_filePath))
        {
            _entries = new Dictionary<string, DateTime>(StringComparer.Ordinal);
            return _entries;
        }

        if (TryRead(_filePath, out var primary))
        {
            _entries = primary;
            return _entries;
        }

        _primaryValid = false;
        _logger.LogWarning("Achievements file {Path} is damaged; trying backup.", _filePath);
        if (File.Exists(BackupPath) && TryRead(BackupPath, out var backup))
        {
            _entries = backup;
            return _entries;
        }

        _entries = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        return _entries;
    }

    private bool TryRead(string path, out Dictionary<string, DateTime> entries)
    {
        entries = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, DateTime>>(File.ReadAllText(path));
            if (data is null) return false;
            foreach (var pair in data)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key))
                    entries[pair.Key] = pair.Value;
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Achievements could not be loaded from {Path}.", path);
            return false;
        }
    }

    private bool Save(Dictionary<string, DateTime> entries)
    {
        string? tempPath = null;
        try
        {
            string? directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);

            tempPath = _filePath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(entries));
            if (_primaryValid && File.Exists(_filePath))
                File.Copy(_filePath, BackupPath, overwrite: true);
            File.Move(tempPath, _filePath, overwrite: true);
            _primaryValid = true;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "Achievements could not be saved to {Path}.", _filePath);
            if (tempPath is not null)
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return false;
        }
    }
}
