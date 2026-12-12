// Phase 1 reverse-engineering helper: find where FM27 keeps a player's attributes.
//
//   scan  --values 14,12,17,9,11,15,13,16,10,8,12,14,7,13 [--scale auto|1|5] [--window 64] [--top 25]
//         Finds memory blocks containing exactly these 1–20 values in any order.
//   peek  <address> [length]     Hex dump of memory (default 128 bytes).
//   poke  <address> <byte>       Writes ONE byte. Use on a copy of your save!
//
// Global option: --pid <pid-or-name>  (default: auto-detect FM27)
// Must run from an Administrator terminal while FM27 is running with a save loaded.

using System.Diagnostics;
using System.Globalization;
using FmEditor.Memory;
using FmEditor.Memory.Scanning;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    PrintUsage();
    return 0;
}

var options = ParseOptions(args.Skip(1).ToArray(), out var positional);

if (args[0] == "players")
    return PlayersCommand(options);
if (args[0] == "analyze")
    return AnalyzeCommand(options);
if (args[0] == "staff")
{
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    var staff = session.FindStaff();
    Console.WriteLine($"{staff.Count:N0} named staff.");
    var filter = options.GetValueOrDefault("name");
    foreach (var s in staff.Where(s => filter is null || s.FullName.Contains(filter, StringComparison.OrdinalIgnoreCase))
                           .Take(int.Parse(options.GetValueOrDefault("top", "15"))))
    {
        var raw = s.Attributes.ReadAll();
        Console.WriteLine($"0x{s.Address:X12} {s.FullName,-28} " + string.Join(" ", raw.Select(b => ((b + 2) / 5).ToString().PadLeft(2))));
    }
    return 0;
}
if (args[0] == "setpersonality")
    return SetPersonality(options);
if (args[0] == "personalityfit")
    return PersonalityFit(options);
