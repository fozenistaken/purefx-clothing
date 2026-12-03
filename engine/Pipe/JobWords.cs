using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArmFit.Pipe
{
    public sealed record JobHit(string Job, string Reason, double Confidence);

    public static class JobWords
    {
        const int MinGroup = 3, MaxGroup = 150, MaxGap = 6, MaxRounds = 4;
        const double GroupShare = 0.3;

        static readonly (string job, HashSet<string> words, HashSet<string> pairs)[] Jobs =
        {
            ("police", Set("police policia polizei sheriff sheriffs trooper deputy lspd lssd lscso bcso sahp sasp nypd lapd cpd swat fib fbi dea k9 holster handcuff handcuffs taser bodycam patrol detective pd pds eup officer sergeant sgt corporal lieutenant undersheriff nightstick"),
                Set("duty+belt body+cam plain+clothes riot+gear highway+patrol collar+pin bureau+chief")),
            ("fire", Set("fireman firefighter firefighters fdny lsfd lafd cfd sffd turnout bunkergear morningpride scba"),
                Set("fire+dept fire+department fire+fighter fire+rescue fire+helmet morning+pride air+tank novo+fire")),
            ("ems", Set("ems emt medic medics paramedic paramedics ambulance scrubs stethoscope"), Set("")),
            ("other", Set("prison prisoner inmate jail"), Set("security+guard")),
        };

        static readonly Regex Slot = new(@"^(head|berd|hair|uppr|lowr|hand|feet|teef|accs|task|decl|jbib|p_[a-z]+)_", RegexOptions.IgnoreCase);
        static readonly HashSet<string> Filler = Set("spec normal norm map diff diffuse specular bump nrm n s d uni whi a b c");
        static readonly HashSet<string> Nobody = Set("givemechecker checker default material");

        static HashSet<string> Set(string words) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();

        public static List<string> Words(string name)
        {
            var s = Regex.Replace(name, "([a-z])([A-Z])", "$1 $2");
            s = Regex.Replace(s, "([A-Z]+)([A-Z][a-z])", "$1 $2").ToLowerInvariant();
            return Regex.Split(s, "[^a-z0-9]+").Where(w => w.Length > 0).Select(w => w == "k9" ? w : Regex.Replace(w, "[0-9]+$", "")).Where(w => w.Length > 0).ToList();
        }

        static string JobOf(string name)
        {
            var w = Words(name);
            foreach (var (job, words, pairs) in Jobs)
                if (w.Any(words.Contains) || w.Zip(w.Skip(1)).Any(p => pairs.Contains($"{p.First}+{p.Second}"))) return job;
            return null;
        }

        public static JobHit Direct(IEnumerable<(string what, string name)> names)
        {
            string job = null; var reasons = new List<string>(); bool pack = false;
            foreach (var group in names.GroupBy(n => n.what))
                foreach (var (what, name) in group)
                {
                    var j = JobOf(name);
                    if (j == null || (job != null && j != job)) continue;
                    job = j; reasons.Add($"{what} {name}"); pack |= what != "texture";
                    break;
                }
            return job == null ? null : new JobHit(job, string.Join(", ", reasons), pack ? 0.9 : 0.8);
        }

        static string Author(string texture)
        {
            if (Slot.IsMatch(texture)) return null;
            var s = string.Join(" ", Words(texture).Where(w => !Filler.Contains(w)));
            return s.Length < 3 || Nobody.Contains(s) ? null : s;
        }

        public static Dictionary<PieceKey, JobHit> Spread(IReadOnlyList<(PieceKey key, List<string> textures, JobHit direct)> pieces)
        {
            var found = pieces.Where(p => p.direct != null).ToDictionary(p => p.key, p => p.direct);
            var authors = new Dictionary<string, List<PieceKey>>();
            foreach (var p in pieces)
                foreach (var a in p.textures.Select(Author).Where(a => a != null).Distinct())
                {
                    if (!authors.TryGetValue(a, out var l)) authors[a] = l = new();
                    l.Add(p.key);
                }
            var bySlot = pieces.Select(p => p.key).GroupBy(k => (k.Gender, k.Coll.ToLowerInvariant(), k.Comp)).Select(g => g.OrderBy(k => k.Index).ToList()).ToList();
            for (int round = 0; round < MaxRounds; round++)
            {
                int before = found.Count;
                foreach (var keys in authors.Values.Where(l => l.Count is >= MinGroup and <= MaxGroup))
                {
                    var hits = keys.Where(found.ContainsKey).ToList();
                    if (hits.Count < 2 || hits.Count < GroupShare * keys.Count) continue;
                    var job = hits.GroupBy(k => found[k].Job).OrderByDescending(g => g.Count()).First().Key;
                    foreach (var k in keys.Where(k => !found.ContainsKey(k))) found[k] = new JobHit(job, $"same textures as {hits.Count} {Word(job)}pieces", 0.6);
                }
                foreach (var keys in bySlot)
                    for (int last = -1, i = 0; i < keys.Count; i++)
                    {
                        if (!found.TryGetValue(keys[i], out var hit)) continue;
                        if (last >= 0 && keys[i].Index - keys[last].Index <= MaxGap && found[keys[last]].Job == hit.Job)
                            for (int k = last + 1; k < i; k++) found[keys[k]] = new JobHit(hit.Job, $"between two {Word(hit.Job)}pieces", 0.5);
                        last = i;
                    }
                if (found.Count == before) break;
            }
            return found;
        }

        static string Word(string job) => job == "other" ? "job " : job + " ";

        public sealed class CheckPiece { public string Key { get; set; } public string Pack { get; set; } public List<string> Textures { get; set; } = new(); }

        public static void Check(string file)
        {
            var list = JsonSerializer.Deserialize<List<CheckPiece>>(File.ReadAllText(file), Views.Json);
            var found = Spread(list.Select(p =>
            {
                PieceKey.TryParse(p.Key, out var k);
                return (k, p.Textures, Direct(p.Textures.Select(t => ("texture", t)).Prepend(("collection", k.Coll)).Prepend(("pack", p.Pack ?? ""))));
            }).ToList());
            foreach (var (k, hit) in found.OrderBy(f => f.Key.ToString(), StringComparer.Ordinal)) Console.WriteLine(JsonSerializer.Serialize(new { key = k.ToString(), hit }, Detect.Json));
        }
    }
}
