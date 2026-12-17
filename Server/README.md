# Finders Keepers (SPT 4.1)

Insurance no longer rolls a flat trader percentage. When a raid ends, the game records **who killed you,
what they can carry, and where your insured gear is**. The server then plays out the rest of the raid:

1. **Your killer** may walk over and loot you. They swap into gear that beats theirs (or fills an empty
   slot), stow loose items that actually fit their free bag/rig/pocket space (best value per cell first),
   and may strip attachments off a gun they leave. A backpack that can't go in their bag (a takedown bag)
   only gets taken if it's an upgrade for them. Then the killer has to **survive and extract**. That chance
   depends on the killer type and how hurt they were.
2. **Other players later in the raid** may find each spot. That depends on how busy it is (nearby
   containers, loose loot, extracts, players), how visible it is (sight lines using the same layers bot
   vision uses, so bushes and grass hide things), how much raid time is left, and how many are still alive.
   Raid containers are searched often (a jacket more than a buried cache).

Outcomes are linked: a taken backpack takes what's inside it, and a killer who dies loses everything they took.
Minimum risks keep insurance a gamble: anything on your body is lost at least 25% of the time, hidden gear
at least 8%, and nothing more than 95%.

It covers deaths and survivals: insured items you dropped or stashed and didn't extract with are judged the same way.

## Install

Extract the zip into your SPT folder (the one with `EscapeFromTarkov.exe`). It contains:

- `BepInEx/plugins/FindersKeepers.Client.dll` - records the raid end (needed; without it every item uses `fallbackLossPercent`)
- `SPT_Runtime/user/mods/FindersKeepers/` - the server mod, `config.json`, this README

Restart the SPT server and the game.

## SVM and other mods

This mod **replaces** the insurance roll, so SVM's (and SPT's) Prapor/Therapist *return chance %* and
"chance no attachments taken" are no longer used. SVM's insurance **return/storage times** still work.
It also forces `simulateItemsBeingTaken` on, because SVM can switch it off.

## In game (F12)

- **Show reasoning in server console** (on by default): after each raid the SPT server window lists every lost
  insured item with its loss chance, whether it comes back, and why. Turn it off to keep the surprise.
- **Sight lines per spot** (Advanced): accuracy of the visibility check.

## config.json

| Key | What it does |
| --- | --- |
| `minLossPercentOnBody`, `minLossPercentHidden`, `maxLossPercent` | The minimum and maximum risk per item |
| `fallbackLossPercent` | Used when no snapshot arrived (client plugin missing) |
| `killer.roles.<type>.lootChance / extractChance` | Per killer type: pmc, scav, raider, rogue, boss, follower, cultist, other |
| `killer.extractAtZeroHealthFactor` | How much a badly hurt killer's extract chance drops |
| `killer.swapIntoEmptySlot`, `upgradeValueRatio`, `swapWhenUpgrade`, `swapWhenNotUpgrade`, `greed` | How the killer picks gear |
| `laterLooters.baseDiscoveryPerMinute` | Overall chance that spots get found later (the main "how harsh" knob) |
| `laterLooters.foliageMultiplier`, `minVisibility`, `groundExposure` | How well hiding works |
| `laterLooters.extractChance`, `freeCells`, `swap...` | The typical later looter |
| `desire.*` | What counts as worth taking (roubles per cell, total value) |
| `attachments.*` | Stripping a gun someone got to but left |
| `mapTraffic` | How busy each map is |
| `containerSearchRates` | How thoroughly each raid container type gets searched, by English name |
| `alwaysLogReasoning` | Print the reasoning even if the F12 option is off |

Decisions are made at raid end and kept in `data/decisions.json` until the trader processes the package,
so they survive a server restart.

## Typical results with default settings

| Situation | Comes back |
| --- | --- |
| Healthy PMC killer, valuable item that fits their bags | ~25-40% |
| Same, killer badly hurt | ~50-60% |
| Bulky gear the killer can't use (takedown bag, worse helmet) | ~70-75% |
| Killed by a scav | ~45-65% |
| No killer, quiet spot / busy spot | ~75% / ~50% |
| Stashed in a jacket in a busy area | ~55% |
| Hidden in a bush away from traffic | ~92% |
