using System.Globalization;
using System.Text;

namespace FmEditor.Game;

/// <summary>The staff list as CSV: contract, every named attribute and the personality, all on the 1–20 scale.</summary>
public static class StaffCsv
{
    public static string Build(GameLayout layout, IEnumerable<(StaffSummary Staff, int? Age)> rows)
    {
        var attributes = StaffFieldGroups.Tabs.SelectMany(t => t.Names).ToArray();
        var traits = layout.Personality.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key)
            .Except(attributes).ToArray();   // Adaptability is already an attribute column

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", new[] { "Name", "Club", "Nation", "Born", "Age", $"Wage {CurrencyInfo.Preferred?.Symbol ?? "GBP"}/wk", "Contract expires" }
            .Concat(attributes).Concat(traits)));

        foreach (var (summary, age) in rows)
        {
            var staff = summary.Staff;
            var contract = staff.Contract;
            var cells = new List<string>
            {
                Escape(summary.Name), Escape(summary.Club), Escape(summary.Nation),
                summary.DateOfBirth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                age?.ToString(CultureInfo.InvariantCulture) ?? "",
                (CurrencyInfo.Preferred is null ? contract?.BaseWage : contract?.Wage)?.ToString(CultureInfo.InvariantCulture) ?? "",
                contract?.Expiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            };
            cells.AddRange(attributes.Select(n => staff.GroupFor(n).Get(n).ToString(CultureInfo.InvariantCulture)));
            cells.AddRange(traits.Select(n => staff.Personality.Get(n).ToString(CultureInfo.InvariantCulture)));
            sb.AppendLine(string.Join(",", cells));
        }
        return sb.ToString();
    }

    private static string Escape(string s) => s.Contains(',') || s.Contains('"') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
}
