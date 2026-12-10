namespace FmEditor.Game;

/// <summary>One line of a side-by-side comparison.</summary>
public sealed record CompareRow(string Group, string Name, string Left, string Right, bool LeftBetter, bool RightBetter)
{
    public bool Differs => Left != Right;
}

public static class PlayerComparison
{
    public static List<CompareRow> Build(IReadOnlyList<FieldValue> left, IReadOnlyList<FieldValue> right)
    {
        var others = right.ToDictionary(v => (v.Group, v.Name));
        var rows = new List<CompareRow>();
        foreach (var a in left)
        {
            if (!others.TryGetValue((a.Group, a.Name), out var b))
            {
                rows.Add(new(a.Group, NameFormat.Humanize(a.Name), a.Text, "", false, false));
                continue;
            }

            // Wages in two different currencies can't be ranked by their numbers.
            bool comparable = a.Number is not null && b.Number is not null && Unit(a.Text) == Unit(b.Text);
            int order = comparable ? a.Number!.Value.CompareTo(b.Number!.Value) : 0;
            if (FieldValues.LowerIsBetter.Contains(a.Name)) order = -order;
            rows.Add(new(a.Group, NameFormat.Humanize(a.Name), a.Text, b.Text, order > 0, order < 0));
        }
        return rows;
    }

    private static string Unit(string text) => new(text.Where(c => !char.IsDigit(c) && c is not (',' or '.' or '/' or '-' or ' ')).ToArray());
}
