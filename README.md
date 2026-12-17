# BlueDragon's Pack

A weapons pack for **Nuclear Option** (BepInEx 5 plugin) by **BlueDragon**. **Preliminary release (v0.20.3), for Nuclear Option 0.35** (it does not run on 0.34). Expect balance changes and bugs.

📘 **Manual (PDF):** [docs/BlueDragonsPack-Manual.pdf](docs/BlueDragonsPack-Manual.pdf)

Everything is built at runtime from the game's own weapons, so the pack is a single DLL and doesn't ship any game assets. The new 3D models are generated procedurally in code. All new weapons appear in the normal loadout screen on the aircraft, launchers and cargo bays listed below.

## Weapons

### Weapons at a glance

| Name | Designation | Class | Guidance | Range | Speed | Payload | Hardpoints | Based on |
|---|---|---|---|---|---|---|---|---|
| **GPO-N (1Mt)** | GPO-N (1Mt) | Strategic nuclear bomb | Free fall | Released as a bomb | — | 1 Mt | GPO-N (250kt) hardpoints | GPO-N (250kt) |
| **GPO-N (5Mt)** | GPO-N (5Mt) | Strategic nuclear bomb | Free fall | Released as a bomb | — | 5 Mt | GPO-N (250kt) hardpoints | GPO-N (250kt) |
| **Trident II** | UGM-133N | MIRV ballistic missile | Ballistic; RVs with radar altimeter | Piledriver's | — | 6 × 10 kt RVs, airburst 75 m above ground | Piledriver and large hardpoints; ground launcher | Piledriver TBM |
| **Trident launcher** | MSV Ballistic Missile Launcher (Trident II MIRV) | Ground launcher vehicle | — | — | — | Trident II | Vehicle | MSV Ballistic Missile Launcher |
| **Lanza** | KEW-AV | Kinetic anti-vehicle missile | AGM-68 optical plus own flight control | 30 km powered, then inertia | Mach 5.5 (1900 m/s) | 100 kg inert penetrator | AGM-68 hardpoints; x2 racks on external ones | AGM-68 |
| **Martillo** | KEW-T | Two-stage kinetic bombardment | Ballistic plus own terminal guidance | Piledriver's (20 km minimum) | Mach 10+ (3430–4500 m/s) | 4 t tungsten rod | Piledriver and large hardpoints | Piledriver TBM |
| **Spike** | MAGM-1010 | Air-to-ground submunition missile | AGM-68 optical; submissiles with own guidance | Up to 30 km intact; submissiles 10 km | AGM-68's; submissiles faster | 10 AGR-L Linchpin submissiles | AGM-68 hardpoints | AGM-68 and AGM-48 |
| **HydraShock** | EKBM-130 | Quasi-ballistic, kinetic submunitions | Ballistic; darts with own guidance | Piledriver's; 3 km search | Darts Mach 6 | 30 inert 20 kg darts | Piledriver and large hardpoints | Piledriver TBM |
| **Bomblet** | AGBM-115 | Quasi-ballistic, bomblets | Ballistic; gliding bomblets | Piledriver's; 2 km search | Gravity | 15 × 15 kg TNT bomblets | Piledriver and large hardpoints | Piledriver TBM |
| **Porcupine** | AAGM-150 | Quasi-ballistic, mine projectiles | Ballistic; unguided projectiles | Piledriver's; 400 m pattern | Gravity | 50 × 50 kg TNT projectiles | Piledriver and large hardpoints | Piledriver TBM |
| **Angel** | ECMCM-200 | Escort drone with anti-missile laser | Own: follows or orbits a friendly unit | ~2 min of fuel; 3 km laser | Mach 1 | Laser, 1338 kJ capacitor | GPO-N hardpoints | AGM-99 |
| **Guardian** | ECMCM-300 | Escort decoy drone | Own: follows or orbits a friendly unit | ~2 min of fuel; 20 km jammer | Mach 1 | 120 flares, jammer and radar | GPO-N hardpoints | AGM-99 |
| **Centinel** | RRCM-3 | Radar picket cruise missile | Own: straight or 30 km loiter, at 30 km altitude | 5 min flight; 150 km radar | 240 m/s (subsonic) | Air/surface radar with data link | AGM-99 and GPO-N hardpoints | AGM-99 |
| **Dandelion** | HSAAM-S20 | Hypersonic dart air-to-air missile | Scythe radar plus own guidance | 60 km powered | Mach 5.5 | 20 × 40 mm darts | Tusko-B hardpoints | AAM-29 Scythe |
| **Sickle** | AVAACM-2M29 | Air-to-air missile carrier (cruise missile) | Own: hunt, guard orbit, escort or weave search, at 30 km altitude; 100 km radar | 5 min at cruise; fires within ~80% of Scythe range | 400 km/h (subsonic jet) | 2 AAM-29 Scythe | Tusko-B and QBM large hardpoints; x2 racks on external ones | AGM-99 body, Tusko-B size |
| **Sierra 2** | AVAACM-4S | Stealthy air-to-air missile carrier (cruise missile) | Like the Sickle at up to 10 km; attacks low and radar-silent; 60 km radar | 7 min at cruise; fires within ~60% of IRM-S2 range | 500 km/h cruise, 900 km/h intercept | 4 IRM-S2 + 30 kg charge | Tusko-B and QBM large hardpoints; x2 racks on external ones | AGM-99 body, Tusko-B size |
| **Saeta** | KEW-AAM | Kinetic air-to-air missile | Scimitar seeker (data link, active radar) plus own flight control | 80% of Scimitar powered, then inertia | Mach 7 (2401 m/s) at 6 s | 25 kg inert tungsten nose | AAM-36 Scimitar hardpoints | AAM-36 Scimitar |
| **Repeater** | GAU-15X | 12.7 mm rotary gun pod | Unguided, half-second bursts | As the 12.7 mm machine gun | 12.7 mm muzzle velocity; 10000 rpm | 2500 kinetic rounds | Any external aircraft hardpoint | 20 mm Autocannon pod and 12.7 mm round |
| **Splinter** | SGAU-60 | Semi-automatic 40 mm gun pod, bursting shells | Unguided; burst fused by distance to the selected target | Bursts 100 m before the target; 3 km with no target | 1400 m/s; up to 150 shots/min | 150 shells, 60 × 8 mm pellets each | Any external aircraft hardpoint | 20 mm Autocannon pod |
| **Sniper** | GAUSL-20 | Railgun pod with narrow gimbal | Gimbal aims at the intercept point (±5°, 1.5° up); small in-flight correction | 20 km | 3200 m/s (about Mach 9) | 40 × 20 mm tungsten flechettes; 600 kJ per shot | Central external hardpoints | 20 mm Autocannon pod (own model) |
| **HEL-L1** | HEL-L1 | High-energy laser pod | Fixed lens; beam reaches a selected target within 15° of the pod's axis, otherwise straight ahead | Full power to 5 km, fades out at 10 km | Speed of light | 1500 kW beam, 9000 kJ capacitor (about 6 s of fire); heats up | Central external hardpoints | 20 mm Autocannon pod (own model) |
| **Mole 468** | AVMH-468 | Deployable missile container | AGM-68, cold launch, no line of sight needed | 15 km | 300 m/s | 4 AGM-68, one at a time | Cargo (cargo manager) | Munitions Container |
| **Mole 1524** | AVMH-1524 | Deployable missile container | Laser Kingpin, continuous line of sight | 6 km | 650 m/s | 15 AGR-24 Kingpin, 4 guided at once | Cargo (cargo manager) | Munitions Container |

