using System;
using System.Collections.Generic;

// Faithful port of cm/engine.py. Keep the two in sync: CatTests.cs replays golden boards exported from Python.
namespace CatMatch
{
    public static class K
    {
        public const int EMPTY = -1, FISH = 10, YARN = 11, TREAT = 12, CRATE = 20, LASER = 30, MEGA = 31;
        public const int NONE = 0, ROW = 1, COL = 2, AREA = 3;
        public static bool IsItem(int k) { return k == FISH || k == YARN || k == TREAT; }
        public static bool IsCat(int k) { return k >= 0 && k <= 5; }
    }

    [Serializable]
    public class LevelDef
    {
        public int id, w, h, breeds, moves, scoreGoal, fish, yarn, treat;
        public string kind;
        public bool iceGoal, crateGoal;
        public int[] ice, crates, itemCols;
    }

    [Serializable]
    public class LevelPackJson { public LevelDef[] levels; }

    public interface ISpawner
    {
        int Next(int col, Board b);
        int Rand(int n);
    }

    public class RandomSpawner : ISpawner
    {
        readonly System.Random rng;
        readonly LevelDef lv;
        readonly int[] itemsLeft = new int[3]; // fish, yarn, treat

        public RandomSpawner(LevelDef lv, int seed)
        {
            this.lv = lv;
            rng = new System.Random(seed);
            itemsLeft[0] = lv.fish; itemsLeft[1] = lv.yarn; itemsLeft[2] = lv.treat;
        }

        public int Rand(int n) { return rng.Next(n); }

        public int Next(int col, Board b)
        {
            bool anyLeft = itemsLeft[0] > 0 || itemsLeft[1] > 0 || itemsLeft[2] > 0;
            bool itemCol = Array.IndexOf(lv.itemCols, col) >= 0;
            if (anyLeft && itemCol && b.CountItems() < 3 && rng.NextDouble() < 0.3)
            {
                var opts = new List<int>();
                for (int i = 0; i < 3; i++) if (itemsLeft[i] > 0) opts.Add(i);
                int t = opts[rng.Next(opts.Count)];
                itemsLeft[t]--;
                return K.FISH + t;
            }
            return rng.Next(lv.breeds);
        }
    }

    public class ScriptedSpawner : ISpawner
    {
        readonly int[] seq; int i;
        public ScriptedSpawner(int[] seq) { this.seq = seq; }
        public int Rand(int n) { return 0; }
        public int Next(int col, Board b) { int v = seq[i % seq.Length]; i++; return v; }
    }

    public class Step
    {
        public int[] cleared;       // cells cleared this cascade step
        public int[] madeSpecial;   // cells where a new special appeared
        public int[] kClear, sClear; // board after clearing (and placing new specials), before refill
        public int scoreAfter;       // total score once this step is done (for the count-up display)
        public int[] kFill, sFill;   // board after gravity + refill
    }

    class Group
    {
        public int breed;
        public HashSet<int> cells = new HashSet<int>();
        public List<int[]> runs = new List<int[]>();       // cells of each run
        public List<bool> runH = new List<bool>();
        public int specKind = -99, specSp, pos = -1;       // specKind -99 = none
    }

    public class Board
    {
        public LevelDef lv;
        public int w, h;
        public int[] k, s;
        public bool[] ice;
        public ISpawner spawner;
        public int movesLeft, score, iceLeft, cratesLeft, lastCascades;
        public int[] collected = new int[3]; // fish, yarn, treat
        public bool noReshuffle, record;
        public List<Step> steps = new List<Step>();

        public Board(LevelDef lv, int[] k, int[] s, bool[] ice, ISpawner sp)
        {
            this.lv = lv; w = lv.w; h = lv.h; this.k = k; this.s = s; this.ice = ice; spawner = sp;
            movesLeft = lv.moves;
            foreach (bool b in ice) if (b) iceLeft++;
            foreach (int x in k) if (x == K.CRATE) cratesLeft++;
        }

        public static Board NewGame(LevelDef lv, int seed)
        {
            int w = lv.w, h = lv.h;
            var sp = new RandomSpawner(lv, seed);
            var k = new int[w * h];
            for (int i = 0; i < k.Length; i++) k[i] = K.EMPTY;
            foreach (int c in lv.crates) k[c] = K.CRATE;
            for (int i = 0; i < w * h; i++)
            {
                if (k[i] == K.CRATE) continue;
                int r = i / w, c = i % w, v;
                while (true)
                {
                    v = sp.Rand(lv.breeds);
                    if (c >= 2 && k[i - 1] == v && k[i - 2] == v) continue;
                    if (r >= 2 && k[i - w] == v && k[i - 2 * w] == v) continue;
                    break;
                }
                k[i] = v;
            }
            var ice = new bool[w * h];
            foreach (int c in lv.ice) ice[c] = true;
            var b = new Board(lv, k, new int[w * h], ice, sp);
            int guard = 0;
            while (b.ValidMoves().Count == 0 && guard < 50) { b.Reshuffle(); guard++; }
            return b;
        }

