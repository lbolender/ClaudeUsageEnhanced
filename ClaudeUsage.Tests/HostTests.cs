using System.Runtime.InteropServices;
using ClaudeUsage.Host;

namespace ClaudeUsage.Tests;

public class LiveHandlersTests
{
    [Theory]
    [InlineData(0x800706BA)]
    [InlineData(0x80010108)]
    public void The_handler_of_a_dead_host_is_dropped_and_does_not_block_the_next_one(uint hresult)
    {
        var handlers = new LiveHandlers<Action>();
        int dead = 0, live = 0;
        handlers.Add(() => { dead++; throw new COMException("gone", unchecked((int)hresult)); });
        handlers.Add(() => live++);

        handlers.Raise(h => h());
        handlers.Raise(h => h());
        Assert.Equal((1, 2), (dead, live));
    }

    [Fact]
    public void A_handler_with_another_error_stays()
    {
        var handlers = new LiveHandlers<Action>();
        int failing = 0, live = 0;
        handlers.Add(() => { failing++; throw new InvalidOperationException(); });
        handlers.Add(() => live++);

        handlers.Raise(h => h());
        handlers.Raise(h => h());
        Assert.Equal((2, 2), (failing, live));
    }

    [Fact]
    public void A_removed_handler_is_not_called()
    {
        var handlers = new LiveHandlers<Action>();
        var calls = 0;
        Action handler = () => calls++;
        handlers.Add(handler);
        handlers.Remove(handler);
        handlers.Raise(h => h());
        Assert.Equal(0, calls);
    }
}