### Nuclear
- **GPO-N (1Mt)** and **GPO-N (5Mt)**: 1 and 5 megaton variants of the strategic GPO-N bomb. Same hardpoints. The game draws every nuclear blast with the same effect, so the pack enlarges the variants' explosion by the cube root of the yield ratio (about 1.6× and 2.7×).
- **UGM-133N Trident II (MIRV)**: ballistic missile whose bus releases **6 independent 10 kt reentry vehicles** during descent, spread over the target area. Each RV airbursts about **75 m above the ground** (radar altimeter). Ships with a ground launcher variant of the MSV Ballistic Missile Launcher.

### Kinetic (no explosive: damage = ½mv² on impact)
- **KEW-AV Lanza**: anti-vehicle kinetic missile with AGM-68 guidance and hardpoints, also on **double racks (x2)** wherever a single one fits on an external hardpoint. Accelerates a 100 kg penetrator to **Mach 5.5**, range 30 km. Flight control is its own (no angle of attack, none of the AGM-68's aerodynamics): proportional navigation up to 60 g, **120 g in the last 6 km**, and a hit counts when it passes within 3.5 m of the target. With no target, or past its range, it coasts on inertia until it hits something or runs out of energy.
- **KEW-AAM Saeta**: kinetic air-to-air missile the size of the AAM-36 Scimitar, on its hardpoints and racks, with the Scimitar's seeker (data link, then active radar; chaff and jamming work on it). No warhead: it reaches **Mach 7 six seconds after launch**, steers by proportional navigation up to 60 g and, in the last 8 km, **up to 120 g** onto the aircraft if the seeker is following it. A 25 kg tungsten nose does the damage. Powered range is 80% of the Scimitar's, then it coasts unguided.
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
  - **1.5 km** out it bursts into **20 kinetic 40 mm darts** that form a **spiral net** (seen from the target) opening to a 20 m radius at the intercept point; they fly on by inertia.

### Air-to-air cruise missiles
6 m stealthy jet cruise missiles with a black nose, wings and tail, their own radar (shared with your faction by data link) and a **ventral weapons bay** whose doors open to launch each air-to-air missile. They mount on **Tusko-B hardpoints**, on the **large hardpoints** of the quasi-ballistic missiles (wing pylons, bays and ship launchers) and on **double racks (x2)** on external hardpoints. What they do depends on what you mark:
- **Enemy aircraft:** they hunt it and fire when it is in range, firing again if it evades. After the kill they look for the next enemy aircraft within 20 km.
- **Ground or naval unit (friend or foe):** they orbit 20 km from it and engage enemy aircraft in range.
- **Friendly aircraft:** they escort it at 1 km and engage enemy aircraft that come into range.
- **Nothing:** they fly in the launch direction weaving left and right (like a torpedo) so their radar covers the sides, and attack what they find.

- **AVAACM-2M29 Sickle**: carries **2 AAM-29 Scythe**. A booster takes it to **30 km**, where it cruises at **400 km/h** with **5 minutes** of fuel and a 100 km radar. Out of missiles, it keeps flying and sharing radar contacts until its fuel runs out.
- **AVAACM-4S Sierra 2**: carries **4 IRM-S2**. Cruises at up to **10 km** and **500 km/h** (up to **900 km/h** when intercepting), **7 minutes** of fuel, 60 km radar.
  - When its radar finds an aircraft it drops to **60 m** (never below 30 m over land or sea), follows the terrain with its **radar off** (pulsing it only when no friendly sensor is tracking the target), fires once in range, breaks away and attacks again until the target is destroyed.
  - After a kill it hunts the next aircraft the same way, or climbs back and orbits 20 km from the last target.
  - Out of missiles it **rams** an aircraft it can catch or, failing that, **dives at full speed** onto a ground target in reach (radars first) with its **30 kg charge**. Otherwise it loiters and self-destructs when out of fuel.

### Gun pods
The Repeater (six spinning barrels) and the Splinter (a single 40 mm barrel) have their own pods and fit **any external aircraft hardpoint**; the Sniper and the HEL-L1 have their own pods for **central external hardpoints**. They use the sounds of the game's own weapons: the 20 mm rotary cannon played 50% faster (Repeater), the 57 mm cannon (Splinter), the Dynamo destroyer's 155 mm railgun (Sniper) and the game's laser (HEL-L1).
- **GAU-15X Repeater**: 12.7 mm (.50 BMG) rotary gun pod, **10000 rounds per minute**, **2500 rounds**. Each trigger pull fires a fixed **half-second burst** (~83 rounds), even if the trigger is released early. Kinetic, non-explosive rounds with the ballistics and damage of the game's 12.7 mm machine gun.
- **SGAU-60 Splinter**: semi-automatic 40 mm gun pod, **150 shells at 1400 m/s**, one shot per trigger pull. With a target selected, each shell bursts **100 m before reaching it** (fused by the distance to the target) into **60 kinetic 8 mm pellets** that keep the shell's path and speed and spread by inertia (like the Dandelion's darts, but smaller) into a 12 m spiral at the target's distance; they burst only if the target is ahead and closing, and are not guided. Normal bullet ballistics, so the HUD gun sight is valid; with no target it bursts after 3 km.
- **GAUSL-20 Sniper**: railgun pod firing **40 tungsten 20 mm flechettes at 3200 m/s** (about Mach 9), out to **20 km**, one per trigger pull, at any type of target. With a target selected, its front semi-turret follows the **intercept point** within ±5° (1.5° up, where the fuselage is); fired inside that angle, the flechette meets the target (with a small correction of up to 10 g). Each shot takes **600 kJ** from the pod's 3000 kJ capacitor, recharged from the aircraft's accumulator at up to 150 kW (own 25 kW generator otherwise). Recoil slows the aircraft slightly and shakes it briefly without changing its heading.
- **HEL-L1**: high-energy laser in an aerodynamic pod with a small hemispherical lens at the front and no moving parts. Hold the trigger: the beam goes to the selected target if it is within **15°** of the pod's axis, otherwise straight ahead, at full power up to **5 km** and fading out at 10 km. Kept **3 s on the same part** of a target it leaves that part badly damaged (red), and a little longer destroys it; armoured vehicles take about a third. A **9000 kJ capacitor** feeds **1500 kW** (about 6 s of fire) and recharges fully in **30 s** (aircraft accumulator plus the pod's own generator). Firing **heats the pod** (20%/s, cools 4%/s): past 100% it damages the part of the aircraft it hangs from. The lens glows red as it heats, and the HUD warns at 75%, when overheating and when the capacitor is empty.

### Deployable launchers (cargo units, like the Munitions Container)
Both are cargo units the size and weight of the game's Munitions Container. In a transport aircraft, open the **cargo manager** from the cargo bay hardpoint and add them to the load; they need no stock at the base. They are air-dropped by parachute or unloaded from the ramp, and can be destroyed like any container.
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
- All automatic systems (Angel laser, Guardian countermeasures, Mole launchers, AVAACM radars and launches, Splinter pellets) run **only on the host**. The host can disable them with `[General] HostAutomaticSystems = false`.

## Building from source
```
dotnet build -c Release -p:GameDir="<path to Nuclear Option>"
```
The source is in `src/Plugin.cs`.

## Disclosure and credits
- This mod was created with substantial **AI assistance** (generative/agentic AI wrote most of the code under the author's direction and testing).
- Not affiliated with Shockfront Studios. No game assets are redistributed: in-game prefabs are cloned at runtime from the player's own installation.

License: MIT.
