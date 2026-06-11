# Farmer Owl

A BepInEx 5 + HarmonyX mod for **Ale & Tale Tavern** that adds a helper owl which runs your
**entire** garden — it plows, plants seeds, fertilizes, waters and harvests garden beds on its own.

📦 **Thunderstore:** <https://thunderstore.io/c/ale-and-tale-tavern/p/KinkoCraft/FarmerOwl/>
🐛 **Bug reports / feedback:** open an [issue](https://github.com/Kinkoux/FarmerOwl/issues)

> *Farming got pretty tedious for me — especially all the hoeing — so I built an owl to run the whole garden. It's my first mod; hope it saves you a few hundred clicks!*

## What it does

Place the **Farmer Owl House** near your garden beds, stock it with tools and seeds, and it runs
the full crop cycle, always doing the most valuable job first:

1. **Plows** abandoned beds
2. **Plants** seeds into plowed beds
3. **Fertilizes** (for the +50% harvest bonus)
4. **Waters** (doubles growth speed)
5. **Harvests** grown plants back into its house

## How to use

Buy the **Farmer Owl House** from the shop and place it. Open the owl's container and drop in:

- A **hoe** or **pro hoe** — to plow
- **Seeds** — any plantable seed
- **Compost / fertilizer** — for the yield bonus
- A **watering can** (with charges) — to water

Harvested crops are deposited back into the owl's house. While the house is full the owl skips
harvesting (and keeps doing everything else) until you empty it.

## Multiplayer

Garden beds are host-authoritative, so install on the **host**. Farming then works for everyone in
the session. Clients may install it too so the owl looks right (green tint + name) on their screen,
but it is not required and is safe to run on clients.

## Building

```powershell
dotnet build src/FarmerOwl.csproj -c Release
# output: src/bin/Release/KinkoCraft.FarmerOwl.dll
```

Requires the game's `Managed/*.dll` references (see `src/FarmerOwl.csproj` `GameManaged` path) plus
`BepInEx.dll` and `0Harmony.dll`.

## Credits

Original **HelperFarmer** concept by **Sayrus**
(<https://thunderstore.io/c/ale-and-tale-tavern/p/Sayrus/HelperFarmer/>). This is an independent,
from-scratch reimplementation inspired by that idea, with the garden cycle completed (seed planting
+ harvesting) and the item/owl names fixed. Not affiliated with or endorsed by the original author.
Made for fun, not for profit.
