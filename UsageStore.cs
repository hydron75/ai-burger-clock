using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace AiBurgerClock;

// Connections live for one operation. SQLite work runs off the UI thread and is
// serialized within this store; WAL and transactions also protect other readers.
internal sealed partial class UsageStore(string? databasePath = null)
{
    internal const int SchemaVersion = 2;
    internal const string HolidaySettingKey = "UsFederalHolidaysEnabled";
    internal const string ProviderDiagnosticsPrefix = "ProviderStatusDiagnostics.v1.";
    internal const int MaximumProviderDiagnosticsBytes = 8 * 1024;
    private const int MaximumXaiTrackingBytes = 32 * 1024;
    private const int MaximumQuotaCacheCharacters = 512 * 1024;
    private const string ClaudeAuthWarningEnabledKey = "ClaudeAuthExpiryNotificationsEnabled";
    private const string ClaudeAuthWarnedExpiryKey = "ClaudeAuthWarnedExpiryUtc";
    private readonly SemaphoreSlim gate = new(1, 1);
    internal SemaphoreSlim OperationGateForTest => gate;
    private Exception? schemaInitializationFailure;
    private string? cachedConnectionString;
    private string? cachedDirectory;
    public string DatabasePath { get; } = databasePath ?? Path.Combine(AppPaths.DataDirectory, "burgerclock.db");

    // SQLite busy timeout for operation connections. Tests shorten it to keep
    // lock regressions fast; the app always uses the default. 0 would mean
    // "wait forever" in Microsoft.Data.Sqlite, so at least one second is required.
    internal int BusyTimeoutSeconds
    {
        get => busyTimeoutSeconds;
        init => busyTimeoutSeconds = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
    private readonly int busyTimeoutSeconds = 5;

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(_ => true, cancellationToken);

    // Source adapters select the key and any validation beyond the shared v1 schema.
    internal Task WriteQuotaCacheAsync(string key, QuotaCache cache, Action<QuotaCache>? validate,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            ValidateQuotaCache(cache, cache.Reading.Provider);
            ValidateAntigravityCacheKey(key, cache.Reading.Provider);
            validate?.Invoke(cache);
            string json = JsonSerializer.Serialize(cache, QuotaJsonContext.Default.QuotaCache);
            if (json.Length > MaximumQuotaCacheCharacters) throw new InvalidDataException("Invalid quota cache size.");
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
            command.Parameters.AddWithValue("$key", key);
            command.Parameters.AddWithValue("$value", json);
            command.ExecuteNonQuery();
            return true;
        }, cancellationToken);

