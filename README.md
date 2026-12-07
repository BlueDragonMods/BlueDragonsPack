# BlueDragon's Pack

A weapons pack for **Nuclear Option** (BepInEx 5 plugin) by **BlueDragon**. **Preliminary release (v0.12.2; v0.13.0 in testing).** Expect balance changes and bugs.

Everything is built at runtime from the game's own weapons, so the pack is a single DLL and doesn't ship any game assets. The new 3D models are generated procedurally in code. All new weapons appear in the normal loadout screen on the aircraft, launchers and cargo bays listed below.

## Weapons

### Nuclear
- **GPO-N (1Mt)**: a 1 megaton variant of the strategic GPO-N bomb. Uses the same hardpoints.
- **UGM-133N Trident II (MIRV)**: ballistic missile whose bus releases **6 independent 10 kt reentry vehicles** during descent, spread over the target area. Each RV airbursts about **75 m above the ground** (radar altimeter). Ships with a ground launcher variant of the MSV Ballistic Missile Launcher.

### Kinetic (no explosive: damage = ½mv² on impact)
- **KEW-AV Lanza**: anti-vehicle kinetic missile with AGM-68 guidance and hardpoints. Accelerates a 100 kg penetrator to **Mach 5.5**, range 30 km. Flight control is its own and has no angle of attack, so it stays accurate at hypersonic speed. With no target, or past its range, it coasts on inertia until it hits something or runs out of energy.
- **KEW-T Martillo**: two-stage kinetic bombardment missile. The main stage climbs to **70 km** and separates (the spent stage visibly falls away). The second stage fires on the way down and drives a **4 t tungsten rod** to **Mach 10+**.

### Smart submunitions
- **MAGM-1010 Spike**: AGM-68-based missile that flies intact until targets are within **10 km**, waits 2 s to gather more, then splits into **10 AGR-L Linchpin** submissiles.
  - With a lock it attacks that target and other ground units within 1 km. Without a lock it attacks targets in a 60° forward cone.
  - Submissiles are shared out when targets are scarce. A Linchpin whose target dies picks a new one or self-destructs.
  - If the Spike flies 30 km without finding targets, it self-destructs.
- **EKBM-130 HydraShock**: quasi-ballistic missile. Climbs to ~36 km and, in free fall **30 km above the target**, releases **30 kinetic darts**. The darts hunt ground targets within 3 km of the marked target and accelerate to **Mach 6** on lock.
- **AGBM-115 Bomblet**: same carrier with **15 gliding bomblets** (15 kg TNT each) that steer onto ground targets within 2 km.
- **AAGM-150 Porcupine**: same carrier with **50 unguided 50 kg projectiles** laid in a fixed pattern around the target.
  - A projectile landing within 2 m of an enemy detonates. Otherwise it stays on the ground as a **mine**.
  - A mine jumps half a metre and detonates when an enemy passes within 2 m, or self-detonates after 10 minutes.

### Escort drones (GPO-N hardpoints)
Both escort the launching aircraft, or any friendly unit you mark:
- **Aircraft, helicopters and friendly missiles** (including another Angel or Guardian): they fly in formation behind it, matching its speed, and orbit it if it is too slow to follow.
- **Ground vehicles, ships and buildings:** they loiter around it at about 1000 m radius, 1000 m above it.
- Several drones on the same unit keep a formation and separate orbits.

