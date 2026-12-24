# Bopl Extra Abilities

A Bopl Battle mod that adds seven new abilities and a colour picker.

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

- If the beam hits another player, their **gravity flips upside down for exactly 3 seconds**. They fall *up*, and can stick to and walk on ceilings.
- A spinning purple ring with an up-arrow shows who is affected. It blinks during the last 2 seconds.
- After 3 seconds their gravity goes back to normal by itself. It also resets if they die or a new round starts.
- **Save your teammate:** shoot someone who is already flying up and their gravity flips **back to normal** straight away.
- Like the game's own beam, it **bounces off the water** once (not on space levels). Use it for trick shots, and the bounced beam can hit **you** too: aim (nearly) **straight down at the water below you** and it bounces back up into you. This works for all three guns.
- Shoot a **black hole** and it turns into a **white hole** (it pushes things away instead of pulling them in). Shoot a white hole and it turns back into a black hole.
- It also works on **projectiles**: shoot a rocket and it turns around; shoot a grenade, arrow or other thrown thing and its gravity flips, so it **falls up**.
- Walls block the beam. Cooldown: 6 seconds.

## Incinerate 🕳️
Charge up, clap, and wipe out the map.

- It has a long charge-up: **22 seconds** from the start of the round.
- Use it like Time Stop, with its **purple and orange glow**: hold the button for **5 seconds** (let go too early and it's cancelled). You float in place while it charges.
- When it's ready, you **clap**, with the same clap animation as the Black Hole ability (but no black hole appears). Then **every other bopple on the map crumbles away** into ash and embers. Your teammates are spared, and so is anyone who is a **Rock** (or Invincible) at that moment.
- On the end-of-round screen, bopples that were incinerated are shown **half crumbled away**.

## Invincible ⭐
Press it and for **4 seconds** **nothing can kill you** (not even black holes, crushing or Incinerate) **except falling in the water or off the map**, and **anyone you run into dies**. **Big stars in your colour** spin around you. Cooldown: 12 seconds.

If **two Invincible bopples bump into each other**, they **bounce apart** and a small **white hole** appears where they met for 2.5 seconds, pushing everything away.

## Flame 🔥
Press it and you **jump up** and do a casting animation (like Time Stop, but without its dark and orange glow). After a second, **all the slime trail you've left this round bursts into big flames** for **1 second**, and **anyone touching it dies** (not you or your teammates).

- If someone else has walked over part of your trail (so it's painted in their colour now), **that part doesn't burn**.
- Cooldown: 12 seconds.

## Speed Up ⏩ and Slow Down ⏪
Two more guns that work like the Gravity Gun: you turn into a gun, aim, and let go to fire a beam (green for Speed Up, orange for Slow Down).

- **Speed Up:** whoever it hits is **faster for 6 seconds**: they move, fall and recharge abilities faster.
- **Slow Down:** whoever it hits is **slower for 5 seconds**.
- Shoot someone who's sped up with Slow Down (or slowed down with Speed Up) and they go straight **back to normal speed**.
- The beams **bounce off the water**, so you can hit yourself on purpose (Speed Up yourself!) or by accident.
- Cooldown: 8 seconds each.

## Colour picker 🎨
On the character select screen, **click your bopple** to open the colour picker.

- Click or drag in the big square to pick the colour, and on the bar next to it for brightness.
- Press **RGB** to make your bopple cycle through the rainbow, in the menus and during matches. Press it again to turn it off.
- Press the green tick (or Esc, or click outside the window) to close it.
- Using the arrows to switch to another colour puts things back to normal.
- Online, your friends see your colour too, as long as they also have this mod.

## Soundboard 🔊
Play your own sounds during the game.

- Open it with the **Soundboard** button in the top-right corner of the menus, or press **F8** or **F10** at any time (you can change F8 in the window). On some laptops F8 is a volume key: hold **Fn** or use F10.
- Click **Add Sound** and pick an **MP3** file. Anything that isn't an MP3 says **"File not compatible"**.
- You can load up to **5 sounds**. Each one has a **key** that plays it: click its key button, then press any key on the keyboard or button on a controller (Esc = no key). They start as **F1 to F5**.
- There's a volume slider, a Play button for each sound, **Remove**, and **Stop all sounds**. The game's own volume settings also apply.
- Your sounds and keys are saved, so they're still there next time. The MP3s are copied into `BepInEx\config\BoplExtraAbilities_Sounds`.
- **Online, friends in your lobby hear your sounds too** (they need this mod version as well). Your sounds are sent to them automatically a few seconds after they join, so they play straight away. Sounds over **2 MB** aren't sent (only you hear those).
- Don't want to hear friends' sounds? Untick **"Hear sounds that friends in my online lobby play"** in the window.
- Sounds you receive are kept in `BepInEx\config\BoplExtraAbilities_Sounds\received`.

## Turning the modded abilities off
Want just the soundboard (and colour picker) without the 7 new abilities? Open the soundboard window and untick **"Modded abilities"**, then **restart the game**. (Or set `ModdedAbilities = false` in `BepInEx\config\com.daboss404.boplextraabilities.cfg`.)

With them off, the ability list is the same as normal Bopl Battle, so you should be able to play online with friends who don't have the mod. Everyone who *does* have the mod needs the same setting. Friends without the mod won't hear your soundboard.

## Ability picker
The ability picker gets a **scroll bar** so the extra abilities fit. Grab it with the mouse and drag, click the bar to jump, use the mouse wheel, or just move the selection and it follows.

All seven abilities show up in the ability picker, in **Random**, and in the between-rounds ability choice.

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
| Incinerate cooldown | `AbilityRegistry.cs` | `IncinerateCooldown` |
| Incinerate hold time | `AbilityRegistry.cs` | `IncinerateChargeSeconds` |
| Invincible bump push and white hole time | `StatusAbilities.cs` | `ClashPushSpeed`, `ClashWhiteHoleSeconds` |
| Invincible, Speed Up, Slow Down timings and strength | `StatusAbilities.cs` | top of `PlayerEffects` |
| Flame burn time and reach | `FlameBurst.cs` | `BurnSeconds`, `BurnReach` |
| Flame cast time | `AbilityRegistry.cs` | `FlameCastSeconds` |
| Team circle size behind icons | `IconBackground.cs` | `CircleSize` |
| Cooldowns | `AbilityRegistry.cs` | the `...Cooldown` settings |

Rebuild after changing anything. If you play online, everyone needs the rebuilt version.

## How it works (for the curious)

- `AbilityRegistry.cs` copies the game's own Grenade ability for the bomb, and copies one of the game's aimable ray guns for the Gravity Gun. Incinerate and the Flame are copies of the game's Time Stop ability that cast the wipe-out or the trail burst instead. Invincible is a copy of Teleport that starts an effect instead; Speed Up and Slow Down are copies of an aimable ray gun, like the Gravity Gun. It then adds all seven to the end of the game's ability list. Online matches send abilities by name, so as long as everyone has the mod, everyone gets the same list.
- `BlackHoleBomb.cs` replaces the grenade's explosion with the game's real black hole, then shrinks and removes it after a few seconds.
- `GravityGun.cs` uses the game's own collision check to see what the beam hits.
- `Incinerate.cs` does the wipe-out and draws the ash.
- `HoleRegistry.cs` keeps a list of the black and white holes so the Gravity Gun can flip them.
- `StatusAbilities.cs` runs Invincible and the Speed Up / Slow Down effects.
- `Soundboard.cs` is the soundboard: the window, the Windows file picker, loading MP3s, and the keys.
- `SoundboardNet.cs` shares soundboard sounds with friends in your lobby (over Steam's peer-to-peer messages, separate from the game's match data).
- `FlameBurst.cs` keeps track of everyone's slime trail (in the synced simulation, so it's the same for everyone online) and sets it alight.
- `ColorPicker.cs` is the colour picker, and `BoppleColors.cs` applies the colours and shares them with your friends through the Steam lobby. They only change how things look, never the game itself.
- `IconBackground.cs` draws the round team-colour circle behind the mod's icons.
- `GravityReversal.cs` flips the direction gravity is applied for affected players, timed on the game's synced clock, so it lasts exactly 3 seconds for everyone.
- Everything that affects gameplay runs inside the game's synchronized update and uses its fixed-point numbers, so online games stay in sync. Visual effects run separately and can't cause desyncs.

This repository contains no files from the game itself. It only refers to them when building.