        public int CountItems()
        {
            int n = 0;
            foreach (int x in k) if (K.IsItem(x)) n++;
            return n;
        }

        public bool IsSpecial(int i) { return s[i] != K.NONE || k[i] == K.LASER || k[i] == K.MEGA; }
        public bool Swappable(int i) { return k[i] != K.EMPTY && k[i] != K.CRATE && !ice[i]; } // frozen tiles are locked

        IEnumerable<int> Neighbors4(int i)
        {
            int r = i / w, c = i % w;
            if (r > 0) yield return i - w;
            if (r < h - 1) yield return i + w;
            if (c > 0) yield return i - 1;
            if (c < w - 1) yield return i + 1;
        }

        // ---------- matches ----------
        List<Group> FindGroups(int p0, int p1)
        {
            var runs = new List<int[]>(); var runsH = new List<bool>(); var runsB = new List<int>();
            for (int r = 0; r < h; r++)
            {
                int c = 0;
                while (c < w)
                {
                    int b = k[r * w + c];
                    if (K.IsCat(b))
                    {
                        int e = c;
                        while (e + 1 < w && k[r * w + e + 1] == b) e++;
                        if (e - c + 1 >= 3)
                        {
                            var cells = new int[e - c + 1];
                            for (int x = c; x <= e; x++) cells[x - c] = r * w + x;
                            runs.Add(cells); runsH.Add(true); runsB.Add(b);
                        }
                        c = e + 1;
                    }
                    else c++;
                }
            }
            for (int c = 0; c < w; c++)
            {
                int r = 0;
                while (r < h)
                {
                    int b = k[r * w + c];
                    if (K.IsCat(b))
                    {
                        int e = r;
                        while (e + 1 < h && k[(e + 1) * w + c] == b) e++;
                        if (e - r + 1 >= 3)
                        {
                            var cells = new int[e - r + 1];
                            for (int y = r; y <= e; y++) cells[y - r] = y * w + c;
                            runs.Add(cells); runsH.Add(false); runsB.Add(b);
                        }
                        r = e + 1;
                    }
                    else r++;
                }
            }
            var groups = new List<Group>();
            for (int ri = 0; ri < runs.Count; ri++)
            {
                var cells = runs[ri]; int b = runsB[ri];
                var merged = new List<Group>();
                foreach (var g in groups)
                {
                    if (g.breed != b) continue;
                    foreach (int x in cells) if (g.cells.Contains(x)) { merged.Add(g); break; }
                }
                foreach (var g in merged) groups.Remove(g);
                var ng = new Group { breed = b };
                foreach (int x in cells) ng.cells.Add(x);
                ng.runs.Add(cells); ng.runH.Add(runsH[ri]);
                foreach (var m in merged)
                {
                    foreach (int x in m.cells) ng.cells.Add(x);
                    ng.runs.AddRange(m.runs); ng.runH.AddRange(m.runH);
                }
                groups.Add(ng);
            }
            foreach (var g in groups)
            {
                int li = 0;
                for (int i = 1; i < g.runs.Count; i++) if (g.runs[i].Length > g.runs[li].Length) li = i;
                var longest = g.runs[li]; int n = longest.Length;
                bool hasH = false, hasV = false;
                foreach (bool hh in g.runH) { if (hh) hasH = true; else hasV = true; }
                var pref = new List<int>();
                if (p0 >= 0 && g.cells.Contains(p0)) pref.Add(p0);
                if (p1 >= 0 && g.cells.Contains(p1)) pref.Add(p1);
                if (n >= 6) { g.specKind = K.MEGA; g.specSp = K.NONE; g.pos = pref.Count > 0 ? pref[0] : longest[n / 2]; }
                else if (n == 5) { g.specKind = K.LASER; g.specSp = K.NONE; g.pos = pref.Count > 0 ? pref[0] : longest[n / 2]; }
                else if (hasH && hasV)
                {
                    var hs = new HashSet<int>(); var vs = new HashSet<int>();
                    for (int i = 0; i < g.runs.Count; i++) foreach (int x in g.runs[i]) (g.runH[i] ? hs : vs).Add(x);
                    int best = int.MaxValue;
                    foreach (int x in hs) if (vs.Contains(x) && x < best) best = x;
                    g.specKind = g.breed; g.specSp = K.AREA; g.pos = pref.Count > 0 ? pref[0] : best;
                }
                else if (n == 4)
                {
                    g.specKind = g.breed; g.specSp = g.runH[li] ? K.ROW : K.COL;
                    int pp = -1;
                    foreach (int x in pref) if (Array.IndexOf(longest, x) >= 0) { pp = x; break; }
                    g.pos = pp >= 0 ? pp : longest[n / 2];
                }
            }
            return groups;
        }

