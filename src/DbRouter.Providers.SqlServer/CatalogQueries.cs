namespace DbRouter.Providers.SqlServer;

/// <summary>
/// Queries that describe a database. They come from Aaronontheweb/mssql-mcp (Apache 2.0); the
/// schema filter is new.
/// </summary>
internal static class CatalogQueries
{
    public const string SchemaParameter = "@schema";

    public const string Schemas =
        """
        SELECT
            SCHEMA_NAME,
            SCHEMA_OWNER,
            DEFAULT_CHARACTER_SET_CATALOG,
            DEFAULT_CHARACTER_SET_SCHEMA,
            DEFAULT_CHARACTER_SET_NAME
        FROM INFORMATION_SCHEMA.SCHEMATA
        ORDER BY SCHEMA_NAME
        """;

    /// <summary>Takes <see cref="SchemaParameter"/>; null means every schema.</summary>
    public const string Tables =
        """
        SELECT
            t.TABLE_SCHEMA,
            t.TABLE_NAME,
            t.TABLE_TYPE,
            ISNULL(p.rows, 0) AS ROW_COUNT
        FROM INFORMATION_SCHEMA.TABLES t
        LEFT JOIN (
            SELECT
                SCHEMA_NAME(o.schema_id) AS schema_name,
                o.name AS table_name,
                SUM(p.rows) AS rows
            FROM sys.objects o
            JOIN sys.partitions p ON o.object_id = p.object_id
            WHERE o.type = 'U' AND p.index_id IN (0, 1)
            GROUP BY o.schema_id, o.name
        ) p ON t.TABLE_SCHEMA = p.schema_name AND t.TABLE_NAME = p.table_name
        WHERE t.TABLE_TYPE = 'BASE TABLE' AND (@schema IS NULL OR t.TABLE_SCHEMA = @schema)
        ORDER BY t.TABLE_SCHEMA, t.TABLE_NAME
        """;
}
