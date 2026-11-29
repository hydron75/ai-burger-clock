using Microsoft.Data.Sqlite;

namespace AiBurgerClock;

internal sealed partial class UsageStore
{
    private const string QuotaCycleColumns = """
        Provider, WindowId, Label, WindowMinutes, CycleResetUtc, FirstSeenUtc, LastSeenUtc,
        MaxUsedPercent, LastUsedPercent, Samples, EndedEarly, ClosedAtUtc, FirstResetPrecisionMinutes
        """;

    internal Task RecordQuotaHistoryAsync(QuotaHistorySample sample, CancellationToken cancellationToken = default)
    {
        if (!QuotaHistory.Providers.Contains(sample.Reading.Provider)) return Task.CompletedTask;
        return ExecuteAsync(connection =>
        {
            using var transaction = connection.BeginTransaction();
            if (!HasQuotaCycles(connection, transaction))
            {
                if (!sample.Reading.Windows.Any(window => window is { UsedPercent: > 0, ResetsAtUtc: not null }))
                    return false;
                using var create = connection.CreateCommand();
                create.Transaction = transaction;
                create.CommandText = """
                    CREATE TABLE QuotaCycles (
                        Provider TEXT NOT NULL, WindowId TEXT NOT NULL, Label TEXT NOT NULL, WindowMinutes INTEGER,
                        CycleResetUtc TEXT NOT NULL, FirstSeenUtc TEXT NOT NULL, LastSeenUtc TEXT NOT NULL,
                        MaxUsedPercent REAL NOT NULL, LastUsedPercent REAL NOT NULL, Samples INTEGER NOT NULL,
                        EndedEarly INTEGER NOT NULL, ClosedAtUtc TEXT, FirstResetPrecisionMinutes INTEGER,
                        PRIMARY KEY (Provider, WindowId, CycleResetUtc)
                    );
                    CREATE UNIQUE INDEX QuotaCycles_OneOpen ON QuotaCycles (Provider, WindowId) WHERE ClosedAtUtc IS NULL;
                    CREATE INDEX QuotaCycles_Retention ON QuotaCycles (ClosedAtUtc) WHERE ClosedAtUtc IS NOT NULL;
                    """;
                create.ExecuteNonQuery();
            }

            var provider = sample.Reading.Provider;
            foreach (var window in sample.Reading.Windows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var latest = ReadLatestQuotaCycle(connection, transaction, provider, window.Id);
                var (closed, open) = QuotaHistory.Apply(latest, provider, window, sample.SeenAtUtc,
                    sample.ResetPrecisionFor(window.Id));
                if (closed is not null) SaveQuotaCycle(connection, transaction, closed);
                if (open is not null) SaveQuotaCycle(connection, transaction, open);
            }

            using var prune = connection.CreateCommand();
            prune.Transaction = transaction;
            prune.CommandText = "DELETE FROM QuotaCycles WHERE ClosedAtUtc < $cutoff;";
            prune.Parameters.AddWithValue("$cutoff", Utc(sample.SeenAtUtc.ToUniversalTime().AddDays(-QuotaHistory.RetentionDays)));
            prune.ExecuteNonQuery();
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return true;
        }, cancellationToken);
    }

    internal Task<IReadOnlyList<QuotaCycle>> ReadQuotaCyclesAsync(DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<QuotaCycle>>(connection =>
        {
            using var transaction = connection.BeginTransaction(deferred: true);
            if (!HasQuotaCycles(connection, transaction)) return [];
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT " + QuotaCycleColumns + """
                 FROM QuotaCycles
                 WHERE ClosedAtUtc IS NULL OR ClosedAtUtc >= $cutoff
                 ORDER BY Provider, WindowId, CycleResetUtc;
                """;
            command.Parameters.AddWithValue("$cutoff", Utc(nowUtc.ToUniversalTime().AddDays(-QuotaHistory.RetentionDays)));
            using var reader = command.ExecuteReader();
            var cycles = new List<QuotaCycle>();
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                cycles.Add(ReadQuotaCycle(reader));
            }
            return cycles;
        }, cancellationToken);

    private static bool HasQuotaCycles(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM sqlite_schema WHERE type='table' AND name='QuotaCycles';";
        return command.ExecuteScalar() is not null;
    }

    private static QuotaCycle? ReadLatestQuotaCycle(SqliteConnection connection, SqliteTransaction transaction,
        QuotaProvider provider, string windowId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT " + QuotaCycleColumns + """
             FROM QuotaCycles WHERE Provider=$provider AND WindowId=$window
             ORDER BY CycleResetUtc DESC LIMIT 1;
            """;
        command.Parameters.AddWithValue("$provider", provider.ToString());
        command.Parameters.AddWithValue("$window", windowId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadQuotaCycle(reader) : null;
    }

    private static QuotaCycle ReadQuotaCycle(SqliteDataReader reader) => new(
        ParseName<QuotaProvider>(reader.GetString(0)), reader.GetString(1), reader.GetString(2),
        reader.IsDBNull(3) ? null : reader.GetInt32(3), ParseUtc(reader.GetString(4)),
        ParseUtc(reader.GetString(5)), ParseUtc(reader.GetString(6)), reader.GetDouble(7), reader.GetDouble(8),
        reader.GetInt64(9), reader.GetBoolean(10), reader.IsDBNull(11) ? null : ParseUtc(reader.GetString(11)),
        reader.IsDBNull(12) ? null : reader.GetInt32(12));

    private static void SaveQuotaCycle(SqliteConnection connection, SqliteTransaction transaction, QuotaCycle cycle)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO QuotaCycles (" + QuotaCycleColumns + """
            ) VALUES ($provider, $window, $label, $minutes, $reset, $first, $last, $max, $used, $samples, $early, $closed, $precision)
            ON CONFLICT (Provider, WindowId, CycleResetUtc) DO UPDATE SET
                Label=excluded.Label, WindowMinutes=excluded.WindowMinutes, LastSeenUtc=excluded.LastSeenUtc,
                MaxUsedPercent=excluded.MaxUsedPercent, LastUsedPercent=excluded.LastUsedPercent, Samples=excluded.Samples,
                EndedEarly=excluded.EndedEarly, ClosedAtUtc=excluded.ClosedAtUtc;
            """;
        command.Parameters.AddWithValue("$provider", cycle.Provider.ToString());
        command.Parameters.AddWithValue("$window", cycle.WindowId);
        command.Parameters.AddWithValue("$label", cycle.Label);
        command.Parameters.AddWithValue("$minutes", (object?)cycle.WindowMinutes ?? DBNull.Value);
        command.Parameters.AddWithValue("$reset", Utc(cycle.CycleResetUtc));
        command.Parameters.AddWithValue("$first", Utc(cycle.FirstSeenUtc));
        command.Parameters.AddWithValue("$last", Utc(cycle.LastSeenUtc));
        command.Parameters.AddWithValue("$max", cycle.MaxUsedPercent);
        command.Parameters.AddWithValue("$used", cycle.LastUsedPercent);
        command.Parameters.AddWithValue("$samples", cycle.Samples);
        command.Parameters.AddWithValue("$early", cycle.EndedEarly);
        command.Parameters.AddWithValue("$closed", cycle.ClosedAtUtc is { } closed ? Utc(closed) : DBNull.Value);
        command.Parameters.AddWithValue("$precision", (object?)cycle.FirstResetPrecisionMinutes ?? DBNull.Value);
        command.ExecuteNonQuery();
    }
}
