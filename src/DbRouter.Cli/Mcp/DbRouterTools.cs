using System.ComponentModel;
using DbRouter.Cli.Output;
using DbRouter.Core.Providers;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DbRouter.Cli.Mcp;

/// <summary>The tools the agent sees. Their number does not depend on the connections.</summary>
[McpServerToolType]
public sealed class DbRouterTools(
    ConnectionCatalog catalog, ProviderRegistry providers, ToolCallPipeline pipeline, QueryOptions options, CallNotice notice)
{
    private const string None = "-";

    [McpServerTool(Name = "list_connections", ReadOnly = true, OpenWorld = false)]
    [Description(
        "List the database connections you can use, with their tenant (client), engine, environment and access "
        + "(read-only or read-write). Call it first: the other tools need one of these names.")]
    public Task<CallToolResult> ListConnections(
        [Description("Show only the connections of this tenant (client).")] string? tenant = null,
        CancellationToken cancellationToken = default) =>
        pipeline.RunAsync("list_connections", null, null, token => ListAsync(tenant, token), cancellationToken);

    [McpServerTool(Name = "execute_sql", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description(
        "Run T-SQL on one Microsoft SQL Server connection and return the rows as a text table. "
        + "Read-only connections accept only SELECT, DECLARE, SET @variable and these procedures: sp_help, sp_helptext, "
        + "sp_helpindex, sp_helpconstraint, sp_columns, sp_tables, sp_fkeys, sp_pkeys, sp_describe_first_result_set. "
        + "Each call is separate: temporary tables and variables do not last until the next one, so put related "
        + "statements in one call; every result comes back. Do not use GO. Long results are cut and say so: select only the columns and rows you need.")]
    public Task<CallToolResult> ExecuteSql(
        [Description("Connection name, as shown by list_connections.")] string connection,
        [Description("The T-SQL to run, with no explanations or markdown.")] string sql,
        IProgress<ProgressNotificationValue>? progress = null,
        CancellationToken cancellationToken = default)
    {
        notice.Announce(progress, connection, sql);
        return pipeline.RunAsync("execute_sql", connection, sql, token => ExecuteAsync(connection, sql, token), cancellationToken);
    }

    [McpServerTool(Name = "list_schemas", ReadOnly = true, OpenWorld = false)]
    [Description("List the schemas of one connection's database, with their owner.")]
    public Task<CallToolResult> ListSchemas(
        [Description("Connection name, as shown by list_connections.")] string connection,
        IProgress<ProgressNotificationValue>? progress = null,
        CancellationToken cancellationToken = default)
    {
        notice.Announce(progress, connection);
        return pipeline.RunAsync("list_schemas", connection, null, token => SchemasAsync(connection, token), cancellationToken);
    }

    [McpServerTool(Name = "list_tables", ReadOnly = true, OpenWorld = false)]
    [Description(
        "List the tables of one connection's database, with their schema and approximate row count. "
        + "For the columns of a table, run sp_help or sp_columns with execute_sql.")]
    public Task<CallToolResult> ListTables(
        [Description("Connection name, as shown by list_connections.")] string connection,
        [Description("Show only the tables of this schema.")] string? schema = null,
        IProgress<ProgressNotificationValue>? progress = null,
        CancellationToken cancellationToken = default)
    {
        notice.Announce(progress, connection);
        return pipeline.RunAsync("list_tables", connection, null, token => TablesAsync(connection, schema, token), cancellationToken);
    }

    private async Task<ToolOutput> SchemasAsync(string connection, CancellationToken cancellationToken) =>
        Output(await OnConnectionAsync(
            connection,
            (provider, target) => provider.ListSchemasAsync(target, options, cancellationToken),
            cancellationToken));

    private async Task<ToolOutput> TablesAsync(string connection, string? schema, CancellationToken cancellationToken)
    {
        schema = string.IsNullOrWhiteSpace(schema) ? null : schema.Trim();
        var result = await OnConnectionAsync(
            connection,
            (provider, target) => provider.ListTablesAsync(target, schema, options, cancellationToken),
            cancellationToken);
        return result.RowCount > 0
            ? Output(result)
            : new ToolOutput(schema is null ? "No tables found." : $"No tables found in schema '{TableWriter.Clean(schema)}'.", 0);
    }

    /// <summary>
    /// Runs something on a connection. If the login fails, nothing ran: when the password was
    /// changed at the source meanwhile, it is tried once more with the new one.
    /// </summary>
    private async Task<QueryResult> OnConnectionAsync(
        string connection,
        Func<IDatabaseProvider, RoutedConnection, Task<QueryResult>> action,
        CancellationToken cancellationToken)
    {
        var target = await catalog.GetAsync(connection, cancellationToken);
        try
        {
            return await action(providers.For(target.Engine), target);
        }
        catch (QueryException error) when (error.Kind == QueryErrorKind.LoginFailed)
        {
            if (await catalog.RefreshAsync(target, cancellationToken) is not { } current)
            {
                throw;
            }

            return await action(providers.For(current.Engine), current);
        }
    }

    private ToolOutput Output(QueryResult result) => new(ResultTableFormatter.Format(result, options), result.RowCount);

    private async Task<ToolOutput> ListAsync(string? tenant, CancellationToken cancellationToken)
    {
        var connections = await catalog.ListAsync(cancellationToken);
        if (connections.Count == 0)
        {
            return new ToolOutput(catalog.EmptyHint, 0);
        }

        if (!string.IsNullOrWhiteSpace(tenant))
        {
            var wanted = connections
                .Where(c => string.Equals(c.Tenant?.Value, tenant.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (wanted.Count == 0)
            {
                var tenants = connections
                    .Select(c => c.Tenant)
                    .OfType<Core.Names.Name>()
                    .Distinct()
                    .Select(t => t.Value)
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                return new ToolOutput(
                    $"No connections for that tenant. Existing tenants: {(tenants.Count == 0 ? "none" : string.Join(", ", tenants))}", 0);
            }

            connections = wanted;
        }

        var text = new StringWriter { NewLine = "\n" };
        TableWriter.Write(
            text,
            ["NAME", "TENANT", "ENGINE", "ENV", "ACCESS", "AVAILABLE"],
            connections.Select(c => (string[])
            [
                c.Name,
                c.Tenant?.Value ?? None,
                c.Engine?.Id ?? None,
                c.Environment?.Value ?? None,
                c.ReadOnly switch { true => "read-only", false => "read-write", null => None },
                c.UnavailableReason is null ? "yes" : $"no: {c.UnavailableReason}",
            ]));
        return new ToolOutput(text.ToString().TrimEnd('\n'), connections.Count);
    }

    private async Task<ToolOutput> ExecuteAsync(string connection, string sql, CancellationToken cancellationToken) =>
        Output(await OnConnectionAsync(
            connection,
            (provider, target) => string.IsNullOrWhiteSpace(sql)
                ? throw new QueryException(QueryErrorKind.EmptySql, "The SQL is empty.")
                : provider.ExecuteAsync(target, sql, options, cancellationToken),
            cancellationToken));
}