        bool LocalMatch(int i)
        {
            int b = k[i];
            if (!K.IsCat(b)) return false;
            int r = i / w, c = i % w, n = 1, x = c - 1;
            while (x >= 0 && k[r * w + x] == b) { n++; x--; }
            x = c + 1;
            while (x < w && k[r * w + x] == b) { n++; x++; }
            if (n >= 3) return true;
            n = 1; int y = r - 1;
            while (y >= 0 && k[y * w + c] == b) { n++; y--; }
            y = r + 1;
            while (y < h && k[y * w + c] == b) { n++; y++; }
            return n >= 3;
        }

        bool MatchAfterSwap(int a, int b)
        {
            int t = k[a]; k[a] = k[b]; k[b] = t;
            bool ok = LocalMatch(a) || LocalMatch(b);
            t = k[a]; k[a] = k[b]; k[b] = t;
            return ok;
        }

        // ---------- specials ----------
        List<int> Blast(int p)
        {
            int r = p / w, c = p % w;
            var cells = new List<int>();
            if (k[p] == K.MEGA) { for (int i = 0; i < w * h; i++) cells.Add(i); }
            else if (k[p] == K.LASER)
            {
                var cnt = new int[6];
                foreach (int x in k) if (K.IsCat(x)) cnt[x]++;
                int b = 0;
                for (int x = 1; x < 6; x++) if (cnt[x] > cnt[b]) b = x;
                for (int i = 0; i < w * h; i++) if (k[i] == b) cells.Add(i);
            }
            else if (s[p] == K.ROW) { for (int x = 0; x < w; x++) cells.Add(r * w + x); }
            else if (s[p] == K.COL) { for (int y = 0; y < h; y++) cells.Add(y * w + c); }
            else
            {
                for (int y = Math.Max(0, r - 1); y < Math.Min(h, r + 2); y++)
                    for (int x = Math.Max(0, c - 1); x < Math.Min(w, c + 2); x++) cells.Add(y * w + x);
            }
            var res = new List<int>();
            foreach (int i in cells) if (k[i] != K.EMPTY && !K.IsItem(k[i])) res.Add(i);
            return res;
        }

        int Expand(HashSet<int> clear)
        {
            var queue = new List<int>();
            foreach (int p in clear) if (IsSpecial(p)) queue.Add(p);
            var done = new HashSet<int>();
            while (queue.Count > 0)
            {
                int p = queue[queue.Count - 1]; queue.RemoveAt(queue.Count - 1);
                if (done.Contains(p)) continue;
                done.Add(p);
                foreach (int q in Blast(p))
                {
                    clear.Add(q);
                    if (!done.Contains(q) && IsSpecial(q)) queue.Add(q);
                }
            }
            return done.Count;
        }

        HashSet<int> ComboClear(int a, int b)
        {
            int ka = k[a], kb = k[b];
            bool sa = IsSpecial(a), sb = IsSpecial(b);
            if (!(sa || sb)) return null;
            int r = b / w, c = b % w;
            if (ka == K.MEGA || kb == K.MEGA || (ka == K.LASER && kb == K.LASER))
            {
                var all = new HashSet<int>();
                for (int i = 0; i < w * h; i++) if (k[i] != K.EMPTY && !K.IsItem(k[i])) all.Add(i);
                return all;
            }
            if (ka == K.LASER || kb == K.LASER)
            {
                int lp = ka == K.LASER ? a : b, op = ka == K.LASER ? b : a;
                if (K.IsItem(k[op])) return null;
                int breed = k[op];
                var cl = new HashSet<int>();
                for (int i = 0; i < w * h; i++) if (k[i] == breed) cl.Add(i);
                if (s[op] != K.NONE) { int typ = s[op]; foreach (int i in cl) s[i] = typ; }
                cl.Add(lp);
                return cl;
            }
            if (!(sa && sb)) return null;
            int ta = s[a], tb = s[b];
            var res = new HashSet<int>();
            if (ta == K.AREA && tb == K.AREA)
            {
                for (int y = Math.Max(0, r - 2); y < Math.Min(h, r + 3); y++)
                    for (int x = Math.Max(0, c - 2); x < Math.Min(w, c + 3); x++)
                    { int i = y * w + x; if (k[i] != K.EMPTY && !K.IsItem(k[i])) res.Add(i); }
                return res;
            }
            if (ta == K.AREA || tb == K.AREA)
            {
                for (int y = Math.Max(0, r - 1); y < Math.Min(h, r + 2); y++)
                    for (int x = 0; x < w; x++) res.Add(y * w + x);
                for (int x = Math.Max(0, c - 1); x < Math.Min(w, c + 2); x++)
                    for (int y = 0; y < h; y++) res.Add(y * w + x);
                var f = new HashSet<int>();
                foreach (int i in res) if (k[i] != K.EMPTY && !K.IsItem(k[i])) f.Add(i);
                return f;
            }
            res.Add(a); res.Add(b);
            return res;
        }

