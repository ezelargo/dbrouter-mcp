namespace DbRouter.Core.Stores;

/// <summary>A source that keeps what it read for a while.</summary>
public interface IRefreshableSource
{
    /// <summary>Forgets it, so that the next read is fresh.</summary>
    void Invalidate();
}
