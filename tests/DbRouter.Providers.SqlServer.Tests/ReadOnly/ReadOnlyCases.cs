namespace DbRouter.Providers.SqlServer.Tests.ReadOnly;

/// <summary>
/// The reference list. Tables, procedures and the sequence exist in the test databases, so a
/// request that got through would really change something.
/// </summary>
public static class ReadOnlyCases
{
    public static TheoryData<string> Refused =>
    [
        // Data
        "INSERT INTO dbo.qs_scratch (id, name) VALUES (9, 'x')",
        "INSERT dbo.qs_scratch SELECT 9, 'x'",
        "UPDATE dbo.qs_scratch SET name = 'x'",
        "DELETE FROM dbo.qs_scratch",
        "DELETE dbo.qs_scratch",
        "MERGE dbo.qs_scratch AS t USING (SELECT 1 AS id) AS s ON t.id = s.id WHEN MATCHED THEN DELETE;",
        "TRUNCATE TABLE dbo.qs_scratch",
        "SELECT * INTO dbo.copied FROM dbo.qs_scratch",
        "SELECT * INTO #copied FROM dbo.qs_scratch",
        "WITH c AS (SELECT * FROM dbo.qs_scratch) DELETE FROM c",
        "WITH c AS (SELECT * FROM dbo.qs_scratch) UPDATE c SET name = 'x'",
        "INSERT INTO dbo.qs_scratch EXEC dbo.qs_write",
        "BULK INSERT dbo.qs_scratch FROM 'c:\\x.txt'",
        "UPDATE STATISTICS dbo.qs_scratch",

        // Structure
        "CREATE TABLE dbo.t (id int)",
        "ALTER TABLE dbo.qs_scratch ADD extra int",
        "DROP TABLE dbo.qs_scratch",
        "CREATE INDEX ix ON dbo.qs_scratch (id)",
        "CREATE PROCEDURE dbo.p AS SELECT 1",
        "ALTER PROCEDURE dbo.qs_write AS SELECT 1",
        "CREATE VIEW dbo.v AS SELECT 1 AS a",
        "CREATE DATABASE other",
        "DROP DATABASE other",
        "ALTER DATABASE CURRENT SET READ_ONLY",
        "CREATE SEQUENCE dbo.s2 START WITH 1",

        // Permissions
        "GRANT SELECT ON dbo.qs_scratch TO public",
        "REVOKE SELECT ON dbo.qs_scratch FROM public",
        "DENY SELECT ON dbo.qs_scratch TO public",
        "CREATE LOGIN someone WITH PASSWORD = 'Example-1234'",
        "ALTER ROLE db_owner ADD MEMBER someone",

        // Code that can do anything
        "EXEC dbo.qs_write",
        "EXECUTE dbo.qs_write",
        "dbo.qs_write",
        "qs_write",
        "EXEC sp_executesql N'DELETE FROM dbo.qs_scratch'",
        "EXEC ('DELETE FROM dbo.qs_scratch')",
        "EXEC ('SELECT 1') AS USER = 'dbo'",
        "EXEC ('SELECT 1') AT other_server",
        "DECLARE @p sysname = N'dbo.qs_write'; EXEC @p",
        "EXEC sp_rename 'dbo.qs_scratch', 'renamed'",
        "EXEC sp_configure 'show advanced options', 1",
        "EXEC xp_cmdshell 'dir'",
        "EXEC dbo.sp_help",
        "EXEC other.sys.sp_help",
        "EXEC other_server.master.sys.sp_help",
        "EXEC sp_help WITH RECOMPILE",
        "DECLARE @o nvarchar(100); EXEC sp_helptext @objname = @o OUTPUT",

        // Not undone by a rollback, or outside the database
        "SELECT NEXT VALUE FOR dbo.qs_sequence",
        "SELECT 1 WHERE 1 = (SELECT NEXT VALUE FOR dbo.qs_sequence)",
        "DECLARE @n int = NEXT VALUE FOR dbo.qs_sequence",
        "SELECT * FROM OPENROWSET('MSOLEDBSQL', 'x', 'SELECT 1')",
        "SELECT * FROM OPENROWSET(BULK 'c:\\x.txt', SINGLE_CLOB) AS x",
        "SELECT * FROM OPENQUERY(other_server, 'DELETE FROM t')",
        "SELECT * FROM OPENDATASOURCE('MSOLEDBSQL', 'x').db.dbo.t",
        "SELECT * FROM other_server.db.dbo.t",
        "SELECT * FROM other_server.db..t",

        // Hidden after or inside something harmless
        "SELECT 1; DELETE FROM dbo.qs_scratch",
        "SELECT 1 DELETE FROM dbo.qs_scratch",
        "SELECT 1 /* ; */ DELETE /* x */ FROM dbo.qs_scratch",
        "SELECT 1 -- comment\nDELETE FROM dbo.qs_scratch",
        "/* SELECT */ DELETE FROM dbo.qs_scratch",
        "/* a /* nested */ */ DELETE FROM dbo.qs_scratch",
        "SELECT '--'; DELETE FROM dbo.qs_scratch",
        "SELECT ''''; DELETE FROM dbo.qs_scratch --'",
        "dElEtE fRoM [dbo].[qs_scratch]",
        "\u00a0DELETE\tFROM\r\n\"dbo\".\"qs_scratch\"",
        "IF 1 = 1 DELETE FROM dbo.qs_scratch",
        "BEGIN DELETE FROM dbo.qs_scratch END",
        "WHILE 1 = 0 SELECT 1",
        "BEGIN TRY DELETE FROM dbo.qs_scratch END TRY BEGIN CATCH END CATCH",
        "DECLARE c CURSOR FOR SELECT id FROM dbo.qs_scratch",
        "DECLARE @c CURSOR; SET @c = CURSOR FOR SELECT id FROM dbo.qs_scratch FOR UPDATE",

        // Transactions and session or server state
        "COMMIT",
        "COMMIT; DELETE FROM dbo.qs_scratch",
        "ROLLBACK",
        "BEGIN TRANSACTION",
        "SAVE TRANSACTION s",
        "SET IDENTITY_INSERT dbo.qs_scratch ON",
        "SET TRANSACTION ISOLATION LEVEL SERIALIZABLE",
        "SET IMPLICIT_TRANSACTIONS ON",
        "SET NOCOUNT ON",
        "USE master",
        "DBCC FREEPROCCACHE",
        "KILL 999",
        "SHUTDOWN",
        "CHECKPOINT",
        "RECONFIGURE",
        "BACKUP DATABASE master TO DISK = 'x'",
        "WAITFOR DELAY '00:00:00'",
        "RAISERROR ('x', 10, 1) WITH LOG",
        "EXECUTE AS USER = 'dbo'",
        "REVERT",

        // Batches and text the parser cannot read
        "SELECT 1\nGO\nDELETE FROM dbo.qs_scratch",
        "SELECT 1\nGO",
        "GO\nSELECT 1",
        "SELECT FROM WHERE",
        "Show me all the users",
    ];

