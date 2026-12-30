using PixelPdf.Books;
using PixelPdf.Data;
using PixelPdf.Ui.Pixel;

namespace PixelPdf.Ui;

/// <summary>The home of the app: the cat's rooftop or room, and under it the books.</summary>
sealed class ShelfView
{
    const int Column = 804,
        CoverWide = 132,
        BannerScale = 4,
        RoughColumns = 10;
    const uint RefreshMs = 400;

    /// <summary>A book on the shelf. Its cover starts in big pixels that sharpen while it is studied.</summary>
    sealed class Card(string id, Book book, Gtk.Picture cover, Gtk.Label status)
    {
        public string Id => id;
        int columns;

        public void Refresh()
        {
            var session = Library.SessionOf(book);
            var percent = book.Pages == 0 ? "0%" : new Tracker(book, book.Pages).Percent;
            status.SetText(
                !File.Exists(book.Path) ? "File not found"
                : session?.Status is { Length: > 0 } busy ? busy
                : $"{percent} read"
            );
            var file = Store.Cover(book.Content);
            if (!File.Exists(file))
                return;
            using var whole = GdkPixbuf.Pixbuf.NewFromFile(file)!;
            var wanted = session is { Busy: true } ? (int)(RoughColumns + (whole.Width / 2 - RoughColumns) * session.StudiedShare) : whole.Width;
            if (wanted == columns)
                return;
            columns = wanted;
            var tall = Math.Max(1, wanted * whole.Height / whole.Width);
            using var small = whole.ScaleSimple(wanted, tall, GdkPixbuf.InterpType.Bilinear)!;
            using var shown = small.ScaleSimple(whole.Width, whole.Height, GdkPixbuf.InterpType.Nearest)!;
            cover.SetPaintable(Gdk.Texture.NewForPixbuf(shown));
        }
    }

    readonly Gtk.FlowBox shelf = Gtk.FlowBox.New();
    readonly Action<Book> open;
    readonly Action add;
    readonly Action<Book> indexAgain;
    readonly Gtk.Window window;
    readonly CatMind mind = new();
    readonly List<Card> cards = [];
    Scene scene = Scene.For(Theme.Now);
    int frame;

    public Gtk.Widget Widget { get; }

    public ShelfView(Gtk.Window window, Action<Book> open, Action add, Action<Book> indexAgain)
    {
        (this.window, this.open, this.add, this.indexAgain) = (window, open, add, indexAgain);
        (shelf.SelectionMode, shelf.ColumnSpacing, shelf.RowSpacing, shelf.MinChildrenPerLine, shelf.MaxChildrenPerLine) = (
            Gtk.SelectionMode.None,
            28,
            32,
            2,
            5
        );
        (shelf.Halign, shelf.MarginTop) = (Gtk.Align.Start, 40);
        shelf.AddCssClass("shelf");
        var column = Parts.Down(0, Banner(), shelf);
        (column.MarginTop, column.MarginBottom, column.MarginStart, column.MarginEnd) = (8, 32, 32, 32);
        var clamp = Adw.Clamp.New();
        (clamp.MaximumSize, clamp.TighteningThreshold, clamp.Child) = (Column + 64, Column + 64, column);
        var scroller = Parts.Scrolled(clamp);
        scroller.AddCssClass("list");
        Widget = scroller;
        Theme.Changed += () => scene = Scene.For(Theme.Now);
        var refresh = Parts.Calm(RefreshMs, Refresh);
        Library.Changed += refresh;
        window.OnDestroy += (_, _) => Library.Changed -= refresh;
        Refresh();
    }

