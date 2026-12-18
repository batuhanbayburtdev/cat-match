"""Cat Match rules engine (pure Python, no deps). Deterministic given a spawner.

Cell = (kind k[i], special s[i]).
  kind 0..5   cat breed (s may be ROW/COL/AREA)
  FISH/YARN/TREAT collectible items (fall to the bottom row and are collected)
  CRATE       static blocker, destroyed by adjacent matches or direct special hits
  LASER       colour bomb, MEGA destroy-all (s unused)
Ice is a separate layer under a cell; it breaks when that cell is cleared.

Fill order (shared with the Unity port): gravity passes bottom-up/left-to-right until stable
(straight fall; diagonal slide when the cell above is a crate, left diagonal first),
then spawn into empty row-0 cells left-to-right, repeat until nothing changes.
"""
import random
from dataclasses import dataclass, field

EMPTY, FISH, YARN, TREAT, CRATE, LASER, MEGA = -1, 10, 11, 12, 20, 30, 31
ITEMS = (FISH, YARN, TREAT)
NONE, ROW, COL, AREA = 0, 1, 2, 3
ITEM_NAME = {FISH: "fish", YARN: "yarn", TREAT: "treat"}
ITEM_KIND = {v: k for k, v in ITEM_NAME.items()}


@dataclass
class Level:
    id: int = 1
    w: int = 8
    h: int = 8
    breeds: int = 5
    moves: int = 20
    goals: dict = field(default_factory=dict)   # score, fish, yarn, treat, ice(True), crates(True)
    ice: tuple = ()
    crates: tuple = ()
    item_cols: tuple = ()


class Spawner:
    """Random refill. Item quota comes from the level's item goals."""

    def __init__(self, level, seed=0):
        self.level = level
        self.rng = random.Random(seed)
        self.items_left = {ITEM_KIND[n]: level.goals.get(n, 0) for n in ("fish", "yarn", "treat")}

    def next(self, col, st):
        lv = self.level
        left = [k for k, v in self.items_left.items() if v > 0]
        on_board = sum(1 for x in st.k if x in ITEMS)
        if left and col in lv.item_cols and on_board < 3 and self.rng.random() < 0.3:
            k = self.rng.choice(left)
            self.items_left[k] -= 1
            return k
        return self.rng.randrange(lv.breeds)

    def copy(self):
        n = Spawner.__new__(Spawner)
        n.level = self.level
        n.rng = random.Random()
        n.rng.setstate(self.rng.getstate())
        n.items_left = dict(self.items_left)
        return n


class ScriptedSpawner:
    """Deterministic refill for golden tests: consumes `seq` in fill order."""

    def __init__(self, seq):
        self.seq, self.i = list(seq), 0
        self.rng = random.Random(0)

    def next(self, col, st):
        v = self.seq[self.i % len(self.seq)]
        self.i += 1
        return v

    def copy(self):
        n = ScriptedSpawner(self.seq)
        n.i = self.i
        return n


class State:
    def __init__(self, level, k, s, ice, spawner):
        self.level, self.w, self.h = level, level.w, level.h
        self.k, self.s, self.ice = k, s, ice
        self.spawner = spawner
        self.moves_left = level.moves
        self.score = 0
        self.collected = {"fish": 0, "yarn": 0, "treat": 0}
        self.ice_left = sum(ice)
        self.crates_left = sum(1 for x in k if x == CRATE)
        self.last_cascades = 0

    def copy(self):
        n = State.__new__(State)
        n.__dict__.update(self.__dict__)
        n.k, n.s, n.ice = self.k[:], self.s[:], self.ice[:]
        n.collected = dict(self.collected)
        n.spawner = self.spawner.copy()
        return n

    def rc(self, i):
        return divmod(i, self.w)


def new_state(level, seed=0):
    w, h = level.w, level.h
    sp = Spawner(level, seed)
    rng = sp.rng
    k = [EMPTY] * (w * h)
    for i in level.crates:
        k[i] = CRATE
    for i in range(w * h):
        if k[i] == CRATE:
            continue
        r, c = divmod(i, w)
        while True:
            v = rng.randrange(level.breeds)
            if c >= 2 and k[i - 1] == v and k[i - 2] == v:
                continue
            if r >= 2 and k[i - w] == v and k[i - 2 * w] == v:
                continue
            break
        k[i] = v
    ice = [i in set(level.ice) for i in range(w * h)]
    st = State(level, k, [0] * (w * h), ice, sp)
    guard = 0
    while not valid_moves(st) and guard < 50:
        reshuffle(st)
        guard += 1
    return st