if (args[0] == "clubs")
{
    // clubs [--name text] [--top 15] [--poor]: lists clubs with their balance in their own currency.
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    var sw = Stopwatch.StartNew();
    var clubs = FmEditor.Game.ClubIndex.Build(session.Process, layout, session.FindClubs(), session.VtableOf(layout.ClubFinance.ClassName!) ?? 0);
    Console.WriteLine($"{clubs.Count:N0} clubs with finances in {sw.Elapsed.TotalSeconds:N1}s.");
    var filter = options.GetValueOrDefault("name");
    var ordered = clubs.Where(c => filter is null || c.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
    ordered = options.ContainsKey("poor") ? ordered.OrderBy(c => c.BaseBalance) : ordered.OrderByDescending(c => c.BaseBalance);
    foreach (var c in ordered.Take(int.Parse(options.GetValueOrDefault("top", "15"))))
        Console.WriteLine($"  {c.Name,-34} {c.Nation,-16} {c.Currency.Symbol}{c.Balance,16:N0}   (stored £{c.BaseBalance:N0})  0x{c.Address:X}");
    return 0;
}
if (args[0] == "date")
{
    // date: the in-game date as the editor estimates it, with the newest contract signing dates behind it.
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    var rows = FmEditor.Game.PlayerIndex.Build(session.Process, layout, session.FindPlayers(), session.VtableOf(layout.Contract.ClassName!) ?? 0);
    Console.WriteLine($"Game version {session.GameBuild ?? "unknown"} (layout {layout.Build}).");
    Console.WriteLine($"Estimated date: {FmEditor.Game.GameDate.Estimate(rows.Select(r => r.ContractSigned)):dd/MM/yyyy}");
    foreach (var g in rows.Where(r => r.ContractSigned is not null).GroupBy(r => r.ContractSigned!.Value).OrderByDescending(g => g.Key).Take(8))
        Console.WriteLine($"  signed {g.Key:dd/MM/yyyy}: {g.Count():N0}");
    return 0;
}
if (args[0] == "injuries")
{
    // injuries [--top 20]: every player who is injured right now, to check the decoding against the game.
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    var players = session.FindPlayers();
    var injured = players.Select(p => (Player: p, Injuries: p.Injuries)).Where(x => x.Injuries.Count > 0).ToList();
    var all = injured.SelectMany(x => x.Injuries).ToList();
    Console.WriteLine($"{injured.Count:N0} of {players.Count:N0} players are injured ({all.Count:N0} injuries).");
    if (all.Count == 0) return 0;
    Console.WriteLine($"Days: {all.Min(i => i.Days)}..{all.Max(i => i.Days)}; since: {all.Min(i => i.Since):d MMM yyyy} .. {all.Max(i => i.Since):d MMM yyyy}");
    Console.WriteLine("Most common: " + string.Join(", ", all.GroupBy(i => i.Name).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key} ×{g.Count()}")));
    foreach (var (player, injuries) in injured.Take(int.Parse(options.GetValueOrDefault("top", "20"))))
        Console.WriteLine($"  {player.FullName,-28} " + string.Join("; ", injuries.Select(i => $"{i.Name}, {i.Since:dd/MM/yyyy}, {i.Days} days")));
    return 0;
}
if (args[0] == "clubcmp")
{
    // clubcmp "Manchester City,Paris Saint-Germain;Some Small Club" [--size 0x170]: u16/u8 columns that rank clubs in order (groups high;low).
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    int size = (int)ParseAddress(options.GetValueOrDefault("size", "0x170"));
    var all = session.FindClubs();
    var named = all.Select(a => (A: a, N: FmEditor.Game.FmText.ReadVia(session.Process, a + layout.Club["name"], 1))).ToList();
    var groups = string.Join(" ", positional).Split(';').Select(g => g.Split(',').Select(n => n.Trim()).Select(n => named.First(x => x.N.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList()).ToList();
    var bufs = groups.Select(g => g.Select(c => { var b = new byte[size]; session.Process.TryReadBytes(c.A, b); return b; }).ToList()).ToList();
    Console.WriteLine(string.Join(" | ", groups.Select(g => string.Join(",", g.Select(c => c.N)))));
    for (int w = 1; w <= 2; w++)
        for (int off = 0; off + w <= size; off += w)
        {
            long V(byte[] b) => w == 1 ? b[off] : BitConverter.ToUInt16(b, off);
            var gv = bufs.Select(g => g.Select(V).ToList()).ToList();
            bool ok = true;
            for (int i = 0; i + 1 < gv.Count; i++) if (gv[i].Min() <= gv[i + 1].Max()) ok = false;
            if (ok && gv.SelectMany(x => x).Distinct().Count() > 1)
                Console.WriteLine($"  +0x{off:X3} w{w}: " + string.Join(" | ", gv.Select(g => string.Join(",", g))));
        }
    return 0;
}
if (args[0] == "clubptrs")
{
    // clubptrs "Club Name" [--size 0x170]: the class of every object the club points to, with a hex peek of the target.
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    int size = (int)ParseAddress(options.GetValueOrDefault("size", "0x170"));
    string want = string.Join(" ", positional);
    var addr = session.FindClubs().First(a => FmEditor.Game.FmText.ReadVia(session.Process, a + layout.Club["name"], 1).Equals(want, StringComparison.OrdinalIgnoreCase));
    Console.WriteLine($"{want} at 0x{addr:X}");
    var b = new byte[size]; session.Process.TryReadBytes(addr, b);
    for (int off = 8; off + 8 <= size; off += 8)
    {
        nint p = (nint)BitConverter.ToInt64(b, off);
        if (p < 0x10000) continue;
        string cls = "?"; try { cls = FmEditor.Memory.Rtti.GetClassName(session.Process, p) ?? "?"; } catch { }
        Console.WriteLine($"  +0x{off:X3} -> 0x{p:X} {cls}");
    }
    return 0;
}
if (args[0] == "clubhop")
{
    // clubhop "high club;low club" [--max 20]: one pointer hop out of each club; byte columns whose values rank the groups in order (high > low) and stay <= max.
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    int max = int.Parse(options.GetValueOrDefault("max", "20"));
    var named = session.FindClubs().Select(a => (A: a, N: FmEditor.Game.FmText.ReadVia(session.Process, a + layout.Club["name"], 1))).ToList();
    var groups = string.Join(" ", positional).Split(';').Select(g => g.Split(',').Select(n => n.Trim().StartsWith("0x") ? (nint)ParseAddress(n.Trim()) : named.First(x => x.N.Equals(n.Trim(), StringComparison.OrdinalIgnoreCase)).A).ToList()).ToList();
    for (int po = 8; po < 0x170; po += 8)
    {
        var tgt = groups.Select(g => g.Select(c => (nint)session.Process.Read<long>(c + po)).ToList()).ToList();
        if (tgt.SelectMany(x => x).Any(p => p < 0x10000 || p > 0x7FFFFFFFFFFF)) continue;
        var bufs = tgt.Select(g => g.Select(p => { var b = new byte[0x200]; return session.Process.TryReadBytes(p, b) ? b : null; }).ToList()).ToList();
        if (bufs.SelectMany(x => x).Any(b => b is null)) continue;
        for (int off = 0; off < 0x200; off++)
        {
            var gv = bufs.Select(g => g.Select(b => (int)b![off]).ToList()).ToList();
            bool ok = gv.SelectMany(x => x).All(v => v <= max);
            for (int i = 0; ok && i + 1 < gv.Count; i++) if (gv[i].Min() <= gv[i + 1].Max()) ok = false;
            if (ok) Console.WriteLine($"  club+0x{po:X3} -> +0x{off:X3}: " + string.Join(" | ", gv.Select(g => string.Join(",", g))));
        }
    }
    return 0;
}
if (args[0] == "clubblock")
{
    // clubblock "A;B;C" [--ptr 0x100] [--from 0x100] [--len 0x30]: bytes of the object club+ptr points to, per club.
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    int ptr = (int)ParseAddress(options.GetValueOrDefault("ptr", "0x100")), from = (int)ParseAddress(options.GetValueOrDefault("from", "0x100")), len = (int)ParseAddress(options.GetValueOrDefault("len", "0x30"));
    var named = session.FindClubs().Select(a => (A: a, N: FmEditor.Game.FmText.ReadVia(session.Process, a + layout.Club["name"], 1))).ToList();
    foreach (var n in string.Join(" ", positional).Split(';'))
        foreach (var c in named.Where(x => x.N.Equals(n.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            nint p = (nint)session.Process.Read<long>(c.A + ptr);
            var b = new byte[len]; session.Process.TryReadBytes(p + from, b);
            Console.WriteLine($"{c.N,-24} 0x{c.A:X} " + string.Join(" ", b.Select(x => x.ToString().PadLeft(3))));
        }
    return 0;
}
if (args[0] == "clubdeep")
{
    // clubdeep "high;mid;low" [--depth 3] [--max 20] [--loose]: follow pointers out of each club (addresses 0x.. or names) and list byte
    // columns that rank the groups in order. --loose allows the first two groups to tie (e.g. "RM,J;Z").
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    int max = int.Parse(options.GetValueOrDefault("max", "20")), depth = int.Parse(options.GetValueOrDefault("depth", "3"));
    var named = session.FindClubs().Select(a => (A: a, N: FmEditor.Game.FmText.ReadVia(session.Process, a + layout.Club["name"], 1))).ToList();
    var groups = string.Join(" ", positional).Split(';').Select(g => g.Split(',').Select(n => n.Trim().StartsWith("0x") ? (nint)ParseAddress(n.Trim()) : named.First(x => x.N.Equals(n.Trim(), StringComparison.OrdinalIgnoreCase)).A).ToList()).ToList();
    var flat = groups.SelectMany(g => g).ToArray();
    var gi = groups.SelectMany((g, i) => g.Select(_ => i)).ToArray();
    var queue = new Queue<(nint[] At, string Path, int D)>();
    queue.Enqueue((flat, "", 0));
    var seen = new HashSet<nint>(flat);
    int hits = 0;
    while (queue.Count > 0)
    {
        var (at, path, d) = queue.Dequeue();
        var blocks = new byte[at.Length][];
        bool ok = true;
        for (int i = 0; i < at.Length && ok; i++) { blocks[i] = new byte[0x200]; ok = session.Process.TryReadBytes(at[i], blocks[i]); }
        if (!ok) continue;
        if (d > 0)
            for (int off = 0; off < 0x200; off++)
            {
                var v = blocks.Select(b => (int)b[off]).ToArray();
                if (v.Any(x => x > max)) continue;
                bool good = true;
                for (int a = 0; a < v.Length && good; a++)
                    for (int b = 0; b < v.Length && good; b++)
                        if (gi[a] < gi[b]) { bool tieOk = options.ContainsKey("loose") && gi[a] == 0 && gi[b] == 0; good = v[a] > v[b] || false; }
                if (good && v.Distinct().Count() > 1 && hits++ < 120) Console.WriteLine($"  {path}+0x{off:X}: " + string.Join(" | ", groups.Select((g, k) => string.Join(",", v.Where((_, i) => gi[i] == k)))));
            }
        if (d >= depth) continue;
        for (int off = 0; off + 8 <= 0x200; off += 8)
        {
            var next = blocks.Select(b => BitConverter.ToInt64(b, off)).ToArray();
            if (next.Any(p => p <= 0x1_0000_0000 || p >= 0x7000_0000_0000 || (p & 3) != 0)) continue;
            if (next.Distinct().Count() < 2 || !seen.Add((nint)next[0])) continue;
            queue.Enqueue((next.Select(p => (nint)p).ToArray(), $"{path}+0x{off:X}>", d + 1));
        }
    }
    Console.WriteLine($"{hits} hit(s).");
    return 0;
}
if (args[0] == "findseq")
    return FindSeq(options.GetValueOrDefault("values") ?? "", options);
if (args[0] == "contract")
{
    // contract --name "Milou Lont" [--staff] [--wage 233] [--expiry 30/06/2031]: prints the decoded contract,
    // and optionally changes it through the same code the app uses (wage in the display currency).
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    bool changing = options.ContainsKey("wage") || options.ContainsKey("expiry");
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: changing);
    string who = options.GetValueOrDefault("name") ?? "";
    FmEditor.Game.ContractView? c = options.ContainsKey("staff")
        ? session.FindStaff().FirstOrDefault(s => s.FullName.Equals(who, StringComparison.OrdinalIgnoreCase))?.Contract
        : session.FindPlayers().FirstOrDefault(p => p.FullName.Equals(who, StringComparison.OrdinalIgnoreCase))?.Contract;
    if (c is null) { Console.WriteLine($"{who}: no (standard) contract found."); return 1; }
    if (changing)
    {
        Console.WriteLine($"before: wage {c.CurrencySymbol}{c.Wage:N0}/week, expires {c.Expiry:dd/MM/yyyy}");
        if (options.TryGetValue("wage", out var newWage)) c.Wage = int.Parse(newWage);
        if (options.TryGetValue("expiry", out var newExpiry)) c.SetExpiry(DateOnly.ParseExact(newExpiry, "d/M/yyyy", CultureInfo.InvariantCulture));
        Console.WriteLine("after:");
    }
    Console.WriteLine($"{who}: wage {c.CurrencySymbol}{c.Wage:N0}/week ({c.CurrencyName}; stored £{c.BaseWage:N0} x {c.Rate:0.###}), expires {c.Expiry:dd/MM/yyyy}, contract at 0x{c.Address:X}");
    return 0;
}
if (args[0] == "contractstats")
    return ContractStatsCommand(options);
if (args[0] == "objstats")
    return ObjStatsCommand(positional.FirstOrDefault() ?? "", options);
if (args[0] == "objects")
    return ObjectsCommand(positional.FirstOrDefault() ?? ".?AVACTUAL_NON_PLAYER@db@@", options);
var process = GameLocator.Find(options.GetValueOrDefault("pid"));
if (process is null)
{
    Console.Error.WriteLine("FM27 is not running (or pass --pid).");
    return 1;
}

ProcessHandle game;
try
{
    game = ProcessHandle.Open(process.Id, requestWrite: args[0] is "poke" or "writeints");
}
catch (System.ComponentModel.Win32Exception ex)
{
    Console.Error.WriteLine($"Could not open {process.ProcessName} (PID {process.Id}): {ex.Message}. Run from an Administrator terminal.");
    return 1;
}

using (game)
{
    return args[0] switch
    {
        "scan" => Scan(game, options),
        "peek" when positional.Count >= 1 => Peek(game, ParseAddress(positional[0]), positional.Count > 1 ? ParseNumber(positional[1]) : 128),
        "poke" when positional.Count >= 2 => Poke(game, ParseAddress(positional[0]), byte.Parse(positional[1])),
        "rtti" when positional.Count >= 1 => RttiCommand(game, ParseAddress(positional[0])),
        "writeints" when positional.Count >= 1 && options.ContainsKey("values") => WriteInts(game, ParseAddress(positional[0]), options["values"]),
        "ints" when positional.Count >= 1 => Ints(game, ParseAddress(positional[0]), positional.Count > 1 ? ParseNumber(positional[1]) : 0x100,
                        double.Parse(options.GetValueOrDefault("rate", "1.164"), CultureInfo.InvariantCulture)),
        "narrow" when positional.Count >= 1 && options.ContainsKey("value") => Narrow(game, positional[0], double.Parse(options["value"], CultureInfo.InvariantCulture),
                        double.Parse(options.GetValueOrDefault("rate", "1.164"), CultureInfo.InvariantCulture),
                        double.Parse(options.GetValueOrDefault("tolerance", "1"), CultureInfo.InvariantCulture)),
        "path" when positional.Count >= 2 => PointerPath(game, ParseAddress(positional[0]), ParseAddress(positional[1]),
                        (int)ParseAddress(options.GetValueOrDefault("interior", "0")), int.Parse(options.GetValueOrDefault("depth", "3"))),
        "rank" when positional.Count >= 1 => Rank(game, string.Join(" ", positional), int.Parse(options.GetValueOrDefault("depth", "2"))),
        "table" when positional.Count >= 1 => Table(game, string.Join(" ", positional), (int)ParseAddress(options.GetValueOrDefault("reach", "0x4000")), (int)ParseAddress(options.GetValueOrDefault("before", "0x80")), options.ContainsKey("ids")),
        "find" when positional.Count >= 1 => FindText(game, string.Join(" ", positional)),
        "strings" when positional.Count >= 1 => ObjectStrings(game, ParseAddress(positional[0]), positional.Count > 1 ? ParseNumber(positional[1]) : 0x200),
        "refs" when positional.Count >= 1 => Refs(game, ParseAddress(positional[0]), (int)ParseAddress(options.GetValueOrDefault("interior", "0")), options.GetValueOrDefault("top", "100")),
        _ => PrintUsage(),
    };
}

static int Scan(ProcessHandle game, Dictionary<string, string> options)
{
    if (!options.TryGetValue("values", out var valueText))
    {
        Console.Error.WriteLine("scan needs --values, e.g. --values 14,12,17,9,11,15,13,16,10,8");
        return 1;
    }

    var values = valueText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
    if (values.Length < 6)
    {
        Console.Error.WriteLine($"Only {values.Length} value(s) given. Use at least 10, or the scan matches almost everything.");
        return 1;
    }
    int window = int.Parse(options.GetValueOrDefault("window", Math.Max(64, values.Length * 2).ToString()));
    int top = int.Parse(options.GetValueOrDefault("top", "25"));
    int minScore = int.Parse(options.GetValueOrDefault("min", Math.Max(1, values.Length - 1).ToString()));
    var scales = options.GetValueOrDefault("scale", "auto") switch
    {
        "1" => new[] { ValueScale.Direct },
        "5" => new[] { ValueScale.Times5 },
        _ => new[] { ValueScale.Direct, ValueScale.Times5 },
    };

    // Players live on the heap (private memory). Mapped sections are mostly GPU/file data,
    // so they're skipped unless --all-regions is passed.
    bool allRegions = options.ContainsKey("all-regions");
    var regions = game.GetWritableRegions().Where(r => allRegions || r.Type == RegionType.Private).ToList();
    long total = regions.Sum(r => r.Size);
    Console.WriteLine($"Scanning {regions.Count:N0} heap regions ({total / 1024 / 1024:N0} MB) for {values.Length} values, window {window} bytes, min score {minScore}, {Environment.ProcessorCount} threads...");

    // Split regions into 4 MB work items so all CPU cores stay busy.
    const int chunk = 4 * 1024 * 1024;
    var work = new List<(nint Address, int Length, int Evaluate)>();
    foreach (var region in regions)
        for (long offset = 0; offset < region.Size; offset += chunk)
        {
            int length = (int)Math.Min(chunk + window - 1, region.Size - offset); // overlap so no window is missed
            work.Add((region.BaseAddress + (nint)offset, length, Math.Min(chunk, length)));
        }

    var scanners = scales.Select(s => new UnorderedValueScanner(values, window, s)).ToArray();
    var hits = new List<Candidate>();
    long scanned = 0;
    var sw = Stopwatch.StartNew();

    using var progress = new Timer(_ =>
    {
        long done = Interlocked.Read(ref scanned);
        Console.Write($"\r  {done * 100 / Math.Max(1, total),3}%  ({done / 1024 / 1024:N0} / {total / 1024 / 1024:N0} MB)   ");
    }, null, 500, 500);

    Parallel.ForEach(
        work,
        () => (Buffer: new byte[chunk + window], Hits: new List<Candidate>()),
        (item, _, local) =>
        {
            var span = local.Buffer.AsSpan(0, item.Length);
            if (game.TryReadBytes(item.Address, span)) // false if the game freed that memory meanwhile
            {
                // Read once, test both scales on the same bytes.
                foreach (var scanner in scanners)
                {
                    var found = new List<WindowHit>();
                    scanner.Scan(span, (long)item.Address, item.Evaluate, minScore, found);
                    foreach (var h in found)
                    {
                        int rel = (int)(h.Offset - (long)item.Address);
                        var bytes = span.Slice(rel, Math.Min(window, span.Length - rel));
                        var (start, length) = scanner.TightestSpan(bytes, h.Score);
                        local.Hits.Add(new Candidate(h.Offset + start, length, h.Score, scanner.Scale));
                    }
                }
            }
            Interlocked.Add(ref scanned, item.Evaluate);
            return local;
        },
        local => { lock (hits) hits.AddRange(local.Hits); });

    progress.Change(Timeout.Infinite, Timeout.Infinite);
    Console.WriteLine($"\r  100%  done in {sw.Elapsed.TotalSeconds:N1}s, {hits.Count:N0} candidate blocks.            \n");

    // Best first: most values matched, then most tightly packed (real data is dense, noise is spread out).
    var best = hits
        .OrderByDescending(h => h.Score)
        .ThenBy(h => h.SpanLength)
        .ThenBy(h => h.Address)
        .Take(top)
        .ToList();
    if (best.Count == 0)
    {
        Console.WriteLine("No matches. Double-check the values, or try --min with a lower number (e.g. values count - 3).");
        return 0;
    }

    Console.WriteLine($"Top {best.Count}. score = how many of your {values.Length} values were found; " +
                      $"span = bytes they occupy (close to {values.Length} = packed bytes, ~{values.Length * 2} = 16-bit values, ~{window} = probably noise):");
    foreach (var c in best)
    {
        // Show the span plus 8 bytes of context on each side.
        const int context = 8;
        nint from = (nint)(c.Address - context);
        var bytes = new byte[c.SpanLength + 2 * context];
        game.TryReadBytes(from, bytes);
        string decoded = string.Join(" ", bytes.Select((b, i) =>
        {
            bool inside = i >= context && i < context + c.SpanLength;
            int d = UnorderedValueScanner.ToDisplay(b, c.Scale);
            string text = d == 0 ? ".." : d.ToString("00");
            return inside ? text : text.Replace('.', '-');
        }));
        Console.WriteLine($"  0x{c.Address:X12}  score {c.Score,2}/{values.Length}  span {c.SpanLength,3}  scale {(c.Scale == ValueScale.Direct ? "1-20 " : "1-100")}");
        Console.WriteLine($"      raw:     {Convert.ToHexString(bytes)}");
        Console.WriteLine($"      as 1-20: {decoded}");
    }
    Console.WriteLine("  (the first and last 8 bytes on each line are surrounding context)");

    Console.WriteLine("\nNext: pick the best candidate and test it with `poke` (see docs/reverse-engineering.md).");
    return 0;
}

/// <summary>End-to-end check of FmEditor.Game: list players, optionally filtered by name, with their attributes.</summary>
static int PlayersCommand(Dictionary<string, string> options)
{
    var layoutFile = FmEditor.Game.GameLayout.FindLayoutFile()
        ?? throw new FileNotFoundException("layouts/fm27-*.json not found.");
    var layout = FmEditor.Game.GameLayout.Load(layoutFile);

    var sw = Stopwatch.StartNew();
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    Console.WriteLine($"Attached. {layout.Module} @ 0x{session.Module.BaseAddress:X}, player vtable 0x{session.PlayerVtable:X} ({sw.Elapsed.TotalSeconds:N1}s)");

    sw.Restart();
    var players = session.FindPlayers();
    Console.WriteLine($"Found {players.Count:N0} players in {sw.Elapsed.TotalSeconds:N1}s.\n");

    var filter = options.GetValueOrDefault("name");
    var shown = players
        .Where(p => filter is null || p.FullName.Contains(filter, StringComparison.OrdinalIgnoreCase))
        .Take(int.Parse(options.GetValueOrDefault("top", "20")))
        .ToList();

    foreach (var p in shown)
    {
        Console.WriteLine($"0x{p.Address:X12}  #{p.PersonId,-8} {p.FullName,-32} born {p.DateOfBirth?.ToString("dd/MM/yyyy") ?? "?"}");
        if (filter is null) continue;

        foreach (var group in new[] { ("Attributes", p.Attributes), ("Positions", p.Positions), ("Personality", p.Personality) })
        {
            var values = group.Item2.Names.Select(n => $"{n} {group.Item2.Get(n)}");
            Console.WriteLine($"    {group.Item1}: {string.Join(", ", values)}");
        }
    }
    return 0;
}

/// <summary>
/// For every player whose contract is a db::FULL_CONTRACT, correlate each contract field with the player's
/// current ability (--by ca, default) or world reputation (--by rep). Wages should rank near the top.
/// </summary>
static int ContractStatsCommand(Dictionary<string, string> options)
{
    const string contractClass = ".?AVFULL_CONTRACT@db@@";
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), false, contractClass);
    var contractVtable = (long)(session.VtableOf(contractClass) ?? throw new InvalidOperationException("FULL_CONTRACT not found."));

    int csize = ParseNumber(options.GetValueOrDefault("size", "0x100"));
    string by = options.GetValueOrDefault("by", "ca");
    var xsBy = new List<double>();
    var blobs = new List<byte[]>();
    foreach (var p in session.FindPlayers())
    {
        var pb = new byte[layout.Player.Size];
        if (!session.Process.TryReadBytes(p.Address, pb)) continue;
        var cptr = (nint)BitConverter.ToInt64(pb, layout.Player["contract"]);
        var cb = new byte[csize];
        if (cptr == 0 || !session.Process.TryReadBytes(cptr, cb) || BitConverter.ToInt64(cb, 0) != contractVtable) continue;
        blobs.Add(cb);
        xsBy.Add(BitConverter.ToInt16(pb, layout.Player[by == "rep" ? "worldReputation" : "currentAbility"]));
    }
    Console.WriteLine($"{blobs.Count:N0} players with a FULL_CONTRACT; correlating each field with {(by == "rep" ? "world reputation" : "current ability")}.");

    var results = new List<(int Off, int W, double R, long Min, long Max, int Distinct)>();
    foreach (int w in options.GetValueOrDefault("width", "2,4").Split(',').Select(int.Parse))
        for (int off = 8; off + w <= csize; off += w)
        {
            var ys = blobs.Select(b => w == 2 ? (double)BitConverter.ToInt16(b, off) : w == 4 ? BitConverter.ToInt32(b, off) : BitConverter.ToInt64(b, off)).ToArray();
            double mx = xsBy.Average(), my = ys.Average(), sxy = 0, sxx = 0, syy = 0;
            for (int i = 0; i < ys.Length; i++) { double dx = xsBy[i] - mx, dy = ys[i] - my; sxy += dx * dy; sxx += dx * dx; syy += dy * dy; }
            double r = sxy / Math.Sqrt(sxx * syy);
            if (!double.IsNaN(r)) results.Add((off, w, r, (long)ys.Min(), (long)ys.Max(), ys.Distinct().Count()));
        }
    foreach (var x in results.OrderByDescending(x => Math.Abs(x.R)).Take(int.Parse(options.GetValueOrDefault("top", "12"))))
        Console.WriteLine($"  +0x{x.Off:X3} (w{x.W})  r={x.R,6:F3}  range {x.Min}..{x.Max}  distinct {x.Distinct}");
    return 0;
}

/// <summary>
/// Field discovery for any class by example. Takes every live object of the class, then for a reference object
/// (--ref 0xADDR) lists each offset whose value equals one of the values you know (--find 150,650,7800), with
/// that field's statistics over ALL objects so coincidences (e.g. a field that is always 0) stand out.
///   objstats ".?AVFULL_CONTRACT@db@@" --size 0x100 --ref 0x2AF2A484198 --find 150,650,7800 --width 2,4,8
/// </summary>
static int ObjStatsCommand(string className, Dictionary<string, string> options)
{
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), false, className);
    if (session.VtableOf(className) is not { } vt) { Console.WriteLine($"{className}: no primary vtable found."); return 1; }

    int size = ParseNumber(options.GetValueOrDefault("size", "0x100"));
    var blobs = new List<byte[]>();
    foreach (var address in session.FindObjects(vt))
    {
        var b = new byte[size];
        if (session.Process.TryReadBytes(address, b)) blobs.Add(b);
    }
    Console.WriteLine($"{blobs.Count:N0} objects of {className} (size read: 0x{size:X}).");

    if (options.ContainsKey("summary"))
    {
        // One line per 2-byte slot: how often it's non-zero, how many distinct values, min..max, and the 3 most common values.
        int sw = int.Parse(options.GetValueOrDefault("sumwidth", "2"));
        for (int off = 0; off + sw <= size; off += sw)
        {
            var xs = blobs.Select(b => sw == 1 ? (long)b[off] : sw == 2 ? BitConverter.ToUInt16(b, off) : BitConverter.ToUInt32(b, off)).ToArray();
            var top = xs.GroupBy(x => x).OrderByDescending(g => g.Count()).Take(3).Select(g => $"{g.Key}×{g.Count() * 100 / xs.Length}%");
            Console.WriteLine($"  +0x{off:X3}  nonzero {xs.Count(x => x != 0) * 100 / xs.Length,3}%  distinct {xs.Distinct().Count(),6}  {xs.Min()}..{xs.Max()}  top: {string.Join(" ", top)}");
        }
        return 0;
    }

    if (!options.TryGetValue("ref", out var refText)) return 0;
    var reference = new byte[size];
    if (!session.Process.TryReadBytes(ParseAddress(refText), reference)) { Console.WriteLine("Could not read --ref."); return 1; }

    var finds = options.GetValueOrDefault("find", "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToHashSet();
    var widths = options.GetValueOrDefault("width", "2,4").Split(',').Select(int.Parse).ToArray();

    long Read(byte[] b, int off, int w) => w switch { 1 => b[off], 2 => BitConverter.ToInt16(b, off), 4 => BitConverter.ToInt32(b, off), _ => BitConverter.ToInt64(b, off) };

    foreach (int w in widths)
        for (int off = 0; off + w <= size; off += w)
        {
            long v = Read(reference, off, w);
            if (!finds.Contains(v)) continue;
            var xs = blobs.Select(b => Read(b, off, w)).ToArray();
            double nonZero = xs.Count(x => x != 0) / (double)xs.Length;
            Console.WriteLine($"  +0x{off:X3} (w{w}) = {v,-8} population min {xs.Min()} max {xs.Max()} mean {xs.Average():F0} distinct {xs.Distinct().Count()} nonzero {nonZero:P0}");
        }
    return 0;
}

/// <summary>Counts live objects of a class (by RTTI name) and lists the vtables inside the first one.</summary>
static int ObjectsCommand(string className, Dictionary<string, string> options)
{
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), false, className);
    if (session.VtableOf(className) is not { } vt)
    {
        Console.WriteLine($"{className}: no primary vtable found.");
        return 1;
    }
    var objects = session.FindObjects(vt);
    Console.WriteLine($"{className}: vtable 0x{vt:X}, {objects.Count:N0} objects.");
    if (objects.Count == 0) return 0;

    // Stride between neighbours hints at the object size when they're stored in arrays.
    var strides = objects.Zip(objects.Skip(1), (a, b) => (long)(b - a)).GroupBy(s => s).OrderByDescending(g => g.Count()).Take(3);
    Console.WriteLine("Most common gaps between objects: " + string.Join(", ", strides.Select(g => $"0x{g.Key:X} ×{g.Count()}")));

    int sample = int.Parse(options.GetValueOrDefault("sample", "1"));
    foreach (var obj in objects.Take(sample))
    {
        Console.WriteLine($"\nObject 0x{obj:X}: embedded vtables (offset, class, COL offset):");
        int from = -int.Parse(options.GetValueOrDefault("before", "0x0").Replace("0x", ""), NumberStyles.HexNumber);
        for (int off = from; off < int.Parse(options.GetValueOrDefault("size", "0x600").Replace("0x", ""), NumberStyles.HexNumber); off += 8)
        {
            var name = Rtti.GetClassName(session.Process, obj + off);
            if (name is null) continue;
            nint v = session.Process.Read<nint>(obj + off);
            nint col = session.Process.Read<nint>(v - 8);
            int colOffset = session.Process.Read<int>(col + 4);
            Console.WriteLine($"  {(off < 0 ? "-" : "+")}0x{Math.Abs(off):X3}  {Rtti.Demangle(name),-32} COL.offset=0x{colOffset:X}");
        }
    }
    return 0;
}

