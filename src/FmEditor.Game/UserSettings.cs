using System.Text.Json;

namespace FmEditor.Game;

/// <summary>What the editor remembers between runs.</summary>
public sealed class UserSettings
{
    public string? Currency { get; set; }
    public bool AutoAttach { get; set; } = true;
    public string MyClub { get; set; } = "";

    /// <summary>"personId|name": the name guards against the ID belonging to somebody else in another database.</summary>
    public HashSet<string> PlayerShortlist { get; set; } = [];
    public HashSet<string> StaffShortlist { get; set; } = [];

    public string Mode { get; set; } = "Players";
    /// <summary>Filter boxes by name; anything missing keeps its default.</summary>
    public Dictionary<string, string> Filters { get; set; } = [];
    /// <summary>List name → sorted column and direction.</summary>
    public Dictionary<string, SortChoice> Sorting { get; set; } = [];

    public double WindowWidth { get; set; }
    public double WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    public double ListWidth { get; set; }
    /// <summary>"List:Header" of columns the user switched off.</summary>
    public HashSet<string> HiddenColumns { get; set; } = [];
    public HashSet<string> CollapsedPanels { get; set; } = [];
    /// <summary>Attribute filters as "Name:minimum".</summary>
    public List<string> AttributeFilters { get; set; } = [];

    public static string Key(int personId, string name) => $"{personId}|{name}";

    /// <summary>%APPDATA%\FM27LiveEditor, or FMEDITOR_SETTINGS_DIR for automated checks.</summary>
    public static string DefaultFolder =>
        Environment.GetEnvironmentVariable("FMEDITOR_SETTINGS_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FM27LiveEditor");

    /// <summary>Never fails: a missing or damaged file just means default settings.</summary>
    public static UserSettings Load(string folder)
    {
        try
        {
            string file = Path.Combine(folder, "settings.json");
            if (File.Exists(file))
                return JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(file)) ?? new UserSettings();

            // The first version only stored the currency, in its own file.
            string old = Path.Combine(folder, "currency.txt");
            return new UserSettings { Currency = File.Exists(old) ? File.ReadAllText(old).Trim() : null };
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new UserSettings();
        }
    }

    public void Save(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "settings.json"),
            JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}

public sealed record SortChoice(string Column, bool Descending);