# ---------- helpers ----------
def is_cat(k):
    return 0 <= k <= 5


def is_special(st, i):
    return st.s[i] != NONE or st.k[i] in (LASER, MEGA)


def neighbors4(st, i):
    w, h = st.w, st.h
    r, c = divmod(i, w)
    if r > 0: yield i - w
    if r < h - 1: yield i + w
    if c > 0: yield i - 1
    if c < w - 1: yield i + 1


def swappable(st, i):
    return st.k[i] != EMPTY and st.k[i] != CRATE and not st.ice[i]   # frozen tiles are locked


# ---------- match detection ----------
def find_groups(st, prefer=()):
    """Return list of dicts: cells(set), breed, special=(kind,sp)|None, pos."""
    w, h, k = st.w, st.h, st.k
    runs = []
    for r in range(h):
        c = 0
        while c < w:
            b = k[r * w + c]
            if is_cat(b):
                e = c
                while e + 1 < w and k[r * w + e + 1] == b:
                    e += 1
                if e - c + 1 >= 3:
                    runs.append(([r * w + x for x in range(c, e + 1)], "h", b))
                c = e + 1
            else:
                c += 1
    for c in range(w):
        r = 0
        while r < h:
            b = k[r * w + c]
            if is_cat(b):
                e = r
                while e + 1 < h and k[(e + 1) * w + c] == b:
                    e += 1
                if e - r + 1 >= 3:
                    runs.append(([x * w + c for x in range(r, e + 1)], "v", b))
                r = e + 1
            else:
                r += 1
    # merge runs sharing a cell (same breed implied)
    groups = []
    for cells, o, b in runs:
        cs = set(cells)
        merged = [g for g in groups if g["breed"] == b and g["cells"] & cs]
        for g in merged:
            groups.remove(g)
        g = {"breed": b, "cells": set(cs), "runs": [(cells, o)]}
        for m in merged:
            g["cells"] |= m["cells"]
            g["runs"] += m["runs"]
        groups.append(g)
    for g in groups:
        longest = max(g["runs"], key=lambda x: len(x[0]))
        n = len(longest[0])
        has_h = any(o == "h" for _, o in g["runs"])
        has_v = any(o == "v" for _, o in g["runs"])
        pref = [p for p in prefer if p in g["cells"]]
        g["special"], g["pos"] = None, None
        if n >= 6:
            g["special"], g["pos"] = (MEGA, NONE), (pref[0] if pref else longest[0][n // 2])
        elif n == 5:
            g["special"], g["pos"] = (LASER, NONE), (pref[0] if pref else longest[0][n // 2])
        elif has_h and has_v:
            hs = [set(c) for c, o in g["runs"] if o == "h"]
            vs = [set(c) for c, o in g["runs"] if o == "v"]
            inter = sorted(set().union(*hs) & set().union(*vs))
            g["special"], g["pos"] = (g["breed"], AREA), (pref[0] if pref else inter[0])
        elif n == 4:
            sp = ROW if longest[1] == "h" else COL
            p = [x for x in pref if x in longest[0]]
            g["special"], g["pos"] = (g["breed"], sp), (p[0] if p else longest[0][n // 2])
    return groups


def has_match_after_swap(st, a, b):
    st.k[a], st.k[b] = st.k[b], st.k[a]
    ok = _local_match(st, a) or _local_match(st, b)
    st.k[a], st.k[b] = st.k[b], st.k[a]
    return ok


def _local_match(st, i):
    b = st.k[i]
    if not is_cat(b):
        return False
    w, h = st.w, st.h
    r, c = divmod(i, w)
    n = 1
    x = c - 1
    while x >= 0 and st.k[r * w + x] == b: n += 1; x -= 1
    x = c + 1
    while x < w and st.k[r * w + x] == b: n += 1; x += 1
    if n >= 3: return True
    n = 1
    y = r - 1
    while y >= 0 and st.k[y * w + c] == b: n += 1; y -= 1
    y = r + 1
    while y < h and st.k[y * w + c] == b: n += 1; y += 1
    return n >= 3


# ---------- specials ----------
def blast(st, p):
    w, h = st.w, st.h
    r, c = divmod(p, w)
    k = st.k
    if k[p] == MEGA:
        cells = range(w * h)
    elif k[p] == LASER:
        cnt = [0] * 6
        for x in k:
            if is_cat(x): cnt[x] += 1
        b = max(range(6), key=lambda x: (cnt[x], -x))
        cells = [i for i in range(w * h) if k[i] == b]
    elif st.s[p] == ROW:
        cells = [r * w + x for x in range(w)]
    elif st.s[p] == COL:
        cells = [y * w + c for y in range(h)]
    else:  # AREA 3x3
        cells = [y * w + x for y in range(max(0, r - 1), min(h, r + 2)) for x in range(max(0, c - 1), min(w, c + 2))]
    return [i for i in cells if k[i] != EMPTY and k[i] not in ITEMS]


def expand(st, clear):
    """Chain-activate specials inside `clear`. Returns number activated."""
    queue = [p for p in clear if is_special(st, p)]
    done = set()
    while queue:
        p = queue.pop()
        if p in done:
            continue
        done.add(p)
        for q in blast(st, p):
            if q not in clear:
                clear.add(q)
            if q not in done and is_special(st, q):
                queue.append(q)
    return len(done)


def combo_clear(st, a, b):
    """Special+special (or laser/mega) swap. Called AFTER the swap. Returns clear set or None."""
    ka, kb = st.k[a], st.k[b]
    sa, sb = is_special(st, a), is_special(st, b)
    if not (sa or sb):
        return None
    w, h = st.w, st.h
    r, c = divmod(b, w)
    if MEGA in (ka, kb) or (ka == LASER and kb == LASER):
        return {i for i in range(w * h) if st.k[i] != EMPTY and st.k[i] not in ITEMS}
    if LASER in (ka, kb):
        lp, op = (a, b) if ka == LASER else (b, a)
        if st.k[op] in ITEMS:
            return None
        if st.s[op] != NONE:
            breed, typ = st.k[op], st.s[op]
            cl = {i for i in range(w * h) if st.k[i] == breed}
            for i in cl:
                st.s[i] = typ
            cl.add(lp)
            return cl
        breed = st.k[op]
        cl = {i for i in range(w * h) if st.k[i] == breed}
        cl.add(lp)
        return cl
    if not (sa and sb):
        return None  # one plain cat + one line/area special: needs a normal match
    ta, tb = st.s[a], st.s[b]
    if ta == AREA and tb == AREA:
        return {y * w + x for y in range(max(0, r - 2), min(h, r + 3)) for x in range(max(0, c - 2), min(w, c + 3))
                if st.k[y * w + x] != EMPTY and st.k[y * w + x] not in ITEMS}
    if AREA in (ta, tb):  # line + area: 3-wide cross
        cl = set()
        for y in range(max(0, r - 1), min(h, r + 2)):
            cl |= {y * w + x for x in range(w)}
        for x in range(max(0, c - 1), min(w, c + 2)):
            cl |= {y * w + x for y in range(h)}
        return {i for i in cl if st.k[i] != EMPTY and st.k[i] not in ITEMS}
    return {a, b}  # row/col pairs: both fire (chain expands them)


# ---------- resolve ----------
def apply_clear(st, clear, spawn, casc, activated):
    for p in clear:
        if st.k[p] == CRATE:
            st.crates_left -= 1
        if st.ice[p]:
            st.ice[p] = False
            st.ice_left -= 1
            st.score += 100
        st.k[p], st.s[p] = EMPTY, NONE
        st.score += 20 * (1 + casc)
    st.score += 60 * activated
    for p, (kind, sp) in spawn.items():
        st.k[p], st.s[p] = kind, sp


def fill(st):
    w, h = st.w, st.h
    k, s = st.k, st.s
    while True:
        changed = False
        while True:
            moved = False
            for r in range(h - 1, 0, -1):
                for c in range(w):
                    i = r * w + c
                    if k[i] != EMPTY:
                        continue
                    a = i - w
                    if k[a] != EMPTY and k[a] != CRATE and not st.ice[a]:
                        k[i], s[i], k[a], s[a] = k[a], s[a], EMPTY, NONE
                        moved = True
                    elif k[a] == CRATE or st.ice[a]:
                        for d in (-1, 1):
                            cc = c + d
                            if 0 <= cc < w:
                                j = a + d
                                if k[j] != EMPTY and k[j] != CRATE and not st.ice[j]:
                                    k[i], s[i], k[j], s[j] = k[j], s[j], EMPTY, NONE
                                    moved = True
                                    break
            # collect items on the bottom row
            for c in range(w):
                i = (h - 1) * w + c
                if k[i] in ITEMS:
                    st.collected[ITEM_NAME[k[i]]] += 1
                    k[i], s[i] = EMPTY, NONE
                    moved = True
            if not moved:
                break
            changed = True
        spawned = False
        for c in range(w):
            if k[c] == EMPTY:
                k[c] = st.spawner.next(c, st)
                s[c] = NONE
                spawned = True
        if not spawned:
            break


def resolve(st, first_clear=None, prefer=()):
    casc = 0
    while True:
        spawn, matched = {}, set()
        if first_clear is not None:
            clear = set(first_clear)
            first_clear = None
        else:
            groups = find_groups(st, prefer if casc == 0 else ())
            if not groups or casc >= 60:
                break
            clear = set()
            for g in groups:
                clear |= g["cells"]
                if g["special"]:
                    spawn[g["pos"]] = g["special"]
            matched = set(clear)
        for p in matched:  # crates next to matched cells
            for q in neighbors4(st, p):
                if st.k[q] == CRATE:
                    clear.add(q)
        act = expand(st, clear)
        # a spawn position must not be activated-away: it is placed after clearing
        apply_clear(st, clear, spawn, casc, act)
        fill(st)
        casc += 1
    st.last_cascades = casc


def reshuffle(st):
    idx = [i for i in range(st.w * st.h) if is_cat(st.k[i]) and st.s[i] == NONE and not st.ice[i]]
    rng = st.spawner.rng
    for _ in range(100):
        vals = [st.k[i] for i in idx]
        rng.shuffle(vals)
        for i, v in zip(idx, vals):
            st.k[i] = v
        if not find_groups(st) and valid_moves(st):
            return True
    return False


def valid_moves(st):
    w, h = st.w, st.h
    out = []
    for r in range(h):
        for c in range(w):
            i = r * w + c
            for j in ((i + 1) if c < w - 1 else None, (i + w) if r < h - 1 else None):
                if j is None or not (swappable(st, i) and swappable(st, j)):
                    continue
                if _move_ok(st, i, j):
                    out.append((i, j))
    return out


def _move_ok(st, a, b):
    ka, kb = st.k[a], st.k[b]
    if MEGA in (ka, kb):
        return True
    if LASER in (ka, kb):
        other = kb if ka == LASER else ka
        return other not in ITEMS
    if is_special(st, a) and is_special(st, b) and st.k[a] not in ITEMS and st.k[b] not in ITEMS:
        return True
    return has_match_after_swap(st, a, b)


def goals_met(st):
    g = st.level.goals
    if st.score < g.get("score", 0):
        return False
    for n in ("fish", "yarn", "treat"):
        if st.collected[n] < g.get(n, 0):
            return False
    if g.get("ice") and st.ice_left > 0:
        return False
    if g.get("crates") and st.crates_left > 0:
        return False
    return True


def try_move(st, a, b):
    """Play a swap. Returns False (state untouched) if illegal. Costs one move."""
    w = st.w
    if not (0 <= a < st.w * st.h and 0 <= b < st.w * st.h):
        return False
    ra, ca = divmod(a, w); rb, cb = divmod(b, w)
    if abs(ra - rb) + abs(ca - cb) != 1:
        return False
    if st.moves_left <= 0 or not (swappable(st, a) and swappable(st, b)):
        return False
    if not _move_ok(st, a, b):
        return False
    st.k[a], st.k[b] = st.k[b], st.k[a]
    st.s[a], st.s[b] = st.s[b], st.s[a]
    st.moves_left -= 1
    combo = combo_clear(st, a, b)
    resolve(st, first_clear=combo, prefer=(a, b))
    guard = 0
    while not getattr(st, 'no_reshuffle', False) and not valid_moves(st) and guard < 50:
        reshuffle(st)
        guard += 1
    return True


def status(st):
    if goals_met(st):
        return "won"
    return "lost" if st.moves_left <= 0 else "playing"
