using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using Windows.Foundation;

namespace ClaudeUsage.Host;

// The toolkit's events cannot be overridden, so these classes implement the event interfaces again:
// Command Palette subscribes here, and the toolkit's own event only passes on what it raises.

/// <summary>A list item whose changes still arrive after Command Palette was restarted, see <see cref="LiveHandlers{T}"/>.</summary>
internal sealed partial class LiveListItem : ListItem, INotifyPropChanged
{
    private readonly LiveHandlers<TypedEventHandler<object, IPropChangedEventArgs>> _handlers = new(DebugLog.WriteLine);

    public LiveListItem(ICommand command) : base(command)
    {
        base.PropChanged += (_, args) => _handlers.Raise(handler => handler(this, args));
    }

    public new event TypedEventHandler<object, IPropChangedEventArgs>? PropChanged
    {
        add => _handlers.Add(value);
        remove => _handlers.Remove(value);
    }
}

/// <summary>A flyout page whose redraw requests still arrive after Command Palette was restarted.</summary>
internal abstract partial class LiveContentPage : ContentPage, INotifyItemsChanged
{
    private readonly LiveHandlers<TypedEventHandler<object, IItemsChangedEventArgs>> _handlers = new(DebugLog.WriteLine);

    protected LiveContentPage()
    {
        base.ItemsChanged += (_, args) => _handlers.Raise(handler => handler(this, args));
    }

    public new event TypedEventHandler<object, IItemsChangedEventArgs>? ItemsChanged
    {
        add => _handlers.Add(value);
        remove => _handlers.Remove(value);
    }
}

/// <summary>The items of the dock band; replaces the toolkit's WrappedDockItem, whose list is not open for this.</summary>
internal sealed partial class LiveDockList : ListPage, INotifyItemsChanged
{
    private readonly LiveHandlers<TypedEventHandler<object, IItemsChangedEventArgs>> _handlers = new(DebugLog.WriteLine);
    private volatile IListItem[] _items;

    public LiveDockList(IListItem[] items, string id, string name)
    {
        _items = items;
        Id = id;
        Name = name;
        base.ItemsChanged += (_, args) => _handlers.Raise(handler => handler(this, args));
    }

    public new event TypedEventHandler<object, IItemsChangedEventArgs>? ItemsChanged
    {
        add => _handlers.Add(value);
        remove => _handlers.Remove(value);
    }

    public override IListItem[] GetItems() => _items;

    public void SetItems(IListItem[] items)
    {
        _items = items;
        RaiseItemsChanged(items.Length);
    }
}
