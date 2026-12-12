using System.Globalization;
using System.Text.Json.Nodes;

namespace FmEditor.Game;

/// <summary>A named group of one-byte fields stored next to each other (attributes, positions, personality).</summary>
public sealed record FieldGroupLayout(int Scale, IReadOnlyDictionary<string, int> Fields);

/// <summary>A C++ object: its RTTI class name (if any), size, and named field offsets.</summary>
public sealed record ObjectLayout(string? ClassName, int Size, IReadOnlyDictionary<string, int> Fields)
{
    public int this[string field] =>
        Fields.TryGetValue(field, out int offset) ? offset : throw new KeyNotFoundException($"Layout has no field '{field}'.");

    public bool Has(string field) => Fields.ContainsKey(field);
}

/// <summary>Where things live in memory for one game build. Loaded from layouts/fm27-&lt;build&gt;.json.</summary>
public sealed class GameLayout
{
    public required string Build { get; init; }
    public required string Module { get; init; }

    /// <summary>Later game versions on which the same offsets were checked in game.</summary>
    public IReadOnlySet<string> AlsoVerified { get; init; } = new HashSet<string>();
    public required ObjectLayout Player { get; init; }
    public required ObjectLayout PlayingData { get; init; }
    public required ObjectLayout Team { get; init; }
    public required ObjectLayout Club { get; init; }
    public required ObjectLayout Nation { get; init; }
    public required ObjectLayout Contract { get; init; }
    public required ObjectLayout Currency { get; init; }
    public required ObjectLayout Injury { get; init; }
    public required ObjectLayout InjuryRecord { get; init; }
    public required ObjectLayout ClubFinance { get; init; }
    public required ObjectLayout ClubDetails { get; init; }
    public required FieldGroupLayout Attributes { get; init; }
    public required FieldGroupLayout Positions { get; init; }
    public required FieldGroupLayout Personality { get; init; }
    public required IReadOnlySet<string> HiddenAttributes { get; init; }
    public required IReadOnlySet<string> GoalkeepingAttributes { get; init; }

    public required ObjectLayout Staff { get; init; }
    public required ObjectLayout NonPlayingData { get; init; }
    public required FieldGroupLayout StaffAttributes { get; init; }
    public required FieldGroupLayout StaffTendencies { get; init; }

    /// <summary>Extra classes to locate at attach time if present (e.g. staff). Missing ones are skipped.</summary>
    public IReadOnlyList<string> OptionalClasses => new[] { NonPlayingData.ClassName, Contract.ClassName, Club.ClassName, ClubFinance.ClassName, Currency.ClassName }.OfType<string>().ToList();

    public static GameLayout Load(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path))!;
        return new GameLayout
        {
            Build = (string)root["build"]!,
            Module = (string)root["module"]!,
            AlsoVerified = Names(root["alsoVerified"]),
            Player = Object(root["player"]!),
            PlayingData = Object(root["playingData"]!),
            Team = Object(root["team"]!),
            Club = Object(root["club"]!),
            Nation = Object(root["nation"]!),
            Contract = Object(root["contract"]!),
            Currency = Object(root["currency"]!),
            Injury = Object(root["injury"]!),
            InjuryRecord = Object(root["injuryRecord"]!),
            ClubFinance = Object(root["clubFinance"]!),
            ClubDetails = Object(root["clubDetails"]!),
            Staff = Object(root["staff"]!),
            NonPlayingData = Object(root["nonPlayingData"]!),
            StaffAttributes = Group(root["staffAttributes"]!),
            StaffTendencies = Group(root["staffTendencies"]!),
            Attributes = Group(root["attributes"]!),
            Positions = Group(root["positions"]!),
            Personality = Group(root["personality"]!),
            HiddenAttributes = Names(root["attributes"]!["hidden"]),
            GoalkeepingAttributes = Names(root["attributes"]!["goalkeeping"]),
        };
    }

    /// <summary>Looks for layouts/fm27-*.json next to the app or in any parent folder (handy when running from bin/).</summary>
    public static string? FindLayoutFile(string build = "*")
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var folder = Path.Combine(dir.FullName, "layouts");
            if (!Directory.Exists(folder)) continue;
            var file = Directory.GetFiles(folder, $"fm27-{build}.json").OrderByDescending(x => x).FirstOrDefault();
            if (file is not null) return file;
        }
        return null;
    }

    private static ObjectLayout Object(JsonNode node) => new(
        (string?)node["class"],
        node["size"] is { } size ? Hex(size) : 0,
        node["fields"]!.AsObject().ToDictionary(kv => kv.Key, kv => Hex(kv.Value)));

    private static FieldGroupLayout Group(JsonNode node) => new(
        (int)node["scale"]!,
        node["fields"]!.AsObject().ToDictionary(kv => kv.Key, kv => (int)kv.Value!));

    private static IReadOnlySet<string> Names(JsonNode? node) =>
        node is null ? new HashSet<string>() : node.AsArray().Select(n => (string)n!).ToHashSet();

    /// <summary>Accepts "0x2D8" or a plain number.</summary>
    private static int Hex(JsonNode? node)
    {
        var text = node!.ToString();
        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? int.Parse(text[2..], NumberStyles.HexNumber)
            : int.Parse(text);
    }
}
