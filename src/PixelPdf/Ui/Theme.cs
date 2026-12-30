using System.Globalization;
using System.Runtime.InteropServices;
using PixelPdf.Data;

namespace PixelPdf.Ui;

/// <summary>The colours of one of the two themes. Page is the paper of the window, Chip a raised part of it and Bar the accent.</summary>
public sealed record Look(string Id, bool Dark, string Page, string Line, string Chip, string Ink, string Mid, string Bar);

/// <summary>Dusk is the light theme and Lo-fi the dark one. Both come from Sachin's Corner.</summary>
public static class Theme
{
    // NOTE: above the user's own GTK theme, which is at 800 and also sets named colours.
    const uint AboveUserTheme = 801;

    public static readonly Look Dusk = new("dusk", false, "#fffefa", "#e8e6e2", "#f1efea", "#242329", "#64636b", "#b4532f");
    public static readonly Look LoFi = new("lofi", true, "#2a1c1f", "#4b3539", "#39272a", "#f6e7d3", "#c8ad9a", "#eda766");

    static readonly Gtk.CssProvider Provider = Gtk.CssProvider.New();
    static readonly Gtk.CssProvider Typing = Gtk.CssProvider.New();
    static readonly string Assets = Path.Combine(AppContext.BaseDirectory, "Assets");

    public static Look Now { get; private set; } = Dusk;
    public static event Action? Changed;

    [DllImport("libfontconfig.so.1")]
    static extern int FcConfigAppFontAddFile(nint config, [MarshalAs(UnmanagedType.LPUTF8Str)] string file);

    /// <summary>Makes the app's own fonts known. This has to happen before GTK draws any text.</summary>
    public static void AddFonts()
    {
        foreach (var font in Directory.GetFiles(Path.Combine(Assets, "fonts"), "*.ttf"))
            FcConfigAppFontAddFile(0, font);
    }

    public static void Start()
    {
        var display = Gdk.Display.GetDefault()!;
        Gtk.IconTheme.GetForDisplay(display).AddSearchPath(Path.Combine(Assets, "icons"));
        Gtk.StyleContext.AddProviderForDisplay(display, Provider, AboveUserTheme);
        Gtk.StyleContext.AddProviderForDisplay(display, Typing, AboveUserTheme + 1);
        Use(
            Store.Settings.Theme switch
            {
                "dusk" => Dusk,
                "lofi" => LoFi,
                _ => Adw.StyleManager.GetDefault().Dark ? LoFi : Dusk,
            }
        );
    }

    public static void Switch()
    {
        Use(Now == Dusk ? LoFi : Dusk);
        Store.Settings.Theme = Now.Id;
        Store.SaveSettings();
    }

    static void Use(Look look)
    {
        Now = look;
        Adw.StyleManager.GetDefault().ColorScheme = look.Dark ? Adw.ColorScheme.ForceDark : Adw.ColorScheme.ForceLight;
        Provider.LoadFromString(Colours(look) + File.ReadAllText(Path.Combine(Assets, "style.css")) + Palette.Style);
        Changed?.Invoke();
    }

    /// <summary>Gives the box for typing on a page the look the text will have.</summary>
    public static void SetTyping(string family, double pixels, uint colour) =>
        Typing.LoadFromString(
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""
                textview.typing { font-family: "{{family}}"; font-size: {{pixels:0.##}}px; }
                textview.typing, textview.typing text { color: #{{colour:x6}}; background: transparent; caret-color: #{{colour:x6}}; }
                """
            )
        );

    static string Colours(Look l) => $$"""
        @define-color paper {{l.Page}}; @define-color line {{l.Line}}; @define-color chip {{l.Chip}};
        @define-color ink {{l.Ink}}; @define-color mid {{l.Mid}}; @define-color bar {{l.Bar}};
        @define-color window_bg_color {{l.Page}}; @define-color window_fg_color {{l.Ink}};
        @define-color view_bg_color {{l.Page}}; @define-color view_fg_color {{l.Ink}};
        @define-color popover_bg_color {{l.Page}}; @define-color popover_fg_color {{l.Ink}};
        @define-color dialog_bg_color {{l.Page}}; @define-color dialog_fg_color {{l.Ink}};
        @define-color card_bg_color {{l.Chip}}; @define-color card_fg_color {{l.Ink}};
        @define-color accent_color {{l.Bar}}; @define-color accent_bg_color {{l.Bar}}; @define-color accent_fg_color {{l.Page}};

        """;
}
