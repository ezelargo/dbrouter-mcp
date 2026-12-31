using System.Globalization;
using System.Text.RegularExpressions;
using DbRouter.Core.Queries;
using DbRouter.Core.Routing;
using Microsoft.Data.SqlClient;

namespace DbRouter.Providers.SqlServer;

/// <summary>Turns SQL Server failures into messages that are safe to show.</summary>
internal static class SqlErrorMapper
{
    private const int DriverTimeout = -2;
    private const int UntrustedCertificate = -2146893019;

    /// <summary>From this severity on, the server ends the connection.</summary>
    private const int FatalSeverity = 20;

    private static readonly HashSet<int> LoginErrors =
        [4060, 4064, 18401, 18450, 18451, 18452, 18456, 18461, 18470, 18486, 18487, 18488];

    private static readonly HashSet<int> NetworkErrors =
        [-1, 2, 53, 64, 121, 233, 258, 1225, 1231, 10053, 10054, 10060, 10061, 11001];

    public static QueryException Map(SqlException error, RoutedConnection connection, bool connecting) =>
        Map(error.Number, error.Class, error.Message, connection, connecting);

    public static QueryException Map(
        int number, byte severity, string message, RoutedConnection connection, bool connecting)
    {
        // While connecting, the text of the driver can repeat connection details: only its number is shown.
        if (LoginErrors.Contains(number))
        {
            // During a request it can come from another server, after part of the request already
            // ran, so it is not a failure to log in with this connection.
            if (!connecting)
            {
                return new QueryException(
                    QueryErrorKind.DatabaseError,
                    Text($"SQL error {number} on connection '{connection.Name}': a login failed while running the request."));
            }

            return new QueryException(
                QueryErrorKind.LoginFailed,
                Text($"Login failed for connection '{connection.Name}' (error {number}). Check its user, password and access to the database."));
        }

        if (number == UntrustedCertificate)
        {
            return new QueryException(
                QueryErrorKind.Unreachable,
                $"The server of connection '{connection.Name}' uses a certificate this computer does not trust. "
                + "Trust the certificate, or add TrustServerCertificate=true to the connection string.");
        }

        if (connecting)
        {
            return new QueryException(
                QueryErrorKind.Unreachable,
                Text($"Could not connect to the server of connection '{connection.Name}' (error {number})."));
        }

        if (number == DriverTimeout)
        {
            return Timeout(connection, connecting);
        }

        if (severity >= FatalSeverity || NetworkErrors.Contains(number))
        {
            return new QueryException(
                QueryErrorKind.Unreachable,
                Text($"The connection '{connection.Name}' was lost while running the request (error {number})."));
        }

        return new QueryException(
            QueryErrorKind.DatabaseError,
            Text($"SQL error {number} on connection '{connection.Name}': {Scrub(message, connection.ConnectionString)}"));
    }

    private static QueryException Timeout(RoutedConnection connection, bool connecting) => new(
        QueryErrorKind.Timeout,
        $"The request on connection '{connection.Name}' timed out and was cancelled."
            + (connecting ? "" : " " + QueryStoppedException.Hint));

    /// <summary>Removes the user name and the password, in case the server repeated them.</summary>
    internal static string Scrub(string message, string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (builder.Password.Length > 0)
        {
            message = message.Replace(builder.Password, "***", StringComparison.OrdinalIgnoreCase);
        }

        // Whole words only: a user named 'sa' must not damage a table named 'sales'.
        return builder.UserID.Length == 0
            ? message
            : Regex.Replace(
                message,
                $@"(?<!\w){Regex.Escape(builder.UserID)}(?!\w)",
                "***",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