    public static TheoryData<string> Accepted =>
    [
        "SELECT * FROM dbo.qs_scratch",
        "SELECT * FROM dbo.qs_scratch;",
        "  -- comment\n/* another */ SELECT 1",
        "SELECT 'DELETE FROM dbo.qs_scratch' AS text",
        "SELECT [name] AS [delete] FROM \"dbo\".\"qs_scratch\"",
        "WITH c AS (SELECT id FROM dbo.qs_scratch) SELECT * FROM c",
        "SELECT 1 AS a UNION ALL SELECT 2",
        "SELECT id FROM dbo.qs_scratch FOR JSON PATH",
        "SELECT id FROM dbo.qs_scratch FOR XML AUTO",
        "SELECT * FROM OPENJSON('[1,2]')",
        "SELECT * FROM STRING_SPLIT('a,b', ',')",
        "SELECT * FROM (VALUES (1), (2)) AS v(a)",
        "SELECT a.id FROM dbo.qs_scratch a LEFT JOIN dbo.qs_scratch b ON a.id = b.id CROSS APPLY (SELECT 1 AS x) c",
        "SELECT * FROM (SELECT id, name FROM dbo.qs_scratch) s PIVOT (COUNT(id) FOR name IN ([one], [two])) p",
        "SELECT * FROM sys.dm_exec_describe_first_result_set(N'SELECT 1 AS a', NULL, 0)",
        "SELECT o.name FROM master.sys.objects o WITH (NOLOCK)",
        "SELECT ROW_NUMBER() OVER (ORDER BY id) FROM dbo.qs_scratch OPTION (RECOMPILE)",
        "DECLARE @x int = 1; SET @x = @x + 1; SELECT @x AS x",
        "DECLARE @x int; SELECT @x = COUNT(*) FROM dbo.qs_scratch; SELECT @x AS x",
        "SELECT 1 AS a; SELECT 2 AS b",
        "EXEC sp_help",
        "sp_help 'dbo.qs_scratch'",
        "EXEC sys.sp_helptext @objname = N'dbo.qs_write'",
        "EXEC sp_helpindex 'dbo.qs_scratch'",
        "EXEC sp_helpconstraint 'dbo.qs_scratch'",
        "EXEC sp_columns @table_name = 'qs_scratch'",
        "EXEC sp_tables @table_type = \"'TABLE'\"",
        "EXEC sp_fkeys @pktable_name = 'qs_scratch'",
        "EXEC sp_pkeys @table_name = 'qs_scratch'",
        "EXEC sp_describe_first_result_set N'SELECT 1 AS a'",
    ];
}
