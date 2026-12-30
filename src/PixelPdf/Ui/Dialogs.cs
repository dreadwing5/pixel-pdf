using PixelPdf.Books;
using PixelPdf.Pdf;

namespace PixelPdf.Ui;

/// <summary>Questions the window asks before it goes on.</summary>
static class Dialogs
{
    public const string Cancel = "cancel";

    /// <summary>Asks and returns the id of the answer, or "cancel".</summary>
    public static Task<string> Choose(Gtk.Widget over, string heading, string body, Gtk.Widget? inside, string main, params (string Id, string Label)[] answers)
    {
        var done = new TaskCompletionSource<string>();
        var dialog = Adw.AlertDialog.New(heading, body);
        dialog.AddResponse(Cancel, "Cancel");
        foreach (var (id, label) in answers)
            dialog.AddResponse(id, label);
        dialog.SetResponseAppearance(main, Adw.ResponseAppearance.Suggested);
        (dialog.CloseResponse, dialog.DefaultResponse, dialog.ExtraChild) = (Cancel, main, inside);
        dialog.OnResponse += (_, answer) => done.TrySetResult(answer.Response);
        dialog.Present(over);
        inside?.GrabFocus();
        return done.Task;
    }

    public static async Task<string?> Name(Gtk.Widget over, string heading, string now)
    {
        var entry = Gtk.Entry.New();
        entry.SetText(now);
        entry.ActivatesDefault = true;
        return await Choose(over, heading, "", entry, "ok", ("ok", "Rename")) == "ok" ? entry.GetText().Trim() : null;
    }

    /// <summary>Opens a book, asking for its password for as long as it takes. Null when the reader gives up.</summary>
    public static async Task<Session?> Open(Gtk.Widget over, string path)
    {
        string? password = null;
        while (true)
        {
            try
            {
                return await Library.Open(path, password);
            }
            catch (PasswordNeeded)
            {
                var entry = Gtk.PasswordEntry.New();
                (entry.ShowPeekIcon, entry.ActivatesDefault) = (true, true);
                var body = password is null ? $"{Path.GetFileName(path)} is protected." : "That password is not right. Try again.";
                if (await Choose(over, "Password", body, entry, "open", ("open", "Open")) != "open")
                    return null;
                password = entry.GetText();
            }
        }
    }

    static Gtk.FileDialog Files(string title)
    {
        var pdfs = Gtk.FileFilter.New();
        pdfs.Name = "PDF";
        pdfs.AddMimeType("application/pdf");
        pdfs.AddSuffix("pdf");
        var dialog = Gtk.FileDialog.New();
        (dialog.Title, dialog.DefaultFilter) = (title, pdfs);
        return dialog;
    }

    public static async Task<List<string>> PickFiles(Gtk.Window over)
    {
        try
        {
            var picked = await Files("Add books").OpenMultipleAsync(over);
            return picked is null
                ? []
                : [.. Enumerable.Range(0, (int)picked.GetNItems()).Select(n => (picked.GetObject((uint)n) as Gio.File)?.GetPath()).OfType<string>()];
        }
        // NOTE: GTK reports a closed file window as an error.
        catch (GLib.GException)
        {
            return [];
        }
    }

    public static async Task<string?> PickTarget(Gtk.Window over, string path)
    {
        var dialog = Files("Save a copy");
        dialog.InitialName = $"{Path.GetFileNameWithoutExtension(path)} (copy).pdf";
        dialog.InitialFolder = Gio.FileHelper.NewForPath(Path.GetDirectoryName(path)!);
        try
        {
            return (await dialog.SaveAsync(over))?.GetPath();
        }
        catch (GLib.GException)
        {
            return null;
        }
    }
}
