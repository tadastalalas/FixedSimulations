# Fixed Simulations

A mod for Mount & Blade II: Bannerlord. Simulated battles, AI against AI and your own Send Troops, are fought like real battles: a limited number of troops at once, reserves and reinforcement waves, battle phases, captains and war banners, morale, and hits that count weapons and armor.

The mod learns from the battles the player fights: they slowly correct the simulated ones. It writes nothing into saves, so it can be added or removed anytime.

- **Download:** [Nexus Mods](https://www.nexusmods.com/mountandblade2bannerlord/mods/12593)
- **Game version:** 1.5.8
- **Required:** [Harmony](https://www.nexusmods.com/mountandblade2bannerlord/mods/2006)
- **Optional:** [Mod Configuration Menu](https://www.nexusmods.com/mountandblade2bannerlord/mods/612), for changing the settings in game

## Features

All features, with their settings and source files, are listed in [FEATURES.md](FEATURES.md). How the simulation works is described in [Docs/SIM_MODEL.md](Docs/SIM_MODEL.md).

## Building

Create a file `supported-game-versions.txt` one folder above this one, with the single line `v1.5.8`. Then:

```
dotnet build FixedSimulations.csproj -c Release
```

## License

MIT, see [LICENSE.txt](_Module/LICENSE.txt).
