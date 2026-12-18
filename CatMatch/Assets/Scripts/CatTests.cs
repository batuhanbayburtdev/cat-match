using System;
using System.Collections.Generic;
using UnityEngine;

namespace CatMatch
{
    [Serializable]
    public class GoldenCase
    {
        public string name;
        public int w, h, score, movesLeft, fish, yarn, treat, cratesLeft, iceLeft, cascades;
        public int[] ice, initK, initS, swap, spawnSeq, expK, expS;
        public bool legal;
    }

    [Serializable]
    public class GoldenPack { public GoldenCase[] cases; }

    // Replays boards exported from the Python engine and compares every cell + counters.
    public static class CatTests
    {
        public static string Run(out int passed, out int total)
        {
            passed = 0; total = 0;
            var ta = Resources.Load<TextAsset>("golden_unity");
            if (ta == null) return "golden_unity.json missing";
            var pack = JsonUtility.FromJson<GoldenPack>(ta.text);
            var fails = new List<string>();
            foreach (var c in pack.cases)
            {
                total++;
                var lv = new LevelDef { w = c.w, h = c.h, breeds = 5, moves = 10, itemCols = new int[0], ice = c.ice, crates = new int[0] };
                var ice = new bool[c.w * c.h];
                foreach (int i in c.ice) ice[i] = true;
                var b = new Board(lv, (int[])c.initK.Clone(), (int[])c.initS.Clone(), ice, new ScriptedSpawner(c.spawnSeq));
                b.noReshuffle = true;
                bool ok = b.TryMove(c.swap[0], c.swap[1]);
                string why = null;
                if (ok != c.legal) why = "legal";
                else if (b.score != c.score) why = "score " + b.score + " vs " + c.score;
                else if (b.movesLeft != c.movesLeft) why = "moves";
                else if (b.collected[0] != c.fish || b.collected[1] != c.yarn || b.collected[2] != c.treat) why = "collected";
                else if (b.cratesLeft != c.cratesLeft) why = "crates";
                else if (b.iceLeft != c.iceLeft) why = "ice";
                else if (b.lastCascades != c.cascades) why = "cascades " + b.lastCascades + " vs " + c.cascades;
                else
                {
                    for (int i = 0; i < b.k.Length; i++)
                        if (b.k[i] != c.expK[i] || b.s[i] != c.expS[i]) { why = "cell " + i; break; }
                }
                if (why == null) passed++; else fails.Add(c.name + ": " + why);
            }
            string res = passed + "/" + total + " golden boards match Python";
            if (fails.Count > 0) res += "  FAIL: " + string.Join("; ", fails.ToArray());
            Debug.Log("[CatMatch] " + res);
            return res;
        }
    }
}