- **ECMCM-200 Angel**: jet-powered escort cruise missile, up to **Mach 1**, about 2 minutes of fuel at full speed.
  - Its **defensive laser** destroys enemy missiles and munitions inbound to itself or to the escorted aircraft within 3 km.
  - The capacitor is 1338 kJ (25% more than the Medusa's), recharged at 120 kW, so it can't fire endlessly.
- **ECMCM-300 Guardian**: Angel airframe without the laser, carrying **120 flares, a radar and a jammer**.
  - It copies the escorted aircraft's radar cross-section and infrared signature, so the enemy sees it as that aircraft.
  - Its jammer (20 km) targets, in order: active-radar missiles, then enemy radars (air, ground or sea), then nearby enemy aircraft.
  - It always keeps **40% of its capacitor in reserve** for imminent threats to the escorted aircraft.
  - The escorted aircraft's survival comes first: if a missile keeps coming and the Guardian can reach it in time, it **intercepts it with its own body**.

### Support
- **RRCM-3 Centinel**: subsonic radar picket cruise missile the size of an AGM-99 (AGM-99 and GPO-N hardpoints).
  - It climbs to **30 km** and flies straight or, with a target marked, loiters **30 km** around it. Endurance is 5 minutes.
  - Its **150 km air/surface radar** shares every enemy contact with your faction by data link, so others can mark and attack them.
- **HSAAM-S20 Dandelion**: radar-guided air-to-air missile the size of a Tusko-B (Tusko-B hardpoints), with 75% of the Scythe's range.
  - Once a target is marked it accelerates to **Mach 5.5**.
  - **2 km** out it bursts into **20 kinetic 40 mm darts** aimed at the intercept point, which fly on by inertia.

### Air-to-air cruise missiles (Tusko-B hardpoints) — *v0.13.0, in testing*
Stealthy jet cruise missiles the size of a Tusko-B, with their own radar (shared with your faction by data link) and a load of air-to-air missiles. What they do depends on what you mark:
- **Enemy aircraft:** they hunt it and fire when it is in range, firing again if it evades. After the kill they look for the next enemy aircraft within 20 km.
- **Ground or naval unit (friend or foe):** they orbit 20 km from it and engage enemy aircraft in range.
- **Friendly aircraft:** they escort it at 1 km and engage enemy aircraft that come into range.
- **Nothing:** they fly in the launch direction weaving left and right (like a torpedo) so their radar covers the sides, and attack what they find.

- **AVAACM-2M29 Sickle**: carries **2 AAM-29 Scythe**. A booster takes it to **30 km**, where it cruises at **400 km/h** with **5 minutes** of fuel and a 100 km radar. Out of missiles, it keeps flying and sharing radar contacts until its fuel runs out.
- **AVAACM-4S Sierra 2**: carries **4 IRM-S2**. Cruises at up to **10 km** and **500 km/h** (up to **900 km/h** when intercepting), **7 minutes** of fuel, 60 km radar.
  - When its radar finds an aircraft it drops to **60 m**, follows the terrain with its **radar off** (pulsing it only when no friendly sensor is tracking the target), fires once in range, breaks away and attacks again until the target is destroyed.
  - After a kill it hunts the next aircraft the same way, or climbs back and orbits 20 km from the last target.
  - Out of missiles it **rams** an aircraft it can catch or, failing that, **dives at full speed** onto a ground target in reach (radars first) with its **30 kg charge**. Otherwise it loiters and self-destructs when out of fuel.

### Deployable launchers (cargo bays, like the Munitions Container)
Both containers are air-dropped by parachute or unloaded from the ramp, and can be destroyed like any container.
- **AVMH-468 Mole**: holds **4 AGM-68**. Cold-launches them one at a time at enemy ground vehicles within 15 km.
- **AVMH-1524 Mole**: holds **15 AGR-24 Kingpin**. Guides up to **4 at once** and requires **continuous line of sight** from the container: a missile loses guidance if sight is lost.

Cold launch works like this: the missile is ejected about 15 m above the container, turns toward the target at the top of its arc, then ignites its motor.

## Installation
- **NOMM (Nuclear Option Mod Manager)**: search for *BlueDragon's Pack*.
- **Manual**:
  1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases).
  2. Put `BlueDragonsPack.dll` in `Nuclear Option/BepInEx/plugins/`.

No other mods are required.

## Configuration
Every value can be tuned in `BepInEx/config/bluedragon.nuclearoption.pack.cfg` (created on first launch). That includes yields, speeds, ranges, counts, capacitor sizes, jammer power, and whether each weapon is enabled.

## Multiplayer
- **Everyone in the session needs the pack installed**, because the new weapons are networked units.
- All automatic systems (Angel laser, Guardian countermeasures, Mole launchers, AVAACM radars and launches) run **only on the host**. The host can disable them with `[General] HostAutomaticSystems = false`.

## Building from source
```
dotnet build -c Release -p:GameDir="<path to Nuclear Option>"
```
The source is in `src/Plugin.cs`.

## Disclosure and credits
- This mod was created with substantial **AI assistance** (generative/agentic AI wrote most of the code under the author's direction and testing).
- Not affiliated with Shockfront Studios. No game assets are redistributed: in-game prefabs are cloned at runtime from the player's own installation.

License: MIT.
