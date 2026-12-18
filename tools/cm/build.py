"""Generate 30 levels, tune move limits by Monte Carlo so greedy-bot win rate follows a target curve."""
import csv, json, math, os, random, sys
from multiprocessing import Pool
from .engine import Level, new_state, try_move, status
from .bots import greedy_bot, random_bot, simulate

N = 30
MAXM = 45

def target_curve(n):
    t = 0.90 - 0.012 * n
    if n % 5 == 0: t -= 0.15          # spike
    elif n % 5 == 1 and n > 1: t += 0.08   # breather
    return round(min(0.95, max(0.35, t)), 2)

def make_level(n):
    rng = random.Random(n * 7919)
    lv = Level(id=n, breeds=4 if n <= 3 else (5 if n < 18 else 6))
    kinds = ["score", "score", "ice", "score", "crates", "ice+score", "items", "crates+ice", "items+crates", "ice+items"]
    kind = kinds[(n - 1) % len(kinds)] if n >= 3 else "score"
    if n % 5 == 0 and n >= 10: kind = ["crates+ice", "items+ice"][(n // 5) % 2]
    goals = {}
    if kind == "score":
        goals["score"] = 1000   # tuned later from the greedy score distribution
    if "ice" in kind:
        k = 4 + n // 4
        lv.ice = tuple(range(64 - k, 64)); goals["ice"] = True
    if "crates" in kind:
        cnt = 6 + n // 3 - (3 if "items" in kind else 0)
        cells = [r * 8 + c for r in range(1, 7) for c in range(0, 8)]
        rng.shuffle(cells)
        picked, per_col = [], {}
        for i in cells:
            if per_col.get(i % 8, 0) < 3 and len(picked) < cnt:
                picked.append(i); per_col[i % 8] = per_col.get(i % 8, 0) + 1
        lv.crates = tuple(sorted(picked)); goals["crates"] = True
    if "items" in kind:
        lv.item_cols = (1, 3, 4, 6)
        goals["fish"] = 2 + n // 15
        if n >= 22: goals["yarn"] = 1
        if n >= 28: goals["treat"] = 1
    lv.goals = goals
    lv.kind = kind
    return lv

def moves_used_distribution(lv, games, seed0):
    used = []

    import copy
    big = copy.copy(lv); big.moves = MAXM
    for i in range(games):
        st = new_state(big, seed0 + i)
        rng = random.Random((seed0 + i) ^ 0x9E3779B9)
        while status(st) == "playing":
            mv = greedy_bot(st, rng)
            if mv is None or not try_move(st, *mv): break
        used.append(MAXM - st.moves_left if status(st) == "won" else 10**9)
    return sorted(used)

def tune(n):
    import copy
    lv = make_level(n)
    target = target_curve(n)
    if lv.kind == "score":
        lv.moves = 14 + n // 2
        big = copy.copy(lv); big.goals = {"score": 10**9}
        sc = []
        for i in range(120):
            st = new_state(big, 5000 + i); rng = random.Random(i)
            while st.moves_left > 0:
                mv = greedy_bot(st, rng)
                if mv is None or not try_move(st, *mv): break
            sc.append(st.score)
        sc.sort()
        lv.goals = {"score": int(sc[int((1 - target) * len(sc))] // 100 * 100)}
    else:
        used = moves_used_distribution(lv, 80, 5000)
        q = used[min(len(used) - 1, max(0, math.ceil(target * len(used)) - 1))]
        lv.moves = int(min(MAXM, max(12, q))) if q < 10**9 else MAXM
    g = simulate(lv, 100, greedy_bot, 9000)      # fresh seeds to verify
    r = simulate(lv, 100, random_bot, 9000)
    return lv, target, g, r

def main(out="out"):
    os.makedirs(out, exist_ok=True)
    with Pool(2) as p:
        res = p.map(tune, range(1, N + 1))
    levels, rows = [], []
    for lv, target, g, r in res:
        levels.append(dict(id=lv.id, kind=lv.kind, w=lv.w, h=lv.h, breeds=lv.breeds, moves=lv.moves,
                           goals=lv.goals, ice=list(lv.ice), crates=list(lv.crates), item_cols=list(lv.item_cols),
                           stats=dict(target=target, greedy_win=g["win_rate"], random_win=r["win_rate"],
                                      moves_left=round(g["avg_moves_left"], 1), score_mean=round(g["score_mean"]))))
        rows.append([lv.id, lv.kind, lv.breeds, lv.moves, target, g["win_rate"], r["win_rate"], round(g["avg_moves_left"], 1)])
    json.dump(levels, open(f"{out}/levels.json", "w"), indent=1)
    with open(f"{out}/report.csv", "w", newline="") as f:
        w = csv.writer(f); w.writerow(["level", "kind", "breeds", "moves", "target", "greedy_win", "random_win", "moves_left"]); w.writerows(rows)
    for r in rows: print(*r)

if __name__ == "__main__":
    main()