/// <summary>
/// Statistical field discovery across ALL players: for every 1/2/4-byte field in ACTUAL_PLAYER, report how
/// strongly it correlates with the player's average outfield attribute (CA should be top), how it relates
/// to another field (--pair 0xOFF: share of players where this field >= that one, for PA), and its value range.
/// </summary>
static int AnalyzeCommand(Dictionary<string, string> options)
{
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    var players = session.FindPlayers();
    int size = layout.Player.Size;

    // Snapshot every object once.
    var blobs = new List<byte[]>(players.Count);
    foreach (var p in players)
    {
        var b = new byte[size];
        if (session.Process.TryReadBytes(p.Address, b)) blobs.Add(b);
    }

    int attrBase = layout.Player["playingData"] + layout.PlayingData["attributes"];
    var outfield = layout.Attributes.Fields
        .Where(kv => !layout.GoalkeepingAttributes.Contains(kv.Key) && !layout.HiddenAttributes.Contains(kv.Key)
                     && kv.Key is not ("LeftFoot" or "RightFoot"))
        .Select(kv => attrBase + kv.Value).ToArray();
    int gkPos = layout.Player["playingData"] + layout.PlayingData["positions"] + layout.Positions.Fields["GK"];

    // Outfield players only (GK familiarity < 15), so CA tracks outfield attributes.
    var sample = blobs.Where(b => b[gkPos] < 15).ToList();
    var mean = sample.Select(b => outfield.Average(o => (double)b[o])).ToArray();
    Console.WriteLine($"{blobs.Count:N0} players read, {sample.Count:N0} outfield used.\n");

    int width = int.Parse(options.GetValueOrDefault("width", "2"));
    long Value(byte[] b, int off) => width switch
    {
        1 => b[off],
        2 => BitConverter.ToInt16(b, off),
        _ => BitConverter.ToInt32(b, off),
    };

    var results = new List<(int Offset, double R, long Min, long Max, double Distinct)>();
    for (int off = 0; off + width <= size; off += width == 1 ? 1 : 2)
    {
        var xs = sample.Select(b => (double)Value(b, off)).ToArray();
        double r = Pearson(xs, mean);
        if (double.IsNaN(r)) continue;
        results.Add((off, r, (long)xs.Min(), (long)xs.Max(), xs.Distinct().Count()));
    }

    Console.WriteLine($"Top fields by correlation with average attribute (width {width}):");
    foreach (var x in results.OrderByDescending(x => Math.Abs(x.R)).Take(int.Parse(options.GetValueOrDefault("top", "15"))))
        Console.WriteLine($"  +0x{x.Offset:X3}  r={x.R,6:F3}  range {x.Min}..{x.Max}  distinct {x.Distinct}");

    if (options.TryGetValue("pair", out var pairText))
    {
        int a = (int)ParseAddress(pairText);
        Console.WriteLine($"\nFields that are >= +0x{a:X} for most players (PA candidates):");
        var pairs = new List<(int Offset, double Share, double R)>();
        for (int off = 0; off + width <= size; off += 2)
        {
            if (off == a) continue;
            int ge = 0, positive = 0;
            foreach (var b in sample)
            {
                long v = Value(b, off), ca = Value(b, a);
                if (v is >= 1 and <= 200) { positive++; if (v >= ca) ge++; }
            }
            if (positive < sample.Count * 0.9) continue;
            var xs = sample.Select(b => (double)Value(b, off)).ToArray();
            var ys = sample.Select(b => (double)Value(b, a)).ToArray();
            pairs.Add((off, ge / (double)positive, Pearson(xs, ys)));
        }
        foreach (var x in pairs.OrderByDescending(x => x.Share).ThenByDescending(x => x.R).Take(8))
            Console.WriteLine($"  +0x{x.Offset:X3}  >= in {x.Share:P1}  r={x.R:F3}");
    }

    // --equals 169 --names "Angelica Rosa": offsets where that player's value is 169, with the population range.
    if (options.TryGetValue("equals", out var equalsText))
    {
        long wanted = long.Parse(equalsText);
        var who = players.First(x => x.FullName.Equals(options.GetValueOrDefault("names", "Angelica Rosa"), StringComparison.OrdinalIgnoreCase));
        var mine = new byte[size];
        session.Process.TryReadBytes(who.Address, mine);
        Console.WriteLine($"\nOffsets where {who.FullName} has {wanted} (width {width}):");
        for (int off = 0; off + width <= size; off += width == 1 ? 1 : 2)
        {
            if (Value(mine, off) != wanted) continue;
            var xs = blobs.Select(b => (double)Value(b, off)).ToArray();
            Console.WriteLine($"  +0x{off:X3}  population {xs.Min()}..{xs.Max()}  mean {xs.Average():F1}  distinct {xs.Distinct().Count()}");
        }
    }

    if (options.TryGetValue("show", out var showText))
    {
        int off = (int)ParseAddress(showText);
        foreach (var name in (options.GetValueOrDefault("names", "Angelica Rosa")).Split(','))
        {
            var p = players.FirstOrDefault(x => x.FullName.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (p is not null) Console.WriteLine($"  {p.FullName}: +0x{off:X} = {session.Process.Read<short>(p.Address + off)}");
        }
    }
    return 0;

    static double Pearson(double[] x, double[] y)
    {
        double mx = x.Average(), my = y.Average(), sxy = 0, sxx = 0, syy = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double dx = x[i] - mx, dy = y[i] - my;
            sxy += dx * dy; sxx += dx * dx; syy += dy * dy;
        }
        return sxy / Math.Sqrt(sxx * syy);
    }
}

