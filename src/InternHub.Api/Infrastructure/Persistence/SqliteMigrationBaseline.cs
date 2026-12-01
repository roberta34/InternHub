using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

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

        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;

        if (shouldClose)
        {
            connection.Open();
        }

        try
        {
            var applicationTableCount = ExecuteScalarInt(
                connection,
                """
                SELECT COUNT(*)
                FROM sqlite_master
                WHERE type = 'table'
                  AND name NOT LIKE 'sqlite_%'
                  AND name <> '__EFMigrationsHistory';
                """);

            if (applicationTableCount > 0 && !HasInitialMigration(connection, db))
            {
                db.EnsureExistingSqliteSchema();
                var matchesCurrentModel = TryValidateCurrentModelSchema(db, connection, out var currentModelErrors);
                if (matchesCurrentModel)
                {
                    RecordMigrations(connection, db.Database.GetMigrations().ToArray());
                }
                else if (TryValidateInitialBaselineSchema(db, connection))
                {
                    var initialMigrationId = db.Database.GetMigrations().FirstOrDefault()
                        ?? throw new InvalidOperationException(
                            "No EF Core migrations are available for the SQLite database.");
                    RecordMigrations(connection, [initialMigrationId]);
                }
                else
                {
                    throw new InvalidOperationException(
                        "The existing SQLite database does not match the Initial migration baseline: " +
                        string.Join("; ", currentModelErrors) +
                        ". Back up the database, complete the documented additive repairs, and verify " +
                        "the schema before starting the API.");
                }
            }
        }
        finally
        {
            if (shouldClose)
            {
                connection.Close();
            }
        }

        db.Database.Migrate();
        db.EnsureExistingSqliteSchema();
    }

    private static bool HasInitialMigration(
        DbConnection connection,
        InternHubDbContext db)
    {
        if (!TableExists(connection, HistoryTable))
        {
            return false;
        }

        var initialMigrationId = db.Database.GetMigrations().FirstOrDefault();
        if (initialMigrationId is null)
        {
            throw new InvalidOperationException(
                "No EF Core migrations are available for the SQLite database.");
        }

        using var command = connection.CreateCommand();
        command.CommandText =
            """SELECT COUNT(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" = @migrationId;""";
        AddParameter(command, "@migrationId", initialMigrationId);
        return Convert.ToInt32(command.ExecuteScalar()) == 1;
    }

    private static readonly HashSet<string> PostInitialAdditiveTables = new(StringComparer.Ordinal)
    {
        "ImpersonationSessions",
        "ImpersonationAuditRecords"
    };

    private static bool TryValidateCurrentModelSchema(
        InternHubDbContext db,
        DbConnection connection,
        out List<string> errors)
    {
        errors = [];
        var modelTables = db.Model.GetRelationalModel().Tables;
        var expectedTableNames = modelTables
            .Select(table => table.Name)
            .ToHashSet(StringComparer.Ordinal);
        var actualTableNames = GetTableNames(connection);

        foreach (var missingTable in expectedTableNames.Except(
                     actualTableNames,
                     StringComparer.Ordinal))
        {
            errors.Add($"missing table '{missingTable}'");
        }

        foreach (var table in modelTables)
        {
            if (!actualTableNames.Contains(table.Name))
            {
                continue;
            }

            ValidateColumns(table, connection, errors);
            ValidateIndexes(table, connection, errors);
            ValidateForeignKeys(table, connection, errors);
        }

        return errors.Count == 0;
    }

    private static bool TryValidateInitialBaselineSchema(
        InternHubDbContext db,
        DbConnection connection)
    {
        var errors = new List<string>();
        var actualTableNames = GetTableNames(connection);

        if (actualTableNames.Any(PostInitialAdditiveTables.Contains))
        {
            return false;
        }

        var initialModelTables = db.Model.GetRelationalModel().Tables
            .Where(table => !PostInitialAdditiveTables.Contains(table.Name))
            .ToArray();

        var expectedTableNames = initialModelTables
            .Select(table => table.Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var missingTable in expectedTableNames.Except(
                     actualTableNames,
                     StringComparer.Ordinal))
        {
            errors.Add($"missing table '{missingTable}'");
        }

        foreach (var table in initialModelTables)
        {
            if (!actualTableNames.Contains(table.Name))
            {
                continue;
            }

            ValidateColumns(table, connection, errors);
            ValidateIndexes(table, connection, errors);
            ValidateForeignKeys(table, connection, errors);
        }

        return errors.Count == 0;
    }

    private static void ValidateColumns(
        ITable table,
        DbConnection connection,
        ICollection<string> errors)
    {
        var actualColumns = new Dictionary<string, (string Type, bool NotNull, int PrimaryKey)>(
            StringComparer.Ordinal);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA table_info({QuoteIdentifier(table.Name)});";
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
                errors.Add($"missing column '{table.Name}.{column.Name}'");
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
        var actualIndexes = new Dictionary<string, (bool Unique, bool Partial)>(
            StringComparer.Ordinal);

        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA index_list({QuoteIdentifier(table.Name)});";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.GetString(1);
                if (!name.StartsWith("sqlite_autoindex_", StringComparison.Ordinal))
                {
                    actualIndexes[name] = (reader.GetInt32(2) != 0, reader.GetInt32(4) != 0);
                }
            }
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

            if (!GetIndexColumns(connection, index.Name).SequenceEqual(
                    index.Columns.Select(column => column.Name),
                    StringComparer.Ordinal))
            {
                errors.Add($"index columns differ for '{index.Name}'");
            }

            if (index.Filter is not null &&
                !NormalizeSql(GetIndexSql(connection, index.Name)).Contains(
                    NormalizeSql(index.Filter),
                    StringComparison.OrdinalIgnoreCase))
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
                GetDeleteAction(foreignKey.OnDeleteAction.ToString())))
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
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names.ToArray();
    }

    private static string[] GetIndexColumns(DbConnection connection, string indexName)
    {
        var columns = new List<string>();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA index_info({QuoteIdentifier(indexName)});";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            columns.Add(reader.GetString(2));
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
        var rows = new List<(int Id, int Sequence, string Table, string From, string To, string OnDelete)>();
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
                    reader.GetString(4),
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
                    orderedRows[0].OnDelete.ToUpperInvariant());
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

    private static int ExecuteScalarInt(DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void RecordMigrations(
        DbConnection connection,
        IReadOnlyList<string> migrationIds)
    {
        if (migrationIds.Count == 0)
        {
            throw new InvalidOperationException(
                "No EF Core migrations are available for the SQLite database.");
        }

        var productVersion = typeof(DbContext).Assembly.GetName().Version?.ToString(3)
            ?? throw new InvalidOperationException(
                "The EF Core product version could not be determined.");

        using (var createTable = connection.CreateCommand())
        {
            createTable.CommandText =
                """
                CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                    "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                    "ProductVersion" TEXT NOT NULL
                );
                """;
            createTable.ExecuteNonQuery();
        }

        foreach (var migrationId in migrationIds)
        {
            using var insert = connection.CreateCommand();
            insert.CommandText =
                """
                INSERT OR IGNORE INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                VALUES (@migrationId, @productVersion);
                """;
            AddParameter(insert, "@migrationId", migrationId);
            AddParameter(insert, "@productVersion", productVersion);
            insert.ExecuteNonQuery();
        }
    }

    private static string GetDeleteAction(string action) =>
        action switch
        {
            "Cascade" => "CASCADE",
            "Restrict" => "RESTRICT",
            "SetNull" => "SET NULL",
            "SetDefault" => "SET DEFAULT",
            _ => "NO ACTION"
        };

    private static string NormalizeSql(string sql) =>
        new string(sql
            .Where(character => !char.IsWhiteSpace(character) &&
                                character is not '"' and not '[' and not ']')
            .ToArray());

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
