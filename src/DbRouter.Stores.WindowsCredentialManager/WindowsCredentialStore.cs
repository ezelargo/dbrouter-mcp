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

    // While other programs use Credential Manager, a change can take some milliseconds to be seen.
    private const int MaxLooks = 6;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(20);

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
                using var turn = new ChangeTurn();
                Save(TargetName.Format(Namespace, profile, connection), connection.Value, content.Span);
                return true;
            },
            cancellationToken);

    public Task<bool> DeleteAsync(string target, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                using var turn = new ChangeTurn();
                return Delete(target);
            },
            cancellationToken);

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
    private RawEntry? Find(string target) =>
        Enumerate(TargetName.Prefix(Namespace))
            .FirstOrDefault(e => e.Target.Equals(target, StringComparison.OrdinalIgnoreCase));

    /// <summary>Writes, and waits until the change can be seen.</summary>
    private void Save(string target, string userName, ReadOnlySpan<byte> content)
    {
        Write(Find(target)?.Target ?? target, userName, content);
        for (var look = 1; look <= MaxLooks; look++)
        {
            if (Find(target) is { } saved && saved.Content.Span.SequenceEqual(content))
            {
                return;
            }

            Thread.Sleep(look * Pause);
        }

        throw NotVisible();
    }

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

        // Not seeing the entry is not enough: it may be too new to be listed. So it is deleted by
        // name anyway, and only reported as missing after looking several times.
        var deleted = false;
        for (var look = 1; look <= MaxLooks; look++)
        {
            var existing = Find(target);
            if (CredentialApi.Delete(existing?.Target ?? target, CredentialApi.TypeGeneric, 0))
            {
                deleted = true;
                continue;
            }

            if (Marshal.GetLastPInvokeError() != CredentialApi.ErrorNotFound)
            {
                throw Failure("delete from");
            }

            if (deleted && existing is null)
            {
                return true;
            }

            Thread.Sleep(look * Pause);
        }

        return Find(target) is null ? deleted : throw NotVisible();
    }

    private static StoreException NotVisible() =>
        new("Windows Credential Manager did not confirm the change. Check it with 'dbrouter connections list'.");

    /// <summary>
    /// Changes made by this program, in any process of the user, take turns, because each one
    /// looks at what is stored before changing it.
    /// </summary>
    internal sealed class ChangeTurn : IDisposable
    {
        private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(30);
        private readonly Mutex _mutex = new(initiallyOwned: false, @"Local\DbRouter.CredentialChanges");

        public ChangeTurn()
        {
            try
            {
                if (!_mutex.WaitOne(MaxWait))
                {
                    _mutex.Dispose();
                    throw new StoreException("Another dbrouter process is changing the stored connections. Try again.");
                }
            }
            catch (AbandonedMutexException)
            {
                // The other process ended without releasing it; the turn is ours.
            }
        }

        public void Dispose()
        {
            _mutex.ReleaseMutex();
            _mutex.Dispose();
        }
    }

    private static StoreException Failure(string action) => new(string.Create(
        CultureInfo.InvariantCulture,
        $"Could not {action} Windows Credential Manager (Windows error {Marshal.GetLastPInvokeError()})."));
}
