# Finders Keepers

An insurance overhaul for **SPT 4.1.x** (Single Player Tarkov).

SPT gives every insured item one flat return roll. Finders Keepers replaces it: when your raid ends, the game records who
killed you, what they can carry, and where your gear is. The server then plays out the rest of the raid:

- **Your killer** swaps into gear that beats theirs, stows only what fits their free bag/rig/pocket space, may strip guns
  they leave behind, and has to survive and extract with it (less likely when they were badly hurt).
- **Other players later in the raid** may find each spot. That depends on traffic, line of sight (bushes and grass hide
  things), raid time left and how many are still alive. Raid containers get searched.
- **Outcomes are linked**: a taken backpack takes its contents, and a dead looter loses everything they took.
- **Minimum and maximum risk** keep insurance a gamble.

Download, full feature list and how to read the console output: see the mod's Forge page.

## Repository layout

| Folder | What it is |
| --- | --- |
| `Server/` | Server mod (C#, .NET 10): config, the loss model (`InsuranceModel.cs`), raid-end and insurance hooks |
| `Client/` | BepInEx 5 client plugin (netstandard2.1): records the killer, body and hidden items when the raid ends |
| `ModelTests/` | Console app that runs the loss model through balance scenarios, and writes the default `config.json` |
| `verify/` | Lists of every method the mod hooks, to re-check after each SPT update |

## Building

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

**Server mod** - references the official `SPTarkov.*` NuGet packages:
```
cd Server
dotnet build -c Release
```
Output: `Server/bin/Release/FindersKeepers/FindersKeepers.dll` → `SPT_Runtime/user/mods/FindersKeepers/`

**Client plugin** - compiles against your own game install (game DLLs are not included in this repo):
```
cd Client
dotnet build -c Release -p:GameDir="C:\Games\SPT 4.1"
```
Output: `Client/bin/Release/netstandard2.1/FindersKeepers.Client.dll` → `BepInEx/plugins/`

**Model scenarios / default config**
```
cd ModelTests
dotnet run -c Release            # prints return rates for each scenario
dotnet run -c Release -- config  # prints the default config.json
```
(Build `Server` first; `ModelTests` references its DLL.)

## How it hooks in

| Side | Hook | Purpose |
| --- | --- | --- |
| Client | `BaseLocalGame.GameEnd` (prefix) | Read killer and world before the game removes players |
| Client | `BaseLocalGame.GetLostInsuredItems` (postfix) | Send the snapshot to `/finderskeepers/snapshot` before the raid-end request |
| Server | `LocationLifecycleService.HandleInsuredItemLostEvent` | Decide every lost insured item at raid end |
| Server | `InsuranceController.ProcessRegularItems` / `ProcessAttachments` | Apply the decisions when the trader processes the package |
| Server | `InsuranceController.FindItemsToDelete` (postfix) | Clean up used decisions |

Every hook is wrapped so that a failure falls back to SPT's normal insurance instead of breaking a raid.

## License

MIT - see `LICENSE`.
