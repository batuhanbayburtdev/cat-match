"""Export golden test boards so the Unity port can be checked against this engine."""
import json, random, sys
from .engine import *

SEQ = random.Random(11).choices(range(5), k=300)

def case(name, rows, swap, mods=None, ice=(), goals=None, item_goal=None):
    h, w = len(rows), len(rows[0])
    k = [CRATE if ch == "#" else {"L": LASER, "M": MEGA, "F": FISH}.get(ch, None) if not ch.isdigit() else int(ch) for ch in "".join(rows)]
    lv = Level(w=w, h=h, breeds=5, moves=10, goals=goals or {}, ice=tuple(ice))
    s = [0] * (w * h)
    for i, sp in (mods or {}).items():
        s[i] = sp
    st = State(lv, k[:], s[:], [i in set(ice) for i in range(w * h)], ScriptedSpawner(SEQ))
    init = dict(k=st.k[:], s=st.s[:])
    st.no_reshuffle = True
    ok = try_move(st, *swap)
    return dict(name=name, w=w, h=h, ice=list(ice), init=init, swap=list(swap), spawn_seq=SEQ, legal=ok,
                expect=dict(k=st.k, s=st.s, score=st.score, moves_left=st.moves_left, collected=st.collected,
                            crates_left=st.crates_left, ice_left=st.ice_left, cascades=st.last_cascades))

B = ["01234", "12340", "23401", "34012", "40123"]
def main(out="out/golden.json"):
    cases = [
        case("triple", ["23043", "10134", "34021", "41032", "12340"], (2, 7)),
        case("four_row_special", ["00103", "23023", "34234", "42342", "23423"], (2, 7)),
        case("five_laser", ["00100", "23023", "34234", "42342", "23423"], (2, 7)),
        case("L_area", ["23043", "00134", "34021", "41032", "12340"], (2, 7)),
        case("laser_swap_cat", ["L1234", "12340", "23401", "34012", "40123"], (0, 1)),
        case("laser_laser_clears_all", ["LL234", "12340", "23401", "34012", "40123"], (0, 1)),
        case("laser_plus_area", ["L1234", "12340", "23401", "34012", "40123"], (0, 1), mods={1: AREA}),
        case("area_plus_area", ["01234", "12340", "23401", "34012", "40123"], (12, 13), mods={12: AREA, 13: AREA}),
        case("row_plus_area_cross", ["01234", "12340", "23401", "34012", "40123"], (12, 13), mods={12: ROW, 13: AREA}),
        case("ice_break", ["L1234", "12340", "23401", "34012", "40123"], (0, 1), ice=(5, 6, 14)),
        case("crate_adjacent", ["00103", "23#02", "34231", "12340", "41234"], (2, 3), goals={"crates": True}),
        case("item_collected", ["121", "2F0", "001"], (5, 8), goals={"fish": 1}),
    ]
    json.dump(cases, open(out, "w"))
    print(len(cases), "golden cases ->", out)

if __name__ == "__main__":
    main()
