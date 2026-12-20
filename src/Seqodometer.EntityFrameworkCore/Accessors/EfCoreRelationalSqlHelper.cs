using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Seqodometer;

internal static class EfCoreRelationalSqlHelper
{
    public static string NormalizeScopeKey(string? scope)
        => scope is null ? string.Empty : $"s:{scope}";

    public static string NormalizePeriodKey(string? period)
        => period is null ? string.Empty : $"p:{period}";

    [SuppressMessage(
        "Security",
        "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "Table and column identifiers originate exclusively from EF Core IEntityType metadata and are delimited via ISqlGenerationHelper; all values are parameterized.")]
    public static async Task ExecuteInsertAsync(
        DbContext db,
        Type entityClrType,
        IReadOnlyList<(string PropertyName, object? Value)> columns,
        CancellationToken ct)
    {
        var entityType = db.Model.FindEntityType(entityClrType)
            ?? throw new InvalidOperationException($"Entity type '{entityClrType.FullName}' is not mapped on '{db.GetType().FullName}'.");

        var tableName = entityType.GetTableName()
            ?? throw new InvalidOperationException($"Entity type '{entityClrType.FullName}' is not mapped to a relational table.");
        var schema = entityType.GetSchema();
        var storeObject = StoreObjectIdentifier.Table(tableName, schema);
        var sqlHelper = db.GetService<ISqlGenerationHelper>();

        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State == ConnectionState.Closed;
        if (openedHere)
        {
            await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        }

        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();

            var colSql = new StringBuilder();
            var valSql = new StringBuilder();

            for (var i = 0; i < columns.Count; i++)
            {
                var (propName, value) = columns[i];
                var property = entityType.FindProperty(propName)
                    ?? throw new InvalidOperationException($"Property '{propName}' not found on '{entityClrType.Name}'.");
                var colName = property.GetColumnName(storeObject)
                    ?? throw new InvalidOperationException($"Column mapping for '{propName}' not found on '{tableName}'.");

                if (i > 0)
                {
                    colSql.Append(", ");
                    valSql.Append(", ");
                }

                colSql.Append(sqlHelper.DelimitIdentifier(colName));
                var paramName = sqlHelper.GenerateParameterName($"p{i}");
                valSql.Append(paramName);

                var mapping = property.FindRelationalTypeMapping(storeObject);
                var dbValue = value;
                if (mapping?.Converter is { } converter)
                {
                    dbValue = converter.ConvertToProvider(value);
                }

                var param = cmd.CreateParameter();
                param.ParameterName = paramName;
                param.Value = dbValue ?? DBNull.Value;
                if (mapping?.DbType is { } dbType && dbValue is not null)
                {
                    param.DbType = dbType;
                }

                cmd.Parameters.Add(param);
            }

            var qualifiedTable = sqlHelper.DelimitIdentifier(tableName, schema);
            cmd.CommandText = $"INSERT INTO {qualifiedTable} ({colSql}) VALUES ({valSql})";
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            if (openedHere)
            {
                await db.Database.CloseConnectionAsync().ConfigureAwait(false);
            }
        }
    }

    public static bool IsUniqueConstraintViolation(DbException ex)
    {
        // PostgreSQL & ANSI SQLSTATE 23505 = unique_violation
        if (string.Equals(ex.SqlState, "23505", StringComparison.Ordinal))
        {
            return true;
        }

        var type = ex.GetType();
        var sqliteError = TryReadIntProperty(type, ex, "SqliteErrorCode");
        if (sqliteError is 19)
        {
            // Accept only SQLITE_CONSTRAINT_UNIQUE (2067) / SQLITE_CONSTRAINT_PRIMARYKEY (1555);
            // avoid swallowing trigger (1811), check (275), not-null (1299), or foreign-key (787) errors.
            var sqliteExtended = TryReadIntProperty(type, ex, "SqliteExtendedErrorCode");
            return sqliteExtended is 2067 or 1555;
        }

        var number = TryReadIntProperty(type, ex, "Number");
        // SQL Server (2601, 2627), MySQL/MariaDB (1062), Oracle (1)
        return number is 2601 or 2627 or 1062 or 1;
    }

    private static int? TryReadIntProperty(Type type, object instance, string propertyName)
    {
        var prop = type.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        if (prop is not null && prop.PropertyType == typeof(int) && prop.GetValue(instance) is int value)
        {
            return value;
        }

        return null;
    }
}