/// <summary>Finds a text in memory, as UTF-8 and as UTF-16 (Windows "wide" strings).</summary>
static int FindText(ProcessHandle game, string text)
{
    var patterns = new (string Kind, byte[] Bytes)[]
    {
        ("utf8 ", System.Text.Encoding.UTF8.GetBytes(text)),
        ("utf16", System.Text.Encoding.Unicode.GetBytes(text)),
    };
    var regions = game.GetWritableRegions().Where(r => r.Type != RegionType.Mapped).ToList();
    var found = new List<(nint Address, string Kind)>();
    const int chunk = 4 * 1024 * 1024;
    int overlap = patterns.Max(p => p.Bytes.Length);

    Parallel.ForEach(regions, () => new byte[chunk + overlap], (region, _, buffer) =>
    {
        for (long offset = 0; offset < region.Size; offset += chunk)
        {
            int length = (int)Math.Min(chunk + overlap, region.Size - offset);
            var span = buffer.AsSpan(0, length);
            if (!game.TryReadBytes(region.BaseAddress + (nint)offset, span)) continue;
            foreach (var (kind, bytes) in patterns)
            {
                int pos = 0;
                while (true)
                {
                    int i = span[pos..].IndexOf(bytes);
                    if (i < 0) break;
                    pos += i;
                    if (pos < chunk) lock (found) found.Add((region.BaseAddress + (nint)offset + pos, kind));
                    pos++;
                }
            }
        }
        return buffer;
    }, _ => { });

    Console.WriteLine($"{found.Count} match(es) for \"{text}\":");
    foreach (var (address, kind) in found.OrderBy(f => f.Address).Take(200))
    {
        var context = new byte[48];
        game.TryReadBytes(address - 8, context);
        string printable = new(context.Select(b => b is >= 32 and < 127 ? (char)b : '.').ToArray());
        Console.WriteLine($"  0x{address:X12}  {kind}  {printable}");
    }
    return 0;
}

