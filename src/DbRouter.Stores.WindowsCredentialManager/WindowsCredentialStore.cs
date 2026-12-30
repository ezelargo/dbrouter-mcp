using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DbRouter.Core.Connections;
using DbRouter.Core.Names;
using DbRouter.Core.Stores;
using DbRouter.Stores.WindowsCredentialManager.Interop;

namespace DbRouter.Stores.WindowsCredentialManager;

/// <summary>
/// Keeps each connection as one generic credential of the current user, on this machine only.
/// It only ever touches entries inside its namespace.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class WindowsCredentialStore(string @namespace) : IConnectionStore
{
    public const string Comment = "Managed by DB Router MCP";
    public const string NotWindows = "Windows Credential Manager is only available on Windows.";

    public string Namespace { get; } = @namespace;

    public int MaxContentBytes => CredentialApi.MaxBlobBytes;

    public Task<IReadOnlyList<RawEntry>> ReadProfileAsync(
        Name profile, Name? environment, CancellationToken cancellationToken) =>
        Run(() => Enumerate(TargetName.Prefix(Namespace, profile)), cancellationToken);

    public Task<IReadOnlyList<RawEntry>> EnumerateAllAsync(CancellationToken cancellationToken) =>
        Run(() => Enumerate(TargetName.Prefix(Namespace)), cancellationToken);

    public Task WriteAsync(
        Name profile, Name connection, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                var target = TargetName.Format(Namespace, profile, connection);
                Write(Find(target) ?? target, connection.Value, content.Span);
                return true;
            },
            cancellationToken);

    public Task<bool> DeleteAsync(string target, CancellationToken cancellationToken) =>
        Run(() => Delete(target), cancellationToken);

    // The Win32 calls are local and fast, so they run synchronously; failures still go to the task.
    private static Task<T> Run<T>(Func<T> action, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<T>(cancellationToken);
        }

        try
        {
            return OperatingSystem.IsWindows()
                ? Task.FromResult(action())
                : throw new StoreException(NotWindows);
        }
        catch (Exception error)
        {
            return Task.FromException<T>(error);
        }
    }

    // Windows can hold two entries whose names differ only in casing, but enumerating shows just one
    // of them. So writing reuses the existing casing, and deleting repeats until none is left.
    // The whole namespace is searched because a target from another program can hold a wildcard.
    private string? Find(string target) =>
        Enumerate(TargetName.Prefix(Namespace)).Select(e => e.Target).FirstOrDefault(t => t.Equals(target, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<RawEntry> Enumerate(string prefix)
    {
        if (!CredentialApi.Enumerate(prefix + "*", 0, out var count, out var credentials))
        {
            return Marshal.GetLastPInvokeError() == CredentialApi.ErrorNotFound ? [] : throw Failure("read");
        }

        try
        {
            var entries = new List<RawEntry>((int)count);
            for (var i = 0; i < count; i++)
            {
                var credential = credentials[i];
                var target = new string(credential->TargetName);
                if (credential->Type == CredentialApi.TypeGeneric
                    && target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    var content = new ReadOnlySpan<byte>(credential->Blob, (int)credential->BlobSize);
                    entries.Add(new RawEntry(target, content.ToArray()));
                }
            }

            return entries;
        }
        finally
        {
            CredentialApi.Free(credentials);
        }
    }

    private static void Write(string target, string userName, ReadOnlySpan<byte> content)
    {
        if (content.Length > CredentialApi.MaxBlobBytes)
        {
            throw new StoreException("The connection is too long for Windows Credential Manager.");
        }

        fixed (char* targetPointer = target, commentPointer = Comment, userPointer = userName)
        fixed (byte* contentPointer = content)
        {
            var credential = new CredentialApi.Credential
            {
                Type = CredentialApi.TypeGeneric,
                TargetName = targetPointer,
                Comment = commentPointer,
                BlobSize = (uint)content.Length,
                Blob = contentPointer,
                Persist = CredentialApi.PersistLocalMachine,
                UserName = userPointer,
            };
            if (!CredentialApi.Write(in credential, 0))
            {
                throw Failure("write to");
            }
        }
    }

    private bool Delete(string target)
    {
        if (!TargetName.IsInNamespace(Namespace, target))
        {
            throw new ArgumentException("The target is outside the namespace.", nameof(target));
        }

        var deleted = false;
        while (Find(target) is { } existing)
        {
            if (!CredentialApi.Delete(existing, CredentialApi.TypeGeneric, 0))
            {
                throw Failure("delete from");
            }

            deleted = true;
        }

        return deleted;
    }

    private static StoreException Failure(string action) => new(string.Create(
        CultureInfo.InvariantCulture,
        $"Could not {action} Windows Credential Manager (Windows error {Marshal.GetLastPInvokeError()})."));
}
