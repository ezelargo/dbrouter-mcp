using System.Reflection;
using DbRouter.Cli.Mcp.Management;
using DbRouter.Core.Providers;
using DbRouter.Core.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DbRouter.Cli.Mcp;

/// <summary>Runs the MCP server on standard input and output until the agent closes it.</summary>
public static class McpServerHost
{
    // Codex reads the first 512 characters, so the text stays under that.
    private const string Usage =
        "Gives access to many databases by connection name. Call list_connections to see the names, their tenant "
        + "(client), environment and access, then pass a name to the other tools. Check the environment before changing "
        + "data. Never ask for a connection string or a password. ";

    internal const string Instructions = Usage + "Connections are managed outside this server.";

    internal const string ManagementInstructions = Usage
        + "To change the stored connections use add_connection and remove_connection: the developer confirms in a window "
        + "on their computer.";

    public static async Task<int> RunAsync(
        CliServices services, ServerSettings settings, CancellationToken cancellationToken)
    {
        // Empty on purpose: the default builder reads appsettings.json from the folder the agent
        // runs in, which belongs to another project.
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });

        // Standard output carries only the protocol.
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Logging.AddConsole(console => console.LogToStandardErrorThreshold = LogLevel.Trace);

        builder.Services.AddSingleton(settings.Query);
        builder.Services.AddSingleton(settings.Notice);
        builder.Services.AddSingleton(new ProviderRegistry(services.Providers));
        builder.Services.AddSingleton(new ConnectionCatalog(
            services.SourceFor(settings.Aws), services.Validators, settings.Profile, settings.Environment, settings.ReadOnly));
        builder.Services.AddSingleton(_ => new ToolCallPipeline(settings.Query, services.Console.Error, TimeProvider.System));
        var mcp = builder.Services
            .AddMcpServer(server =>
            {
                server.ServerInfo = new Implementation
                {
                    Name = "dbrouter",
                    Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0",
                };
                server.ServerInstructions = settings.Manage ? ManagementInstructions : Instructions;
            })
            .WithStdioServerTransport()
            .WithTools<DbRouterTools>();

        if (settings.Manage)
        {
            builder.Services.AddSingleton(services);
            builder.Services.AddSingleton(settings);
            builder.Services.AddSingleton<ConfirmationWindow>();
            mcp.WithTools<ManagementTools>();
        }

        if (settings.ReadOnly)
        {
            builder.Services.PostConfigure<McpServerOptions>(DeclareReadOnly);
        }

        using var host = builder.Build();
        await host.RunAsync(cancellationToken);
        return ExitCodes.Success;
    }

    /// <summary>
    /// Agents ask for permission before a tool that may change data. On a read-only instance no
    /// tool can, so they are told.
    /// </summary>
    internal static void DeclareReadOnly(McpServerOptions options)
    {
        foreach (var tool in options.ToolCollection ?? [])
        {
            tool.ProtocolTool.Annotations = new ToolAnnotations
            {
                ReadOnlyHint = true, DestructiveHint = false, OpenWorldHint = false,
            };
        }
    }
}
