using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InternHub.Api.Infrastructure.Persistence;

public static class SqliteMigrationBaseline
{
    private const string HistoryTable = "__EFMigrationsHistory";

    public static void MigrateAndBaseline(this InternHubDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);

        if (!db.Database.IsSqlite())
        {
            throw new InvalidOperationException(
                "The InternHub migration baseline is currently supported only for SQLite.");
        }

        db.Database.OpenConnection();

        try
        {
            var connection = db.Database.GetDbConnection();
            if (!TableExists(connection, HistoryTable) && GetTableNames(connection).Length > 0)
            {
                using var transaction = db.Database.BeginTransaction();
                if (!TableExists(connection, HistoryTable))
                {
                    BaselineExistingDatabase(db, connection);
                }

                transaction.Commit();
            }
        }
        finally
        {
            db.Database.CloseConnection();
        }

        db.Database.Migrate();
    }

    private static void BaselineExistingDatabase(InternHubDbContext db, DbConnection connection)
    {
        var assembly = db.GetService<IMigrationsAssembly>();
        var initializer = db.GetService<IModelRuntimeInitializer>();
        var migrations = assembly.Migrations
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry =>
            {
                var migration = assembly.CreateMigration(entry.Value, db.Database.ProviderName!);
                var model = initializer.Initialize(migration.TargetModel, designTime: true);
                return (Id: entry.Key, Model: model.GetRelationalModel());
            })
            .ToArray();

        if (migrations.Length == 0)
        {
            throw new InvalidOperationException("No EF Core migrations are available for the SQLite database.");
        }

        // Limit repair eligibility to the two target schemas supported by the legacy initializer.
        var actualTables = GetTableNames(connection).ToHashSet(StringComparer.Ordinal);
        var requiresLegacyRepair = migrations
            .Where(migration => migration.Id is "20261201141340_Initial" or "20261201182554_AddSupportImpersonation")
            .Any(migration =>
                CompareSchema(migration.Model, connection, actualTables, allowLegacyGaps: true).Count == 0 &&
                CompareSchema(migration.Model, connection, actualTables).Count > 0);
        if (requiresLegacyRepair)
        {
            db.EnsureExistingSqliteSchema();
            actualTables = GetTableNames(connection).ToHashSet(StringComparer.Ordinal);
        }

        var closestMigrationId = string.Empty;
        List<string>? closestErrors = null;
        for (var index = migrations.Length - 1; index >= 0; index--)
        {
            var migration = migrations[index];
            var errors = CompareSchema(migration.Model, connection, actualTables);
            if (errors.Count == 0)
            {
                var history = db.GetService<IHistoryRepository>();
                db.Database.ExecuteSqlRaw(history.GetCreateScript());
                foreach (var applied in migrations.Take(index + 1))
                {
                    db.Database.ExecuteSqlRaw(history.GetInsertScript(
                        new HistoryRow(applied.Id, ProductInfo.GetVersion())));
                }

                return;
            }

            if (closestErrors is null || errors.Count < closestErrors.Count)
            {
                closestMigrationId = migration.Id;
                closestErrors = errors;
            }
        }

        throw new InvalidOperationException(
            $"The existing SQLite database does not match any migration. Closest migration: " +
            $"{closestMigrationId}. Schema differences: {string.Join("; ", closestErrors!)}. " +
            "Back up the database and verify the schema before starting the API.");
    }

    private static List<string> CompareSchema(
        IRelationalModel model,
        DbConnection connection,
        HashSet<string> actualTables,
        bool allowLegacyGaps = false)
    {
        var errors = new List<string>();
        var tables = model.Tables.ToArray();
        var expectedNames = tables.Select(table => table.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var unexpectedTable in actualTables.Except(expectedNames, StringComparer.Ordinal))
        {
            errors.Add($"unexpected table '{unexpectedTable}'");
        }

        foreach (var table in tables)
        {
            if (!actualTables.Contains(table.Name))
            {
                if (!allowLegacyGaps || table.Name is not ("NotificationOutboxEntries" or "AiEvaluationHistories"))
                {
                    errors.Add($"missing table '{table.Name}'");
                }

                continue;
            }

            ValidateColumns(table, connection, errors, allowLegacyGaps);
            ValidateIndexes(table, connection, errors);
            ValidateForeignKeys(table, connection, errors);
        }

        return errors;
    }

    private static void ValidateColumns(
        ITable table,
        DbConnection connection,
        ICollection<string> errors,
        bool allowLegacyGaps)
    {
        var actualColumns = new Dictionary<string, (string Type, bool NotNull, int PrimaryKey)>(
            StringComparer.Ordinal);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA table_xinfo({QuoteIdentifier(table.Name)});";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                actualColumns[reader.GetString(1)] = (
                    reader.GetString(2),
                    reader.GetInt32(3) != 0,
                    reader.GetInt32(5));
            }
        }

        var expectedNames = table.Columns.Select(column => column.Name)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var unexpectedColumn in actualColumns.Keys.Except(
                     expectedNames,
                     StringComparer.Ordinal))
        {
            errors.Add($"unexpected column '{table.Name}.{unexpectedColumn}'");
        }

        foreach (var column in table.Columns)
        {
            if (!actualColumns.TryGetValue(column.Name, out var actual))
            {
                if (!allowLegacyGaps || table.Name != "Offers" || column.Name != "RecruiterId")
                {
                    errors.Add($"missing column '{table.Name}.{column.Name}'");
                }
                continue;
            }

            if (!string.Equals(
                    actual.Type,
                    column.StoreType,
                    StringComparison.OrdinalIgnoreCase) ||
                actual.NotNull != !column.IsNullable)
            {
                errors.Add($"column definition differs for '{table.Name}.{column.Name}'");
            }
        }

        var expectedPrimaryKey = table.PrimaryKey?.Columns
            .Select(column => column.Name)
            .ToArray() ?? [];
        var actualPrimaryKey = actualColumns
            .Where(column => column.Value.PrimaryKey > 0)
            .OrderBy(column => column.Value.PrimaryKey)
            .Select(column => column.Key)
            .ToArray();

        if (!expectedPrimaryKey.SequenceEqual(actualPrimaryKey, StringComparer.Ordinal))
        {
            errors.Add($"primary key differs for '{table.Name}'");
        }
    }

    private static void ValidateIndexes(
        ITable table,
        DbConnection connection,
        ICollection<string> errors)
    {
        var uniqueConstraintIndexes = new List<string>();
        var actualIndexes = new Dictionary<string, (bool Unique, bool Partial)>(
            StringComparer.Ordinal);

        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA index_list({QuoteIdentifier(table.Name)});";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.GetString(1);
                var origin = reader.GetString(3);
                if (origin == "u")
                {
                    uniqueConstraintIndexes.Add(name);
                }
                else if (origin != "pk")
                {
                    actualIndexes[name] = (reader.GetInt32(2) != 0, reader.GetInt32(4) != 0);
                }
            }
        }

        var expectedUniqueKeys = table.UniqueConstraints
            .Where(key => key != table.PrimaryKey)
            .Select(key => string.Join("|", key.Columns.Select(column => column.Name)))
            .Order(StringComparer.Ordinal);
        var actualUniqueKeys = uniqueConstraintIndexes
            .Select(name => string.Join("|", GetIndexColumns(connection, name).Select(column => column.Name)))
            .Order(StringComparer.Ordinal);
        if (!expectedUniqueKeys.SequenceEqual(actualUniqueKeys, StringComparer.Ordinal))
        {
            errors.Add($"unique keys differ for '{table.Name}'");
        }

        var expectedNames = table.Indexes.Select(index => index.Name)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var missingIndex in expectedNames.Except(actualIndexes.Keys, StringComparer.Ordinal))
        {
            errors.Add($"missing index '{missingIndex}'");
        }

        foreach (var unexpectedIndex in actualIndexes.Keys.Except(expectedNames, StringComparer.Ordinal))
        {
            errors.Add($"unexpected index '{unexpectedIndex}'");
        }

        foreach (var index in table.Indexes)
        {
            if (!actualIndexes.TryGetValue(index.Name, out var actual))
            {
                continue;
            }

            if (actual.Unique != index.IsUnique || actual.Partial != (index.Filter is not null))
            {
                errors.Add($"index definition differs for '{index.Name}'");
                continue;
            }

            var descending = index.IsDescending;
            var expectedColumns = index.Columns.Select((column, position) =>
                (Name: (string?)column.Name, Descending: descending is not null &&
                    (descending.Count == 0 || descending[position])));
            if (!GetIndexColumns(connection, index.Name).SequenceEqual(expectedColumns))
            {
                errors.Add($"index columns differ for '{index.Name}'");
            }

            if (index.Filter is not null &&
                !SqlTokens(GetIndexSql(connection, index.Name)).SkipWhile(token => token != "WHERE")
                    .Skip(1).SequenceEqual(SqlTokens(index.Filter), StringComparer.Ordinal))
            {
                errors.Add($"index filter differs for '{index.Name}'");
            }
        }
    }

    private static void ValidateForeignKeys(
        ITable table,
        DbConnection connection,
        ICollection<string> errors)
    {
        var expected = table.ForeignKeyConstraints
            .Select(foreignKey => string.Join(
                "|",
                foreignKey.PrincipalTable.Name,
                string.Join(",", foreignKey.Columns.Select(column => column.Name)),
                string.Join(",", foreignKey.PrincipalColumns.Select(column => column.Name)),
                "NO ACTION",
                DeleteActions[foreignKey.OnDeleteAction]))
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        var actual = GetForeignKeys(connection, table.Name)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        if (!expected.SequenceEqual(actual, StringComparer.OrdinalIgnoreCase))
        {
            errors.Add($"foreign keys differ for '{table.Name}'");
        }
    }

    private static string[] GetTableNames(DbConnection connection)
    {
        var names = new List<string>();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT name FROM sqlite_master
            WHERE type = 'table' AND name NOT GLOB 'sqlite_*'
              AND name NOT IN ('__EFMigrationsHistory', '__EFMigrationsLock');
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names.ToArray();
    }

    private static (string? Name, bool Descending)[] GetIndexColumns(DbConnection connection, string indexName)
    {
        var columns = new List<(string? Name, bool Descending)>();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA index_xinfo({QuoteIdentifier(indexName)});";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (reader.GetInt32(5) != 0)
            {
                columns.Add((reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetInt32(3) != 0));
            }
        }

        return columns.ToArray();
    }

    private static string GetIndexSql(DbConnection connection, string indexName)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT sql FROM sqlite_master WHERE type = 'index' AND name = @indexName;";
        AddParameter(command, "@indexName", indexName);
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }

    private static string[] GetForeignKeys(DbConnection connection, string tableName)
    {
        var rows = new List<(int Id, int Sequence, string Table, string From, string To, string OnUpdate, string OnDelete)>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA foreign_key_list({QuoteIdentifier(tableName)});";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                rows.Add((
                    reader.GetInt32(0),
                    reader.GetInt32(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                    reader.GetString(5),
                    reader.GetString(6)));
            }
        }

        return rows
            .GroupBy(row => row.Id)
            .Select(group =>
            {
                var orderedRows = group.OrderBy(row => row.Sequence).ToArray();
                return string.Join(
                    "|",
                    orderedRows[0].Table,
                    string.Join(",", orderedRows.Select(row => row.From)),
                    string.Join(",", orderedRows.Select(row => row.To)),
                    orderedRows[0].OnUpdate,
                    orderedRows[0].OnDelete);
            })
            .ToArray();
    }

    private static bool TableExists(DbConnection connection, string tableName)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = @tableName;";
        AddParameter(command, "@tableName", tableName);
        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }

    private static readonly IReadOnlyDictionary<ReferentialAction, string> DeleteActions =
        new Dictionary<ReferentialAction, string>
        {
            [ReferentialAction.NoAction] = "NO ACTION",
            [ReferentialAction.Cascade] = "CASCADE",
            [ReferentialAction.Restrict] = "RESTRICT",
            [ReferentialAction.SetNull] = "SET NULL",
            [ReferentialAction.SetDefault] = "SET DEFAULT"
        };

    private static IEnumerable<string> SqlTokens(string sql) =>
        Regex.Matches(sql, """'(?:''|[^'])*'|"(?:""|[^"])*"|\[[^\]]*\]|\w+|[^\s]""")
            .Select(token => token.Value[0] == '\''
                ? token.Value
                : token.Value.Trim('"', '[', ']').ToUpperInvariant());

    private static string QuoteIdentifier(string identifier) =>
        $"\"{identifier.Replace("\"", "\"\"")}\"";

    private static void AddParameter(
        DbCommand command,
        string name,
        object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
