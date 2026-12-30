using PixelPdf.Ask.Helpers;
using PixelPdf.Data;
using PixelPdf.Ui;

namespace PixelPdf;

/// <summary>Starts the app and hands files to its windows. A second start only tells the first one what to open.</summary>
public static class App
{
    public const string Name = "Pixel PDF",
        Id = "dev.dreadwing5.PixelPdf";

    static readonly List<Window> Windows = [];
    static Adw.Application app = null!;

    public static int Main(string[] arguments)
    {
        Adw.Module.Initialize();
        Theme.AddFonts();
        app = Adw.Application.New(Id, Gio.ApplicationFlags.HandlesOpen);
        app.OnStartup += (_, _) =>
        {
            Theme.Start();
            Gtk.Window.SetDefaultIconName(Id);
        };
        app.OnActivate += (_, _) => Activate();
        app.OnOpen += (_, given) =>
        {
            foreach (var path in given.Files.Select(f => f.GetPath()).OfType<string>())
                Open(path);
        };
        var result = app.RunWithSynchronizationContext([Name, .. arguments]);
        Choice.Reset();
        return result;
    }

    static void Activate()
    {
        if (Windows.Count == 0)
        {
            var window = NewWindow();
            if (File.Exists(Store.Settings.LastBook))
                Parts.Go(() => window.Open(Store.Settings.LastBook), _ => { });
        }
        Windows[^1].Present();
    }

    static void Open(string path)
    {
        var window = Windows.FirstOrDefault(w => w.IsHome) ?? NewWindow();
        window.Present();
        Parts.Go(() => window.Open(path), _ => { });
    }

    public static Window NewWindow()
    {
        var window = new Window(app, closed => Windows.Remove(closed));
        Windows.Add(window);
        return window;
    }
}
