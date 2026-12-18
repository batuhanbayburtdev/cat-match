# Cat Match

A cat-themed match-3 mobile game (Unity 2D) built as a level-design portfolio piece: the rules engine is written twice (Python + C#), checked against each other, and the 30 levels are tuned by Monte Carlo bot simulation.

![difficulty](tools/out/difficulty.png)

## Game
- 8x8 swap-match-3 with cascades, 6 cat breeds, own generated art (cairo)
- Specials: line clear (4), area bomb per breed (L/T), laser colour bomb (5), destroy-all (6+); all special+special combos
- Blockers and goals: ice (locks tiles until matched), crates, collectible items (fish/yarn/treat), score with 3 stars
- Boosters (+5 moves, hammer, shuffle), coins and store, leftover-moves bonus round

## AI tooling (`tools/`)
- `cm/engine.py` pure-Python rules engine, deterministic given a spawner
- `cm/bots.py` random + greedy bots (the greedy bot cannot see future refills) and a Monte Carlo `simulate`
- `cm/build.py` generates 30 levels; each level's move limit (or score goal) is tuned so the greedy bot's win rate follows a target curve (ramp, spike every 5th level, breather after) -> `out/levels.json`, `out/report.csv`
- `cm/golden.py` exports golden boards; the Unity build replays them on startup and shows "12/12 golden boards match Python" on the title screen
- `art/make_sprites.py` draws all sprites

Run from `tools/`: `PYTHONPATH=. python -m pytest tests`, `PYTHONPATH=. python -m cm.build`, `PYTHONPATH=. python -m cm.golden`, `PYTHONPATH=. python -m cm.unity_export`

## Known limits
- Difficulty comes from a heuristic bot, not human playtests. Several late ice/crate levels hit the 45-move cap and the bot wins them less often than the target.
- No ads or real-money purchases; the store uses in-game coins only.

## Unity
Open `CatMatch/` with Unity (2D, Built-in Render Pipeline) and press Play in any scene; the game bootstraps itself. Input System and legacy input are both supported.

## Development notes
Built with Claude (Anthropic) as the main coding tool. I directed the game design, playtested every build on desktop and iPhone, and made the balancing decisions. The Python-to-Unity golden tests and bot-based level tuning exist so the rules and difficulty are verified rather than assumed.
