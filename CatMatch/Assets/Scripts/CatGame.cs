using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CatMatch
{
    // Self-bootstrapping: no scene wiring needed. Press Play in any scene.
    public class CatGame : MonoBehaviour
    {
        class TileView { public GameObject go; public SpriteRenderer sr; public int k, s; }
        class Mv { public Transform t; public Vector3 a, b; public SpriteRenderer sr; public bool fadeIn; }

        static bool booted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { booted = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (booted) return;
            booted = true;
            new GameObject("CatMatch").AddComponent<CatGame>();
        }

        const float Fit = 0.94f;
        static readonly Color IceCol = new Color(0.30f, 0.58f, 1f, 0.82f);   // deeper, easier to see
        const float Star2 = 1.2f, Star3 = 1.45f;                              // score-level star thresholds (x goal)

        LevelDef[] levels;
        Board board;
        int levelIdx, unlocked = 1, sel = -1, lastStars;
        string state = "title";
        string testResult = "";
        bool busy;
        TileView[] views;
        GameObject[] iceViews;
        Transform root;
        Camera cam;
        float camSize, boardY;
        int lastW, lastH;
        readonly Dictionary<string, Sprite> spr = new Dictionary<string, Sprite>();
        readonly Dictionary<string, Texture2D> tex = new Dictionary<string, Texture2D>();
        Sprite white;
        Texture2D whiteTex;

        // economy
        int coins, lastReward;
        readonly int[] inv = new int[3];                       // +5 moves, hammer, shuffle
        static readonly int[] Price = { 30, 20, 25 };
        static readonly string[] BName = { "+5 Moves", "Hammer", "Shuffle" };
        static readonly string[] BDesc = { "Adds 5 moves to the level", "Smash any tile (crates, ice too)", "Reshuffle the whole board" };
        float dispScore; int shownTarget;
        bool hammerMode, bonusOn, newBest;
        int bonusLeft, bestScore;
        string storeBack = "menu";

        void SaveEco()
        {
            PlayerPrefs.SetInt("cm_coins", coins);
            for (int i = 0; i < 3; i++) PlayerPrefs.SetInt("cm_inv" + i, inv[i]);
            PlayerPrefs.Save();
        }

        bool CanGet(int t) { return inv[t] > 0 || coins >= Price[t]; }

        bool Acquire(int t)
        {
            if (inv[t] > 0) { inv[t]--; SaveEco(); return true; }
            if (coins >= Price[t]) { coins -= Price[t]; SaveEco(); return true; }
            return false;
        }

        void Refund(int t) { inv[t]++; SaveEco(); }

        // swipe input
        bool pressing; int pressCell = -1; Vector2 pressPos;

        // ---------- setup ----------
        void Awake()
        {
            var ta = Resources.Load<TextAsset>("levels_unity");
            levels = JsonUtility.FromJson<LevelPackJson>(ta.text).levels;
            coins = PlayerPrefs.GetInt("cm_coins", 50);
            for (int i = 0; i < 3; i++) inv[i] = PlayerPrefs.GetInt("cm_inv" + i, 0);
            unlocked = Mathf.Clamp(PlayerPrefs.GetInt("cm_unlocked", 1), 1, levels.Length);
            whiteTex = new Texture2D(1, 1); whiteTex.SetPixel(0, 0, Color.white); whiteTex.Apply();
            white = Sprite.Create(whiteTex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            cam = Camera.main;
            if (cam == null) { var g = new GameObject("Main Camera"); cam = g.AddComponent<Camera>(); g.tag = "MainCamera"; }
            cam.orthographic = true;
            cam.backgroundColor = new Color32(0x2b, 0x23, 0x40, 255);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.transform.position = new Vector3(0, 0, -10);
            CatSfx.Init(gameObject);
            int p, t;
            testResult = CatTests.Run(out p, out t);
        }

        Sprite S(string n)
        {
            Sprite s;
            if (spr.TryGetValue(n, out s)) return s;
            var t = Resources.Load<Texture2D>("Sprites/" + n);
            t.filterMode = FilterMode.Bilinear;
            s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), t.width);
            spr[n] = s; tex[n] = t;
            return s;
        }

        static string SpriteName(int k, int s)
        {
            if (k == K.LASER) return "laser";
            if (k == K.MEGA) return "mega";
            if (k == K.CRATE) return "crate";
            if (k == K.FISH) return "fish";
            if (k == K.YARN) return "yarn";
            if (k == K.TREAT) return "treat";
            if (s == K.ROW) return "row" + k;
            if (s == K.COL) return "col" + k;
            if (s == K.AREA) return "bomb" + k;
            return "cat" + k;
        }

        // ---------- layout ----------
        void Layout()
        {
            lastW = Screen.width; lastH = Screen.height;
            float aspect = (float)Screen.width / Screen.height;
            camSize = Mathf.Max(5.6f, 4.5f / aspect);
            cam.orthographicSize = camSize;
            boardY = -0.2f * camSize;
        }

        Vector3 P(int i)
        {
            int w = board.w, h = board.h;
            return new Vector3((i % w) - (w - 1) / 2f, (h - 1) / 2f - (i / w) + boardY, 0f);
        }

        SpriteRenderer MakeSr(string name, Sprite sp, Vector3 pos, float scale, int order, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp; sr.sortingOrder = order; sr.color = col;
            return sr;
        }

        TileView MakeView(int i, int k, int s, Vector3 pos, float scale)
        {
            var sr = MakeSr("t" + i, S(SpriteName(k, s)), pos, scale, 2, Color.white);
            return new TileView { go = sr.gameObject, sr = sr, k = k, s = s };
        }

        void StartLevel(int idx)
        {
            levelIdx = idx;
            if (hammerMode) { hammerMode = false; Refund(1); }
            if (root != null) Destroy(root.gameObject);
            root = new GameObject("Board").transform;
            Layout();
            board = Board.NewGame(levels[idx], Environment.TickCount);
            dispScore = 0f; shownTarget = 0;
            int w = board.w, h = board.h;
            MakeSr("plate", white, new Vector3(0, boardY, 0), 1f, 0, new Color32(0x3a, 0x2f, 0x55, 255)).transform.localScale = new Vector3(w + 0.3f, h + 0.3f, 1f);
            for (int i = 0; i < w * h; i++)
            {
                bool alt = ((i / w) + (i % w)) % 2 == 0;
                MakeSr("c" + i, white, P(i), 0.96f, 1, alt ? new Color32(0x4a, 0x3d, 0x6b, 255) : new Color32(0x43, 0x37, 0x62, 255));
            }
            views = new TileView[w * h];
            iceViews = new GameObject[w * h];
            for (int i = 0; i < w * h; i++)
            {
                if (board.k[i] != K.EMPTY) views[i] = MakeView(i, board.k[i], board.s[i], P(i), Fit);
                if (board.ice[i])
                    iceViews[i] = MakeSr("ice" + i, S("ice"), P(i), Fit, 3, IceCol).gameObject;
            }
            sel = -1; busy = false; state = "play";
        }

        // ---------- input ----------
        static bool Ptr(out Vector2 pos, out bool down, out bool up)
        {
            pos = default; down = false; up = false; bool held = false;
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current;
            if (m != null) { pos = m.position.ReadValue(); down = m.leftButton.wasPressedThisFrame; up = m.leftButton.wasReleasedThisFrame; held = m.leftButton.isPressed; }
            var t = Touchscreen.current;
            if (t != null && (t.primaryTouch.press.isPressed || t.primaryTouch.press.wasReleasedThisFrame))
            {
                pos = t.primaryTouch.position.ReadValue();
                down = t.primaryTouch.press.wasPressedThisFrame; up = t.primaryTouch.press.wasReleasedThisFrame; held = t.primaryTouch.press.isPressed;
            }
#else
            pos = Input.mousePosition; down = Input.GetMouseButtonDown(0); up = Input.GetMouseButtonUp(0); held = Input.GetMouseButton(0);
#endif
            return held;
        }

        int CellAt(Vector2 screen)
        {
            Vector3 wp = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 10f));
            int w = board.w, h = board.h;
            int c = Mathf.FloorToInt(wp.x + w / 2f);
            int r = Mathf.FloorToInt((boardY + h / 2f) - wp.y);
            if (c < 0 || c >= w || r < 0 || r >= h) return -1;
            return r * w + c;
        }

        void Update()
        {
            if (cam == null) return;
            if (root != null) root.gameObject.SetActive(state == "play");
            if (board != null)
            {
                dispScore = Mathf.Abs(shownTarget - dispScore) < 1f ? shownTarget : Mathf.Lerp(dispScore, shownTarget, Mathf.Min(1f, Time.deltaTime * 7f));
            }
            if (Screen.width != lastW || Screen.height != lastH) { Layout(); if (state == "play") StartRelayout(); }
            if (state != "play" || busy || board == null) return;
            Vector2 pos; bool down, up;
            bool held = Ptr(out pos, out down, out up);
            if (hammerMode)
            {
                if (down && pos.y < Screen.height * 0.8f)
                {
                    int hc = CellAt(pos);
                    if (hc >= 0 && board.CanHammer(hc)) { hammerMode = false; StartCoroutine(PlayHammer(hc)); }
                }
                return;
            }
            if (down && pos.y < Screen.height * 0.8f)   // below the HUD strip
            {
                pressing = true; pressPos = pos; pressCell = CellAt(pos);
            }
            if (pressing && held && pressCell >= 0)
            {
                Vector2 d = pos - pressPos;
                float thr = Screen.height * 0.035f;
                if (d.magnitude > thr)
                {
                    int w = board.w, to;
                    if (Mathf.Abs(d.x) > Mathf.Abs(d.y)) to = pressCell + (d.x > 0 ? 1 : -1);
                    else to = pressCell + (d.y > 0 ? -w : w);   // screen y grows upward, rows grow downward
                    bool wrap = Mathf.Abs(d.x) > Mathf.Abs(d.y) && (to / w != pressCell / w);
                    int from = pressCell; pressing = false; pressCell = -1;
                    if (!wrap && to >= 0 && to < board.w * board.h) { Select(-1); StartCoroutine(PlayMove(from, to)); }
                    return;
                }
            }
            if (pressing && up)
            {
                pressing = false;
                int c = CellAt(pos);
                if (c >= 0 && c == pressCell)
                {
                    if (sel < 0) Select(c);
                    else if (sel == c) Select(-1);
                    else if (Adjacent(sel, c)) { int from = sel; Select(-1); StartCoroutine(PlayMove(from, c)); }
                    else Select(c);
                }
                pressCell = -1;
            }
        }

        static bool ScoreOnly(LevelDef l) { return l.scoreGoal > 0 && !l.iceGoal && !l.crateGoal && l.fish + l.yarn + l.treat == 0; }

        // Score levels play until the moves run out (so you can earn stars above the goal).
        string Result()
        {
            var l = board.lv;
            if (ScoreOnly(l)) return board.movesLeft > 0 ? "playing" : (board.score >= l.scoreGoal ? "won" : "lost");
            return board.Status();
        }

        int Stars()
        {
            var l = board.lv;
            if (ScoreOnly(l))
                return board.score >= l.scoreGoal * Star3 ? 3 : (board.score >= l.scoreGoal * Star2 ? 2 : 1);
            float f = (float)board.movesLeft / l.moves;
            return f >= 0.35f ? 3 : (f >= 0.15f ? 2 : 1);
        }

        bool Adjacent(int a, int b)
        {
            int w = board.w;
            return Mathf.Abs(a / w - b / w) + Mathf.Abs(a % w - b % w) == 1;
        }

        void Select(int c)
        {
            if (sel >= 0 && views[sel] != null) views[sel].go.transform.localScale = new Vector3(Fit, Fit, 1f);
            sel = c;
            if (sel >= 0 && views[sel] != null) views[sel].go.transform.localScale = new Vector3(Fit * 1.12f, Fit * 1.12f, 1f);
        }

        void StartRelayout()
        {
            // keep game state, just rebuild visuals at the new scale
            if (busy) return;
            var b = board; int idx = levelIdx;
            if (root != null) Destroy(root.gameObject);
            root = new GameObject("Board").transform;
            int w = b.w, h = b.h;
            MakeSr("plate", white, new Vector3(0, boardY, 0), 1f, 0, new Color32(0x3a, 0x2f, 0x55, 255)).transform.localScale = new Vector3(w + 0.3f, h + 0.3f, 1f);
            for (int i = 0; i < w * h; i++)
            {
                bool alt = ((i / w) + (i % w)) % 2 == 0;
                MakeSr("c" + i, white, P(i), 0.96f, 1, alt ? new Color32(0x4a, 0x3d, 0x6b, 255) : new Color32(0x43, 0x37, 0x62, 255));
            }
            views = new TileView[w * h]; iceViews = new GameObject[w * h];
            Sync();
            levelIdx = idx; sel = -1;
        }

        // ---------- animation ----------
        IEnumerator Tween(float dur, Action<float> f)
        {
            float t = 0f;
            while (t < dur) { t += Time.deltaTime; f(Mathf.Clamp01(t / dur)); yield return null; }
            f(1f);
        }

        static float Ease(float t) { float u = 1f - t; return 1f - u * u * u; }

        IEnumerator PlayMove(int a, int b)
        {
            if (a >= 0 && b >= 0 && (!board.Swappable(a) || !board.Swappable(b)))
            {
                CatSfx.Play("bad");
                if (!board.Swappable(a)) StartCoroutine(Shake(a));
                if (!board.Swappable(b)) StartCoroutine(Shake(b));
                yield break;
            }
            busy = true;
            bool legal = board.CanMove(a, b);
            CatSfx.Play(legal ? "swap" : "bad");
            yield return SwapAnim(a, b);
            if (!legal) { yield return SwapAnim(a, b); busy = false; yield break; }
            var tmp = views[a]; views[a] = views[b]; views[b] = tmp;
            board.record = true;
            board.TryMove(a, b);
            board.record = false;
            int stepNo = 0;
            foreach (var st in board.steps) yield return PlayStep(st, stepNo++);
            Sync();
            busy = false;
            string status = Result();
            if (status != "playing") yield return Finish(status == "won");
        }

        IEnumerator PlayHammer(int c)
        {
            busy = true;
            CatSfx.Play("boom");
            board.record = true;
            board.Hammer(c);
            board.record = false;
            int stepNo = 0;
            foreach (var st in board.steps) yield return PlayStep(st, stepNo++);
            Sync();
            busy = false;
            string status = Result();
            if (status != "playing") yield return Finish(status == "won");
        }

        void UseMoves()
        {
            if (busy || state != "play") return;
            if (!Acquire(0)) { storeBack = "play"; state = "store"; return; }
            board.movesLeft += 5; CatSfx.Play("special");
        }

        void UseHammer()
        {
            if (busy || state != "play") return;
            if (hammerMode) { hammerMode = false; Refund(1); return; }
            if (!Acquire(1)) { storeBack = "play"; state = "store"; return; }
            hammerMode = true; Select(-1);
        }

        void UseShuffle()
        {
            if (busy || state != "play") return;
            if (!Acquire(2)) { storeBack = "play"; state = "store"; return; }
            if (!board.Reshuffle()) { Refund(2); return; }
            Sync(); CatSfx.Play("special");
            StartCoroutine(PopAll());
        }

        IEnumerator PopAll()
        {
            busy = true;
            yield return Tween(0.22f, t =>
            {
                float sc = Fit * (0.55f + 0.45f * Ease(t));
                foreach (var v in views) if (v != null && v.go != null) v.go.transform.localScale = Vector3.one * sc;
            });
            busy = false;
        }

        IEnumerator Shake(int i)
        {
            var v = views[i];
            if (v == null) yield break;
            var ice = iceViews[i];
            Vector3 p = P(i);
            yield return Tween(0.25f, t =>
            {
                Vector3 o = new Vector3(Mathf.Sin(t * 40f) * 0.07f * (1f - t), 0f, 0f);
                if (v.go != null) v.go.transform.position = p + o;
                if (ice != null) ice.transform.position = p + o;
            });
            if (v.go != null) v.go.transform.position = P(i);
            if (ice != null) ice.transform.position = P(i);
        }

        IEnumerator SwapAnim(int a, int b)
        {
            var va = views[a]; var vb = views[b];
            Vector3 pa = va != null ? va.go.transform.position : P(a);
            Vector3 pb = vb != null ? vb.go.transform.position : P(b);
            yield return Tween(0.12f, t =>
            {
                float e = Ease(t);
                if (va != null) va.go.transform.position = Vector3.Lerp(pa, pb, e);
                if (vb != null) vb.go.transform.position = Vector3.Lerp(pb, pa, e);
            });
        }

        IEnumerator PlayStep(Step st, int stepNo)
        {
            shownTarget = st.scoreAfter;
            if (st.cleared.Length >= 9) CatSfx.Play("boom");
            else CatSfx.Play("pop", 1f + 0.1f * stepNo);
            if (st.madeSpecial.Length > 0) CatSfx.Play("special");
            // 1) clear (+ new specials pop in)
            var gone = new List<TileView>(); var goneIce = new List<GameObject>(); var pops = new List<TileView>();
            foreach (int i in st.cleared)
            {
                if (views[i] != null) { Burst(P(i)); gone.Add(views[i]); views[i] = null; }
                if (iceViews[i] != null && !board.ice[i]) { goneIce.Add(iceViews[i]); iceViews[i] = null; }
            }
            foreach (int i in st.madeSpecial)
                pops.Add(views[i] = MakeView(i, st.kClear[i], st.sClear[i], P(i), 0f));
            yield return Tween(0.16f, t =>
            {
                foreach (var v in gone) if (v.go != null) v.go.transform.localScale = Vector3.one * Fit * (1f - t);
                foreach (var g in goneIce) if (g != null) g.GetComponent<SpriteRenderer>().color = new Color(IceCol.r, IceCol.g, IceCol.b, IceCol.a * (1f - t));
                foreach (var v in pops) v.go.transform.localScale = Vector3.one * Fit * Ease(t);
            });
            foreach (var v in gone) Destroy(v.go);
            foreach (var g in goneIce) Destroy(g);

            // 2) gravity + refill: reuse tiles by column order, new ones fall in from above
            int w = board.w, h = board.h;
            var mvs = new List<Mv>(); var leftovers = new List<TileView>();
            for (int c = 0; c < w; c++)
            {
                var existing = new List<TileView>();
                for (int r = h - 1; r >= 0; r--)
                {
                    int i = r * w + c;
                    if (views[i] != null && views[i].k != K.CRATE) { existing.Add(views[i]); views[i] = null; }
                }
                int ptr = 0, fresh = 0;
                for (int r = h - 1; r >= 0; r--)
                {
                    int i = r * w + c;
                    int dk = st.kFill[i], ds = st.sFill[i];
                    if (dk == K.EMPTY || dk == K.CRATE) continue;
                    int found = -1;
                    for (int q = ptr; q < existing.Count; q++)
                        if (existing[q].k == dk && existing[q].s == ds) { found = q; break; }
                    if (found >= 0)
                    {
                        for (int q = ptr; q < found; q++) leftovers.Add(existing[q]);
                        var v = existing[found]; ptr = found + 1;
                        views[i] = v;
                        mvs.Add(new Mv { t = v.go.transform, a = v.go.transform.position, b = P(i) });
                    }
                    else
                    {
                        Vector3 start = new Vector3(P(c).x, ((h - 1) / 2f + boardY) + 1.0f + fresh, 0f);
                        var v = MakeView(i, dk, ds, start, Fit);
                        v.sr.color = new Color(1, 1, 1, 0);
                        views[i] = v; fresh++;
                        mvs.Add(new Mv { t = v.go.transform, a = start, b = P(i), sr = v.sr, fadeIn = true });
                    }
                }
                for (int q = ptr; q < existing.Count; q++) leftovers.Add(existing[q]);
            }
            foreach (var v in leftovers) Destroy(v.go);
            yield return Tween(0.3f, t =>
            {
                float e = Ease(t);
                foreach (var m in mvs)
                {
                    if (m.t == null) continue;
                    m.t.position = Vector3.Lerp(m.a, m.b, e);
                    if (m.fadeIn) m.sr.color = new Color(1, 1, 1, Mathf.Min(1f, t * 3f));
                }
            });
        }

        // Make views equal the board exactly (also handles reshuffles).
        void Sync()
        {
            shownTarget = board.score;
            int n = board.w * board.h;
            for (int i = 0; i < n; i++)
            {
                int k = board.k[i], s = board.s[i];
                var v = views[i];
                if (k == K.EMPTY) { if (v != null) { Destroy(v.go); views[i] = null; } }
                else if (v == null || v.k != k || v.s != s)
                {
                    if (v != null) Destroy(v.go);
                    views[i] = MakeView(i, k, s, P(i), Fit);
                }
                else { v.go.transform.position = P(i); v.go.transform.localScale = Vector3.one * Fit; v.sr.color = Color.white; }
                if (board.ice[i] && iceViews[i] == null)
                    iceViews[i] = MakeSr("ice" + i, S("ice"), P(i), Fit, 3, IceCol).gameObject;
                else if (!board.ice[i] && iceViews[i] != null) { Destroy(iceViews[i]); iceViews[i] = null; }
            }
        }

        void Burst(Vector3 pos)
        {
            for (int i = 0; i < 4; i++)
            {
                var sr = MakeSr("p", white, pos, 0.12f, 5, new Color(1f, 0.95f, 0.7f, 1f));
                StartCoroutine(Particle(sr, new Vector3(UnityEngine.Random.Range(-1.5f, 1.5f), UnityEngine.Random.Range(0.5f, 2.5f), 0)));
            }
        }

        IEnumerator Particle(SpriteRenderer sr, Vector3 v)
        {
            float t = 0f, life = 0.35f;
            while (t < life && sr != null)
            {
                t += Time.deltaTime;
                v.y -= 6f * Time.deltaTime;
                sr.transform.position += v * Time.deltaTime;
                sr.color = new Color(1f, 0.95f, 0.7f, 1f - t / life);
                yield return null;
            }
            if (sr != null) Destroy(sr.gameObject);
        }

        IEnumerator Finish(bool won)
        {
            busy = true;
            yield return new WaitForSeconds(0.45f);
            if (won)
            {
                lastStars = Stars();                       // stars count the leftover moves, before they are spent
                if (board.movesLeft > 0) yield return Bonus();
                if (levelIdx + 2 > unlocked) { unlocked = Mathf.Min(levels.Length, levelIdx + 2); PlayerPrefs.SetInt("cm_unlocked", unlocked); PlayerPrefs.Save(); }
                int best = PlayerPrefs.GetInt("cm_stars_" + levelIdx, 0);
                lastReward = best == 0 ? 15 + 10 * lastStars : 5;   // first clear pays well, replays pay a little
                coins += lastReward; SaveEco();
                if (lastStars > best) PlayerPrefs.SetInt("cm_stars_" + levelIdx, lastStars);
                int prevBest = PlayerPrefs.GetInt("cm_best_" + levelIdx, 0);
                newBest = board.score > prevBest;
                bestScore = Mathf.Max(prevBest, board.score);
                if (newBest) PlayerPrefs.SetInt("cm_best_" + levelIdx, board.score);
                PlayerPrefs.Save();
            }
            state = won ? "won" : "lost";
            CatSfx.Play(won ? "win" : "lose");
            busy = false;
        }

        IEnumerator Bonus()
        {
            bonusOn = true; bonusLeft = board.movesLeft;
            var cells = board.PrepareBonus();
            float gap = Mathf.Min(0.12f, 1.6f / Mathf.Max(1, cells.Count));
            for (int q = 0; q < cells.Count; q++)
            {
                int i = cells[q];
                if (views[i] != null) Destroy(views[i].go);
                var v = MakeView(i, board.k[i], board.s[i], P(i), 0f);
                views[i] = v;
                CatSfx.Play("pop", 1f + 0.04f * q);
                StartCoroutine(PopIn(v));
                yield return new WaitForSeconds(gap);
            }
            yield return new WaitForSeconds(0.35f);
            board.record = true;
            board.Detonate(cells);
            board.record = false;
            int stepNo = 0;
            foreach (var st in board.steps) yield return PlayStep(st, stepNo++);
            Sync();
            bonusOn = false;
        }

        IEnumerator PopIn(TileView v)
        {
            yield return Tween(0.15f, t => { if (v.go != null) v.go.transform.localScale = Vector3.one * Fit * Ease(t); });
        }

        // ---------- UI ----------
        GUIStyle sLabel, sBtn, sBig;
        void Styles()
        {
            int fs = Mathf.Max(14, Mathf.RoundToInt(Mathf.Min(Screen.height / 38f, Screen.width / 20f)));
            if (sLabel == null) { sLabel = new GUIStyle(GUI.skin.label); sBtn = new GUIStyle(GUI.skin.button); sBig = new GUIStyle(GUI.skin.label); }
            sLabel.fontSize = fs; sLabel.normal.textColor = Color.white; sLabel.alignment = TextAnchor.MiddleLeft;
            sBtn.fontSize = fs; sBtn.fontStyle = FontStyle.Bold;
            sBig.fontSize = fs * 2; sBig.fontStyle = FontStyle.Bold; sBig.normal.textColor = Color.white; sBig.alignment = TextAnchor.MiddleCenter;
        }

        void Dim(float a)
        {
            var c = GUI.color; GUI.color = new Color(0, 0, 0, a);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), whiteTex);
            GUI.color = c;
        }

        void Icon(string n, Rect r) { S(n); GUI.DrawTexture(r, tex[n], ScaleMode.ScaleToFit); }

        void OnGUI()
        {
            if (levels == null) return;
            Styles();
            float W = Screen.width, H = Screen.height, u = Mathf.Min(H / 38f, W / 20f);   // phone-safe unit
            if (state == "title")
            {
                Dim(0.35f);
                GUI.Label(new Rect(0, H * 0.18f, W, u * 4), "Cat Match", sBig);
                Icon("cat0", new Rect(W / 2 - u * 3, H * 0.3f, u * 6, u * 6));
                if (GUI.Button(new Rect(W / 2 - u * 5, H * 0.52f, u * 10, u * 3), "Play", sBtn)) state = "menu";
                if (GUI.Button(new Rect(W / 2 - u * 5, H * 0.52f + u * 3.5f, u * 10, u * 3), CatSfx.On ? "Sound: On" : "Sound: Off", sBtn)) CatSfx.Toggle();
                if (GUI.Button(new Rect(W / 2 - u * 5, H * 0.52f + u * 7f, u * 10, u * 3), "Store", sBtn)) { storeBack = "title"; state = "store"; }
                GUI.Label(new Rect(u, H - u * 2.5f, W - u * 2, u * 2), testResult, sLabel);
                return;
            }
            if (state == "menu")
            {
                Dim(0.55f);
                GUI.Label(new Rect(0, u, W, u * 3), "Choose a level", sBig);
                int cols = 5, n = levels.Length;
                float cell = Mathf.Min((W - u * 2) / cols, (H - u * 8) / ((n + cols - 1) / cols));
                float x0 = (W - cell * cols) / 2f, y0 = u * 5;
                if (GUI.Button(new Rect(u, u, u * 7, u * 2.2f), CatSfx.On ? "Sound: On" : "Sound: Off", sBtn)) CatSfx.Toggle();
                if (GUI.Button(new Rect(W / 2 - u * 3.5f, u, u * 7, u * 2.2f), "Store", sBtn)) { storeBack = "menu"; state = "store"; }
                if (board != null && !busy && Result() == "playing" && GUI.Button(new Rect(W - u * 8, u, u * 7, u * 2.2f), "Resume", sBtn)) state = "play";
                for (int i = 0; i < n; i++)
                {
                    var r = new Rect(x0 + (i % cols) * cell + 3, y0 + (i / cols) * cell + 3, cell - 6, cell - 6);
                    bool open = i < unlocked;
                    int stars = PlayerPrefs.GetInt("cm_stars_" + i, 0);
                    GUI.enabled = open;
                    string label = open ? (i + 1) + (stars > 0 ? "\n" + new string('*', stars) : "") : "?";
                    if (GUI.Button(r, label, sBtn)) StartLevel(i);
                    GUI.enabled = true;
                }
                return;
            }
            if (state == "store")
            {
                Dim(0.6f);
                GUI.Label(new Rect(0, u, W, u * 3), "Store", sBig);
                GUI.Label(new Rect(0, u * 4.2f, W, u * 2), "Coins: " + coins, CenterStyle());
                for (int t = 0; t < 3; t++)
                {
                    float ry = u * 8 + t * u * 6.5f;
                    var pc1 = GUI.color; GUI.color = new Color(0.17f, 0.14f, 0.27f, 1f);
                    float pw = Mathf.Min(u * 28f, W - u), px = W / 2 - pw / 2;
                    GUI.DrawTexture(new Rect(px, ry, pw, u * 5.5f), whiteTex);
                    GUI.color = pc1;
                    GUI.Label(new Rect(px + u * 0.5f, ry + u * 0.3f, pw - u * 8.5f, u * 2.2f), BName[t] + " (x" + inv[t] + ")", sLabel);
                    GUI.Label(new Rect(px + u * 0.5f, ry + u * 2.6f, pw - u * 8.5f, u * 2.2f), BDesc[t], new GUIStyle(sLabel) { fontSize = Mathf.RoundToInt(sLabel.fontSize * 0.7f), wordWrap = true });
                    GUI.enabled = coins >= Price[t];
                    if (GUI.Button(new Rect(px + pw - u * 7.5f, ry + u * 1.2f, u * 7f, u * 3f), "Buy " + Price[t] + "c", sBtn)) { coins -= Price[t]; inv[t]++; SaveEco(); CatSfx.Play("pop"); }
                    GUI.enabled = true;
                }
                if (GUI.Button(new Rect(W / 2 - u * 4, u * 8 + 3 * u * 6.5f + u, u * 8, u * 3), "Back", sBtn)) state = storeBack;
                return;
            }
            if (board == null) return;
            // HUD
            var lv = board.lv;
            GUI.Label(new Rect(u, u * 0.5f, W * 0.3f, u * 2), "Level " + lv.id, sLabel);
            GUI.Label(new Rect(W * 0.3f, u * 0.5f, W * 0.4f, u * 2), "Moves: " + board.movesLeft, CenterStyle());
            GUI.enabled = !busy;
            bool menuClicked = GUI.Button(new Rect(W - u * 6, u * 0.5f, u * 5, u * 2.2f), "Menu", sBtn);
            GUI.enabled = true;
            if (menuClicked) { state = "menu"; return; }
            float gx = u, gy = u * 3.4f, iw = u * 2.2f;
            if (state == "play")
            {
                GUI.Label(new Rect(W - u * 9, gy, u * 8, iw), "Coins: " + coins, new GUIStyle(sLabel) { alignment = TextAnchor.MiddleRight });
                bool wide = W > H * 1.1f;
                for (int t = 0; t < 3; t++)
                {
                    Rect br = wide ? new Rect(u, H * 0.32f + t * u * 4.2f, u * 9, u * 3.6f)
                                   : new Rect(u * 0.6f + t * ((W - u * 1.2f - u * 1.2f) / 3f + u * 0.6f), H - u * 4.8f, (W - u * 1.2f - u * 1.2f) / 3f, u * 3.6f);
                    string lab = (t == 1 && hammerMode) ? "Cancel" : BName[t] + "\n" + (inv[t] > 0 ? "x" + inv[t] : Price[t] + "c");
                    GUI.enabled = !busy;
                    if (GUI.Button(br, lab, sBtn)) { if (t == 0) UseMoves(); else if (t == 1) UseHammer(); else UseShuffle(); }
                    GUI.enabled = true;
                }
                if (hammerMode) GUI.Label(new Rect(0, H * 0.18f, W, u * 2), "Tap a tile to smash it", CenterStyle());
            }
            if (lv.scoreGoal > 0) { GUI.Label(new Rect(gx, gy, u * 12, iw), "Score " + Mathf.RoundToInt(dispScore) + " / " + lv.scoreGoal, sLabel); gx += u * 12; }
            if (lv.iceGoal) { Icon("ice", new Rect(gx, gy, iw, iw)); GUI.Label(new Rect(gx + iw, gy, u * 3, iw), "x" + board.iceLeft, sLabel); gx += iw + u * 3.5f; }
            if (lv.crateGoal) { Icon("crate", new Rect(gx, gy, iw, iw)); GUI.Label(new Rect(gx + iw, gy, u * 3, iw), "x" + board.cratesLeft, sLabel); gx += iw + u * 3.5f; }
            string[] names = { "fish", "yarn", "treat" }; int[] need = { lv.fish, lv.yarn, lv.treat };
            for (int i = 0; i < 3; i++)
                if (need[i] > 0)
                {
                    Icon(names[i], new Rect(gx, gy, iw, iw));
                    GUI.Label(new Rect(gx + iw, gy, u * 4, iw), Mathf.Min(board.collected[i], need[i]) + "/" + need[i], sLabel);
                    gx += iw + u * 4f;
                }
            {
                float by0 = u * 6.2f;
                if (ScoreOnly(lv))
                {
                    float bx = u * 2f, bw0 = W - u * 4f, bh = u * 0.9f;
                    float max = lv.scoreGoal * Star3;
                    var pc0 = GUI.color;
                    GUI.color = new Color(1, 1, 1, 0.18f);
                    GUI.DrawTexture(new Rect(bx, by0 + u, bw0, bh), whiteTex);
                    GUI.color = new Color(1f, 0.8f, 0.25f, 1f);
                    GUI.DrawTexture(new Rect(bx, by0 + u, bw0 * Mathf.Clamp01(dispScore / max), bh), whiteTex);
                    float[] marks = { 1f, Star2, Star3 };
                    for (int m = 0; m < 3; m++)
                    {
                        float mx = bx + bw0 * (marks[m] * lv.scoreGoal / max);
                        bool got = dispScore >= marks[m] * lv.scoreGoal;
                        GUI.color = got ? new Color(1f, 0.8f, 0.25f, 1f) : new Color(1, 1, 1, 0.6f);
                        GUI.DrawTexture(new Rect(mx - 2, by0 + u * 0.8f, 4, bh + u * 0.4f), whiteTex);
                        GUI.Label(new Rect(mx - u * 2, by0 - u * 0.9f, u * 4, u * 1.8f), new string('*', m + 1), CenterStyle());
                    }
                    GUI.color = pc0;
                }
                else
                {
                    GUI.Label(new Rect(u, by0, W - u * 2, u * 2), "3 stars: finish with " + Mathf.CeilToInt(0.35f * lv.moves) + "+ moves left", sLabel);
                }
            }
            if (bonusOn) GUI.Label(new Rect(0, H * 0.14f, W, u * 3), "Bonus! x" + bonusLeft, sBig);
            if (state == "won" || state == "lost")
            {
                bool won = state == "won";
                var pc = GUI.color; GUI.color = new Color(0.17f, 0.14f, 0.27f, 1f);
                GUI.DrawTexture(new Rect(W / 2 - u * 9, H * 0.2f, u * 18, H * 0.65f), whiteTex);
                GUI.color = pc;
                GUI.Label(new Rect(0, H * 0.25f, W, u * 4), won ? "Purrfect!" : "Out of moves", sBig);
                if (won) GUI.Label(new Rect(0, H * 0.25f + u * 4, W, u * 3), new string('*', lastStars), sBig);
                if (won) GUI.Label(new Rect(0, H * 0.25f + u * 7.2f, W, u * 2.2f), "+" + lastReward + " coins", CenterStyle());
                if (won) GUI.Label(new Rect(0, H * 0.25f + u * 9.4f, W, u * 2.2f), "Score " + board.score + (newBest ? "  NEW BEST!" : "  (best " + bestScore + ")"), CenterStyle());
                float bw = u * 9, by = H * 0.5f + u * 2.2f;
                if (won && levelIdx + 1 < levels.Length)
                { if (GUI.Button(new Rect(W / 2 - bw / 2, by, bw, u * 3), "Next", sBtn)) StartLevel(levelIdx + 1); by += u * 3.5f; }
                if (!won && CanGet(0))
                {
                    if (GUI.Button(new Rect(W / 2 - bw / 2, by, bw, u * 3), "+5 Moves (" + (inv[0] > 0 ? "owned" : Price[0] + "c") + ")", sBtn)) { Acquire(0); board.movesLeft += 5; state = "play"; }
                    by += u * 3.5f;
                }
                if (GUI.Button(new Rect(W / 2 - bw / 2, by, bw, u * 3), won ? "Replay" : "Retry", sBtn)) StartLevel(levelIdx);
                by += u * 3.5f;
                if (GUI.Button(new Rect(W / 2 - bw / 2, by, bw, u * 3), "Levels", sBtn)) state = "menu";
            }
        }

        GUIStyle centerStyle;
        GUIStyle CenterStyle()
        {
            if (centerStyle == null) centerStyle = new GUIStyle(GUI.skin.label);
            centerStyle.fontSize = sLabel.fontSize; centerStyle.fontStyle = FontStyle.Bold;
            centerStyle.normal.textColor = Color.white; centerStyle.alignment = TextAnchor.MiddleCenter;
            return centerStyle;
        }
    }
}