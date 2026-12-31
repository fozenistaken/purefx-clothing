using System.Diagnostics;
using System.Text.Json;

namespace ArmFit.Pipe
{
    /// <summary>Progress and estimated finish time of a pipeline run, for the app's interface.
    /// Every stage registers its work units up front (one unit = one top in one step). The time per unit is measured
    /// per kind of step as the run goes; kinds not started yet use the default costs below (seconds per unit, measured on
    /// a 65-top run at load 0.7), scaled by how fast this machine has been so far on the kinds already measured. A kind's
    /// first units also count Prior units at that scaled default, so one slow first unit (a child process starting) does
    /// not swing the estimate.
    /// Written to &lt;work&gt;/progress.json after every unit and printed as one "progress:" line.</summary>
    public sealed class Progress
    {
        static readonly Dictionary<string, double> DefaultCost = new()
        {
            ["assets"] = 0.5, ["top"] = 0.1, ["layer"] = 0.9, ["seen"] = 1.1, ["layer2"] = 1.6, ["cut"] = 0.6,
            ["merge"] = 0.05, ["rockcut"] = 2.0, ["score"] = 1.4, ["export"] = 1.0, ["arm"] = 0.8,
            ["armrough"] = 0.2, ["thinarm"] = 7.0, ["body"] = 10.0, ["armgen"] = 2.0, ["sleeve"] = 4.0,
        };
        const double Prior = 3;
        sealed class Kind { public int Total, Done, Timed; public double Busy; public long Since = -1; }
        readonly Dictionary<string, Kind> kinds = new(); readonly List<string> order = new();
        readonly Stopwatch clock = Stopwatch.StartNew(); readonly string file; readonly object gate = new();
        string stage = "";
        long lastPrint;

        public Progress(string workDir)
        {
            file = Path.Combine(workDir, "progress.json");
            if (Directory.Exists(workDir)) foreach (var f in Directory.GetFiles(workDir, "progress.json.tmp*")) File.Delete(f);
        }

        /// <summary>Adds units to a kind; a negative number corrects an estimate made earlier.</summary>
        public void Plan(string kind, int units)
        {
            lock (gate) { var k = Get(kind); k.Total = Math.Max(k.Done, k.Total + units); }
        }

        public void Replan(string kind, int units)
        {
            lock (gate) { var k = Get(kind); k.Total = Math.Max(k.Done, units); }
        }

        /// <summary>The units of a kind still to come, once their number is known.</summary>
        public void Left(string kind, int units)
        {
            lock (gate) { var k = Get(kind); k.Total = k.Done + Math.Max(0, units); }
        }

        Kind Get(string kind)
        {
            if (!kinds.TryGetValue(kind, out var k)) { kinds[kind] = k = new Kind(); order.Add(kind); }
            return k;
        }

        /// <summary>No more units of these kinds will come (planned units that failed or were not needed).</summary>
        public void Finish(params string[] names) { lock (gate) foreach (var n in names) if (kinds.TryGetValue(n, out var k)) k.Total = k.Done; }

        /// <summary>Takes dropped tops out of the plan: each kind loses tops x its units per top.</summary>
        public void Unplan(int tops, (string kind, int per)[] kinds)
        {
            if (tops <= 0) return;
            lock (gate) foreach (var (kind, per) in kinds) if (this.kinds.TryGetValue(kind, out var k)) k.Total = Math.Max(k.Done, k.Total - tops * per);
        }

        public void Stage(string s) { lock (gate) stage = s; Write(true); }

        /// <summary>One unit of `kind` finished (call `Start` before the first one so its time is measured).</summary>
        public void Start(string kind) { lock (gate) { var k = Get(kind); if (k.Since < 0) k.Since = clock.ElapsedMilliseconds; } }

        public void Done(string kind, int n = 1)
        {
            lock (gate)
            {
                var k = Get(kind); long now = clock.ElapsedMilliseconds;
                if (k.Since < 0) k.Since = now;
                k.Busy += (now - k.Since) / 1000.0; k.Since = now; k.Done += n; k.Timed += n; k.Total = Math.Max(k.Total, k.Done);
            }
            Write(false);
            Pause.Point();
        }

        /// <summary>Units of this kind skipped because their output is already there (resumed run).</summary>
        public void Skip(string kind, int n = 1) { lock (gate) { var k = Get(kind); k.Done += n; k.Total = Math.Max(k.Total, k.Done); } }

        public void Stop(string kind) { lock (gate) { if (kinds.TryGetValue(kind, out var k)) k.Since = -1; } }

        void Write(bool force)
        {
            double eta, frac; string json;
            lock (gate)
            {
                // speed factor: measured / default over the kinds with measured units
                double meas = 0, def = 0;
                foreach (var (name, k) in kinds) if (k.Timed > 0 && k.Busy > 0) { meas += k.Busy; def += k.Timed * DefaultCost.GetValueOrDefault(name, 1.0); }
                double speed = def > 0 ? meas / def : 1.0;
                eta = 0; double total = 0, done = 0;
                foreach (var (name, k) in kinds)
                {
                    double per = (k.Busy + Prior * DefaultCost.GetValueOrDefault(name, 1.0) * speed) / (k.Timed + Prior);
                    eta += (k.Total - k.Done) * per; total += k.Total * per; done += k.Done * per;
                }
                frac = total > 0 ? done / total : 0;
                if (stage == "done") { eta = 0; frac = 1; }
                var finish = DateTime.Now.AddSeconds(eta);
                json = JsonSerializer.Serialize(new
                {
                    stage, percent = Math.Round(100 * frac, 1), elapsedSec = Math.Round(clock.Elapsed.TotalSeconds), etaSec = Math.Round(eta),
                    finishAt = finish.ToString("s"), steps = order.Select(n => new { step = n, done = kinds[n].Done, total = kinds[n].Total }),
                });
            }
            try { SafeFile.WriteAllText(file + ".tmp", json); File.Move(file + ".tmp", file, true); } catch { }
            long now = clock.ElapsedMilliseconds;
            if (force || now - lastPrint > 5000)
            {
                lastPrint = now;
                double shown = stage == "done" ? 100 : Math.Min(99, Math.Floor(100 * frac));
                Console.WriteLine($"progress: {stage} {shown:F0}%, about {TimeSpan.FromSeconds(eta):hh\\:mm\\:ss} left (done ~{DateTime.Now.AddSeconds(eta):HH:mm})");
            }
        }
    }
}
