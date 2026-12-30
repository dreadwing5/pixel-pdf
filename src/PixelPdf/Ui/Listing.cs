namespace PixelPdf.Ui;

/// <summary>A long list that only makes the rows that can be seen. A row is drawn from its item each time it comes into view.</summary>
sealed class Listing<T>
{
    readonly Gtk.StringList places = Gtk.StringList.New([]);
    IReadOnlyList<T> items = [];

    public Gtk.ScrolledWindow Widget { get; }

    /// <summary>Draw makes the row of an item and says whether it can be pressed.</summary>
    public Listing(Func<T, (Gtk.Widget Row, bool CanPress)> draw, Action<T> press, bool grid = false)
    {
        var factory = Gtk.SignalListItemFactory.New();
        factory.OnBind += (_, at) =>
        {
            var item = (Gtk.ListItem)at.Object;
            var (row, canPress) = draw(items[(int)item.Position]);
            item.Child = row;
            item.Activatable = canPress;
        };
        factory.OnUnbind += (_, at) => ((Gtk.ListItem)at.Object).Child = null;
        var model = Gtk.NoSelection.New(places);
        if (grid)
        {
            var view = Gtk.GridView.New(model, factory);
            (view.SingleClickActivate, view.MinColumns, view.MaxColumns) = (true, 2, 2);
            view.OnActivate += (_, at) => press(items[(int)at.Position]);
            Show = to => view.ScrollTo((uint)to, Gtk.ListScrollFlags.None, null);
            Widget = Parts.Scrolled(view);
        }
        else
        {
            var view = Gtk.ListView.New(model, factory);
            view.SingleClickActivate = true;
            view.OnActivate += (_, at) => press(items[(int)at.Position]);
            Show = to => view.ScrollTo((uint)to, Gtk.ListScrollFlags.None, null);
            Widget = Parts.Scrolled(view);
        }
        Widget.AddCssClass("list");
    }

    /// <summary>Scrolls an item into view.</summary>
    public Action<int> Show { get; }

    /// <summary>Shows other items. The same ones are left as they are, so the reader's place is kept, unless they have to be drawn anew.</summary>
    public void Set(IReadOnlyList<T> all, bool anew = false)
    {
        if (!anew && all.SequenceEqual(items))
            return;
        var before = (uint)items.Count;
        items = all;
        places.Splice(0, before, [.. all.Select(_ => "")]);
    }
}