/// <summary>
/// For each 8-byte field of an object: if it points (directly, or via one more pointer) at an FM
/// length-prefixed string { int32 length; utf8 }, print it. Also names the class of pointed-to objects.
/// </summary>
static int ObjectStrings(ProcessHandle game, nint address, int length)
{
    var ownClass = Rtti.GetClassName(game, address);
    Console.WriteLine($"Object at 0x{address:X}: {(ownClass is null ? "(no RTTI)" : Rtti.Demangle(ownClass))}");
    for (int off = 0; off < length; off += 8)
    {
        if (!TryPtr(address + off, out nint p)) continue;
        string? text = TryString(p);
        string via = "";
        if (text is null && TryPtr(p, out nint p2)) { text = TryString(p2); via = " (via *ptr)"; }
        var cls = Rtti.GetClassName(game, p);
        if (text is null && cls is null) continue;
        Console.WriteLine($"  +0x{off:X3} -> 0x{p:X}  {(cls is null ? "" : Rtti.Demangle(cls) + "  ")}{(text is null ? "" : $"\"{text}\"{via}")}");
    }
    return 0;

    bool TryPtr(nint at, out nint value)
    {
        value = 0;
        var b = new byte[8];
        if (!game.TryReadBytes(at, b)) return false;
        value = (nint)BitConverter.ToInt64(b);
        return value > 0x10000 && value < 0x7FFF_FFFF_FFFF;
    }

    string? TryString(nint at)
    {
        var b = new byte[132];
        if (!game.TryReadBytes(at, b)) return null;
        int len = BitConverter.ToInt32(b, 0);
        if (len is < 2 or > 120) return null;
        var s = System.Text.Encoding.UTF8.GetString(b, 4, len);
        return s.All(c => !char.IsControl(c) && c != '�') ? s : null;
    }
}

