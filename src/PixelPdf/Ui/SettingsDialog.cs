using System.Diagnostics;
using PixelPdf.Ask.Helpers;
using PixelPdf.Books;
using PixelPdf.Data;

namespace PixelPdf.Ui;

/// <summary>Where the reader chooses who answers questions and how the tools behave. Every change counts at once and is kept when the window closes.</summary>
sealed class SettingsDialog
{
    const int Wide = 480,
        Margin = 24,
        TallestFields = 250,
        TryTokens = 30;
    static readonly TimeSpan TryFor = TimeSpan.FromMinutes(1);

    readonly Gtk.Box fields = Parts.Down(10);
    readonly Gtk.Label result = Parts.Wrapped("", "quiet", "small");
    readonly CancellationTokenSource closed = new();
    Helper chosen = Choice.ForQuestions;
    int tries;

    public void Show(Gtk.Widget over)
    {
        var all = Parts.Down(6, Parts.Words("Who answers your questions", "section"));
        (all.MarginStart, all.MarginEnd, all.MarginTop, all.MarginBottom) = (Margin, Margin, 8, Margin);
        Gtk.CheckButton? first = null;
        foreach (var helper in Choice.All)
        {
            var button = Gtk.CheckButton.NewWithLabel(helper.Name);
            button.SetGroup(first);
            first ??= button;
            button.Active = helper == chosen;
            button.OnToggled += (_, _) =>
            {
                if (button.Active)
                    Choose(helper);
            };
            all.Append(button);
        }
        fields.MarginTop = 10;
        // NOTE: room for the longest choice, so that the window does not change its height under the pointer.
        fields.SetSizeRequest(-1, TallestFields);
        all.Append(fields);
        ShowFields();
        var hide = Gtk.CheckButton.NewWithLabel("Hide colours and sizes when not in use");
        hide.Active = Store.Settings.HideTools;
        hide.OnToggled += (_, _) => Store.Settings.HideTools = hide.Active;
        var tools = Parts.Words("Drawing and typing", "section");
        tools.MarginTop = 14;
        all.Append(tools);
        all.Append(hide);
        all.Append(Parts.Wrapped("Click the tool again to bring them back.", "quiet", "small"));

        var bar = Adw.HeaderBar.New();
        bar.TitleWidget = Parts.Words("Settings", "strong");
        var view = Adw.ToolbarView.New();
        view.AddTopBar(bar);
        view.Content = all;
        var dialog = Adw.Dialog.New();
        (dialog.ContentWidth, dialog.Child) = (Wide, view);
        dialog.OnClosed += (_, _) =>
        {
            closed.Cancel();
            Store.SaveSettings();
            Library.HelperChanged();
        };
        dialog.Present(over);
    }

    void Choose(Helper helper)
    {
        chosen = helper;
        Store.Settings.Helper = helper.Id;
        ShowFields();
    }

    void ShowFields()
    {
        fields.Empty();
        var privacy = Parts.Wrapped(chosen.Privacy, "quiet");
        fields.Append(privacy);
        if (chosen is LaptopOllama)
            fields.Append(Field("Laptop", "Its name for SSH", Store.Settings.Laptop, name => Store.Settings.Laptop = name));
        if (chosen is LocalServer)
            fields.Append(Field("Address", "http://127.0.0.1:1234/v1", Store.Settings.Server, address =>
                {
                    Store.Settings.Server = address;
                    privacy.SetText(chosen.Privacy);
                }));
        var usual = chosen switch
        {
            LaptopOllama => chosen.UsualModel,
            LocalServer => "The first one it offers",
            _ => "Its own choice",
        };
        var model = Field("Model", usual, Store.Settings.Models.GetValueOrDefault(chosen.Id) ?? "", name => chosen.Model = name);
        model.Append(ModelList((Gtk.Entry)model.GetLastChild()!));
        fields.Append(model);
        if (chosen.Web != WebAccess.None)
            AddWeb();
        if (!chosen.IsLocal)
            fields.Append(Parts.Wrapped("It only gets the questions you ask. Studying the pages in the background stays with the laptop.", "quiet", "small"));

        var test = Gtk.Button.NewWithLabel("Try it");
        test.Halign = Gtk.Align.Start;
        test.OnClicked += (_, _) => Parts.Go(Try, Say);
        Say("");
        fields.Append(test);
        fields.Append(result);
    }

