using System.Diagnostics;
using PixelPdf.Ask.Helpers;
using PixelPdf.Books;
using PixelPdf.Data;

namespace PixelPdf.Ui;

/// <summary>Where the reader chooses who answers questions. Every change counts at once and is kept when the window closes.</summary>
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
        fields.Append(Field("Model", usual, Store.Settings.Models.GetValueOrDefault(chosen.Id) ?? "", model => chosen.Model = model));
        if (!chosen.IsLocal)
            fields.Append(Parts.Wrapped("It only gets the questions you ask. Studying the pages in the background stays with the laptop.", "quiet", "small"));

        var test = Gtk.Button.NewWithLabel("Try it");
        test.Halign = Gtk.Align.Start;
        test.OnClicked += (_, _) => Parts.Go(Try, Say);
        Say("");
        fields.Append(test);
        fields.Append(result);
    }

    Gtk.Widget Field(string name, string otherwise, string now, Action<string> keep)
    {
        const int NameLetters = 8;
        var label = Parts.Words(name);
        label.WidthChars = NameLetters;
        var entry = Gtk.Entry.New();
        entry.SetText(now);
        (entry.PlaceholderText, entry.Hexpand) = (otherwise, true);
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