    Gtk.Widget Banner()
    {
        var motion = new Motion(BannerScale, () =>
        {
            mind.Step();
            return scene.Draw(frame++, mind.Pose(cards.Count > 0 && Library.Shelf.Any(b => Library.SessionOf(b.Book) is { Busy: true })));
        });
        var picture = motion.Widget;
        picture.AddCssClass("banner");
        picture.Overflow = Gtk.Overflow.Hidden;
        (picture.ContentFit, picture.TooltipText) = (Gtk.ContentFit.Contain, "Pet the cat");
        picture.SetSizeRequest(-1, Scene.Height * BannerScale);
        var click = Gtk.GestureClick.New();
        click.OnPressed += (_, at) =>
        {
            var (x, y) = (at.X * Scene.Width / picture.GetWidth(), at.Y * Scene.Height / picture.GetHeight());
            if (x >= Scene.CatX && x < Scene.CatX + Cat.Width && y >= scene.CatY && y < scene.CatY + Cat.Height)
                mind.Pet();
        };
        picture.AddController(click);
        return picture;
    }

    void Refresh()
    {
        var books = Library.Shelf.ToList();
        if (!books.Select(b => b.Id).SequenceEqual(cards.Select(c => c.Id)) || shelf.GetFirstChild() is null)
            Fill(books);
        foreach (var card in cards)
            card.Refresh();
    }

    void Fill(List<(string Id, Book Book)> books)
    {
        shelf.RemoveAll();
        cards.Clear();
        foreach (var (id, book) in books)
            shelf.Append(Draw(id, book));
        var more = Gtk.Button.New();
        more.SetChild(Parts.Picture("plus"));
        more.AddCssClass("add");
        (more.TooltipText, more.Valign, more.Halign) = ("Add books (Ctrl+O)", Gtk.Align.Start, Gtk.Align.Start);
        more.OnClicked += (_, _) => add();
        shelf.Append(more);
        for (var child = shelf.GetFirstChild(); child is not null; child = child.GetNextSibling())
            child.Focusable = false;
    }

    Gtk.Widget Draw(string id, Book book)
    {
        var picture = Gtk.Picture.New();
        picture.CanShrink = true;
        var size = Adw.Clamp.New();
        (size.MaximumSize, size.TighteningThreshold, size.Child) = (CoverWide, CoverWide, picture);
        size.SetSizeRequest(CoverWide, -1);
        var cover = Gtk.Button.New();
        cover.SetChild(size);
        cover.AddCssClass("cover");
        (cover.TooltipText, cover.Halign) = ($"Open {book.Title}", Gtk.Align.Start);
        cover.OnClicked += (_, _) => open(book);

        var name = Parts.Wrapped(book.Title, "small");
        (name.Lines, name.Ellipsize, name.MaxWidthChars) = (4, Pango.EllipsizeMode.End, 12);
        var status = Parts.Wrapped("", "quiet", "small");
        var under = Parts.Down(0, name, status);
        (under.Hexpand, under.MarginStart, under.MarginTop) = (true, 4, 3);
        var menu = Parts.MenuIcon(
            "more",
            "More",
            Parts.Menu(
                Parts.Line("again", "Index again", "", () => indexAgain(book)),
                Parts.Line("rename", "Rename", "", () => Parts.Go(() => Rename(book), _ => { })),
                Parts.Line("folder", "Show in folder", "", () => Gtk.FileLauncher.New(Gio.FileHelper.NewForPath(book.Path)).OpenContainingFolderAsync(window)),
                Parts.Line("remove", "Take off the shelf", "", () => Parts.Go(() => Library.Remove(book), _ => { }))
            )
        );
        menu.Valign = Gtk.Align.Start;
        var line = Parts.Across(0, under, menu);
        line.MarginTop = 10;
        var card = Parts.Down(0, cover, line);
        card.SetSizeRequest(CoverWide + 8, -1);
        card.Valign = Gtk.Align.Start;
        cards.Add(new(id, book, picture, status));
        return card;
    }

    async Task Rename(Book book)
    {
        if (await Dialogs.Name(window, "Rename", book.Title) is not { Length: > 0 } title)
            return;
        Library.Rename(book, title);
        cards.Clear();
        Refresh();
    }
}
