"""Write the Unity project's Resources: levels, golden cases (flat arrays), renamed sprites."""
import json, os, shutil, sys
ROOT = "../CatMatch/Assets/Resources"   # run from tools/
os.makedirs(ROOT + "/Sprites", exist_ok=True)
lv = json.load(open("out/levels.json"))
out = []
for l in lv:
    g = l["goals"]
    out.append(dict(id=l["id"], w=l["w"], h=l["h"], breeds=l["breeds"], moves=l["moves"], kind=l["kind"],
                    scoreGoal=g.get("score", 0), fish=g.get("fish", 0), yarn=g.get("yarn", 0), treat=g.get("treat", 0),
                    iceGoal=bool(g.get("ice")), crateGoal=bool(g.get("crates")),
                    ice=l["ice"], crates=l["crates"], itemCols=l["item_cols"]))
json.dump(dict(levels=out), open(ROOT + "/levels_unity.json", "w"))
gold = []
for c in json.load(open("out/golden.json")):
    e = c["expect"]
    gold.append(dict(name=c["name"], w=c["w"], h=c["h"], ice=c["ice"], initK=c["init"]["k"], initS=c["init"]["s"],
                     swap=c["swap"], spawnSeq=c["spawn_seq"], legal=c["legal"], expK=e["k"], expS=e["s"],
                     score=e["score"], movesLeft=e["moves_left"], fish=e["collected"]["fish"], yarn=e["collected"]["yarn"],
                     treat=e["collected"]["treat"], cratesLeft=e["crates_left"], iceLeft=e["ice_left"], cascades=e["cascades"]))
json.dump(dict(cases=gold), open(ROOT + "/golden_unity.json", "w"))
src = "art/out/"
m = {}
for f in os.listdir(src):
    if not f.endswith(".png") or f == "preview.png": continue
    b = f[:-4]; parts = b.split("_")
    if parts[0] == "cat": n = f"cat{parts[1]}"
    elif b.startswith("special_areabomb"): n = f"bomb{parts[2]}"
    elif b.startswith("special_rowclear"): n = f"row{parts[2]}"
    elif b.startswith("special_colclear"): n = f"col{parts[2]}"
    elif "colorbomb" in b: n = "laser"
    elif "destroyall" in b: n = "mega"
    elif b == "blocker_box": n = "crate"
    elif b == "blocker_ice": n = "ice"
    elif b.startswith("item_"): n = parts[1]
    else: continue
    shutil.copy(src + f, f"{ROOT}/Sprites/{n}.png"); m[n] = f
print(len(m), "sprites", sorted(m)[:6], "...", len(lv), "levels")
