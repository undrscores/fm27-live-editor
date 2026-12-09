using System.Globalization;
using System.Text.Json.Nodes;

namespace FmEditor.Game;

/// <summary>A named group of one-byte fields stored next to each other (attributes, positions, personality).</summary>
public sealed record FieldGroupLayout(int Scale, IReadOnlyDictionary<string, int> Fields);

public sealed record PlayerLayout(
    string ClassName, int Size,
    int Team, int PlayingData, int PersonId, int FirstName, int LastName,
    int Nation, int Personality, int BirthCity, int DateOfBirth, int Contract);

/// <summary>Where things live in memory for one game build. Loaded from layouts/fm27-&lt;build&gt;.json.</summary>
public sealed class GameLayout
{
    public required string Build { get; init; }
    public required string Module { get; init; }
    public required PlayerLayout Player { get; init; }
    public required string PlayingDataClass { get; init; }
    public required int PositionsOffset { get; init; }
    public required int AttributesOffset { get; init; }
    public required FieldGroupLayout Attributes { get; init; }
    public required FieldGroupLayout Positions { get; init; }
    public required FieldGroupLayout Personality { get; init; }
    public required IReadOnlySet<string> HiddenAttributes { get; init; }
    public required IReadOnlySet<string> GoalkeepingAttributes { get; init; }

    public static GameLayout Load(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path))!;
        var p = root["player"]!;
        var f = p["fields"]!;
        var pd = root["playingData"]!;

        return new GameLayout
        {
            Build = (string)root["build"]!,
            Module = (string)root["module"]!,
            Player = new PlayerLayout(
                (string)p["class"]!, Hex(p["size"]),
                Hex(f["team"]), Hex(f["playingData"]), Hex(f["personId"]), Hex(f["firstName"]), Hex(f["lastName"]),
                Hex(f["nation"]), Hex(f["personality"]), Hex(f["birthCity"]), Hex(f["dateOfBirth"]), Hex(f["contract"])),
            PlayingDataClass = (string)pd["class"]!,
            PositionsOffset = Hex(pd["positionsOffset"]),
            AttributesOffset = Hex(pd["attributesOffset"]),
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
