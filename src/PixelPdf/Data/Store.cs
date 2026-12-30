using System.Text.Json;
using System.Text.Json.Serialization;

namespace PixelPdf.Data;

/// <summary>Choices of the reader, in ~/.config/pixel-pdf/settings.json.</summary>
public sealed class Settings
{
    /// <summary>"dusk", "lofi", or empty to follow the desktop.</summary>
    public string Theme { get; set; } = "";

    /// <summary>The book that was open when the app was closed. It opens again at the next start.</summary>
    public string LastBook { get; set; } = "";

    /// <summary>Who answers questions: "laptop", "server", "claude", "codex" or "agy".</summary>
    public string Helper { get; set; } = "laptop";

    /// <summary>The model for each helper. Without one it uses its own choice.</summary>
    public Dictionary<string, string> Models { get; set; } = [];

    /// <summary>What SSH calls the laptop.</summary>
    public string Laptop { get; set; } = "rtx";

    /// <summary>The address of a local model.</summary>
    public string Server { get; set; } = "http://127.0.0.1:1234/v1";
    public int LocalPort { get; set; } = 11435;

    /// <summary>Whether the web may be searched for an answer that is not in the book.</summary>
    public bool SearchWeb { get; set; }
    public uint PenColour { get; set; } = 0x1a4fd6;
    public double PenWidth { get; set; } = 2;
    public uint HighlightColour { get; set; } = 0xffe45c;
    public uint TextColour { get; set; } = 0x1a4fd6;
    public double TextSize { get; set; } = 12;
    public string TextFont { get; set; } = "hand";
    public bool Sidebar { get; set; }

    /// <summary>Whether the colours and sizes of a tool go away when they are not used.</summary>
    public bool HideTools { get; set; } = true;
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 900;
    public bool Maximized { get; set; }
}

/// <summary>What is remembered about one book.</summary>
public sealed class Book
{
    public string Path { get; set; } = "";

    /// <summary>What the book is recognised by, whatever its file is called. See Fingerprint.</summary>
    public string Content { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime Opened { get; set; }
    public int Pages { get; set; }
    public int Page { get; set; }
    public double Down { get; set; }
    public double Zoom { get; set; }
    public string Fit { get; set; } = "width";
    public bool TwoUp { get; set; }
    public int Turn { get; set; }

    /// <summary>Pages that were read: 0-based page numbers as ranges, such as "0-14,20".</summary>
    public string Read { get; set; } = "";
    public double Seconds { get; set; }
    public Dictionary<string, double> Days { get; set; } = [];
    public bool StudyPaused { get; set; }
    public bool OnShelf { get; set; } = true;
}

/// <summary>What a helper wrote down about a page.</summary>
public sealed record Study(string Title, string Summary, List<Tip> Tips, List<Visual> Visuals, List<string> Topics);

public sealed record Tip(string Kind, string Text);

public sealed record Visual(string Kind, string Description, string ReadableValues);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true)]
[
    JsonSerializable(typeof(Settings)),
    JsonSerializable(typeof(Dictionary<string, Book>)),
    JsonSerializable(typeof(Study)),
    JsonSerializable(typeof(Ask.CheckedAnswers))
]
public sealed partial class Shapes : JsonSerializerContext;

/// <summary>The app's own files: settings, the shelf, reading progress and page studies.</summary>
public static class Store
{
    static string Home(string variable, string otherwise) =>
        System.IO.Path.Combine(
            Environment.GetEnvironmentVariable(variable) is { Length: > 0 } set
                ? set
                : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), otherwise),
            "pixel-pdf"
        );

    static readonly string SettingsFile = System.IO.Path.Combine(Home("XDG_CONFIG_HOME", ".config"), "settings.json");
    static readonly string Folder = Home("XDG_DATA_HOME", ".local/share");
    static readonly string BooksFile = System.IO.Path.Combine(Folder, "books.json");

    public static Settings Settings { get; } = Read(SettingsFile, Shapes.Default.Settings) ?? new();
    public static Dictionary<string, Book> Books { get; } = Read(BooksFile, Shapes.Default.DictionaryStringBook) ?? [];

    public static string Cover(string key) => System.IO.Path.Combine(Folder, "covers", $"{key}.png");

    public static string StudyFolder(string key) => System.IO.Path.Combine(Folder, "study", key);

    public static string StudyOf(string key, int page) => System.IO.Path.Combine(StudyFolder(key), $"{page + 1:0000}.json");

    /// <summary>Where the words are kept that were recognised on scanned pages.</summary>
    public static string ScanFolder(string key) => System.IO.Path.Combine(Folder, "scans", key);

    public static string ScanOf(string key, int page) => System.IO.Path.Combine(ScanFolder(key), $"{page + 1:0000}.txt");

    public static void SaveSettings() => Write(SettingsFile, Settings, Shapes.Default.Settings);

    public static void SaveBooks() => Write(BooksFile, Books, Shapes.Default.DictionaryStringBook);

    public static T? Read<T>(string file, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> shape)
        where T : class
    {
        if (!File.Exists(file))
            return null;
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(file), shape);
        }
        // NOTE: a damaged file is put aside, not overwritten, so progress can still be rescued by hand.
        catch (JsonException)
        {
            File.Move(file, file + ".damaged", true);
            return null;
        }
    }

    public static void Write<T>(string file, T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> shape) =>
        Write(file, JsonSerializer.Serialize(value, shape));

    public static void Write(string file, string text)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        var fresh = file + ".new";
        File.WriteAllText(fresh, text);
        File.Move(fresh, file, true);
    }
}
