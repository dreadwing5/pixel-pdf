using PixelPdf.Books;
using PixelPdf.Data;

namespace PixelPdf.Ui;

/// <summary>The percentage in the bar, and behind it what has been read, how long it took and how long the rest may take.</summary>
sealed class ReadingMenu
{
    readonly Viewer viewer;
    readonly Gtk.MenuButton button = Gtk.MenuButton.New();
    readonly Gtk.Label share = Parts.Words("", "huge"),
        pages = Parts.Words("", "quiet"),
        chapter = Parts.Wrapped("", "quiet", "small"),
        time = Parts.Wrapped("", "quiet", "small");
    readonly Gtk.ProgressBar line = Gtk.ProgressBar.New();
    readonly Gtk.Button thisPage;
    Session? session;

    public Gtk.Widget Widget => button;

    /// <summary>The reader changed by hand which pages count as read.</summary>
    public event Action? Changed;

    public ReadingMenu(Viewer viewer)
    {
        this.viewer = viewer;
        var numbers = Parts.Down(8, Parts.Across(10, share, pages), line, chapter, time);
        numbers.AddCssClass("stats");
        thisPage = Parts.Line("check", "", "", () => Set(tracker => tracker.Set(viewer.Current, viewer.Current, !tracker.IsRead(viewer.Current))));
        var menu = Parts.Menu(
            numbers,
            thisPage,
            Parts.Line("page", "Everything up to here is read", "", () => Set(tracker => tracker.Set(0, viewer.Current, true))),
            Parts.Line("undo", "Start again from 0%", "", () => Set(tracker => tracker.Restart()))
        );
        menu.OnShow += (_, _) => Refresh();
        button.AddCssClass("percent");
        (button.Valign, button.Popover, button.TooltipText) = (Gtk.Align.Center, menu, "How much you have read");
    }

    public void Use(Session? open)
    {
        session = open;
        Refresh();
    }

    void Set(Action<Tracker> change)
    {
        if (session is null)
            return;
        change(session.Tracker);
        Refresh();
        Changed?.Invoke();
    }

    public void Refresh()
    {
        if (session is null)
            return;
        var read = session.Tracker;
        button.Label = read.Percent;
        share.SetText(read.Percent);
        pages.SetText($"{read.Done} of {read.Pages} pages read");
        line.Fraction = read.Share;
        chapter.Visible = false;
        if (session.Insight.ChapterOf(viewer.Current) is var (title, from, to))
        {
            chapter.SetText($"{title}: {Tracker.Of(read.DoneBetween(from, to), to - from)}");
            chapter.Visible = true;
        }
        time.SetText(
            $"{InWords(read.Seconds)} in all, {InWords(read.Today)} today{(read.Left is { } left ? $"\nAbout {InWords(left.TotalSeconds)} left at this pace" : "")}"
        );
        thisPage.Say(read.IsRead(viewer.Current) ? "close" : "check", read.IsRead(viewer.Current) ? "This page is not read" : "This page is read");
    }

    public static string InWords(double seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes} min" : $"{(int)time.TotalMinutes} min";
    }
}