        // ---------- resolve ----------
        void ApplyClear(HashSet<int> clear, Dictionary<int, int[]> spawn, int casc, int activated)
        {
            foreach (int p in clear)
            {
                if (k[p] == K.CRATE) cratesLeft--;
                if (ice[p]) { ice[p] = false; iceLeft--; score += 100; }
                k[p] = K.EMPTY; s[p] = K.NONE;
                score += 20 * (1 + casc);
            }
            score += 60 * activated;
            foreach (var kv in spawn) { k[kv.Key] = kv.Value[0]; s[kv.Key] = kv.Value[1]; }
        }

        void Fill()
        {
            while (true)
            {
                while (true)
                {
                    bool moved = false;
                    for (int r = h - 1; r > 0; r--)
                        for (int c = 0; c < w; c++)
                        {
                            int i = r * w + c;
                            if (k[i] != K.EMPTY) continue;
                            int a = i - w;
                            if (k[a] != K.EMPTY && k[a] != K.CRATE && !ice[a])
                            {
                                k[i] = k[a]; s[i] = s[a]; k[a] = K.EMPTY; s[a] = K.NONE; moved = true;
                            }
                            else if (k[a] == K.CRATE || ice[a])
                            {
                                for (int d = -1; d <= 1; d += 2)
                                {
                                    int cc = c + d;
                                    if (cc >= 0 && cc < w)
                                    {
                                        int j = a + d;
                                        if (k[j] != K.EMPTY && k[j] != K.CRATE && !ice[j])
                                        {
                                            k[i] = k[j]; s[i] = s[j]; k[j] = K.EMPTY; s[j] = K.NONE; moved = true;
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    for (int c = 0; c < w; c++)
                    {
                        int i = (h - 1) * w + c;
                        if (K.IsItem(k[i])) { collected[k[i] - K.FISH]++; k[i] = K.EMPTY; s[i] = K.NONE; moved = true; }
                    }
                    if (!moved) break;
                }
                bool spawned = false;
                for (int c = 0; c < w; c++)
                    if (k[c] == K.EMPTY) { k[c] = spawner.Next(c, this); s[c] = K.NONE; spawned = true; }
                if (!spawned) break;
            }
        }

        void Resolve(HashSet<int> firstClear, int p0, int p1)
        {
            int casc = 0;
            while (true)
            {
                var spawn = new Dictionary<int, int[]>();
                var matched = new HashSet<int>();
                HashSet<int> clear;
                if (firstClear != null) { clear = new HashSet<int>(firstClear); firstClear = null; }
                else
                {
                    var groups = casc == 0 ? FindGroups(p0, p1) : FindGroups(-1, -1);
                    if (groups.Count == 0 || casc >= 60) break;
                    clear = new HashSet<int>();
                    foreach (var g in groups)
                    {
                        foreach (int x in g.cells) clear.Add(x);
                        if (g.specKind != -99) spawn[g.pos] = new[] { g.specKind, g.specSp };
                    }
                    matched = new HashSet<int>(clear);
                }
                foreach (int p in matched)
                    foreach (int q in Neighbors4(p)) if (k[q] == K.CRATE) clear.Add(q);
                int act = Expand(clear);
                var clearedList = new List<int>(clear);
                ApplyClear(clear, spawn, casc, act);
                Step st = null;
                if (record)
                {
                    st = new Step { cleared = clearedList.ToArray(), madeSpecial = new List<int>(spawn.Keys).ToArray(),
                                    kClear = (int[])k.Clone(), sClear = (int[])s.Clone() };
                }
                Fill();
                if (st != null) { st.scoreAfter = score; st.kFill = (int[])k.Clone(); st.sFill = (int[])s.Clone(); steps.Add(st); }
                casc++;
            }
            lastCascades = casc;
        }

        public bool Reshuffle()
        {
            var idx = new List<int>();
            for (int i = 0; i < w * h; i++) if (K.IsCat(k[i]) && s[i] == K.NONE && !ice[i]) idx.Add(i);
            for (int t = 0; t < 100; t++)
            {
                var vals = new List<int>();
                foreach (int i in idx) vals.Add(k[i]);
                for (int i = vals.Count - 1; i > 0; i--) { int j = spawner.Rand(i + 1); int tmp = vals[i]; vals[i] = vals[j]; vals[j] = tmp; }
                for (int n = 0; n < idx.Count; n++) k[idx[n]] = vals[n];
                if (FindGroups(-1, -1).Count == 0 && ValidMoves().Count > 0) return true;
            }
            return false;
        }

        public List<int[]> ValidMoves()
        {
            var res = new List<int[]>();
            for (int r = 0; r < h; r++)
                for (int c = 0; c < w; c++)
                {
                    int i = r * w + c;
                    for (int d = 0; d < 2; d++)
                    {
                        int j = d == 0 ? (c < w - 1 ? i + 1 : -1) : (r < h - 1 ? i + w : -1);
                        if (j < 0 || !Swappable(i) || !Swappable(j)) continue;
                        if (MoveOk(i, j)) res.Add(new[] { i, j });
                    }
                }
            return res;
        }

        bool MoveOk(int a, int b)
        {
            int ka = k[a], kb = k[b];
            if (ka == K.MEGA || kb == K.MEGA) return true;
            if (ka == K.LASER || kb == K.LASER) return !K.IsItem(ka == K.LASER ? kb : ka);
            if (IsSpecial(a) && IsSpecial(b) && !K.IsItem(ka) && !K.IsItem(kb)) return true;
            return MatchAfterSwap(a, b);
        }

        public bool CanMove(int a, int b)
        {
            if (a < 0 || b < 0 || a >= w * h || b >= w * h) return false;
            int ra = a / w, ca = a % w, rb = b / w, cb = b % w;
            if (Math.Abs(ra - rb) + Math.Abs(ca - cb) != 1) return false;
            if (movesLeft <= 0 || !Swappable(a) || !Swappable(b)) return false;
            return MoveOk(a, b);
        }

        // End-of-level bonus: every leftover move turns a random plain cat into a line/area special.
        public List<int> PrepareBonus()
        {
            var cand = new List<int>();
            for (int i = 0; i < w * h; i++) if (K.IsCat(k[i]) && s[i] == K.NONE && !ice[i]) cand.Add(i);
            for (int i = cand.Count - 1; i > 0; i--) { int j = spawner.Rand(i + 1); int t = cand[i]; cand[i] = cand[j]; cand[j] = t; }
            int n = Math.Min(movesLeft, cand.Count);
            var res = new List<int>();
            for (int q = 0; q < n; q++) { s[cand[q]] = 1 + spawner.Rand(3); res.Add(cand[q]); }
            movesLeft = 0;
            return res;
        }

        public void Detonate(List<int> cells)
        {
            steps.Clear();
            Resolve(new HashSet<int>(cells), -1, -1);
        }

        public bool CanHammer(int i) { return i >= 0 && i < w * h && k[i] != K.EMPTY && !K.IsItem(k[i]); }

        // Booster: smash one tile (specials chain, crates and ice break). Costs no move.
        public bool Hammer(int i)
        {
            steps.Clear();
            if (!CanHammer(i)) return false;
            Resolve(new HashSet<int> { i }, -1, -1);
            int guard = 0;
            while (!noReshuffle && ValidMoves().Count == 0 && guard < 50) { Reshuffle(); guard++; }
            return true;
        }

        public bool GoalsMet()
        {
            if (score < lv.scoreGoal) return false;
            if (collected[0] < lv.fish || collected[1] < lv.yarn || collected[2] < lv.treat) return false;
            if (lv.iceGoal && iceLeft > 0) return false;
            if (lv.crateGoal && cratesLeft > 0) return false;
            return true;
        }

        public string Status() { return GoalsMet() ? "won" : (movesLeft <= 0 ? "lost" : "playing"); }

        public bool TryMove(int a, int b)
        {
            steps.Clear();
            if (!CanMove(a, b)) return false;
            int t = k[a]; k[a] = k[b]; k[b] = t;
            t = s[a]; s[a] = s[b]; s[b] = t;
            movesLeft--;
            var combo = ComboClear(a, b);
            Resolve(combo, a, b);
            int guard = 0;
            while (!noReshuffle && ValidMoves().Count == 0 && guard < 50) { Reshuffle(); guard++; }
            return true;
        }
    }
}