/// <summary>
/// Controlled personality test edits. Every change records the original personality bytes, Determination and Leadership
/// in a backup file so "--restore file" puts them back exactly.
///   setpersonality --name "X" --values 10,10,20,10,10,10,10,10 [--det 12] [--lead 8] [--backup file]
///   setpersonality --restore file
/// </summary>
static int SetPersonality(Dictionary<string, string> options)
{
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: true);
    var players = session.FindPlayers();
    FmEditor.Game.Player? Find(string name) => players.FirstOrDefault(x => x.FullName.Equals(name, StringComparison.OrdinalIgnoreCase));

    if (options.TryGetValue("restore", out var restoreFile))
    {
        foreach (var line in File.ReadAllLines(restoreFile).Where(l => l.Contains('|')).Reverse())
        {
            var f = line.Split('|');
            if (Find(f[0]) is not { } p) { Console.WriteLine($"  (no player named \"{f[0]}\")"); continue; }
            p.Personality.WriteAll(Convert.FromHexString(f[1]));
            p.Attributes.SetRaw("Determination", byte.Parse(f[2]));
            p.Attributes.SetRaw("Leadership", byte.Parse(f[3]));
            Console.WriteLine($"restored {p.FullName}: personality {string.Join(",", p.Personality.ReadAll())}");
        }
        return 0;
    }

    string who = options.GetValueOrDefault("name") ?? "";
    if (Find(who) is not { } player) { Console.WriteLine($"No player named \"{who}\"."); return 1; }
    string backup = options.GetValueOrDefault("backup") ?? "dumps/personality-backup.txt";

    // --type "Model Citizen": use the designer (the same code as the editor's "Set personality type" button).
    if (options.TryGetValue("type", out var typeName))
    {
        var type = FmEditor.Game.PersonalityTypes.Find(typeName);
        var design = type is null ? null : FmEditor.Game.PersonalityDesigner.Design(type);
        if (design is null) { Console.WriteLine($"No design for \"{typeName}\"."); return 1; }
        File.AppendAllLines(backup, [$"{player.FullName}|{Convert.ToHexString(player.Personality.ReadAll())}|{player.Attributes.GetRaw("Determination")}|{player.Attributes.GetRaw("Leadership")}"]);
        foreach (var (trait, value) in design.Traits) player.Personality.Set(trait, value);
        player.Attributes.Set("Determination", design.Determination);
        player.Attributes.Set("Leadership", design.Leadership);
        var predicted = FmEditor.Game.PersonalityDesigner.Estimate(player);
        Console.WriteLine($"{player.FullName,-20} wanted {design.Type.Name,-20} exact={design.Exact,-5} predicts {predicted?.Name,-20} values: {string.Join(", ", design.Values.Select(kv => $"{kv.Key[..4]} {kv.Value}"))}");
        return 0;
    }

    var values = (options.GetValueOrDefault("values") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
    if (values.Length != 8) { Console.WriteLine("--values needs eight numbers (slots 0..7)."); return 1; }

    File.AppendAllLines(backup, [$"{player.FullName}|{Convert.ToHexString(player.Personality.ReadAll())}|{player.Attributes.GetRaw("Determination")}|{player.Attributes.GetRaw("Leadership")}"]);

    var names = layout.Personality.Fields.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToArray();
    for (int i = 0; i < 8; i++) player.Personality.Set(names[i], values[i]);
    if (options.TryGetValue("det", out var det)) player.Attributes.Set("Determination", int.Parse(det));
    if (options.TryGetValue("lead", out var lead)) player.Attributes.Set("Leadership", int.Parse(lead));
    Console.WriteLine($"{player.FullName}: personality now {string.Join(",", player.Personality.ReadAll())}, Determination {player.Attributes.Get("Determination")}, Leadership {player.Attributes.Get("Leadership")}");
    return 0;
}