    internal Task DeleteQuotaCacheAsync(string key, CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM AppMetadata WHERE Key=$key;";
            command.Parameters.AddWithValue("$key", key);
            return command.ExecuteNonQuery();
        }, cancellationToken);

    internal Task<QuotaCache?> ReadQuotaCacheAsync(string key, QuotaProvider provider, Action<QuotaCache>? validate,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<QuotaCache?>(connection =>
        {
            ValidateAntigravityCacheKey(key, provider);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Value FROM AppMetadata WHERE Key=$key;";
            command.Parameters.AddWithValue("$key", key);
            if (command.ExecuteScalar() is not string json) return null;
            if (json.Length > MaximumQuotaCacheCharacters) throw new InvalidDataException("Invalid quota cache size.");
            var cache = JsonSerializer.Deserialize(json, QuotaJsonContext.Default.QuotaCache) ?? throw new InvalidDataException("Invalid quota cache.");
            ValidateQuotaCache(cache, provider);
            validate?.Invoke(cache);
            return cache;
        }, cancellationToken);

    private static void ValidateAntigravityCacheKey(string key, QuotaProvider provider)
    {
        if ((key is QuotaCacheAdapter.AntigravityKey or QuotaCacheAdapter.LegacyAntigravityWebKey) != (provider == QuotaProvider.Antigravity))
            throw new InvalidDataException("Invalid quota cache key.");
    }

    internal static void ValidateQuotaCache(QuotaCache cache, QuotaProvider provider)
    {
        if (cache.Version != 1 || cache.ResetAnchorPolicyVersion is < 0 or > AccountQuotaPolicy.ResetAnchorPolicyVersion ||
            !Enum.IsDefined(provider) || cache.Reading is null || cache.Reading.Provider != provider ||
            cache.Reading.Windows is not { Count: > 0 and <= 64 } || cache.ResetAnchors is not { Count: <= 64 } ||
            cache.SuccessfulAtUtc < DateTimeOffset.UnixEpoch ||
            cache.Reading.Windows.Any(w => w is null || string.IsNullOrWhiteSpace(w.Id) || w.Id.Length > 512 ||
                string.IsNullOrWhiteSpace(w.Label) || w.Label.Length > 180 || !double.IsFinite(w.UsedPercent) ||
                w.UsedPercent < 0 || w.UsedPercent > 100 || w.WindowMinutes is <= 0 ||
                w.ResetPrecisionMinutes is { } precision && (provider != QuotaProvider.Antigravity || precision <= 0 || w.ResetsAtUtc is null) ||
                w.ResetsAtUtc is { } reset && (reset.Year < 1970 || reset.Year > 9000)) ||
            cache.ResetAnchors.Any(r => r.Year < 1970 || r.Year > 9000) ||
            cache.Reading.Windows.Select(w => w.Id).Distinct(StringComparer.Ordinal).Count() != cache.Reading.Windows.Count)
            throw new InvalidDataException("Invalid quota cache.");
    }

    // Missing means the new default applies. Invalid data is reported rather than
    // silently changing the user's selected schedule policy.
    public Task<bool> GetHolidayAdjustmentAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT Value FROM AppMetadata WHERE Key=$key;";
            command.Parameters.AddWithValue("$key", HolidaySettingKey);
            return command.ExecuteScalar() switch
            {
                null => true,
                "1" => true,
                "0" => false,
                _ => throw new InvalidOperationException("미국 연방 공휴일 보정 설정을 읽을 수 없습니다.")
            };
        }, cancellationToken);

    public Task SetHolidayAdjustmentAsync(bool enabled, CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO AppMetadata(Key,Value) VALUES($key,$value)
                ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;
                """;
            command.Parameters.AddWithValue("$key", HolidaySettingKey);
            command.Parameters.AddWithValue("$value", enabled ? "1" : "0");
            command.ExecuteNonQuery();
            return true;
        }, cancellationToken);

    // This independent opt-in setting uses existing metadata, not a new schema.
    // A missing key stays OFF on existing databases and fresh installations.
    public Task<bool> GetQuotaRecoveryNotificationsEnabledAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Value FROM AppMetadata WHERE Key=$key;";
            command.Parameters.AddWithValue("$key", QuotaRecoveryText.SettingKey);
            return command.ExecuteScalar() switch
            {
                null => false,
                "1" => true,
                "0" => false,
                _ => throw new InvalidDataException("한도 회복 알림 설정을 읽을 수 없습니다.")
            };
        }, cancellationToken);

    public Task SetQuotaRecoveryNotificationsEnabledAsync(bool enabled, CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
            command.Parameters.AddWithValue("$key", QuotaRecoveryText.SettingKey);
            command.Parameters.AddWithValue("$value", enabled ? "1" : "0");
            command.ExecuteNonQuery();
            return true;
        }, cancellationToken);

    // Early-reset inference is a separate opt-in, never inherited from recovery
    // notifications. Only the preference is saved; recent reset observations stay in memory.
    public Task<bool> GetQuotaEarlyResetNotificationsEnabledAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Value FROM AppMetadata WHERE Key=$key;";
            command.Parameters.AddWithValue("$key", QuotaEarlyResetText.SettingKey);
            return command.ExecuteScalar() switch
            {
                null => false,
                "1" => true,
                "0" => false,
                _ => throw new InvalidDataException("한도 조기 초기화 알림 설정을 읽을 수 없습니다.")
            };
        }, cancellationToken);

    public Task SetQuotaEarlyResetNotificationsEnabledAsync(bool enabled, CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
            command.Parameters.AddWithValue("$key", QuotaEarlyResetText.SettingKey);
            command.Parameters.AddWithValue("$value", enabled ? "1" : "0");
            command.ExecuteNonQuery();
            return true;
        }, cancellationToken);

    internal Task<(bool Enabled, DateTimeOffset? WarnedExpiry)> ReadClaudeAuthWarningAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Key,Value FROM AppMetadata WHERE Key IN ($enabled,$expired);";
            command.Parameters.AddWithValue("$enabled", ClaudeAuthWarningEnabledKey);
            command.Parameters.AddWithValue("$expired", ClaudeAuthWarnedExpiryKey);
            using var reader = command.ExecuteReader();
            bool enabled = false;
            DateTimeOffset? warnedExpiry = null;
            while (reader.Read())
            {
                string value = reader.GetString(1);
                if (reader.GetString(0) == ClaudeAuthWarningEnabledKey) enabled = value == "1";
                else if (DiagnosticUtc(value, out var expiry)) warnedExpiry = expiry;
            }
            return (enabled, warnedExpiry);
        }, cancellationToken);

    internal Task SetClaudeAuthWarningEnabledAsync(bool enabled, CancellationToken cancellationToken = default) =>
        WriteClaudeAuthWarningAsync(ClaudeAuthWarningEnabledKey, enabled ? "1" : "0", cancellationToken);

    internal Task RememberClaudeAuthWarningAsync(DateTimeOffset expiry, CancellationToken cancellationToken = default) =>
        WriteClaudeAuthWarningAsync(ClaudeAuthWarnedExpiryKey, Utc(expiry), cancellationToken);

    private Task WriteClaudeAuthWarningAsync(string key, string value, CancellationToken cancellationToken) =>
        ExecuteAsync(connection =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
            command.Parameters.AddWithValue("$key", key);
            command.Parameters.AddWithValue("$value", value);
            command.ExecuteNonQuery();
            return true;
        }, cancellationToken);

    public Task AddUsageAsync(UsageMeasurement item, CancellationToken cancellationToken = default) =>
        AddUsageBatchAsync([item], cancellationToken);

    // Each column sits next to its value, so adding a column cannot misalign parameters.
    private static readonly (string Column, Func<UsageMeasurement, object> Value)[] UsageColumns =
    [
        ("EventId", item => item.EventId),
        ("Provider", item => item.Provider.ToString()),
        ("EventType", item => item.EventType.ToString()),
        ("TimestampUtc", item => Utc(item.TimestampUtc)),
        ("ScheduleState", item => item.ScheduleState.ToString()),
        ("WeekendExtendedFullThrottle", item => item.WeekendExtendedFullThrottle),
        ("EasternUtcOffsetMinutes", item => item.EasternUtcOffsetMinutes),
        ("PacificUtcOffsetMinutes", item => item.PacificUtcOffsetMinutes),
        ("EasternIsDst", item => item.EasternIsDst),
        ("PacificIsDst", item => item.PacificIsDst),
        ("SchedulePolicyVersion", item => item.SchedulePolicyVersion),
        ("OfficialStatus", item => item.OfficialStatus.ToString()),
        ("EffectiveRecommendation", item => item.EffectiveRecommendation.ToString()),
        ("RelevantComponent", item => item.RelevantComponent),
        ("IncidentId", item => item.IncidentId),
        ("UserNote", item => item.UserNote),
        ("AppVersion", item => item.AppVersion),
        ("HolidayAdjustmentEnabled", item => (object?)item.HolidayAdjustmentEnabled ?? DBNull.Value),
        ("HolidayExtendedFullThrottle", item => item.HolidayExtendedFullThrottle),
        ("HolidayNames", item => item.HolidayNames),
    ];

    private static readonly string InsertUsageSql =
        "INSERT INTO UsageEvents(" + string.Join(",", UsageColumns.Select(c => c.Column)) +
        ") VALUES(" + string.Join(",", UsageColumns.Select(c => "$" + c.Column)) + ");";

    internal Task AddUsageBatchAsync(IReadOnlyList<UsageMeasurement> items, CancellationToken cancellationToken = default) =>
        ExecuteAsync(connection =>
        {
            using SqliteTransaction transaction = connection.BeginTransaction();
            using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = InsertUsageSql;
            foreach (var (column, _) in UsageColumns)
                command.Parameters.Add(new SqliteParameter("$" + column, null));
            foreach (UsageMeasurement item in items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (int i = 0; i < UsageColumns.Length; i++) command.Parameters[i].Value = UsageColumns[i].Value(item);
                command.ExecuteNonQuery();
            }
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return true;
        }, cancellationToken);

    public async Task<IReadOnlyList<UsageMeasurement>> ReadUsageAsync(DateTimeOffset? sinceUtc,
        CancellationToken cancellationToken = default) =>
        (await ReadUsageWithSkippedAsync(sinceUtc, cancellationToken).ConfigureAwait(false)).Rows;

    // A row this version cannot interpret (e.g. written by a newer version) is skipped
    // and counted instead of failing every statistics read.
    public Task<(IReadOnlyList<UsageMeasurement> Rows, int Skipped)> ReadUsageWithSkippedAsync(DateTimeOffset? sinceUtc,
        CancellationToken cancellationToken = default) => ExecuteAsync<(IReadOnlyList<UsageMeasurement>, int)>(connection =>
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT EventId,Provider,EventType,TimestampUtc,ScheduleState,WeekendExtendedFullThrottle,
                  EasternUtcOffsetMinutes,PacificUtcOffsetMinutes,EasternIsDst,PacificIsDst,SchedulePolicyVersion,
                  OfficialStatus,EffectiveRecommendation,RelevantComponent,IncidentId,UserNote,AppVersion,
                  HolidayAdjustmentEnabled,HolidayExtendedFullThrottle,HolidayNames
                FROM UsageEvents
                """ + (sinceUtc.HasValue ? " WHERE TimestampUtc >= $since" : "") + " ORDER BY TimestampUtc,EventId;";
            if (sinceUtc.HasValue) command.Parameters.AddWithValue("$since", Utc(sinceUtc.Value));
            using SqliteDataReader reader = command.ExecuteReader();
            List<UsageMeasurement> rows = [];
            int skipped = 0;
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    rows.Add(new UsageMeasurement(reader.GetString(0), ParseName<ProviderKind>(reader.GetString(1)),
                        ParseName<UsageEventType>(reader.GetString(2)), ParseUtc(reader.GetString(3)),
                        ParseName<AgentState>(reader.GetString(4)), reader.GetBoolean(5), reader.GetInt32(6),
                        reader.GetInt32(7), reader.GetBoolean(8), reader.GetBoolean(9), reader.GetString(10),
                        ParseName<OfficialStatus>(reader.GetString(11)), ParseName<Recommendation>(reader.GetString(12)),
                        reader.GetString(13), reader.GetString(14), reader.GetString(15), reader.GetString(16),
                        reader.IsDBNull(17) ? null : reader.GetBoolean(17), reader.GetBoolean(18), reader.GetString(19)));
                }
                catch (FormatException) { skipped++; }
            }
            return (rows, skipped);
        }, cancellationToken);

    public Task SaveProviderAsync(ProviderStatus status, ScheduleSnapshot schedule, Recommendation recommendation,
        CancellationToken cancellationToken = default) => ExecuteAsync(connection =>
        {
            using SqliteTransaction transaction = connection.BeginTransaction();
            bool changed;
            using (SqliteCommand previous = connection.CreateCommand())
            {
                previous.Transaction = transaction;
                previous.CommandText = """
                    SELECT OfficialStatus,EffectiveRecommendation,RelevantComponent,IncidentId,IncidentTitle,LastKnownStatus
                    FROM ProviderStatusHistory WHERE Provider=$provider ORDER BY StatusId DESC LIMIT 1;
                    """;
                previous.Parameters.AddWithValue("$provider", status.Provider.ToString());
                using SqliteDataReader reader = previous.ExecuteReader();
                changed = !reader.Read() || reader.GetString(0) != status.Status.ToString() ||
                    reader.GetString(1) != recommendation.ToString() || reader.GetString(2) != status.RelevantComponent ||
                    reader.GetString(3) != status.IncidentId || reader.GetString(4) != status.IncidentTitle ||
                    (reader.IsDBNull(5) ? null : reader.GetString(5)) != status.LastKnownStatus?.ToString();
            }
            cancellationToken.ThrowIfCancellationRequested();
            using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            const string columns = "Provider,CheckedAtUtc,OfficialStatus,EffectiveRecommendation,RelevantComponent," +
                "IncidentId,IncidentTitle,ScheduleStateAtCheck,LastSuccessfulCheckUtc,Source,Reason,LastKnownStatus";
            const string values = "$provider,$checked,$official,$recommendation,$component,$incident,$title," +
                "$schedule,$success,$source,$reason,$known";
            command.CommandText = "INSERT INTO ProviderStatusCache(" + columns + ") VALUES(" + values + ") " +
                "ON CONFLICT(Provider) DO UPDATE SET CheckedAtUtc=excluded.CheckedAtUtc," +
                "OfficialStatus=excluded.OfficialStatus,EffectiveRecommendation=excluded.EffectiveRecommendation," +
                "RelevantComponent=excluded.RelevantComponent,IncidentId=excluded.IncidentId,IncidentTitle=excluded.IncidentTitle," +
                "ScheduleStateAtCheck=excluded.ScheduleStateAtCheck,LastSuccessfulCheckUtc=excluded.LastSuccessfulCheckUtc," +
                "Source=excluded.Source,Reason=excluded.Reason,LastKnownStatus=excluded.LastKnownStatus;";
            AddProviderParameters(command, status, schedule, recommendation);
            command.ExecuteNonQuery();
            if (changed)
            {
                command.CommandText = "INSERT INTO ProviderStatusHistory(" + columns + ") VALUES(" + values + ");";
                command.ExecuteNonQuery();
            }
            SaveProviderDiagnostics(connection, transaction, status);
            if (status.Provider == ProviderKind.Xai)
            {
                // Independent bounded restart state survives a failed/stale visible receipt
                // and even an oversized auxiliary diagnostic. Older builds ignore this key.
                command.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES('XaiPendingIncidents.v1',$pending) " +
                    "ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
                string ids = status.PendingXaiIncidentIds;
                if (Encoding.UTF8.GetByteCount(ids) > 2048) ids = "?";
                command.Parameters.AddWithValue("$pending", Utc(status.CheckedAtUtc) + "\n" + ids);
                command.ExecuteNonQuery();
                SaveXaiTracking(connection, transaction, status, ids);
            }
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return true;
        }, cancellationToken);

    // The Gemini cache holds Workspace only. Keep the independent Studio recovery guard across restarts.
    internal Task<bool> ReadAiStudioIssueAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(connection =>
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM AppMetadata WHERE Key='AiStudioIssueUnresolved.v1';";
            return command.ExecuteScalar() is not null;
        }, cancellationToken);

    internal Task SaveAiStudioIssueAsync(bool unresolved) =>
        ExecuteAsync(connection =>
        {
            using var command = connection.CreateCommand();
            command.CommandText = unresolved
                ? "INSERT OR IGNORE INTO AppMetadata(Key,Value) VALUES('AiStudioIssueUnresolved.v1','1');"
                : "DELETE FROM AppMetadata WHERE Key='AiStudioIssueUnresolved.v1';";
            return command.ExecuteNonQuery();
        }, CancellationToken.None);

    public Task<IReadOnlyList<ProviderStatus>> ReadLatestStatusesAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<ProviderStatus>>(connection =>
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT Provider,OfficialStatus,CheckedAtUtc,LastSuccessfulCheckUtc,Reason,
                  RelevantComponent,IncidentId,IncidentTitle,Source,LastKnownStatus
                FROM ProviderStatusCache ORDER BY Provider;
                """;
            using SqliteDataReader reader = command.ExecuteReader();
            List<ProviderStatus> rows = [];
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                // An unreadable cache row is only a missing cache entry; the next poll replaces it.
                try
                {
                    rows.Add(new ProviderStatus(ParseName<ProviderKind>(reader.GetString(0)),
                        ParseName<OfficialStatus>(reader.GetString(1)), ParseUtc(reader.GetString(2)),
                        reader.IsDBNull(3) ? null : ParseUtc(reader.GetString(3)), reader.GetString(4), reader.GetString(5),
                        reader.GetString(6), reader.GetString(7), reader.GetString(8),
                        reader.IsDBNull(9) ? null : ParseName<OfficialStatus>(reader.GetString(9))));
                }
                catch (FormatException) { }
            }
            reader.Close();
            return rows.Select(status => ReadXaiPending(connection, ReadProviderDiagnostics(connection, status))).ToArray();
        }, cancellationToken);

    private static ProviderStatus ReadXaiPending(SqliteConnection connection, ProviderStatus status)
    {
        if (status.Provider != ProviderKind.Xai) return status;
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM AppMetadata WHERE Key='XaiPendingIncidents.v1';";
        if (command.ExecuteScalar() is not string value) return ReadXaiTracking(connection, status);
        int separator = value.IndexOf('\n');
        if (separator < 0 || !DiagnosticUtc(value[..separator], out var time) || time != status.CheckedAtUtc ||
            Encoding.UTF8.GetByteCount(value) > 2100)
            return ReadXaiTracking(connection, status with { PendingXaiIncidentIds = "?" });
        return ReadXaiTracking(connection, status with { PendingXaiIncidentIds = value[(separator + 1)..] });
    }

    private static void SaveXaiTracking(SqliteConnection connection, SqliteTransaction transaction, ProviderStatus status, string ids)
    {
        using var data = new MemoryStream();
        using (var writer = new Utf8JsonWriter(data))
        {
            writer.WriteStartObject();
            writer.WriteNumber("Version", 2);
            writer.WriteString(nameof(ProviderStatus.CheckedAtUtc), Utc(status.CheckedAtUtc));
            writer.WriteString("PendingIds", ids);
            writer.WriteStartArray("Missing");
            foreach (var item in status.XaiMissingIncidents.Take(256))
            {
                writer.WriteStartObject();
                writer.WriteString(nameof(XaiMissingIncident.Id), item.Id);
                writer.WriteString(nameof(XaiMissingIncident.MissingSinceUtc), Utc(item.MissingSinceUtc));
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteString(nameof(ProviderStatus.XaiIncidentExpiryNote), status.XaiIncidentExpiryNote);
            writer.WriteBoolean(nameof(ProviderStatus.XaiRecoveryUnconfirmed), status.XaiRecoveryUnconfirmed);
            writer.WriteEndObject();
        }
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.AddWithValue("$key", "XaiPendingIncidents.v2");
        if (data.Length > MaximumXaiTrackingBytes)
            command.CommandText = "DELETE FROM AppMetadata WHERE Key=$key;";
        else
        {
            command.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
            command.Parameters.AddWithValue("$value", Encoding.UTF8.GetString(data.GetBuffer(), 0, checked((int)data.Length)));
        }
        command.ExecuteNonQuery();
    }

    private static ProviderStatus ReadXaiTracking(SqliteConnection connection, ProviderStatus status)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM AppMetadata WHERE Key='XaiPendingIncidents.v2' AND length(CAST(Value AS BLOB)) <= $maximum;";
        command.Parameters.AddWithValue("$maximum", MaximumXaiTrackingBytes);
        if (command.ExecuteScalar() is not string json) return status;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Version", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number) || number != 2 ||
                !DiagnosticString(root, nameof(ProviderStatus.CheckedAtUtc), out string checkedText) ||
                !DiagnosticUtc(checkedText, out var checkedAt) || checkedAt != status.CheckedAtUtc ||
                !DiagnosticString(root, "PendingIds", out string ids) || Encoding.UTF8.GetByteCount(ids) > 2048 ||
                !DiagnosticString(root, nameof(ProviderStatus.XaiIncidentExpiryNote), out string note) || note.Length > 1000 ||
                !root.TryGetProperty(nameof(ProviderStatus.XaiRecoveryUnconfirmed), out var unconfirmed) ||
                unconfirmed.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                !root.TryGetProperty("Missing", out var items) || items.ValueKind != JsonValueKind.Array || items.GetArrayLength() > 256)
                return status;
            var pending = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var missing = new List<XaiMissingIncident>();
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !DiagnosticString(item, nameof(XaiMissingIncident.Id), out string id) ||
                    !pending.Contains(id) || !seen.Add(id) ||
                    !DiagnosticString(item, nameof(XaiMissingIncident.MissingSinceUtc), out string sinceText) ||
                    !DiagnosticUtc(sinceText, out var since) || since > checkedAt)
                    return status;
                missing.Add(new(id, since));
            }
            return status with
            {
                PendingXaiIncidentIds = ids, XaiMissingIncidents = missing.Count == 0 ? Array.Empty<XaiMissingIncident>() : missing.ToArray(),
                XaiIncidentExpiryNote = note, XaiRecoveryUnconfirmed = unconfirmed.GetBoolean()
            };
        }
        catch (JsonException) { return status; }
    }

    // Auxiliary diagnostics do not alter the schema or grow with the polling history.
    // They are committed with the cache row and applied only to that exact receipt.
    private static void SaveProviderDiagnostics(SqliteConnection connection, SqliteTransaction transaction, ProviderStatus status)
    {
        using var data = new MemoryStream();
        using (var writer = new Utf8JsonWriter(data))
        {
            writer.WriteStartObject();
            writer.WriteNumber("Version", 1);
            writer.WriteString(nameof(ProviderStatus.CheckedAtUtc), Utc(status.CheckedAtUtc));
            writer.WriteString(nameof(ProviderStatus.AssessmentIssue), status.AssessmentIssue);
            writer.WriteString(nameof(ProviderStatus.UncertainIncidentId), status.UncertainIncidentId);
            writer.WriteString(nameof(ProviderStatus.UncertainIncidentTitle), status.UncertainIncidentTitle);
            if (status.LastKnownStatusUtc is { } known)
                writer.WriteString(nameof(ProviderStatus.LastKnownStatusUtc), Utc(known));
            else writer.WriteNull(nameof(ProviderStatus.LastKnownStatusUtc));
            if (status.XaiNotice is { } notice)
            {
                int noticeBytes = JsonEncodedText.Encode(notice.Title).EncodedUtf8Bytes.Length +
                    JsonEncodedText.Encode(notice.Scope).EncodedUtf8Bytes.Length +
                    JsonEncodedText.Encode(notice.IncidentId).EncodedUtf8Bytes.Length;
                // Omit an oversized optional notice without losing the existing receipt diagnostics.
                if (writer.BytesCommitted + writer.BytesPending + noticeBytes <= MaximumProviderDiagnosticsBytes - 64)
                {
                    writer.WriteStartObject(nameof(ProviderStatus.XaiNotice));
                    writer.WriteString(nameof(XaiStatusNotice.Title), notice.Title);
                    writer.WriteString(nameof(XaiStatusNotice.Scope), notice.Scope);
                    writer.WriteString(nameof(XaiStatusNotice.IncidentId), notice.IncidentId);
                    writer.WriteEndObject();
                }
            }
            writer.WriteEndObject();
        }
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.AddWithValue("$key", ProviderDiagnosticsPrefix + status.Provider);
        if (data.Length > MaximumProviderDiagnosticsBytes)
        {
            // The core cache is still useful. Never retain diagnostics from an earlier receipt.
            command.CommandText = "DELETE FROM AppMetadata WHERE Key=$key;";
        }
        else
        {
            command.CommandText = "INSERT INTO AppMetadata(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;";
            command.Parameters.AddWithValue("$value", Encoding.UTF8.GetString(data.GetBuffer(), 0, checked((int)data.Length)));
        }
        command.ExecuteNonQuery();
    }

    private static ProviderStatus ReadProviderDiagnostics(SqliteConnection connection, ProviderStatus status)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM AppMetadata WHERE Key=$key AND length(CAST(Value AS BLOB)) <= $maximum;";
        command.Parameters.AddWithValue("$key", ProviderDiagnosticsPrefix + status.Provider);
        command.Parameters.AddWithValue("$maximum", MaximumProviderDiagnosticsBytes);
        if (command.ExecuteScalar() is string json)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("Version", out var version) &&
                    version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out int number) && number == 1 &&
                    DiagnosticString(root, nameof(ProviderStatus.CheckedAtUtc), out string checkedText) &&
                    DiagnosticUtc(checkedText, out var checkedAt) && checkedAt == status.CheckedAtUtc &&
                    DiagnosticString(root, nameof(ProviderStatus.AssessmentIssue), out string issue) &&
                    DiagnosticString(root, nameof(ProviderStatus.UncertainIncidentId), out string incidentId) &&
                    DiagnosticString(root, nameof(ProviderStatus.UncertainIncidentTitle), out string incidentTitle) &&
                    root.TryGetProperty(nameof(ProviderStatus.LastKnownStatusUtc), out var knownElement))
                {
                    DateTimeOffset? known = null;
                    if (knownElement.ValueKind != JsonValueKind.Null)
                    {
                        if (knownElement.ValueKind != JsonValueKind.String ||
                            !DiagnosticUtc(knownElement.GetString()!, out var knownAt) || knownAt > checkedAt ||
                            status.LastKnownStatus is null or OfficialStatus.Unknown or OfficialStatus.Stale)
                            return LegacyProviderDiagnostics(status);
                        known = knownAt;
                    }
                    return status with
                    {
                        AssessmentIssue = issue,
                        UncertainIncidentId = incidentId,
                        UncertainIncidentTitle = incidentTitle,
                        LastKnownStatusUtc = known,
                        XaiNotice = status.Provider == ProviderKind.Xai ? ReadXaiNotice(root) : null
                    };
                }
            }
            catch (JsonException) { /* A malformed auxiliary entry does not invalidate the core cache. */ }
        }
        return LegacyProviderDiagnostics(status);
    }

    private static XaiStatusNotice? ReadXaiNotice(JsonElement root) =>
        root.TryGetProperty(nameof(ProviderStatus.XaiNotice), out var notice) && notice.ValueKind == JsonValueKind.Object &&
        DiagnosticString(notice, nameof(XaiStatusNotice.Title), out string title) && title.Length <= 500 &&
        DiagnosticString(notice, nameof(XaiStatusNotice.Scope), out string scope) && scope.Length is > 0 and <= 500 &&
        DiagnosticString(notice, nameof(XaiStatusNotice.IncidentId), out string ids) && ids.Length <= 500
            ? new(title, scope, ids) : null;

    private static ProviderStatus LegacyProviderDiagnostics(ProviderStatus status) =>
        (status.Status is OfficialStatus.Unknown or OfficialStatus.Stale) &&
            (status.IncidentId.Length > 0 || status.IncidentTitle.Length > 0)
            ? status with
            {
                IncidentId = "",
                IncidentTitle = "",
                Reason = "이전 사건의 현재 상태·범위를 확인할 수 없음",
                UncertainIncidentId = status.IncidentId,
                UncertainIncidentTitle = status.IncidentTitle
            }
            : status;

    private static bool DiagnosticString(JsonElement root, string name, out string value)
    {
        value = "";
        if (!root.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.String) return false;
        value = item.GetString()!;
        return true;
    }

    private static bool DiagnosticUtc(string text, out DateTimeOffset value) =>
        DateTimeOffset.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out value) &&
        value.Year is >= 1970 and <= 9000;

    private async Task<T> ExecuteAsync<T>(Func<SqliteConnection, T> operation, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (schemaInitializationFailure is not null)
                    throw SchemaInitializationError(schemaInitializationFailure);
                cachedDirectory ??= Path.GetDirectoryName(Path.GetFullPath(DatabasePath));
                if (cachedDirectory is not null && !File.Exists(DatabasePath))
                    Directory.CreateDirectory(cachedDirectory);
                cachedConnectionString ??= new SqliteConnectionStringBuilder
                {
                    DataSource = DatabasePath, Mode = SqliteOpenMode.ReadWriteCreate,
                    Pooling = false, DefaultTimeout = busyTimeoutSeconds
                }.ToString();
                using SqliteConnection connection = new(cachedConnectionString);
                connection.Open();
                // A transient read error is not a failed migration. Read the
                // version before entering the backup/schema-mutation latch so
                // the next operation can recover after a temporary lock clears.
                long version;
                using (SqliteCommand schema = connection.CreateCommand())
                    version = ReadSchemaVersion(schema);
                try { EnsureSchema(connection, version); }
                catch (Exception ex) when (LatchesSchemaFailure(ex))
                {
                    // Polling must not repeatedly create whole-DB backups after a
                    // failed migration. The app owns one store; retry on restart.
                    schemaInitializationFailure = ex;
                    throw SchemaInitializationError(ex);
                }
                cancellationToken.ThrowIfCancellationRequested();
                return operation(connection);
            }, cancellationToken).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    // A failed backup verification (InvalidDataException) must also stop retries;
    // otherwise every poll would create another whole-DB backup. A newer schema is
    // rejected before any backup, so that check remains safe to repeat.
    internal static bool LatchesSchemaFailure(Exception ex) =>
        ex is SqliteException or IOException or UnauthorizedAccessException or InvalidDataException;

    private static InvalidOperationException SchemaInitializationError(Exception cause) => new(
        "데이터베이스 준비에 실패하여 자동 재시도를 중단했습니다. 원본과 pre-schema2 백업을 확인한 뒤 앱을 다시 시작하세요. " + cause.Message,
        cause);

    private static void EnsureSchema(SqliteConnection connection, long version)
    {
        using SqliteCommand command = connection.CreateCommand();
        if (version == SchemaVersion) return;

        if (version == 1) BackupBeforeMigration(connection);

        command.CommandText = "PRAGMA journal_mode=WAL;";
        command.ExecuteScalar();
        using SqliteTransaction transaction = connection.BeginTransaction();
        command.Transaction = transaction;
        // A different store/process may have migrated after the initial check.
        // Recheck while holding SQLite's write transaction before ALTER TABLE.
        version = ReadSchemaVersion(command);
        if (version == SchemaVersion)
        {
            transaction.Commit();
            return;
        }
        if (version == 0)
        {
            command.CommandText = """
            CREATE TABLE IF NOT EXISTS AppMetadata(Key TEXT PRIMARY KEY, Value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS UsageEvents(
              EventId TEXT PRIMARY KEY, Provider TEXT NOT NULL, EventType TEXT NOT NULL,
              TimestampUtc TEXT NOT NULL, ScheduleState TEXT NOT NULL,
              WeekendExtendedFullThrottle INTEGER NOT NULL, EasternUtcOffsetMinutes INTEGER NOT NULL,
              PacificUtcOffsetMinutes INTEGER NOT NULL, EasternIsDst INTEGER NOT NULL, PacificIsDst INTEGER NOT NULL,
              SchedulePolicyVersion TEXT NOT NULL, OfficialStatus TEXT NOT NULL, EffectiveRecommendation TEXT NOT NULL,
              RelevantComponent TEXT NOT NULL, IncidentId TEXT NOT NULL, UserNote TEXT NOT NULL, AppVersion TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_UsageEvents_Timestamp ON UsageEvents(TimestampUtc);
            CREATE INDEX IF NOT EXISTS IX_UsageEvents_ProviderTimestamp ON UsageEvents(Provider,TimestampUtc);
            CREATE TABLE IF NOT EXISTS ProviderStatusHistory(
              StatusId INTEGER PRIMARY KEY AUTOINCREMENT, Provider TEXT NOT NULL, CheckedAtUtc TEXT NOT NULL,
              OfficialStatus TEXT NOT NULL, EffectiveRecommendation TEXT NOT NULL, RelevantComponent TEXT NOT NULL,
              IncidentId TEXT NOT NULL, IncidentTitle TEXT NOT NULL, ScheduleStateAtCheck TEXT NOT NULL,
              LastSuccessfulCheckUtc TEXT, Source TEXT NOT NULL, Reason TEXT NOT NULL, LastKnownStatus TEXT);
            CREATE INDEX IF NOT EXISTS IX_StatusHistory_ProviderStatusId ON ProviderStatusHistory(Provider,StatusId DESC);
            CREATE INDEX IF NOT EXISTS IX_StatusHistory_Checked ON ProviderStatusHistory(CheckedAtUtc);
            CREATE TABLE IF NOT EXISTS ProviderStatusCache(
              Provider TEXT PRIMARY KEY, CheckedAtUtc TEXT NOT NULL, OfficialStatus TEXT NOT NULL,
              EffectiveRecommendation TEXT NOT NULL, RelevantComponent TEXT NOT NULL, IncidentId TEXT NOT NULL,
              IncidentTitle TEXT NOT NULL, ScheduleStateAtCheck TEXT NOT NULL, LastSuccessfulCheckUtc TEXT,
              Source TEXT NOT NULL, Reason TEXT NOT NULL, LastKnownStatus TEXT);
            """;
            command.ExecuteNonQuery();
        }
        // Additive v1 -> v2 migration. NULL deliberately means the old event did
        // not record this setting: historical classifications are never guessed.
        command.CommandText = """
            ALTER TABLE UsageEvents ADD COLUMN HolidayAdjustmentEnabled INTEGER;
            ALTER TABLE UsageEvents ADD COLUMN HolidayExtendedFullThrottle INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE UsageEvents ADD COLUMN HolidayNames TEXT NOT NULL DEFAULT '';
            INSERT INTO AppMetadata(Key,Value) VALUES('SchemaVersion','2')
              ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value;
            PRAGMA user_version=2;
            """;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    // Reads PRAGMA user_version and refuses a database written by a newer app version.
    private static long ReadSchemaVersion(SqliteCommand command)
    {
        command.CommandText = "PRAGMA user_version;";
        long version = (long)(command.ExecuteScalar() ?? 0L);
        if (version > SchemaVersion)
            throw new InvalidOperationException("이 데이터베이스는 더 새로운 AI Burger Clock 버전에서 생성되었습니다.");
        return version;
    }

    private static void BackupBeforeMigration(SqliteConnection source)
    {
        // SQLite's online backup API includes committed WAL contents; copying
        // only the .db file would not. Each migration attempt keeps a unique file.
        string original = Path.GetFullPath(source.DataSource);
        string backupPath = Path.Combine(Path.GetDirectoryName(original)!,
            Path.GetFileNameWithoutExtension(original) + ".pre-schema2-" +
            DateTimeOffset.UtcNow.ToString("yyyyMMddTHHmmssfff'Z'", CultureInfo.InvariantCulture) +
            "-" + Guid.NewGuid().ToString("N") + ".db");
        using (FileStream reserved = new(backupPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        using SqliteConnection backup = new(new SqliteConnectionStringBuilder
        {
            DataSource = backupPath, Mode = SqliteOpenMode.ReadWrite, Pooling = false, DefaultTimeout = 5
        }.ToString());
        backup.Open();
        source.BackupDatabase(backup);
        using SqliteCommand check = backup.CreateCommand();
        check.CommandText = "PRAGMA quick_check;";
        if (!string.Equals(check.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
            throw new InvalidDataException("마이그레이션 전 데이터베이스 백업 검증에 실패했습니다.");
    }

    private static void AddProviderParameters(SqliteCommand command, ProviderStatus status,
        ScheduleSnapshot schedule, Recommendation recommendation)
    {
        command.Parameters.AddWithValue("$provider", status.Provider.ToString());
        command.Parameters.AddWithValue("$checked", Utc(status.CheckedAtUtc));
        command.Parameters.AddWithValue("$official", status.Status.ToString());
        command.Parameters.AddWithValue("$recommendation", recommendation.ToString());
        command.Parameters.AddWithValue("$component", status.RelevantComponent);
        command.Parameters.AddWithValue("$incident", status.IncidentId);
        command.Parameters.AddWithValue("$title", status.IncidentTitle);
        command.Parameters.AddWithValue("$schedule", schedule.State.ToString());
        command.Parameters.AddWithValue("$success", status.LastSuccessfulCheckUtc.HasValue ? Utc(status.LastSuccessfulCheckUtc.Value) : DBNull.Value);
        command.Parameters.AddWithValue("$source", status.Source);
        command.Parameters.AddWithValue("$reason", status.Reason);
        command.Parameters.AddWithValue("$known", (object?)status.LastKnownStatus?.ToString() ?? DBNull.Value);
    }

    private static string Utc(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
    // Values are stored with ToString(); numeric text such as "7" is not a known name.
    private static T ParseName<T>(string value) where T : struct, Enum =>
        Enum.IsDefined(typeof(T), value) ? Enum.Parse<T>(value)
            : throw new FormatException($"알 수 없는 {typeof(T).Name} 값: {value}");

    private static DateTimeOffset ParseUtc(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
