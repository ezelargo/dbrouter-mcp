using System.ComponentModel;
using DbRouter.Cli.Output;
using DbRouter.Core.Providers;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DbRouter.Cli.Mcp;

/// <summary>The tools the agent sees. Their number does not depend on the connections.</summary>
[McpServerToolType]
public sealed class DbRouterTools(
    ConnectionCatalog catalog, ProviderRegistry providers, ToolCallPipeline pipeline, QueryOptions options)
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
        + "Do not use GO. Long results are cut and say so: select only the columns and rows you need.")]
    public Task<CallToolResult> ExecuteSql(
        [Description("Connection name, as shown by list_connections.")] string connection,
        [Description("The T-SQL to run, with no explanations or markdown.")] string sql,
        CancellationToken cancellationToken = default) =>
        pipeline.RunAsync("execute_sql", connection, sql, token => ExecuteAsync(connection, sql, token), cancellationToken);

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

    private async Task<ToolOutput> ExecuteAsync(string connection, string sql, CancellationToken cancellationToken)
    {
        var target = await catalog.GetAsync(connection, cancellationToken);
        if (string.IsNullOrWhiteSpace(sql))
        {
            throw new QueryException(QueryErrorKind.EmptySql, "The SQL is empty.");
        }

        var result = await providers.For(target.Engine).ExecuteAsync(target, sql, options, cancellationToken);
        return new ToolOutput(ResultTableFormatter.Format(result, options), result.RowCount);
    }
}
