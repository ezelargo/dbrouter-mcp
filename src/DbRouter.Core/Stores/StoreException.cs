namespace DbRouter.Core.Stores;

/// <summary>A store failure. The message is safe to show: it never holds stored content.</summary>
public sealed class StoreException(string message) : Exception(message);
