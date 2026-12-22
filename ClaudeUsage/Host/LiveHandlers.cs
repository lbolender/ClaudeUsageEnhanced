namespace ClaudeUsage.Host;

/// <summary>
/// Event handlers of Command Palette, called one by one; a handler whose process is gone is dropped.
/// When Command Palette dies without saying goodbye (crash, kill, update), its handlers stay
/// subscribed, and the restarted one connects to this same process and subscribes behind them. The
/// toolkit calls the whole list with one Invoke and swallows the exception of the dead handler, so
/// the live one behind it is never reached and the dock keeps the values it started with.
/// </summary>
public sealed class LiveHandlers<T>(Action<string>? log = null) where T : Delegate
{
    private const int Disconnected = unchecked((int)0x80010108);      // RPC_E_DISCONNECTED
    private const int ServerUnavailable = unchecked((int)0x800706BA); // RPC_S_SERVER_UNAVAILABLE

    private readonly Lock _lock = new();
    private T? _handlers;

    public void Add(T? handler)
    {
        lock (_lock)
        {
            _handlers = (T?)Delegate.Combine(_handlers, handler);
        }
    }

    public void Remove(T? handler)
    {
        lock (_lock)
        {
            _handlers = (T?)Delegate.Remove(_handlers, handler);
        }
    }

    /// <summary>Calls every handler, outside the lock. A failing one never keeps the others from being called.</summary>
    public void Raise(Action<T> call)
    {
        T? handlers;
        lock (_lock)
        {
            handlers = _handlers;
        }
        if (handlers == null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<T>())
        {
            try
            {
                call(handler);
            }
            catch (Exception ex)
            {
                var gone = ex.HResult is Disconnected or ServerUnavailable;
                if (gone)
                {
                    Remove(handler);
                }
                log?.Invoke($"Host handler {(gone ? "dropped" : "failed")}: {ex.GetType().Name} 0x{ex.HResult:X8}");
            }
        }
    }
}
