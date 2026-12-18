"""Bots and Monte Carlo simulation."""
import random
import statistics
from .engine import new_state, try_move, valid_moves, status, ITEMS, is_special


def eval_delta(before, after):
    """Heuristic value of a move: score + goal progress + specials + items nearer the bottom."""
    v = after.score - before.score
    v += 150 * (before.ice_left - after.ice_left)
    v += 150 * (before.crates_left - after.crates_left)
    for n in ("fish", "yarn", "treat"):
        v += 400 * (after.collected[n] - before.collected[n])
    v += 40 * (sum(1 for i in range(len(after.k)) if is_special(after, i))
               - sum(1 for i in range(len(before.k)) if is_special(before, i)))
    w = after.w
    need = after.level.goals
    if any(need.get(n, 0) for n in ("fish", "yarn", "treat")):
        v += sum(5 * (i // w) for i in range(len(after.k)) if after.k[i] in ITEMS) \
             - sum(5 * (i // w) for i in range(len(before.k)) if before.k[i] in ITEMS)
    return v


def random_bot(st, rng):
    mv = valid_moves(st)
    return rng.choice(mv) if mv else None


def greedy_bot(st, rng):
    mv = valid_moves(st)
    if not mv:
        return None
    best, bv = [], -1e18
    for a, b in mv:
        t = st.copy()
        t.spawner.rng.seed(rng.random())   # no peeking at the real future refills
        try_move(t, a, b)
        v = eval_delta(st, t) + rng.random()
        if v > bv:
            bv, best = v, [(a, b)]
    return best[0]


def play(level, seed, bot):
    st = new_state(level, seed)
    rng = random.Random(seed ^ 0x9E3779B9)
    while status(st) == "playing":
        mv = bot(st, rng)
        if mv is None or not try_move(st, *mv):
            break
    return st


def simulate(level, n=60, bot=greedy_bot, seed0=1000):
    wins, left, scores = 0, [], []
    for i in range(n):
        st = play(level, seed0 + i, bot)
        scores.append(st.score)
        if status(st) == "won":
            wins += 1
            left.append(st.moves_left)
    return dict(
        win_rate=wins / n,
        avg_moves_left=statistics.mean(left) if left else 0.0,
        score_mean=statistics.mean(scores),
        score_sd=statistics.pstdev(scores),
        n=n,
    )
