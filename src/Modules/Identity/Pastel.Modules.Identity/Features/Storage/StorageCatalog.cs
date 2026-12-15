using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Pastel.Modules.Identity.Persistence;

namespace Pastel.Modules.Identity.Features.Storage;

/// <summary>
/// Lee del catálogo de PostgreSQL cuánto ocupa la base y cada esquema. Es de plataforma (no de un módulo): consulta <c>pg_class</c> y
/// <c>pg_namespace</c>, que no son tablas de ninguna app, y no lee datos de los módulos. Solo lectura estricta: cada consulta
/// corre en su propia transacción <c>READ ONLY</c> con <c>statement_timeout</c>, y el SQL es constante (sin datos interpolados).
/// Si el rol de la base (en Neon, el de la aplicación) no puede leer algo, esa parte se marca como no disponible y el resto se muestra.
/// </summary>
internal sealed class StorageCatalog(IdentityDbContext db, ILogger<StorageCatalog> logger)
{
    private const string DatabaseSizeSql = "SELECT pg_database_size(current_database())";

    // Un esquema sin tablas aparece con `relname` nulo. Los componentes salen de pg_table_size (tabla + FSM + VM + TOAST): al
    // restar el TOAST (con su índice) queda la tabla; pg_indexes_size son los índices. Las filas son la estimación del planificador.
    private const string RelationsSql = """
        SELECT
            n.nspname::text AS schema_name,
            c.relname::text AS table_name,
            coalesce(greatest(c.reltuples, 0), 0)::bigint AS estimated_rows,
            coalesce(pg_table_size(c.oid) - coalesce(pg_total_relation_size(nullif(c.reltoastrelid, 0)), 0), 0)::bigint AS table_bytes,
            coalesce(pg_indexes_size(c.oid), 0)::bigint AS index_bytes,
            coalesce(pg_total_relation_size(nullif(c.reltoastrelid, 0)), 0)::bigint AS toast_bytes
        FROM pg_namespace AS n
        LEFT JOIN pg_class AS c ON c.relnamespace = n.oid AND c.relkind IN ('r', 'p', 'm')
        WHERE n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'
        ORDER BY n.nspname, c.relname
        LIMIT 5000
        """;

    public async Task<StorageReading> ReadAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var connection = db.Database.GetDbConnection();
            var (bytes, bytesIssue) = await RunAsync<long?>(
                connection, DatabaseSizeSql, async reader => await reader.ReadAsync(cancellationToken) ? reader.GetInt64(0) : null, cancellationToken);
            var (relations, relationsIssue) = await RunAsync<IReadOnlyList<StorageRelationRow>>(
                connection, RelationsSql, async reader => await ReadRelationsAsync(reader, cancellationToken), cancellationToken);
            return new StorageReading(bytes, bytesIssue, relations, relationsIssue);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<IReadOnlyList<StorageRelationRow>> ReadRelationsAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        var rows = new List<StorageRelationRow>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new StorageRelationRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetInt64(2),
                reader.GetInt64(3),
                reader.GetInt64(4),
                reader.GetInt64(5)));
        }

        return rows;
    }

    /// <summary>Una consulta en una transacción de solo lectura. Un error de PostgreSQL no tumba el panel: se devuelve como «no disponible».</summary>
    private async Task<(T? Value, string? Issue)> RunAsync<T>(
        DbConnection connection, string sql, Func<DbDataReader, Task<T?>> read, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            await using (var guard = connection.CreateCommand())
            {
                guard.Transaction = transaction;
                guard.CommandText = "SET TRANSACTION READ ONLY; SET LOCAL statement_timeout = '8s'";
                await guard.ExecuteNonQueryAsync(cancellationToken);
            }

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var value = await read(reader);
            await reader.CloseAsync();
            await transaction.CommitAsync(cancellationToken);
            return (value, null);
        }
        catch (PostgresException ex)
        {
            // Solo el código SQLSTATE: el mensaje de PostgreSQL puede nombrar objetos internos y no se muestra ni se registra.
            logger.LogWarning("La lectura del catálogo de almacenamiento no está disponible (SQLSTATE {SqlState})", ex.SqlState);
            return (default, ex.SqlState == PostgresErrorCodes.InsufficientPrivilege ? StorageIssues.Permission : StorageIssues.Unavailable);
        }
    }
}
