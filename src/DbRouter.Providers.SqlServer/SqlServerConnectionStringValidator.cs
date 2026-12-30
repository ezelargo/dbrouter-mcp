using System.Diagnostics.CodeAnalysis;
using DbRouter.Core.Connections;
using DbRouter.Core.Engines;
using Microsoft.Data.SqlClient;

namespace DbRouter.Providers.SqlServer;

/// <summary>Validates SQL Server connection strings with the driver's own parser. Never connects.</summary>
public sealed class SqlServerConnectionStringValidator : IEngineValidator
{
    public const string Unreadable = "The connection string could not be read as a SQL Server connection string.";
    public const string NoServer = "The connection string does not name a server.";

    public Engine Engine => Engine.SqlServer;

    public bool TryValidate(
        string connectionString,
        [NotNullWhen(true)] out ConnectionTarget? target,
        [NotNullWhen(false)] out string? reason)
    {
        target = null;
        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString);
        }
        catch (Exception)
        {
            // The parser throws several exception types and their messages can quote the input.
            reason = Unreadable;
            return false;
        }

        if (string.IsNullOrWhiteSpace(builder.DataSource))
        {
            reason = NoServer;
            return false;
        }

        target = new ConnectionTarget(builder.DataSource, builder.InitialCatalog, builder.UserID);
        reason = null;
        return true;
    }
}
