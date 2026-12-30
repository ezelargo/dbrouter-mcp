using System.Globalization;
using System.Text.RegularExpressions;
using DbRouter.Core.Providers;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace DbRouter.Providers.SqlServer.ReadOnly;

/// <summary>
/// Decides whether a request is certain not to change anything. Only what is on the allowlist
/// passes; everything else, including what cannot be parsed, is refused.
/// </summary>
internal static partial class ReadOnlyClassifier
{
    public const int MaxLength = 50_000;
    public const int MaxNesting = 500;

    // The parser is recursive: with the normal stack, a deeply nested request would end the whole
    // process. This size holds the deepest request that MaxLength allows.
    private const int StackBytes = 256 * 1024 * 1024;

    private static readonly HashSet<string> Procedures = new(StringComparer.OrdinalIgnoreCase)
    {
        "sp_help", "sp_helptext", "sp_helpindex", "sp_helpconstraint", "sp_columns", "sp_tables",
        "sp_fkeys", "sp_pkeys", "sp_describe_first_result_set",
    };

    public static ReadOnlyCheck Check(string sql)
    {
        if (sql.Length > MaxLength)
        {
            return new ReadOnlyCheck(string.Create(
                CultureInfo.InvariantCulture, $"request longer than {MaxLength} characters."));
        }

        // Anything that goes wrong in the thread leaves the request refused.
        var result = new ReadOnlyCheck("request that could not be checked.");
        var thread = new Thread(
            () =>
            {
                try
                {
                    result = new ReadOnlyCheck(FindReason(sql));
                }
                catch (Exception)
                {
                    // Refused by the initial value.
                }
            },
            StackBytes);
        thread.Start();
        thread.Join();
        return result;
    }

    private static string? FindReason(string sql)
    {
        var parser = new TSql180Parser(initialQuotedIdentifiers: true);
        using (var reader = new StringReader(sql))
        {
            var depth = 0;
            foreach (var token in parser.GetTokenStream(reader, out _))
            {
                switch (token.TokenType)
                {
                    // The server does not know GO: it would read it as a procedure name.
                    case TSqlTokenType.Go:
                        return "GO batch separator.";
                    case TSqlTokenType.LeftParenthesis when ++depth > MaxNesting:
                        return "too many nested parentheses.";
                    case TSqlTokenType.RightParenthesis:
                        depth--;
                        break;
                }
            }
        }

        using var text = new StringReader(sql);
        var fragment = parser.Parse(text, out var errors);
        if (errors.Count > 0)
        {
            return $"SQL that could not be parsed (line {errors[0].Line}: {errors[0].Message})";
        }

        if (fragment is not TSqlScript { Batches: [var batch] })
        {
            return "request that is not a single batch.";
        }

        foreach (var statement in batch.Statements)
        {
            if (FindReason(statement) is { } reason)
            {
                return reason;
            }
        }

        var visitor = new ExpressionVisitor();
        batch.Accept(visitor);
        return visitor.Reason;
    }

    private static string? FindReason(TSqlStatement statement) => statement switch
    {
        SelectStatement { Into: null } => null,
        SelectStatement => "SELECT INTO statement.",
        DeclareVariableStatement => null,
        SetVariableStatement { CursorDefinition: null, Identifier: null } => null,
        ExecuteStatement execute => FindReason(execute),
        _ => $"{Describe(statement)} statement.",
    };

    private static string? FindReason(ExecuteStatement statement)
    {
        if (statement.ExecuteSpecification is not
            {
                ExecuteContext: null,
                LinkedServer: null,
                ExecutableEntity: ExecutableProcedureReference
                {
                    AdHocDataSource: null,
                    ProcedureReference: { ProcedureVariable: null, ProcedureReference: { Number: null, Name: { } name } },
                } procedure,
            }
            || statement.Options.Count > 0)
        {
            return "EXECUTE of something other than a read-only system procedure.";
        }

        var isAllowed = name is { ServerIdentifier: null, DatabaseIdentifier: null }
            && (name.SchemaIdentifier is null || name.SchemaIdentifier.Value.Equals("sys", StringComparison.OrdinalIgnoreCase))
            && Procedures.Contains(name.BaseIdentifier.Value);
        if (!isAllowed)
        {
            return $"EXECUTE of procedure '{name.BaseIdentifier.Value}'.";
        }

        return procedure.Parameters.Any(p => p.IsOutput) ? "EXECUTE with OUTPUT parameters." : null;
    }

    /// <summary>From <c>DropTableStatement</c> to <c>DROP TABLE</c>.</summary>
    private static string Describe(TSqlStatement statement) =>
        WordStart()
            .Replace(statement.GetType().Name.Replace("Statement", "", StringComparison.Ordinal), " ")
            .ToUpperInvariant();

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex WordStart();

    /// <summary>Looks inside accepted statements for what a rollback would not undo.</summary>
    private sealed class ExpressionVisitor : TSqlFragmentVisitor
    {
        public string? Reason { get; private set; }

        public override void Visit(TSqlFragment node) => Reason ??= node switch
        {
            NextValueForExpression => "NEXT VALUE FOR, which changes a sequence.",
            SchemaObjectName { ServerIdentifier: not null } => "name on a linked server.",
            TableReference table when !IsAllowed(table) => "table source that can reach outside the database or change it.",
            _ => null,
        };

        private static bool IsAllowed(TableReference table) => table is
            NamedTableReference
            or QueryDerivedTable
            or InlineDerivedTable
            or JoinTableReference
            or JoinParenthesisTableReference
            or OdbcQualifiedJoinTableReference
            or PivotedTableReference
            or UnpivotedTableReference
            or SchemaObjectFunctionTableReference
            or GlobalFunctionTableReference
            or BuiltInFunctionTableReference
            or OpenJsonTableReference
            or FullTextTableReference
            or VariableTableReference
            or VariableMethodCallTableReference
            or ChangeTableChangesTableReference
            or ChangeTableVersionTableReference;
    }
}
