# Bopl Extra Abilities

A Bopl Battle mod that adds three new abilities and a colour picker.

## Black Hole Bomb 🌀
Throw it like a normal grenade (hold to aim, release to throw). It's an orange bomb with a black hole in it.
It goes off when it **hits something** or after **2.5 seconds**, and opens a **black hole** where it lands.

- It's the game's real black hole: same swirling look, same dark center, same sounds.
- It pulls in players, projectiles and loose objects, and works with other abilities the same way the normal Black Hole does.
- Players are pulled **twice as hard** as by a normal black hole, so escaping is difficult.
- Like the normal black hole, **touching its center is deadly**.
- After about **5 seconds** it shrinks away and disappears.
- Cooldown: 8 seconds.

## Gravity Gun 🔫
Press the ability button and you turn into a ray gun, just like the game's other guns. Aim, then let go of the button to fire a purple beam.

- If the beam hits another player, their **gravity flips upside down for exactly 10 seconds**. They fall *up*, and can stick to and walk on ceilings.
- A spinning purple ring with an up-arrow shows who is affected. It blinks during the last 2 seconds.
- After 10 seconds their gravity goes back to normal by itself. It also resets if they die or a new round starts.
- Getting hit again restarts the 10 seconds (it doesn't stack).
- Like the game's own beam, it **bounces off the water** once (not on space levels). Use it for trick shots, but careful: the bounced beam can hit **you** too.
- It also works on **projectiles**: shoot a rocket and it turns around; shoot a grenade, arrow or other thrown thing and its gravity flips, so it **falls up**.
- Walls block the beam. Cooldown: 6 seconds.

## Gauntlet 🧤
A golden gauntlet with six coloured gems.

- It stays **empty until you get a kill** in the round. Then it starts charging, which takes **30 seconds**.
- Use it like Time Stop: hold the button. You turn into the gauntlet and float in place while it powers up (let go too early and it's cancelled).
- Then you **snap**: the screen flashes and **every other bopple on the map turns to dust**. Your teammates are spared.
- On the end-of-round screen, bopples that were snapped are shown **half turned to dust**.

## Colour picker 🎨
On the character select screen, **click your bopple** to open the colour picker.

- Click or drag in the big square to pick the colour, and on the bar next to it for brightness.
- Press **RGB** to make your bopple cycle through the rainbow. Press it again to turn it off.
- Press the green tick (or Esc, or click outside the window) to close it.
- Using the arrows to switch to another colour puts things back to normal.
- The colour shows on **your** screen. Online, other players still see your normal colour.

## Ability picker
The ability picker gets a **scroll bar** so the extra abilities fit. Grab it with the mouse and drag, click the bar to jump, use the mouse wheel, or just move the selection and it follows.

All three abilities show up in the ability picker, in **Random**, and in the between-rounds ability choice.

---

## Installing (for players)

1. Install **BepInEx 5 (x64)** into Bopl Battle. A mod manager like **r2modman** or **Gale** does this for you.
2. Put `BoplExtraAbilities.dll` in `Bopl Battle\BepInEx\plugins`.
3. Start the game.

**Online play:** everyone in the lobby must have **this mod, the same version** installed. Otherwise the games will get out of sync.

## Building it yourself (making the .dll)

You need the free **.NET SDK** (version 8 or newer) and the game with **BepInEx already installed**. Run the game once after installing BepInEx.

1. Download this project. On GitHub, click the green **Code** button, then **Download ZIP**, and unzip it.
2. Open the unzipped folder. Click the address bar at the top of the window, type `cmd` and press Enter. A black command window opens in that folder.
3. Type this and press Enter:
   ```
   dotnet build -c Release
   ```
4. Wait for **Build succeeded**. The mod is copied into your game's `BepInEx\plugins` folder automatically.

If your game is **not** in the usual Steam folder, use this instead, with your own path:
```
dotnet build -c Release -p:BoplDir="D:\SteamLibrary\steamapps\common\Bopl Battle"
```

## If something goes wrong

- Turn on the BepInEx console. In `BepInEx\config\BepInEx.cfg`, set `Enabled = true` under `[Logging.Console]`.
- Start the game. Lines starting with `[Bopl Extra Abilities]` say whether the abilities were added.
- Copy any red error text and open an issue on this repository.

## Changing the numbers

All the settings are near the top of these files in `src\`:

| What | File | Setting |
|---|---|---|
| Bomb fuse time | `BlackHoleBomb.cs` | `FuseSeconds` |
| How long the black hole lasts | `BlackHoleBomb.cs` | `LifetimeSeconds` |
| How hard it pulls players | `BlackHoleBomb.cs` | `PlayerPullMultiplier` |
| Black hole starting strength | `BlackHoleBomb.cs` | `StartMassMultiplier` |
| Gravity flip duration | `GravityReversal.cs` | `DurationSeconds` |
| Beam range | `GravityGun.cs` | `Range` |
| Water bounces | `GravityGun.cs` | `MaxWaterBounces` |
| Icon size | `IconPainter.cs` | `IconFill` |
| Gauntlet charge time | `AbilityRegistry.cs` | `GauntletCooldown` |
| Team circle size behind icons | `IconBackground.cs` | `CircleSize` |
| Cooldowns | `AbilityRegistry.cs` | `BlackHoleBombCooldown`, `GravityGunCooldown` |

Rebuild after changing anything. If you play online, everyone needs the rebuilt version.

## How it works (for the curious)

- `AbilityRegistry.cs` copies the game's own Grenade ability for the bomb, and copies one of the game's aimable ray guns for the Gravity Gun. The Gauntlet is a copy of the game's Time Stop ability that casts the snap instead. It then adds all three to the end of the game's ability list. Online matches send abilities by name, so as long as everyone has the mod, everyone gets the same list.
- `BlackHoleBomb.cs` replaces the grenade's explosion with the game's real black hole, then shrinks and removes it after a few seconds.
- `GravityGun.cs` uses the game's own collision check to see what the beam hits.
- `Gauntlet.cs` keeps the Gauntlet empty until you have a kill, does the snap, and draws the dust.
- `ColorPicker.cs` is the colour picker. It only changes how things look, never the game itself.
- `IconBackground.cs` draws the round team-colour circle behind the mod's icons.
- `GravityReversal.cs` flips the direction gravity is applied for affected players, timed on the game's synced clock, so it lasts exactly 10 seconds for everyone.
- Everything that affects gameplay runs inside the game's synchronized update and uses its fixed-point numbers, so online games stay in sync. Visual effects run separately and can't cause desyncs.

This repository contains no files from the game itself. It only refers to them when building.