    void AddWeb()
    {
        var search = Gtk.CheckButton.NewWithLabel("Search the web when the book does not say");
        search.Active = Store.Settings.SearchWeb;
        search.OnToggled += (_, _) => Store.Settings.SearchWeb = search.Active;
        fields.Append(search);
        var way =
            chosen.Web == WebAccess.ByItself
                ? $"{chosen.Name} searches by itself, with words it chooses."
                : "A few search words go to DuckDuckGo, or to Wikipedia. Pages of your book do not.";
        fields.Append(Parts.Wrapped(way, "quiet", "small"));
    }

    /// <summary>The models the helper has, asked for when the list is opened.</summary>
    Gtk.Widget ModelList(Gtk.Entry entry)
    {
        var helper = chosen;
        var lines = Parts.Down(0);
        var menu = Parts.Menu(lines);
        menu.OnShow += (_, _) =>
            Parts.Go(
                async () =>
                {
                    lines.Empty();
                    lines.Append(Parts.Words("Looking…", "quiet"));
                    var all = await helper.Models(closed.Token);
                    lines.Empty();
                    foreach (var name in all.Prepend(""))
                    {
                        var line = Parts.Line("check", name == "" ? "Its usual one" : name, "", () =>
                        {
                            entry.SetText(name);
                            menu.Popdown();
                        });
                        line.Child!.GetFirstChild()!.Opacity = name == entry.GetText() ? 1 : 0;
                        lines.Append(line);
                    }
                    if (all.Count == 0)
                        lines.Append(Parts.Wrapped("No list to choose from. Type the name of a model.", "quiet", "small"));
                },
                Say
            );
        return Parts.MenuIcon("down", "Choose a model", menu);
    }

    Gtk.Box Field(string name, string otherwise, string now, Action<string> keep)
    {
        const int NameLetters = 8;
        var label = Parts.Words(name);
        label.WidthChars = NameLetters;
        var entry = Gtk.Entry.New();
        entry.SetText(now);
        (entry.PlaceholderText, entry.Hexpand, entry.Valign) = (otherwise, true, Gtk.Align.Center);
        entry.OnNotify += (_, change) =>
        {
            if (change.Pspec.GetName() != "text")
                return;
            keep(entry.GetText().Trim());
            chosen.Reset();
        };
        return Parts.Across(12, label, entry);
    }

    void Say(string words)
    {
        tries++;
        result.SetText(words);
        result.Visible = words != "";
    }

    async Task Try()
    {
        var helper = chosen;
        Say($"Connecting to {helper.Name}…");
        var mine = tries;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        limit.CancelAfter(TryFor);
        string said;
        try
        {
            said = await helper.Connect(limit.Token) ?? await Answer(helper, limit.Token);
        }
        catch (OperationCanceledException)
        {
            said = $"{helper.Name} took too long.";
        }
        catch (Exception e) when (e is InvalidOperationException or HttpRequestException or IOException or System.Text.Json.JsonException)
        {
            said = e.Message;
        }
        // NOTE: another choice may have been made meanwhile, and after closing there is nothing left to write on.
        if (mine == tries && !closed.IsCancellationRequested)
            Say(said);
    }

    static async Task<string> Answer(Helper helper, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew();
        var answer = await helper.Ask([new("user", "Answer with the single word: ready")], TryTokens, stop);
        return answer.Trim() == "" ? $"{helper.Name} gave no answer."
            : helper.Model == "" ? $"It works. It answered in {clock.Elapsed.TotalSeconds:0.0} seconds."
            : $"It works, with {helper.Model}. It answered in {clock.Elapsed.TotalSeconds:0.0} seconds.";
    }
}