/// <summary>
/// Works out how the eight stored personality values map to traits. You give real labels from the game
/// (--labels "Angelica Rosa=Fairly Ambitious; Name Two=Professional"); for every possible order of the six uncertain
/// slots it predicts each player's label from the published rules and counts how many match.
/// </summary>
static int PersonalityFit(Dictionary<string, string> options)
{
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    var players = session.FindPlayers();

    // Observed labels may use FM's own wording for a few types.
    string Normalise(string s) => s.Trim().ToLowerInvariant().Replace("very loyal", "devoted").Replace("devoted / devoted", "devoted");

    var samples = new List<(string Name, byte[] Raw, int Determination, int Leadership, string Label)>();
    foreach (var entry in (options.GetValueOrDefault("labels") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        var parts = entry.Split('=', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2) continue;
        var p = players.FirstOrDefault(x => x.FullName.Equals(parts[0], StringComparison.OrdinalIgnoreCase));
        if (p is null) { Console.WriteLine($"  (no player named \"{parts[0]}\")"); continue; }
        samples.Add((p.FullName, p.Personality.ReadAll(), p.Attributes.Get("Determination"), p.Attributes.Get("Leadership"), Normalise(parts[1])));
    }
    if (samples.Count == 0) { Console.WriteLine("Give --labels \"Name=Label; Name=Label\"."); return 1; }

    // Slots 0 (Adaptability) and 1 (Ambition) are treated as known; the other six traits are permuted over slots 2..7.
    string[] traits = ["Controversy", "Loyalty", "Pressure", "Professionalism", "Sportsmanship", "Temperament"];
    var results = new List<(string[] Order, int AnyMatch, int FirstMatch)>();
    foreach (var order in Permutations(traits))
    {
        int any = 0, first = 0;
        foreach (var s in samples)
        {
            int Get(string trait) => trait switch
            {
                "Ambition" => s.Raw[1],
                "Determination" => s.Determination,
                "Leadership" => s.Leadership,
                _ => s.Raw[2 + Array.IndexOf(order, trait)],
            };
            var matching = FmEditor.Game.PersonalityTypes.Matching(Get);
            if (matching.Any(t => Normalise(t.Name) == s.Label)) any++;
            if (matching.FirstOrDefault() is { } f && Normalise(f.Name) == s.Label) first++;
        }
        results.Add((order, any, first));
    }

    var alphabetical = traits.Order().ToArray();
    Console.WriteLine($"{samples.Count} labelled players, {results.Count} possible orders of slots 2..7.\n");
    Console.WriteLine("Best orders (any = the label is one the rules allow, first = it is also the first match):");
    foreach (var r in results.OrderByDescending(r => r.AnyMatch).ThenByDescending(r => r.FirstMatch).Take(8))
        Console.WriteLine($"  any {r.AnyMatch}/{samples.Count}  first {r.FirstMatch}/{samples.Count}   slots 2..7 = {string.Join(", ", r.Order)}{(r.Order.SequenceEqual(alphabetical) ? "   <== alphabetical" : "")}");
    var alpha = results.First(r => r.Order.SequenceEqual(alphabetical));
    Console.WriteLine($"\nAlphabetical order scores any {alpha.AnyMatch}/{samples.Count}, first {alpha.FirstMatch}/{samples.Count}.");

    Console.WriteLine("\nPer player (raw slots 0..7, Determination, observed label, what the alphabetical order predicts):");
    foreach (var s in samples)
    {
        int Get(string trait) => trait switch
        {
            "Ambition" => s.Raw[1], "Determination" => s.Determination, "Leadership" => s.Leadership,
            _ => s.Raw[2 + Array.IndexOf(alphabetical, trait)],
        };
        var matching = FmEditor.Game.PersonalityTypes.Matching(Get);
        Console.WriteLine($"  {s.Name,-26} [{string.Join(",", s.Raw)}] det {s.Determination,2}  observed: {s.Label,-18} predicts: {string.Join(" > ", matching.Take(4).Select(t => t.Name))}");
    }
    return 0;

    static IEnumerable<string[]> Permutations(string[] items)
    {
        if (items.Length <= 1) { yield return items; yield break; }
        for (int i = 0; i < items.Length; i++)
        {
            var rest = items.Where((_, idx) => idx != i).ToArray();
            foreach (var tail in Permutations(rest)) yield return [items[i], .. tail];
        }
    }
}

/// <summary>
/// Finds a sequence of signed 32-bit numbers (4-byte aligned) anywhere in the game's heap and prints each hit with a few
/// numbers of context, e.g. findseq --values 3626,4337 --before 3 --after 6.
/// </summary>
static int FindSeq(string valuesText, Dictionary<string, string> options)
{
    var values = valuesText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
    if (values.Length == 0) { Console.Error.WriteLine("findseq needs --values a,b,c"); return 1; }
    var layout = FmEditor.Game.GameLayout.Load(FmEditor.Game.GameLayout.FindLayoutFile()!);
    using var session = FmEditor.Game.GameSession.Attach(layout, options.GetValueOrDefault("pid"), write: false);
    var pattern = values.SelectMany(BitConverter.GetBytes).ToArray();
    int before = int.Parse(options.GetValueOrDefault("before", "2")), after = int.Parse(options.GetValueOrDefault("after", "4"));

    var hits = new List<nint>();
    const int chunk = 4 * 1024 * 1024;
    Parallel.ForEach(session.Process.GetWritableRegions().Where(r => r.Type == RegionType.Private).ToList(), () => new byte[chunk + pattern.Length], (region, _, buffer) =>
    {
        for (long offset = 0; offset < region.Size; offset += chunk)
        {
            int length = (int)Math.Min(chunk + pattern.Length - 1, region.Size - offset);
            var span = buffer.AsSpan(0, length);
            if (!session.Process.TryReadBytes(region.BaseAddress + (nint)offset, span)) continue;
            int pos = 0;
            while (true)
            {
                int i = span[pos..].IndexOf(pattern);
                if (i < 0) break;
                pos += i;
                if (pos < chunk && ((long)region.BaseAddress + offset + pos & 3) == 0)
                    lock (hits) hits.Add(region.BaseAddress + (nint)offset + pos);
                pos++;
            }
        }
        return buffer;
    }, _ => { });

    hits.Sort();
    Console.WriteLine($"{hits.Count} hit(s) for [{string.Join(", ", values)}]:");
    foreach (var hit in hits.Take(40))
    {
        var context = new byte[(before + values.Length + after) * 4];
        session.Process.TryReadBytes(hit - before * 4, context);
        string text = string.Join(" ", Enumerable.Range(0, context.Length / 4).Select(i =>
        {
            int v = BitConverter.ToInt32(context, i * 4);
            return i >= before && i < before + values.Length ? $"[{v}]" : v.ToString();
        }));
        Console.WriteLine($"  0x{hit:X12}: {text}");
    }
    return 0;
}

/// <summary>Writes comma-separated signed 32-bit numbers one after another, starting at an address. Prints what it replaced.</summary>
static int WriteInts(ProcessHandle game, nint address, string valuesText)
{
    var values = valuesText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
    var before = new byte[values.Length * 4];
    if (!game.TryReadBytes(address, before)) { Console.Error.WriteLine($"Could not read 0x{address:X}."); return 1; }
    var bytes = values.SelectMany(BitConverter.GetBytes).ToArray();
    if (!game.TryWriteBytes(address, bytes)) { Console.Error.WriteLine($"Write to 0x{address:X} failed."); return 1; }
    Console.WriteLine($"wrote {values.Length} numbers at 0x{address:X}. Previous values: " +
                      string.Join(",", Enumerable.Range(0, values.Length).Select(i => BitConverter.ToInt32(before, i * 4))));
    return 0;
}

/// <summary>Prints a block as signed 32-bit numbers, each with its value times a currency rate (default: GBP to EUR).</summary>
static int Ints(ProcessHandle game, nint address, int length, double rate)
{
    var bytes = new byte[length];
    if (!game.TryReadBytes(address, bytes)) { Console.Error.WriteLine($"Could not read 0x{address:X}."); return 1; }
    for (int off = 0; off + 4 <= length; off += 4)
    {
        int v = BitConverter.ToInt32(bytes, off);
        Console.WriteLine($"  +0x{off:X3}  {v,12:N0}   x{rate} = {v * rate,14:N0}");
    }
    return 0;
}

static int RttiCommand(ProcessHandle game, nint address)
{
    var name = Rtti.GetClassName(game, address);
    Console.WriteLine(name is null
        ? $"0x{address:X}: no RTTI (not the start of a polymorphic C++ object)"
        : $"0x{address:X}: {Rtti.Demangle(name)}   ({name})");
    return 0;
}

/// <summary>
/// Finds every 8-byte-aligned pointer to <paramref name="target"/> (or into its first
/// <paramref name="interior"/> bytes), then walks back from each to find the owning object's class.
/// </summary>
static int Refs(ProcessHandle game, nint target, int interior, string top)
{
    var regions = game.GetWritableRegions().Where(r => r.Type != RegionType.Mapped).ToList();
    Console.WriteLine($"Searching {regions.Sum(r => r.Size) / 1024 / 1024:N0} MB for pointers to 0x{target:X}{(interior > 0 ? $"..+0x{interior:X}" : "")}...");

    var found = new List<(nint Where, long Value)>();
    const int chunk = 4 * 1024 * 1024;
    Parallel.ForEach(regions, () => new byte[chunk], (region, _, buffer) =>
    {
        for (long offset = 0; offset < region.Size; offset += chunk)
        {
            int length = (int)Math.Min(chunk, region.Size - offset);
            if (!game.TryReadBytes(region.BaseAddress + (nint)offset, buffer.AsSpan(0, length))) continue;
            var qwords = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, long>(buffer.AsSpan(0, length & ~7));
            for (int i = 0; i < qwords.Length; i++)
            {
                long v = qwords[i];
                if (v >= target && v <= target + interior)
                    lock (found) found.Add((region.BaseAddress + (nint)offset + i * 8, v));
            }
        }
        return buffer;
    }, _ => { });

    Console.WriteLine($"{found.Count} reference(s):");
    foreach (var (where, value) in found.OrderBy(f => f.Where).Take(int.Parse(top)))
    {
        // Walk back (8-byte steps, up to 4 KB) to the nearest address that starts an RTTI object.
        string owner = "?";
        for (int back = 0; back <= 0x1000; back += 8)
        {
            var name = Rtti.GetClassName(game, where - back);
            if (name is null) continue;
            owner = $"{Rtti.Demangle(name)} @ 0x{where - back:X} + 0x{back:X}";
            break;
        }
        string into = value == target ? "" : $" (target+0x{value - target:X})";
        Console.WriteLine($"  0x{where:X12}{into}   owner: {owner}");
    }
    return 0;
}

/// <summary>
/// Finds the stored value behind a number on screen. The first run records every int32 or float close to it; each later
/// run keeps only the addresses that follow the new number. Read-only. <paramref name="shown"/> is in the display
/// currency and memory is in the base currency, so it is divided by --rate and matched within --tolerance percent.
/// </summary>
static int Narrow(ProcessHandle game, string file, double shown, double rate, double tolerance)
{
    double target = shown / rate, slack = Math.Max(Math.Abs(target) * tolerance / 100, 1);
    double low = target - slack, high = target + slack;
    bool Near(int bits, bool isFloat)
    {
        double v = isFloat ? BitConverter.Int32BitsToSingle(bits) : bits;
        return v >= low && v <= high;
    }

    var kept = new List<(long Address, bool IsFloat)>();
    if (File.Exists(file))
    {
        var bytes = new byte[4];
        foreach (var line in File.ReadLines(file))
        {
            var parts = line.Split(',');
            long address = Convert.ToInt64(parts[0], 16);
            bool isFloat = parts[1] == "f";
            if (game.TryReadBytes((nint)address, bytes) && Near(BitConverter.ToInt32(bytes), isFloat)) kept.Add((address, isFloat));
        }
    }
    else
    {
        const int chunk = 4 * 1024 * 1024;
        Parallel.ForEach(game.GetWritableRegions().Where(r => r.Type == RegionType.Private).ToList(), () => new byte[chunk], (region, _, buffer) =>
        {
            for (long offset = 0; offset < region.Size; offset += chunk)
            {
                var span = buffer.AsSpan(0, (int)Math.Min(chunk, region.Size - offset));
                if (!game.TryReadBytes(region.BaseAddress + (nint)offset, span)) continue;
                var ints = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(span);
                for (int i = 0; i < ints.Length; i++)
                {
                    bool asInt = Near(ints[i], false);
                    if (asInt || Near(ints[i], true))
                        lock (kept) kept.Add(((long)region.BaseAddress + offset + i * 4L, !asInt));
                }
            }
            return buffer;
        }, _ => { });
        kept.Sort();
    }

    File.WriteAllLines(file, kept.Select(k => $"{k.Address:X},{(k.IsFloat ? "f" : "i")}"));
    Console.WriteLine($"{kept.Count:N0} address(es) hold {low:N0} to {high:N0}. Saved to {file}.");
    if (kept.Count <= 60)
        foreach (var (address, isFloat) in kept)
        {
            var bytes = new byte[4];
            game.TryReadBytes((nint)address, bytes);
            Console.WriteLine($"  0x{address:X12}  {(isFloat ? "float" : "int  ")}  {(isFloat ? BitConverter.ToSingle(bytes) : BitConverter.ToInt32(bytes)):N0}");
        }
    return 0;
}

/// <summary>
/// Breadth-first walk of the pointers leading out of an object, looking for any pointer into
/// [target, target+span]. Prints the offsets taken to get there. Read-only.
/// </summary>
static int PointerPath(ProcessHandle game, nint start, nint target, int span, int depth)
{
    var queue = new Queue<(nint Address, string Path, int Depth)>();
    queue.Enqueue((start, $"0x{start:X}", 0));
    var seen = new HashSet<nint> { start };
    var buffer = new byte[0x100];
    int found = 0;
    while (queue.Count > 0 && found < 40)
    {
        var (address, path, level) = queue.Dequeue();
        int size = level == 0 ? 0x400 : buffer.Length;
        var block = size == buffer.Length ? buffer : new byte[size];
        if (!game.TryReadBytes(address, block)) continue;
        for (int off = 0; off + 8 <= block.Length; off += 8)
        {
            long value = BitConverter.ToInt64(block, off);
            if (value >= target && value <= target + span)
            {
                Console.WriteLine($"  {path} +0x{off:X} (at 0x{address + off:X}) -> target+0x{value - target:X}");
                found++;
            }
            else if (level < depth && value > 0x10000_0000 && value < 0x7000_0000_0000 && (value & 3) == 0 && seen.Add((nint)value))
                queue.Enqueue(((nint)value, $"{path} +0x{off:X} >", level + 1));
        }
    }
    Console.WriteLine($"{found} path(s), {seen.Count:N0} blocks visited.");
    return 0;
}

/// <summary>
/// Finds numbers that put several objects in a known order. Every object is walked along the same pointer offsets, and a
/// byte, 16-bit number or float is reported when each higher group is entirely above (or below) the one under it.
/// <paramref name="groups"/> is "addr,addr;addr;..." from the lowest level to the highest. Read-only.
/// </summary>
static int Rank(ProcessHandle game, string groups, int depth)
{
    var levels = groups.Split(';').Select(g => g.Split(',').Select(ParseAddress).ToArray()).ToArray();
    var level = levels.SelectMany((g, i) => g.Select(_ => i)).ToArray();
    var roots = levels.SelectMany(g => g).ToArray();
    var queue = new Queue<(nint[] At, string Path, int Depth)>();
    queue.Enqueue((roots, "", 0));
    var seen = new HashSet<nint>(roots);
    var hits = new List<string>();

    while (queue.Count > 0)
    {
        var (at, path, d) = queue.Dequeue();
        int size = d == 0 ? 0x3C8 : 0x200;
        var blocks = new byte[at.Length][];
        bool readable = true;
        for (int i = 0; i < at.Length && readable; i++)
        {
            blocks[i] = new byte[size];
            readable = game.TryReadBytes(at[i], blocks[i]);
        }
        if (!readable) continue;

        foreach (var (kind, width, read) in new (string, int, Func<byte[], int, double>)[]
        {
            ("u8", 1, (b, o) => b[o]),
            ("u16", 2, (b, o) => BitConverter.ToInt16(b, o)),
            ("float", 4, (b, o) => BitConverter.ToSingle(b, o)),
        })
        {
            for (int off = 0; off + width <= size; off += width)
            {
                var v = blocks.Select(b => read(b, off)).ToArray();
                if (v.Any(x => !double.IsFinite(x) || Math.Abs(x) > 20000 || (kind == "float" && x != 0 && Math.Abs(x) < 0.001))) continue;
                bool up = true, down = true;
                for (int a = 0; a < v.Length; a++)
                    for (int b = 0; b < v.Length; b++)
                        if (level[a] < level[b]) { up &= v[a] < v[b]; down &= v[a] > v[b]; }
                if (up || down) hits.Add($"{(up ? "rises" : "falls")} {kind,-5} {path}+0x{off:X}: {string.Join(" ", v.Select(x => x.ToString("0.##")))}");
            }
        }

        if (d >= depth) continue;
        for (int off = 0; off + 8 <= size; off += 8)
        {
            var next = blocks.Select(b => BitConverter.ToInt64(b, off)).ToArray();
            if (next.Any(p => p <= 0x1_0000_0000 || p >= 0x7000_0000_0000 || (p & 3) != 0)) continue;
            // Targets shared by every object (nation, team...) can't tell them apart.
            if (next.Distinct().Count() < 2 || !seen.Add((nint)next[0])) continue;
            queue.Enqueue((next.Select(p => (nint)p).ToArray(), $"{path}+0x{off:X}>", d + 1));
        }
    }
    Console.WriteLine($"{hits.Count} candidate(s), lowest level first:");
    foreach (var hit in hits.Take(80)) Console.WriteLine("  " + hit);
    return 0;
}

/// <summary>
/// Finds tables with one entry per player: places where pointers to all the given players lie close together. For each
/// such cluster, <see cref="Rank"/> compares the entries. <paramref name="groups"/> is as for Rank. Read-only.
/// </summary>
static int Table(ProcessHandle game, string groups, int reach, int before, bool byIdOnly)
{
    var levels = groups.Split(';').Select(g => g.Split(',').Select(ParseAddress).ToArray()).ToArray();
    var players = levels.SelectMany(g => g).ToArray();
    var index = new Dictionary<long, int>();
    for (int i = 0; i < players.Length; i++) { index[players[i]] = i; index[players[i] + 0x288] = i; }
    // Some tables name players by person ID instead of by pointer.
    var byId = new Dictionary<int, int>();
    var idBytes = new byte[4];
    for (int i = 0; i < players.Length; i++)
        if (game.TryReadBytes(players[i] + 0x290, idBytes)) byId[BitConverter.ToInt32(idBytes)] = i;

    var hits = new List<(long At, int Player)>();
    const int chunk = 4 * 1024 * 1024;
    Parallel.ForEach(game.GetWritableRegions().Where(r => r.Type == RegionType.Private).ToList(), () => new byte[chunk], (region, _, buffer) =>
    {
        for (long offset = 0; offset < region.Size; offset += chunk)
        {
            int length = (int)Math.Min(chunk, region.Size - offset);
            if (!game.TryReadBytes(region.BaseAddress + (nint)offset, buffer.AsSpan(0, length))) continue;
            var qwords = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, long>(buffer.AsSpan(0, length & ~7));
            if (byIdOnly)
            {
                var ints = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(buffer.AsSpan(0, length & ~3));
                for (int i = 0; i < ints.Length; i++)
                    if (byId.TryGetValue(ints[i], out int who))
                        lock (hits) hits.Add(((long)region.BaseAddress + offset + i * 4L, who));
                continue;
            }
            for (int i = 0; i < qwords.Length; i++)
                if (index.TryGetValue(qwords[i], out int player))
                    lock (hits) hits.Add(((long)region.BaseAddress + offset + i * 8L, player));
        }
        return buffer;
    }, _ => { });
    hits.Sort();

    // Walk the hits; each time a window holds every player once, treat it as one table.
    var tables = new List<long[]>();
    var strides = new HashSet<string>();
    for (int start = 0; start < hits.Count; start++)
    {
        var at = new long[players.Length];
        int have = 0, i = start;
        for (; i < hits.Count && hits[i].At - hits[start].At <= reach && have < players.Length; i++)
            if (at[hits[i].Player] == 0) { at[hits[i].Player] = hits[i].At; have++; }
        if (have < players.Length) continue;
        tables.Add(at);
        start = i - 1;
    }
    Console.WriteLine($"{hits.Count:N0} pointers to these players; {tables.Count} table(s) holding all {players.Length}.");

    foreach (var at in tables.Take(12))
    {
        Console.WriteLine($"-- table at 0x{at.Min():X}..0x{at.Max():X}, entries: {string.Join(" ", at.Select(a => (a - at.Min()).ToString("X")))}");
        int n = 0;
        var text = string.Join(";", levels.Select(g => string.Join(",", g.Select(_ => $"0x{at[n++] - before:X}"))));
        Rank(game, text, 1);
    }
    return 0;
}

static int Peek(ProcessHandle game, nint address, int length)
{
    var bytes = new byte[length];
    if (!game.TryReadBytes(address, bytes))
    {
        Console.Error.WriteLine($"Could not read 0x{address:X}.");
        return 1;
    }

    for (int row = 0; row < length; row += 16)
    {
        var line = bytes.AsSpan(row, Math.Min(16, length - row));
        string hex = string.Join(" ", line.ToArray().Select(b => b.ToString("X2")));
        string dec = string.Join(" ", line.ToArray().Select(b => b.ToString().PadLeft(3)));
        Console.WriteLine($"0x{address + row:X12}  +{row:X3}  {hex,-47}  | {dec}");
    }
    return 0;
}

static int Poke(ProcessHandle game, nint address, byte value)
{
    var before = new byte[1];
    if (!game.TryReadBytes(address, before))
    {
        Console.Error.WriteLine($"Could not read 0x{address:X}.");
        return 1;
    }
    if (!game.TryWriteBytes(address, [value]))
    {
        Console.Error.WriteLine($"Write to 0x{address:X} failed.");
        return 1;
    }
    Console.WriteLine($"0x{address:X}: {before[0]} -> {value}. To undo: poke 0x{address:X} {before[0]}");
    return 0;
}

static nint ParseAddress(string text)
{
    text = text.Trim();
    if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
    return (nint)long.Parse(text, NumberStyles.HexNumber);
}

/// <summary>Decimal ("656") or hex with 0x prefix ("0x290").</summary>
static int ParseNumber(string text) =>
    text.Trim().StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? (int)ParseAddress(text) : int.Parse(text);

static Dictionary<string, string> ParseOptions(string[] args, out List<string> positional)
{
    var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    positional = [];
    for (int i = 0; i < args.Length; i++)
    {
        if (args[i].StartsWith("--"))
        {
            string name = args[i][2..];
            // An option takes every following token up to the next --option, so
            // "--values 3, 10, 12" (which PowerShell splits on spaces) still arrives as one list.
            var parts = new List<string>();
            while (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                parts.Add(args[++i]);
            options[name] = string.Join(",", parts);
        }
        else
        {
            positional.Add(args[i]);
        }
    }
    return options;
}

static int PrintUsage()
{
    Console.WriteLine("""
        FM27 memory scanner (run as Administrator, with a save loaded)

          scan --values 14,12,17,9,11,15,13,16,10,8 [--scale auto|1|5] [--window 64] [--min N] [--top 25]
          peek <hexAddress> [length]
          poke <hexAddress> <byte>
          rtti <hexAddress>                     C++ class of the object at an address
          refs <hexAddress> [--interior 0x80]   who points to this address (and the owner's class)
          path <from> <to> [--interior 0x80] [--depth 3]   follow pointers from an object to a target
          rank "low1,low2;mid;high" [--depth 2]   numbers that put objects in a known order
          narrow <file> --value 4221 [--rate 1.164] [--tolerance 1]
                                                find a number on screen; run again after it changes

          --pid <pid-or-name>   target a specific process
        """);
    return 0;
}

/// <summary>A scan match: where the values start, how many bytes they span, and how well they matched.</summary>
internal readonly record struct Candidate(long Address, int SpanLength, int Score, ValueScale Scale);
