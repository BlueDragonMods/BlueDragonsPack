using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Mirage;
using UnityEngine;

[assembly: System.Reflection.AssemblyVersion("0.20.4.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.20.4.0")]
[assembly: System.Reflection.AssemblyTitle("BlueDragon's Pack")]

namespace NuclearArsenal
{
    [BepInPlugin(GUID, "BlueDragon's Pack", "0.20.4")]
    public class Plugin : BaseUnityPlugin
    {
        public const string GUID = "bluedragon.nuclearoption.pack";
        internal static ManualLogSource Log;
        internal static Plugin I;

        // kg TNT por julio
        internal const float J_PER_KG_TNT = 4.184e6f;

        ConfigEntry<bool> cDump;
        ConfigEntry<string> cYieldVariants; ConfigEntry<float> cNukeFxExp;
        const string OldDefaultVariants = "GPO-N (250kt)|NA_GPON_1MT|GPO-N (1Mt)|GPO-N (1Mt)|1000|1.15";
        const string DefaultVariants = OldDefaultVariants + ";GPO-N (250kt)|NA_GPON_5MT|GPO-N (5Mt)|GPO-N (5Mt)|5000|1.4";
        ConfigEntry<bool> cMirv;
        ConfigEntry<string> cMirvBase;
        ConfigEntry<int> cMirvCount;
        ConfigEntry<float> cMirvRvKt;
        ConfigEntry<float> cMirvSpread;
        ConfigEntry<float> cMirvRvMass;
        ConfigEntry<string> cMirvAircraft;
        ConfigEntry<bool> cTel;
        ConfigEntry<bool> cKinetic;
        ConfigEntry<string> cKinAvBase;
        ConfigEntry<float> cKinAvMass, cKinAvSpeed, cKinAvAccel, cKinAvRange, cKinAvPierce;
        ConfigEntry<float> cKinTacMass, cHamApogee, cHamBoost, cHamTerminal, cHamMin, cHamMax;
        ConfigEntry<float> cMirvBurst;
        ConfigEntry<float> cKinEnergyMult;
        ConfigEntry<bool> cSpike;
        ConfigEntry<string> cSpikeBase, cSpikeSubBase;
        ConfigEntry<int> cSpikeCount;
        ConfigEntry<float> cSpikeDelay, cSpikeRadius, cSpikeRange, cSpikeCone, cSpikeSubThrust, cSpikeSubFuel, cSpikeFuse, cSpikeConfirm, cSpikeMaxFlight;

        internal static float KineticEnergyMult = 1f;
        internal static readonly HashSet<WeaponInfo> Kinetic = new HashSet<WeaponInfo>();
        internal static readonly Dictionary<Missile, GlobalPosition> RvAim = new Dictionary<Missile, GlobalPosition>();

        static bool built;
        static GameObject holder;
        static readonly List<INetworkDefinition> added = new List<INetworkDefinition>();
        static readonly List<KeyValuePair<WeaponMount, WeaponMount>> offers = new List<KeyValuePair<WeaponMount, WeaponMount>>();

        static readonly FieldInfo fBlast = AccessTools.Field(typeof(Missile), "blastYield");
        static readonly FieldInfo fPierce = AccessTools.Field(typeof(Missile), "pierceDamage");
        static readonly FieldInfo fMass = AccessTools.Field(typeof(Missile), "mass");
        static readonly FieldInfo fInfo = AccessTools.Field(typeof(Missile), "info");
        static readonly FieldInfo fMotors = AccessTools.Field(typeof(Missile), "motors");
        static readonly FieldInfo fSupDrag = AccessTools.Field(typeof(Missile), "supersonicDrag");
        static readonly FieldInfo fImpactFuse = AccessTools.Field(typeof(Missile), "impactFuse");
        internal static readonly FieldInfo fSeekerMissile = AccessTools.Field(typeof(MissileSeeker), "missile");
        internal static readonly FieldInfo fSeekerTarget = AccessTools.Field(typeof(MissileSeeker), "targetUnit");
        internal static readonly FieldInfo fKnownPos = AccessTools.Field(typeof(BallisticMissileGuidance), "knownPos");
        internal static readonly FieldInfo fKnownVel = AccessTools.Field(typeof(BallisticMissileGuidance), "knownVel");
        internal static readonly FieldInfo fErr = AccessTools.Field(typeof(BallisticMissileGuidance), "errorOffset");

        void Awake()
        {
            I = this; Log = Logger;
            cDump = Config.Bind("General", "Dump", false, "Debug: write BepInEx/BlueDragonsPack_dump.txt listing every weapon, aircraft and launcher.");
            cYieldVariants = Config.Bind("Nuclear", "Variants",
                DefaultVariants,
                "Variants separated by ';'. Format: baseWeaponText|newJsonKey|shortName|longName|kilotons|massMultiplier");
            if (cYieldVariants.Value.Trim() == OldDefaultVariants) cYieldVariants.Value = DefaultVariants;   // añade la de 5 Mt a configuraciones antiguas
            cNukeFxExp = Config.Bind("Nuclear", "EffectScaleExponent", 0.333f, "The explosion effect of a variant is scaled by (yield / base yield) ^ this. 0 = same size as the base bomb.");
            cMirv = Config.Bind("MIRV", "Enabled", true, "Crea el misil balístico MIRV.");
            cMirvBase = Config.Bind("MIRV", "BaseWeapon", "", "Texto del nombre del misil balístico base. Vacío = automático (el balístico más pesado).");
            cMirvCount = Config.Bind("MIRV", "Warheads", 6, "Número de cabezas.");
            cMirvRvKt = Config.Bind("MIRV", "WarheadKt", 10f, "Kilotones por cabeza.");
            cMirvSpread = Config.Bind("MIRV", "SpreadMeters", 1500f, "Radio del patrón de impactos alrededor del blanco.");
            cMirvRvMass = Config.Bind("MIRV", "WarheadMassKg", 180f, "Masa de cada vehículo de reentrada.");
            cMirvAircraft = Config.Bind("MIRV", "ExtraAircraftHardpoints", "", "aircraftJsonKey:idx,idx;... para forzar el MIRV en anclajes concretos (ver dump).");
            cTel = Config.Bind("MIRV", "TelVehicle", true, "Clona el lanzador terrestre del misil balístico base con el MIRV.");
            cKinetic = Config.Bind("Kinetic", "Enabled", true, "Crea las armas cinéticas.");
            cKinAvBase = Config.Bind("Lance", "BaseWeapon", "AGM-68", "Missile cloned for the KEW-AV Lance (guidance and hardpoints).");
            cKinAvMass = Config.Bind("Lance", "PenetratorMassKg", 100f, "Penetrator mass (fuel not included).");
            cKinAvSpeed = Config.Bind("Lance", "MaxSpeedMs", 1900f, "Top speed in m/s (Mach 5.5 ≈ 1890).");
            cKinAvAccel = Config.Bind("Lance", "AccelerationMs2", 200f, "Extra acceleration of the kinetic motor, m/s².");
            cKinAvRange = Config.Bind("Lance", "RangeMeters", 30000f, "Range; past it the penetrator is removed.");
            cKinAvPierce = Config.Bind("Lance", "PierceMult", 4f, "Pierce multiplier over the base missile.");
            cHamApogee = Config.Bind("Hammer", "ApogeeMeters", 70000f, "Apogee reached by the main stage.");
            cHamBoost = Config.Bind("Hammer", "BoostAccelMs2", 45f, "Main stage acceleration, m/s².");
            cHamTerminal = Config.Bind("Hammer", "TerminalAccelMs2", 120f, "Second stage acceleration during descent, m/s².");
            cHamMin = Config.Bind("Hammer", "MinTerminalSpeedMs", 3430f, "Minimum terminal speed (Mach 10 ≈ 3430).");
            cHamMax = Config.Bind("Hammer", "MaxTerminalSpeedMs", 4500f, "Maximum terminal speed.");
            cMirvBurst = Config.Bind("MIRV", "AirburstHeightMeters", 75f, "Height above ground (radar altimeter) at which each RV detonates.");
            cKinTacMass = Config.Bind("Kinetic", "TacticalRodMassKg", 4000f, "Masa de la barra táctica (sobre el balístico base).");
            cKinEnergyMult = Config.Bind("Kinetic", "EnergyMultiplier", 1f, "1 = física real (E=½mv²). Súbelo solo si quieres efectos 'de juego'.");
            KineticEnergyMult = cKinEnergyMult.Value;
            cSpike = Config.Bind("Spike", "Enabled", true, "MAGM-1010 Spike: missile that splits into Linchpin submissiles once targets are within their range.");
            cSpikeBase = Config.Bind("Spike", "BaseWeapon", "AGM-68", "Misil portador base.");
            cSpikeSubBase = Config.Bind("Spike", "SubmissileBase", "AGM-48", "Misil base de los submisiles Linchpin (debe existir al cargar la enciclopedia; los de addons .nobp no valen).");
            cSpikeSubFuel = Config.Bind("Spike", "SubmissileFuelMult", 0.35f, "Fracción del combustible del misil base que llevan los submisiles (alcance reducido).");
            cSpikeFuse = Config.Bind("Spike", "SelfDestructSeconds", 3f, "Segundos hasta que un submisil sin objetivo se autodestruye.");
            cSpikeCount = Config.Bind("Spike", "Submissiles", 10, "Número de submisiles.");
            cSpikeDelay = Config.Bind("Spike", "SplitDelaySeconds", 1.5f, "Segundos mínimos tras el lanzamiento antes de poder dividirse.");
            cSpikeRadius = Config.Bind("Spike", "TargetRadiusMeters", 1000f, "Con blanco marcado: radio alrededor del blanco donde buscar más objetivos.");
            cSpikeRange = Config.Bind("Spike", "SubmissileRangeMeters", 10000f, "Alcance de un Linchpin: el Spike no se divide hasta tener objetivos a esta distancia.");
            cSpikeConfirm = Config.Bind("Spike", "ConfirmSeconds", 2f, "Segundos de espera tras detectar el primer objetivo, para reunir más antes de dividirse.");
            cSpikeMaxFlight = Config.Bind("Spike", "MaxFlightMeters", 30000f, "Distancia máxima sin dividirse; después se autodestruye.");
            cSpikeCone = Config.Bind("Spike", "SearchConeDegrees", 60f, "Sin blanco marcado: ángulo total del cono de búsqueda.");
            cSpikeSubThrust = Config.Bind("Spike", "SubmissileThrustMult", 1.8f, "Multiplicador de empuje de los submisiles.");

            var h = new Harmony(GUID);
            h.Patch(AccessTools.Method(typeof(Encyclopedia), "AfterLoad"), postfix: new HarmonyMethod(typeof(Plugin), nameof(AfterLoadPost)));
            // 0.35: los buscadores destruyen un misil sin motor que se aleja del blanco o pierde altura; el lanzamiento en frío del Mole hace justo eso
            foreach (var n in new[] { "MissedTarget", "LosingGround" })
            {
                var mt = AccessTools.Method(typeof(Missile), n);
                if (mt != null && mt.ReturnType == typeof(bool)) h.Patch(mt, postfix: new HarmonyMethod(typeof(VlsGuide), nameof(VlsGuide.NotYetPost)));
            }
            h.Patch(AccessTools.Method(typeof(Missile), "Detonate", new[] { typeof(Vector3), typeof(bool), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(Kinetics), nameof(Kinetics.DetonatePre)));
            var rpc = typeof(Missile).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name.StartsWith("UserCode_RpcDetonate"));
            if (rpc != null) h.Patch(rpc, prefix: new HarmonyMethod(typeof(Kinetics), nameof(Kinetics.RpcDetonatePre)));
            else Log.LogError("No encuentro UserCode_RpcDetonate: las cinéticas no funcionarán.");
            h.Patch(AccessTools.Method(typeof(Missile), "Detonate", new[] { typeof(Vector3), typeof(bool), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(Submunition), nameof(Submunition.DetonatePre)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(Missile), "Detonate", new[] { typeof(Vector3), typeof(bool), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(AngelDrone), nameof(AngelDrone.DetonatePre)) { priority = Priority.First });
            foreach (var sm in typeof(Spawner).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(x => x.Name == "SpawnMissile" && x.ReturnType == typeof(Missile)))
                h.Patch(sm, postfix: new HarmonyMethod(typeof(AngelDrone), nameof(AngelDrone.SpawnPost)));
            h.Patch(AccessTools.Method(typeof(BallisticMissileGuidance), "Initialize"), postfix: new HarmonyMethod(typeof(Mirv), nameof(Mirv.GuidanceInitPost)));
            h.Patch(AccessTools.Method(typeof(Gun), "Fire"), prefix: new HarmonyMethod(typeof(TriggerLimiter), nameof(TriggerLimiter.FirePre)));
            h.Patch(AccessTools.Method(typeof(Gun), "FixedUpdate"), prefix: new HarmonyMethod(typeof(TriggerLimiter), nameof(TriggerLimiter.FixedPre)),
                postfix: new HarmonyMethod(typeof(TriggerLimiter), nameof(TriggerLimiter.FixedPost)));
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (sc, mode) =>
            {
                if (!built) return;
                Safe("reaplicar", ReapplyOffers);
                if (cDump.Value) Safe("dump", () => Dump(Encyclopedia.i));
            };
            Log.LogInfo("BlueDragon's Pack loaded.");
        }

        static void AfterLoadPost(Encyclopedia __instance)
        {
            if (built) return;
            built = true;
            try { I.Build(__instance); }
            catch (Exception e) { Log.LogError("Fallo construyendo el arsenal: " + e); }
        }

        // ---------------- construcción ----------------
        void Build(Encyclopedia enc)
        {
            holder = new GameObject("NuclearArsenal_Templates");
            holder.SetActive(false);
            DontDestroyOnLoad(holder);

            if (cDump.Value) Safe("dump", () => Dump(enc));
            foreach (var v in cYieldVariants.Value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                Safe("variante " + v, () => YieldVariant(enc, v));
            WeaponMount ballisticMount = null; MissileWeapon mirv = null;
            if (cMirv.Value) Safe("MIRV", () => mirv = BuildMirv(enc, out ballisticMount));
            if (cMirv.Value && cTel.Value && mirv != null) Safe("TEL", () => BuildTel(enc, mirv));
            if (cKinetic.Value) Safe("cinéticas", () => BuildKinetics(enc));
            if (cSpike.Value) Safe("Spike", () => BuildSpike(enc));
            Safe("QBM", () => BuildQbms(enc));
            Safe("Angel", () => BuildAngel(enc));
            Safe("Mole", () => BuildMoles(enc));
            Safe("Centinel", () => BuildCentinel(enc));
            Safe("Dandelion", () => BuildDandelion(enc));
            Safe("AVAACM", () => BuildAvaacm(enc));
            Safe("Saeta", () => BuildSaeta(enc));
            Safe("Guns", () => BuildGuns(enc));

            Register(enc); registered = true;
            Log.LogInfo($"Arsenal listo: {added.Count} definiciones nuevas.");
        }

        static ConfigEntry<bool> autoSys;
        // Sistemas automáticos (láser, contramedidas, Mole): su lógica solo corre en el anfitrión y solo si este lo permite.
        internal static bool AutoSystems => (autoSys ??= I.Config.Bind("General", "HostAutomaticSystems", true,
            "Host only: allow the automatic systems (Angel laser, Guardian countermeasures, Mole launchers). They only run on the host.")).Value;

        internal static bool ModelsOn => I.Config.Bind("Models", "Enabled", true, "Replace the visual model of the new weapons with procedural ones.").Value;

        // Modelo nuevo en el prefab del arma y en todos sus montajes clonados.
        static void Reskin(MissileWeapon w, ModelSpec spec) => Reskin(w, spec, null);
        static void Reskin(MissileWeapon w, ModelSpec spec, GameObject extraMeshes)
        {
            if (!ModelsOn) return;
            try
            {
                var orig = new HashSet<Mesh>();
                Models.ApplyToMissile(w.prefab, spec, orig, fit: !w.info.hideInDisplay && extraMeshes == null);
                var extra = new List<GameObject>(); if (extraMeshes != null) extra.Add(extraMeshes);
                if (donorPrefabs.TryGetValue(w.info, out var dps)) extra.AddRange(dps);
                foreach (var go in extra.Where(x => x != null))
                    foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) orig.Add(mf.sharedMesh);
                int n = 0;
                foreach (var wm in added.OfType<WeaponMount>().Where(x => x.info == w.info && x.prefab != null))
                    n += Models.ApplyToMount(wm.prefab, spec, orig);
                if (n > 0) Log.LogInfo($"[Modelos] {spec.name}: {n} mallas sustituidas en montajes.");
            }
            catch (Exception e) { Log.LogError($"[Modelos] {spec.name}: {e}"); }
        }

        static void Safe(string what, Action a)
        {
            try { a(); } catch (Exception e) { Log.LogError($"[{what}] {e}"); }
        }

        internal class MissileWeapon
        {
            public WeaponMount mount; public WeaponInfo info; public MissileDefinition def; public GameObject prefab; public Missile missile;
            public WeaponMount baseMount; public WeaponInfo baseInfo; public Dictionary<UnityEngine.Object, UnityEngine.Object> map;
        }

        static IEnumerable<WeaponMount> MissileMounts(Encyclopedia enc) =>
            enc.weaponMounts.Where(m => m != null && m.info != null && m.info.weaponPrefab != null && m.info.weaponPrefab.GetComponent<Missile>() != null);

        static Missile M(WeaponMount m) => m.info.weaponPrefab.GetComponent<Missile>();
        static float TopSpeed(Missile m)
        {
            float best = 0f;
            try { if (fMotors.GetValue(m) is Array a) foreach (var mo in a) if (mo != null && mo.GetType().GetField("topSpeed")?.GetValue(mo) is float f && f > best) best = f; } catch { }
            return best;
        }
        static float DefMass(WeaponMount m) { try { return ((MissileDefinition)M(m).definition).mass; } catch { return 0f; } }
        static float Yield(Missile m) => (float)fBlast.GetValue(m);

        static WeaponMount FindMount(Encyclopedia enc, string text) =>
            MissileMounts(enc).FirstOrDefault(m => (m.info.weaponName ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                || (m.info.shortName ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                || (m.jsonKey ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);

        // Clona montaje + info + definición + prefab del misil, y remapea referencias internas.
        internal static MissileWeapon CloneWeapon(WeaponMount baseMount, string key, string shortName, string longName)
        {
            var w = new MissileWeapon { baseMount = baseMount, baseInfo = baseMount.info };
            var baseMissile = M(baseMount);
            var baseDef = (MissileDefinition)baseMissile.definition;

            w.info = Instantiate(baseMount.info); w.info.name = "WI_" + key;
            w.info.weaponName = longName; w.info.shortName = shortName;
            w.def = Instantiate(baseDef); w.def.name = key; w.def.jsonKey = key; w.def.unitName = longName;

            w.prefab = Instantiate(baseMount.info.weaponPrefab, holder.transform); w.prefab.name = key;
            w.info.weaponPrefab = w.prefab; w.def.unitPrefab = w.prefab;
            var map = new Dictionary<UnityEngine.Object, UnityEngine.Object>
            { { baseMount.info, w.info }, { baseDef, w.def }, { baseMount.info.weaponPrefab, w.prefab } };
            Remap(w.prefab, map);
            w.map = map;
            w.missile = w.prefab.GetComponent<Missile>();

            w.mount = Instantiate(baseMount); w.mount.name = key + "_mount"; w.mount.jsonKey = key + "_mount";
            w.mount.info = w.info; w.mount.mountName = longName;
            if (baseMount.prefab != null)
            {
                w.mount.prefab = Instantiate(baseMount.prefab, holder.transform); w.mount.prefab.name = key + "_mountprefab";
                Remap(w.mount.prefab, map);
            }
            return w;
        }

        // Sustituye en todos los componentes (y en sus clases/listas serializables) las referencias a originales por clones.
        internal static void Remap(GameObject root, Dictionary<UnityEngine.Object, UnityEngine.Object> map)
        {
            var seen = new HashSet<object>();
            foreach (var c in root.GetComponentsInChildren<Component>(true))
                if (c != null) Walk(c, map, seen, 0);
        }

        const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static void Walk(object obj, Dictionary<UnityEngine.Object, UnityEngine.Object> map, HashSet<object> seen, int depth)
        {
            if (obj == null || depth > 6 || !seen.Add(obj)) return;
            for (var t = obj.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(Component) && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(BF))
                {
                    var ft = f.FieldType;
                    if (ft.IsPrimitive || ft.IsEnum || ft == typeof(string) || ft.IsPointer) continue;
                    object v;
                    try { v = f.GetValue(obj); } catch { continue; }
                    if (v == null) continue;
                    if (v is UnityEngine.Object uo)
                    {
                        if (uo != null && map.TryGetValue(uo, out var nv) && ft.IsInstanceOfType(nv)) f.SetValue(obj, nv);
                    }
                    else if (v is System.Collections.IList list)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            var e = list[i];
                            if (e is UnityEngine.Object eo) { if (eo != null && map.TryGetValue(eo, out var ne) && (ft.IsArray ? ft.GetElementType() : ft.IsGenericType ? ft.GetGenericArguments()[0] : typeof(UnityEngine.Object)).IsInstanceOfType(ne)) list[i] = ne; }
                            else if (e != null && !e.GetType().IsValueType && e.GetType().IsSerializable) Walk(e, map, seen, depth + 1);
                        }
                    }
                    else if (!ft.IsValueType && v.GetType().IsSerializable && !(v is Delegate)) Walk(v, map, seen, depth + 1);
                }
        }

        internal static void SetRuntimeMass(Missile m, float massKg)
        {
            fMass.SetValue(m, massKg);
            if (m.rb != null) m.rb.mass = massKg;
        }

        static void SetMass(MissileWeapon w, float massKg)
        {
            fMass.SetValue(w.missile, massKg);
            w.def.mass = massKg;
            var rb = w.prefab.GetComponent<Rigidbody>(); if (rb != null) rb.mass = massKg;
        }

        static void Add(MissileWeapon w)
        {
            added.Add(w.def); added.Add(w.mount);
        }

        // Clona el resto de montajes que usan la misma arma base (x2, x4, interno, externo…) y los ofrece junto a su original.
        static int Family(Encyclopedia enc, MissileWeapon w)
        {
            int n = 0;
            foreach (var m in enc.weaponMounts.ToList())
            {
                if (m == null || m == w.baseMount || m.info != w.baseInfo) continue;
                var c = Instantiate(m); c.name = c.jsonKey = w.def.jsonKey + "_" + m.jsonKey;
                c.info = w.info;
                c.mountName = (m.mountName ?? "").Replace(w.baseInfo.weaponName ?? "", w.info.weaponName);
                if (m.prefab != null) { c.prefab = Instantiate(m.prefab, holder.transform); c.prefab.name = c.jsonKey + "_prefab"; Remap(c.prefab, w.map); }
                added.Add(c);
                n += OfferNextTo(enc, m, c);
            }
            return n;
        }

        static float Fuel(Missile m)
        {
            float f = 0f;
            if (fMotors.GetValue(m) is Array a) foreach (var mo in a) if (mo != null && mo.GetType().GetField("fuelMass")?.GetValue(mo) is float x) f += x;
            return f;
        }

        // Añade el montaje nuevo a todos los anclajes que ya ofrecen el original.
        static int OfferNextTo(Encyclopedia enc, WeaponMount original, WeaponMount clone)
        {
            offers.Add(new KeyValuePair<WeaponMount, WeaponMount>(original, clone));
            return ApplyNextTo(enc, original, clone);
        }

        // Ofrece el arma en todo anclaje que ya admita algún misil de masa >= minMass ("anclajes grandes").
        // En cada anclaje se clona el montaje del misil más pesado que ya ofrece (su soporte, posición y número),
        // así el arma cuelga del ala o va en la bodega como ese misil. Se omiten los anclajes que ya tienen el arma.
        static readonly List<KeyValuePair<MissileWeapon, float>> massOffers = new List<KeyValuePair<MissileWeapon, float>>();
        static readonly Dictionary<WeaponInfo, Dictionary<WeaponMount, WeaponMount>> donorClones = new Dictionary<WeaponInfo, Dictionary<WeaponMount, WeaponMount>>();
        static readonly Dictionary<WeaponInfo, HashSet<GameObject>> donorPrefabs = new Dictionary<WeaponInfo, HashSet<GameObject>>();
        static bool registered;

        static int OfferByMass(Encyclopedia enc, MissileWeapon w, float minMass)
        {
            massOffers.Add(new KeyValuePair<MissileWeapon, float>(w, minMass));
            return ApplyByMass(enc, w, minMass);
        }

        static WeaponMount Donor(HardpointSet hs, float minMass) =>
            hs.weaponOptions.Where(o => o != null && !added.Contains(o) && o.info != null && o.info.weaponPrefab != null
                    && o.info.weaponPrefab.GetComponent<Missile>() != null && DefMass(o) >= minMass)
                .OrderByDescending(o => DefMass(o))
                .ThenByDescending(o => (o.jsonKey ?? "").IndexOf("single", StringComparison.OrdinalIgnoreCase) >= 0)
                .FirstOrDefault();

        // Donante para un anclaje: su misil original más pesado; si solo lo es por armas del pack, un Piledriver
        // externo o de bodega según el tipo de anclaje (así no se pone un soporte de bodega en un ala).
        static WeaponMount DonorFor(Encyclopedia enc, HardpointSet hs, float minMass)
        {
            var d = Donor(hs, minMass); if (d != null) return d;
            bool bay = hs.weaponOptions.Any(o => o != null && IsBay(o));
            return MissileMounts(enc).Where(m => !added.Contains(m) && IsBallistic(m) && !m.info.nuclear && !m.info.strategic && IsBay(m) == bay)
                .OrderByDescending(m => DefMass(m)).ThenBy(m => m.ammo).FirstOrDefault();
        }
        static bool IsBay(WeaponMount m) => m.missileBay || (m.jsonKey ?? "").IndexOf("internal", StringComparison.OrdinalIgnoreCase) >= 0;

        static WeaponMount DonorClone(MissileWeapon w, WeaponMount donor)
        {
            if (!donorClones.TryGetValue(w.info, out var clones)) donorClones[w.info] = clones = new Dictionary<WeaponMount, WeaponMount>();
            if (!donorPrefabs.TryGetValue(w.info, out var dps)) donorPrefabs[w.info] = dps = new HashSet<GameObject>();
            if (clones.TryGetValue(donor, out var c)) return c;
            if (registered) return null; // aviones cargados tarde: solo montajes ya registrados
            c = Instantiate(donor); c.name = c.jsonKey = w.def.jsonKey + "_on_" + donor.jsonKey;
            c.info = w.info;
            c.mountName = (donor.mountName ?? "").Replace(donor.info.weaponName ?? "\u0000", w.info.weaponName);
            if (!c.mountName.Contains(w.info.weaponName)) c.mountName = w.info.weaponName;
            if (donor.prefab != null)
            {
                c.prefab = Instantiate(donor.prefab, holder.transform); c.prefab.name = c.jsonKey + "_prefab";
                Remap(c.prefab, new Dictionary<UnityEngine.Object, UnityEngine.Object> { { donor.info, w.info }, { donor.info.weaponPrefab, w.prefab } });
            }
            clones[donor] = c; added.Add(c); dps.Add(donor.info.weaponPrefab);
            return c;
        }

        static int ApplyByMass(Encyclopedia enc, MissileWeapon w, float minMass)
        {
            int n = 0;
            foreach (var ac in enc.aircraft)
            {
                var wm = ac?.unitPrefab?.GetComponentInChildren<WeaponManager>(true);
                if (wm?.hardpointSets == null) continue;
                foreach (var hs in wm.hardpointSets)
                {
                    if (hs?.weaponOptions == null || hs.weaponOptions.Any(o => o != null && o.info == w.info)) continue;
                    if (!hs.weaponOptions.Any(o => o != null && o.info != null && o.info.weaponPrefab != null && o.info.weaponPrefab.GetComponent<Missile>() != null && DefMass(o) >= minMass)) continue;
                    var donor = DonorFor(enc, hs, minMass);
                    var c = donor != null ? DonorClone(w, donor) : null;
                    if (c == null) continue;
                    hs.weaponOptions.Add(c); n++;
                }
            }
            return n;
        }

        // Racks dobles: copia cada montaje externo de una sola arma y duplica el misil a un lado, con un adaptador encima.
        static readonly Dictionary<WeaponMount, WeaponMount> twins = new Dictionary<WeaponMount, WeaponMount>();
        static int TwinRacks(Encyclopedia enc, MissileWeapon w)
        {
            int n = 0;
            foreach (var src in added.OfType<WeaponMount>().Where(x => x.info == w.info && x.ammo == 1 && !IsBay(x) && x.prefab != null && !twins.ContainsKey(x) && !twins.ContainsValue(x)).ToList())
            {
                var mms = src.prefab.GetComponentsInChildren<MountedMissile>(true);
                if (mms.Length == 1 && mms[0].transform == src.prefab.transform) { Log.LogWarning($"[Racks] {src.jsonKey}: el misil está en la raíz del montaje, se omite."); continue; }
                if (mms.Length != 1) { Log.LogWarning($"[Racks] {src.jsonKey}: {mms.Length} MountedMissile, se omite."); continue; }
                var t = Instantiate(src); t.name = t.jsonKey = src.jsonKey + "_twin";
                t.info = w.info; t.ammo = 2; t.mountName = w.info.weaponName + " x2";
                t.mass = src.mass * 2f; t.drag = src.drag * 2f; t.RCS = src.RCS * 2f;
                t.prefab = Instantiate(src.prefab, holder.transform); t.prefab.name = t.jsonKey + "_prefab";
                var root = t.prefab.transform; var a = t.prefab.GetComponentInChildren<MountedMissile>(true).transform;
                // ancho del misil en el sistema del montaje (renderers visibles del misil)
                Bounds? bb = null;
                foreach (var r in a.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                    var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                    var mb = mf.sharedMesh.bounds; var l2 = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    for (int i = 0; i < 8; i++)
                    {
                        var c = l2.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                        if (bb == null) bb = new Bounds(c, Vector3.zero); else { var x = bb.Value; x.Encapsulate(c); bb = x; }
                    }
                }
                if (bb == null) { Log.LogWarning($"[Racks] {src.jsonKey}: sin malla, se omite."); Destroy(t.prefab); continue; }
                float hs = bb.Value.size.x * 0.5f + 0.06f;
                var b = Instantiate(a.gameObject, a.parent).transform; b.name = a.name + "_2";
                Vector3 side = root.right;
                b.position = a.position + side * hs; a.position -= side * hs;
                b.rotation = a.rotation;
                var box = bb.Value;
                Models.Adapter(root, new Vector3(box.center.x, box.max.y + 0.04f, box.center.z), new Vector3(hs * 2f + 0.12f, 0.08f, Mathf.Min(box.size.z * 0.35f, 1.6f)), a.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial);
                twins[src] = t; added.Add(t);
                n += OfferNextTo(enc, src, t);
                Log.LogInfo($"[Racks] {t.mountName}: rack doble a partir de '{src.jsonKey}' (separación {hs * 2f:0.##} m).");
            }
            return n;
        }

        // Anclajes externos de aeronave: los que ofrecen algún arma externa (misil, bomba o contenedor), no bodegas,
        // carga, tropas ni cañones internos. "Centrales": además, todos sus puntos sobre el eje longitudinal.
        static readonly List<KeyValuePair<WeaponMount, bool>> externalOffers = new List<KeyValuePair<WeaponMount, bool>>();
        static bool IsExternalSet(HardpointSet hs) =>
            hs?.weaponOptions != null && hs.weaponOptions.Any(o => o != null && o.info != null && !IsBay(o) && !o.Cargo && !o.Troops && !o.turret
                && (o.info.missile || o.info.bomb || o.info.gun || (o.info.weaponPrefab != null && o.info.weaponPrefab.GetComponent<Missile>() != null)));
        static bool IsCentralSet(AircraftDefinition ac, HardpointSet hs, float maxX)
        {
            if (hs.hardpoints == null || hs.hardpoints.Count == 0) return false;
            var root = ac.unitPrefab.transform;
            return hs.hardpoints.All(h => h?.transform != null && Mathf.Abs(root.InverseTransformPoint(h.transform.position).x) <= maxX);
        }
        static int OfferExternal(Encyclopedia enc, WeaponMount m, bool centralOnly)
        {
            if (!externalOffers.Any(kv => kv.Key == m)) externalOffers.Add(new KeyValuePair<WeaponMount, bool>(m, centralOnly));
            int n = 0;
            foreach (var ac in enc.aircraft)
            {
                var wm = ac?.unitPrefab?.GetComponentInChildren<WeaponManager>(true);
                if (wm?.hardpointSets == null) continue;
                foreach (var hs in wm.hardpointSets)
                {
                    if (!IsExternalSet(hs) || hs.weaponOptions.Contains(m)) continue;
                    if (centralOnly && !IsCentralSet(ac, hs, 0.6f)) continue;
                    hs.weaponOptions.Add(m); n++;
                }
            }
            return n;
        }

        static void ReapplyOffers()
        {
            var enc = Encyclopedia.i; if (enc == null) return;
            int n = 0;
            foreach (var kv in externalOffers.ToList()) n += OfferExternal(enc, kv.Key, kv.Value);
            foreach (var kv in offers) n += ApplyNextTo(enc, kv.Key, kv.Value);
            foreach (var kv in massOffers) n += ApplyByMass(enc, kv.Key, kv.Value);
            if (I.cMirv.Value) I.ApplyExtraHardpoints(enc);
            if (n > 0) Log.LogInfo($"Reaplicadas {n} ofertas (aviones cargados después, p. ej. de mods).");
        }

        static int ApplyNextTo(Encyclopedia enc, WeaponMount original, WeaponMount clone)
        {
            int n = 0;
            foreach (var ac in enc.aircraft)
            {
                var wm = ac?.unitPrefab?.GetComponentInChildren<WeaponManager>(true);
                if (wm?.hardpointSets == null) continue;
                foreach (var hs in wm.hardpointSets)
                {
                    if (hs?.weaponOptions == null) continue;
                    int i = hs.weaponOptions.IndexOf(original);
                    if (i >= 0 && !hs.weaponOptions.Contains(clone)) { hs.weaponOptions.Insert(i + 1, clone); n++; }
                }
            }
            return n;
        }

        // ---------------- variantes de potencia ----------------
        void YieldVariant(Encyclopedia enc, string spec)
        {
            var p = spec.Split('|');
            if (p.Length < 6) { Log.LogWarning("Variante mal formada: " + spec); return; }
            var baseMount = FindMount(enc, p[0].Trim());
            if (baseMount == null) { Log.LogWarning($"No encuentro el arma base '{p[0]}'. Mira el dump."); return; }
            float kt = float.Parse(p[4], System.Globalization.CultureInfo.InvariantCulture);
            float mm = float.Parse(p[5], System.Globalization.CultureInfo.InvariantCulture);
            var w = CloneWeapon(baseMount, p[1].Trim(), p[2].Trim(), p[3].Trim());
            float baseYield = Yield(M(baseMount));
            fBlast.SetValue(w.missile, kt * 1e6f);
            SetMass(w, ((MissileDefinition)M(baseMount).definition).mass * mm);
            w.def.value *= Mathf.Max(1f, kt * 1e6f / Mathf.Max(baseYield, 1f)) * 0.25f;
            w.info.description = $"{baseMount.info.description}\n[BlueDragon's Pack] Yield: {kt:0.#} kt.";
            float fxk = Mathf.Pow(Mathf.Max(kt * 1e6f / Mathf.Max(baseYield, 1f), 1f), cNukeFxExp.Value);
            if (fxk > 1.01f) ScaleWarheadEffects(w.missile, fxk, p[1].Trim());
            Add(w);
            Log.LogInfo($"Variante {p[1]} de '{baseMount.info.weaponName}' ({baseYield / 1e6f:0.###} kt -> {kt} kt) ofrecida en {OfferNextTo(enc, baseMount, w.mount) + Family(enc, w)} anclajes.");
        }

        // El juego usa el mismo efecto visual para cualquier potencia: clona los efectos de la cabeza y los agranda.
        static void ScaleWarheadEffects(Missile m, float k, string key)
        {
            var fw = AccessTools.Field(typeof(Missile), "warhead"); var wh = fw?.GetValue(m);
            if (wh == null) { Log.LogWarning($"[Nuclear] {key}: sin cabeza que escalar."); return; }
            int nFx = 0, nPs = 0, nVfx = 0, nLight = 0;
            foreach (var f in wh.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.FieldType == typeof(GameObject)))
            {
                var go = f.GetValue(wh) as GameObject; if (go == null) continue;
                var c = Instantiate(go, holder.transform); c.name = go.name + "_" + key;
                c.transform.localScale = go.transform.localScale * k;
                foreach (var ps in c.GetComponentsInChildren<ParticleSystem>(true)) { var mn = ps.main; mn.scalingMode = ParticleSystemScalingMode.Hierarchy; nPs++; }
                foreach (var l in c.GetComponentsInChildren<Light>(true)) { l.range *= k; nLight++; }
                foreach (var a in c.GetComponentsInChildren<AudioSource>(true)) a.maxDistance *= k;
                foreach (var v in c.GetComponentsInChildren<Component>(true)) if (v != null && v.GetType().Name == "VisualEffect") nVfx++;
                f.SetValue(wh, c); nFx++;
            }
            fw.SetValue(m, wh);
            Log.LogInfo($"[Nuclear] {key}: {nFx} efectos de explosión agrandados x{k:0.##} ({nPs} partículas, {nLight} luces, {nVfx} VFX).");
        }

        // ---------------- MIRV ----------------
        // ---------------- misiles cuasibalísticos con submuniciones ----------------
        ConfigEntry<T> B<T>(string sec, string key, T def, string desc) => Config.Bind(sec, key, def, desc);

        void BuildQbms(Encyclopedia enc)
        {
            var carBase = MissileMounts(enc).Where(m => IsBallistic(m) && !m.info.nuclear && !m.info.strategic)
                .OrderByDescending(m => DefMass(m)).FirstOrDefault();
            if (carBase == null) { Log.LogWarning("QBM: no hay balístico convencional base."); return; }
            float split = B("QBM", "SplitAltitudeMeters", 30000f, "Altitude above the target at which the carriers split.").Value;
            float apo = B("QBM", "ApogeeMeters", 36000f, "Carrier apogee (must be above the split altitude).").Value;

            if (B("EKBM", "Enabled", true, "EKBM-130 HydraShock: kinetic submissiles.").Value)
            {
                int n = B("EKBM", "Submissiles", 30, "Number of kinetic submissiles.").Value;
                float r = B("EKBM", "SearchRadiusMeters", 3000f, "Search radius around the marked target.").Value;
                float v = B("EKBM", "MaxSpeedMs", 2060f, "Submissile top speed (Mach 6 ≈ 2060).").Value;
                float kg = B("EKBM", "DartMassKg", 20f, "Mass of each kinetic dart.").Value;
                var sub = MakeSub(enc, "NA_EKBM_DART", "HydraShock dart", new[] { "AGM-48" }, kg, 0f, true);
                if (sub != null)
                {
                    Reskin(sub, Models.HydraDart());
                    var c = MakeQbm(enc, carBase, "NA_EKBM130", "EKBM-130", "EKBM-130 HydraShock", Models.Qbm("EKBM", 1),
                        $"Quasi-ballistic missile that climbs to {apo / 1000f:0} km and, in free fall {split / 1000f:0} km above the target, releases {n} inert kinetic submissiles. Each one hunts ground targets within {r / 1000f:0.#} km of the marked target, accelerates to Mach {v / 343f:0.#} once locked and destroys it by impact energy (E=½mv²). Submissiles are shared out when there are fewer targets than submissiles; without a target they keep falling by inertia.");
                    var q = c.prefab.AddComponent<QbmCarrier>();
                    q.Set(sub.prefab, n, SubMode.Kinetic, split, apo); q.radius = r; q.vmax = v; q.accel = 150f; q.turn = 25f;
                }
            }
            if (B("AGBM", "Enabled", true, "AGBM-115 Bomblet: guided free-fall bomblets.").Value)
            {
                int n = B("AGBM", "Bomblets", 15, "Number of bomblets.").Value;
                float r = B("AGBM", "SearchRadiusMeters", 2000f, "Search radius around the marked target.").Value;
                float kg = B("AGBM", "BlastKgTnt", 15f, "Explosive per bomblet (AGM-48 ≈ 9).").Value;
                var sub = MakeSub(enc, "NA_AGBM_BOMBLET", "Bomblet", new[] { "PAB-125", "AGM-48" }, 35f, kg, false);
                if (sub != null)
                {
                    Reskin(sub, Models.Bomblet());
                    var c = MakeQbm(enc, carBase, "NA_AGBM115", "AGBM-115", "AGBM-115 Bomblet", Models.Qbm("AGBM", 2),
                        $"Quasi-ballistic missile that climbs to {apo / 1000f:0} km and, in free fall {split / 1000f:0} km above the target, releases {n} aerodynamic bomblets ({kg:0} kg TNT each). The bomblets glide unpowered onto ground targets within {r / 1000f:0.#} km of the marked target, sharing them out when needed.");
                    var q = c.prefab.AddComponent<QbmCarrier>();
                    q.Set(sub.prefab, n, SubMode.Bomb, split, apo); q.radius = r; q.turn = 12f;
                }
            }
            if (B("AAGM", "Enabled", true, "AAGM-150 Porcupine: unguided projectiles that become mines.").Value)
            {
                int n = B("AAGM", "Projectiles", 50, "Number of projectiles.").Value;
                float kg = B("AAGM", "BlastKgTnt", 50f, "Explosive per projectile.").Value;
                float pr = B("AAGM", "PatternRadiusMeters", 400f, "Radius of the impact pattern around the marked target.").Value;
                Submunition.mineLife = B("AAGM", "MineSeconds", 600f, "Time a projectile stays on the ground as a mine before self-detonating.").Value;
                Submunition.trigger = B("AAGM", "TriggerRadiusMeters", 2f, "Enemy distance that triggers a projectile on impact or as a mine.").Value;
                var sub = MakeSub(enc, "NA_AAGM_PROJ", "Porcupine projectile", new[] { "PAB-125", "AGM-48" }, 70f, kg, false);
                if (sub != null)
                {
                    Reskin(sub, Models.Quill());
                    var c = MakeQbm(enc, carBase, "NA_AAGM150", "AAGM-150", "AAGM-150 Porcupine", Models.Qbm("AAGM", 3),
                        $"Quasi-ballistic missile that climbs to {apo / 1000f:0} km and, {split / 1000f:0} km above the target, releases {n} unguided {kg:0} kg projectiles in a fixed pattern {pr:0} m around the marked target. A projectile landing within {Submunition.trigger:0.#} m of an enemy detonates; otherwise it stays on the ground as a mine, jumps half a metre and detonates when an enemy passes within {Submunition.trigger:0.#} m, and self-detonates after {Submunition.mineLife / 60f:0} minutes.");
                    var q = c.prefab.AddComponent<QbmCarrier>();
                    q.Set(sub.prefab, n, SubMode.Pattern, split, apo); q.radius = pr; q.turn = 20f;
                }
            }
        }

        MissileWeapon MakeSub(Encyclopedia enc, string key, string name, string[] bases, float mass, float blastKg, bool kinetic)
        {
            var bm = bases.Select(b => FindMount(enc, b)).FirstOrDefault(x => x != null);
            if (bm == null) { Log.LogWarning($"{key}: no encuentro base ({string.Join(", ", bases)})."); return null; }
            var s = CloneWeapon(bm, key, name, name);
            KillMotors(s.missile); SetMass(s, mass);
            if (kinetic) MakeKinetic(s); else fBlast.SetValue(s.missile, blastKg);
            s.info.hideInDisplay = true;
            added.Add(s.def);
            Log.LogInfo($"Submunición {key} basada en '{bm.info.weaponName}'.");
            return s;
        }

        MissileWeapon MakeQbm(Encyclopedia enc, WeaponMount baseMount, string key, string shortName, string longName, ModelSpec model, string desc)
        {
            var c = CloneWeapon(baseMount, key, shortName, longName);
            fBlast.SetValue(c.missile, 50f);
            c.info.nuclear = false; c.info.description = desc;
            Add(c);
            Log.LogInfo($"{longName} basado en '{baseMount.info.weaponName}' ofrecido en {OfferNextTo(enc, baseMount, c.mount) + Family(enc, c) + OfferByMass(enc, c, DefMass(baseMount) * 0.6f)} anclajes.");
            Reskin(c, model);
            return c;
        }

        // ---------------- ECMCM-200 Angel: escolta con láser defensivo ----------------
        // Copia de un misil aire-aire los campos de WeaponInfo que definen qué se puede marcar (blancos aéreos).
        void CopyAirTargeting(Encyclopedia enc, WeaponInfo dst)
        {
            var aam = FindMount(enc, B("Angel", "AirTargetingFrom", "AAM-36", "Air-to-air missile whose target marking the Angel copies.").Value);
            if (aam == null) { Log.LogWarning("[Angel] sin misil aire-aire de referencia."); return; }
            var rx = new System.Text.RegularExpressions.Regex("^target", System.Text.RegularExpressions.RegexOptions.IgnoreCase); // solo qué se puede marcar (no espoletas ni rearme)
            var copied = new List<string>(); var all = new List<string>();
            for (var t = typeof(WeaponInfo); t != null && t != typeof(ScriptableObject); t = t.BaseType)
                foreach (var f in t.GetFields(BF))
                {
                    var ft = f.FieldType;
                    if (typeof(UnityEngine.Object).IsAssignableFrom(ft) || ft == typeof(string)) continue;
                    object va = f.GetValue(aam.info), vd = f.GetValue(dst);
                    all.Add($"{f.Name}={Fmt(vd)}/{Fmt(va)}");
                    if (!rx.IsMatch(f.Name) && !rx.IsMatch(ft.Name)) continue;
                    if (ft.IsClass && va != null && !ft.IsArray)
                    {
                        // clase serializable: copia superficial de sus campos a una instancia nueva
                        var clone = Activator.CreateInstance(ft);
                        foreach (var g in ft.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) g.SetValue(clone, g.GetValue(va));
                        f.SetValue(dst, clone);
                    }
                    else f.SetValue(dst, va);
                    copied.Add(f.Name);
                }
            Log.LogInfo($"[Angel] WeaponInfo (Angel/{aam.info.weaponName}): {string.Join(", ", all)}");
            Log.LogInfo($"[Angel] marcado aéreo copiado de '{aam.info.weaponName}': {string.Join(", ", copied)}");
        }

        static string Fmt(object o)
        {
            if (o == null) return "null";
            var t = o.GetType();
            if (t.IsPrimitive || t.IsEnum) return o.ToString();
            return "{" + string.Join(",", t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.FieldType.IsPrimitive || f.FieldType.IsEnum).Select(f => f.Name + ":" + f.GetValue(o))) + "}";
        }

        void BuildAngel(Encyclopedia enc)
        {
            if (!B("Angel", "Enabled", true, "ECMCM-200 Angel: escort cruise missile with a defensive laser.").Value) return;
            string baseText = B("Angel", "BaseStore", "GPO-N (1.5kt)", "Store cloned for the Angel: it uses the same hardpoints and size.").Value;
            var baseMount = FindMount(enc, baseText);
            if (baseMount == null) { Log.LogWarning("Angel: no hay misil de crucero base."); return; }

            // referencia: láser del juego (Medusa); sus valores se registran para poder ajustar
            float refCap = 0f, refPow = 0f, refRange = 0f;
            var lm = enc.weaponMounts.FirstOrDefault(x => x != null && (x.jsonKey ?? "").IndexOf("laser", StringComparison.OrdinalIgnoreCase) >= 0);
            var roots = new List<GameObject>();
            if (lm?.info?.weaponPrefab != null) roots.Add(lm.info.weaponPrefab);
            if (lm?.prefab != null) roots.Add(lm.prefab);
            foreach (var ac in enc.aircraft.Where(a => a?.unitPrefab != null && (a.unitName ?? "").IndexOf("Medusa", StringComparison.OrdinalIgnoreCase) >= 0)) roots.Add(ac.unitPrefab);
            foreach (var go in roots)
                foreach (var c in go.GetComponentsInChildren<Component>(true))
                {
                    if (c == null) continue; var t = c.GetType();
                    if (t.Namespace != null && t.Namespace.StartsWith("Unity")) continue;
                    var fs = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                        .Where(f => (f.FieldType == typeof(float) || f.FieldType == typeof(int)) && System.Text.RegularExpressions.Regex.IsMatch(f.Name, "capacit|charge|power|range|kw|energy", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
                    if (fs.Count == 0) continue;
                    Log.LogInfo($"[Angel] ref {go.name}/{t.Name}: " + string.Join(", ", fs.Select(f => $"{f.Name}={f.GetValue(c)}")));
                    foreach (var f in fs)
                    {
                        float val = Convert.ToSingle(f.GetValue(c)); string n = f.Name.ToLowerInvariant();
                        if (t.Name == "PowerSupply" && n == "maxcharge") refCap = val;          // condensador de la Medusa (kJ)
                        else if (t.Name == "PowerSupply" && n == "maxpower") refPow = val;      // potencia de recarga (kW)
                        else if (t.Name == "Laser" && n == "power" && refPow <= 0f) refPow = val;
                    }
                }
            float capMult = B("Angel", "CapacitorVsMedusa", 1.25f, "Capacitor size relative to the game's laser (Medusa).").Value;
            float cap = B("Angel", "CapacitorKJ", 0f, "Capacitor in kJ. 0 = Medusa × CapacitorVsMedusa (2000 kJ if not found).").Value;
            if (cap <= 0f) cap = refCap > 0f ? refCap * capMult : 2000f;
            float recharge = B("Angel", "RechargeKW", 0f, "Recharge from the jet engine, kW. 0 = same as the game's laser (120 if not found).").Value;
            if (recharge <= 0f) recharge = refPow > 0f ? refPow : 120f;
            float range = B("Angel", "LaserRangeMeters", 0f, "Laser range. 0 = game's laser range (2500 m if not found).").Value;
            if (range <= 0f) range = 3000f;

            // cuerpo de vuelo convencional (la GPO-N trae efectos de explosión nuclear en el prefab); montajes de la familia GPO-N
            var flight = FindMount(enc, B("Angel", "FlightBase", "AGM-99", "Conventional missile used for the Angel's flying body and effects.").Value) ?? FindMount(enc, "AGM-68");
            var a = CloneWeapon(flight, "NA_ECMCM200", "ECMCM-200", "ECMCM-200 Angel");
            fBlast.SetValue(a.missile, 5f);
            a.info.nuclear = false; a.info.strategic = false;
            foreach (var s in a.prefab.GetComponentsInChildren<MissileSeeker>(true)) s.proximityFuse = false;
            var ad = a.prefab.AddComponent<AngelDrone>();
            ad.vmax = B("Angel", "MaxSpeedMs", 343f, "Top speed (Mach 1 ≈ 343).").Value;
            ad.fuel = B("Angel", "EnduranceSeconds", 120f, "Fuel endurance at top speed.").Value;
            ad.follow = B("Angel", "FollowDistanceMeters", 100f, "Station-keeping distance behind the escorted aircraft.").Value;
            ad.groundR = B("Angel", "GroundLoiterRadiusMeters", 1000f, "Loiter radius around a friendly ground or naval unit.").Value;
            ad.groundAlt = B("Angel", "GroundLoiterHeightMeters", 1000f, "Loiter height above a friendly ground or naval unit.").Value;
            ad.orbitR = B("Angel", "OrbitRadiusMeters", 250f, "Orbit radius when it cannot fly behind the aircraft.").Value;
            ad.cap = cap; ad.recharge = recharge; ad.range = range;
            ad.beamKW = B("Angel", "BeamPowerKW", 400f, "Power drawn from the capacitor while lasing.").Value;
            ad.killBase = B("Angel", "KillEnergyKJ", 250f, "Energy to destroy a missile (plus 1 kJ per kg of the missile).").Value;
            a.info.description = $"Defensive escort cruise missile. A jet engine (up to Mach {ad.vmax / 343f:0.#}, about {ad.fuel / 60f:0.#} min of fuel at full speed) keeps it about {ad.follow:0} m behind the escorted aircraft, or orbiting it when it cannot follow. Fired without a target it escorts the launching aircraft; with a friendly aircraft marked, it escorts that one. Its laser engages enemy missiles and munitions inbound to itself or to the escorted aircraft within {range / 1000f:0.#} km. Capacitor {cap:0} kJ, recharged at {recharge:0} kW, so it cannot fire endlessly.";
            // montaje de misil (lanzamiento, HUD e iconos de misil de crucero) ofrecido en los anclajes de la familia GPO-N
            CopyAirTargeting(enc, a.info);
            Add(a);
            int offered = 0;
            foreach (var gm in enc.weaponMounts.Where(x => x != null && x.info == baseMount.info).ToList()) offered += OfferNextTo(enc, gm, a.mount);
            Log.LogInfo($"Angel: cuerpo y montaje de '{flight.info.weaponName}', anclajes de '{baseMount.info.weaponName}' (condensador {cap:0} kJ, recarga {recharge:0} kW, alcance {range:0} m; ref Medusa: {refCap:0} kJ / {refPow:0} kW), ofrecido en {offered} anclajes.");
            Reskin(a, Models.Angel());
            a.prefab.AddComponent<WingDeploy>();
            // ---------------- ECMCM-300 Guardian ----------------
            if (B("Guardian", "Enabled", true, "ECMCM-300 Guardian: escort decoy with flares, jammer and radar.").Value)
            {
                var gd = CloneWeapon(flight, "NA_ECMCM300", "ECMCM-300", "ECMCM-300 Guardian");
                fBlast.SetValue(gd.missile, 5f);
                gd.info.nuclear = false; gd.info.strategic = false;
                foreach (var sk in gd.prefab.GetComponentsInChildren<MissileSeeker>(true)) sk.proximityFuse = false;
                var gdr = gd.prefab.AddComponent<AngelDrone>();
                gdr.laser = false; gdr.vmax = ad.vmax; gdr.fuel = ad.fuel; gdr.follow = ad.follow; gdr.orbitR = ad.orbitR; gdr.groundR = ad.groundR; gdr.groundAlt = ad.groundAlt;
                var gs = gd.prefab.AddComponent<GuardianSuite>();
                gs.flares = B("Guardian", "Flares", 120, "Flares carried.").Value;
                gs.cap = cap; gs.recharge = recharge;
                gs.reserveFrac = B("Guardian", "ReserveFraction", 0.4f, "Capacitor fraction kept for imminent threats to the escorted aircraft.").Value;
                gs.jamRange = B("Guardian", "JamRangeMeters", 20000f, "Jammer range.").Value;
                gs.radarRange = B("Guardian", "RadarRangeMeters", 15000f, "Own radar range for incoming missiles.").Value;
                // jammer de referencia: el RadarJammer de la Medusa
                var rj = enc.aircraft.Where(x => x?.unitPrefab != null).Select(x => x.unitPrefab.GetComponentInChildren<RadarJammer>(true)).FirstOrDefault(x => x != null);
                gs.jamKW = rj != null ? Mathf.Max(Fx.Get<float>(rj, "powerUsage"), 1f) : 50f;
                gs.jamIntensity = B("Guardian", "JamIntensity", rj != null ? Fx.Get<float>(rj, "jammingIntensity") : 1f, "Jamming intensity (default: the game's radar jammer).").Value;
                if (GuardianSuite.flarePrefab == null)
                    GuardianSuite.flarePrefab = enc.aircraft.Where(x => x?.unitPrefab != null).Select(x => x.unitPrefab.GetComponentInChildren<FlareEjector>(true)).Where(x => x != null).Select(x => Fx.Get<GameObject>(x, "flarePrefab")).FirstOrDefault(x => x != null);
                gd.info.description = $"Defensive escort decoy. Flies like the Angel (Mach {gdr.vmax / 343f:0.#}, about {gdr.fuel / 60f:0.#} min of fuel), about {gdr.follow:0} m behind the escorted aircraft, and copies its radar cross-section and infrared signature so the enemy sees it as that aircraft. Carries {gs.flares} flares, a radar and a jammer ({gs.jamRange / 1000f:0} km) that it points at active-radar missiles, then enemy radars (air, ground or sea), then nearby enemy aircraft. It always keeps {gs.reserveFrac * 100f:0}% of its {cap:0} kJ capacitor for imminent threats to the escorted aircraft, whose survival comes first: if a missile keeps coming and the Guardian can reach it in time, it intercepts it with its own body.";
                CopyAirTargeting(enc, gd.info);
                Add(gd);
                int go2 = 0;
                foreach (var gm in enc.weaponMounts.Where(x => x != null && x.info == baseMount.info).ToList()) go2 += OfferNextTo(enc, gm, gd.mount);
                Log.LogInfo($"Guardian: jammer {gs.jamKW:0} kW / intensidad {gs.jamIntensity:0.##}, bengalas {(GuardianSuite.flarePrefab != null ? GuardianSuite.flarePrefab.name : "sin prefab")}, ofrecido en {go2} anclajes.");
                Reskin(gd, Models.Guardian());
                gd.prefab.AddComponent<WingDeploy>();
            }
        }

        // ---------------- AVMH Mole: contenedores lanzamisiles desplegables ----------------
        static IEnumerable<UnitDefinition> AllDefs(Encyclopedia enc)
        {
            foreach (var f in typeof(Encyclopedia).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (f.GetValue(enc) is System.Collections.IEnumerable list && !(list is string))
                    foreach (var o in list) if (o is UnitDefinition d) yield return d;
        }

        static void CollectRefs(object obj, HashSet<UnityEngine.Object> refs, HashSet<object> seen, int depth)
        {
            if (obj == null || depth > 4 || !seen.Add(obj)) return;
            for (var t = obj.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject) && t != typeof(object); t = t.BaseType)
                foreach (var f in t.GetFields(BF))
                {
                    var ft = f.FieldType;
                    if (ft.IsPrimitive || ft.IsEnum || ft == typeof(string)) continue;
                    object v; try { v = f.GetValue(obj); } catch { continue; }
                    if (v == null) continue;
                    if (v is UnityEngine.Object uo) { if (uo != null) refs.Add(uo); }
                    else if (v is System.Collections.IEnumerable en) { foreach (var e in en) if (e is UnityEngine.Object eo) { if (eo != null) refs.Add(eo); } else if (e != null && !e.GetType().IsPrimitive) CollectRefs(e, refs, seen, depth + 1); }
                    else if (!ft.IsValueType || ft.IsSerializable) CollectRefs(v, refs, seen, depth + 1);
                }
        }

        static int Depth(Type t) { int n = 0; while (t != null) { n++; t = t.BaseType; } return n; }

        static void AddDefToEncyclopedia(Encyclopedia enc, UnitDefinition d)
        {
            // la lista cuyo tipo de elemento es el más específico para esta definición
            foreach (var f in typeof(Encyclopedia).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(List<>) && f.FieldType.GetGenericArguments()[0].IsAssignableFrom(d.GetType()))
                .OrderByDescending(f => Depth(f.FieldType.GetGenericArguments()[0])))
            {
                var list = (System.Collections.IList)f.GetValue(enc);
                if (list == null) continue;
                list.Add(d); Log.LogInfo($"[Mole] {d.jsonKey} añadido a Encyclopedia.{f.Name}.");
                return;
            }
            Log.LogWarning($"[Mole] no encuentro lista para {d.GetType().Name}.");
        }

        void BuildMoles(Encyclopedia enc)
        {
            string ck = B("Mole", "ContainerMount", "MunitionsContainerx1", "Cargo mount cloned for the Mole containers.").Value;
            var mc = enc.weaponMounts.FirstOrDefault(x => x != null && x.jsonKey == ck);
            UnitDefinition cdef = null;
            if (mc == null)
            {
                // Nuclear Option 0.35+: la carga ya no son montajes sino unidades que se meten en la bodega (UnitCargo).
                string cu = B("Mole", "ContainerUnit", "MunitionsContainer1", "Cargo unit cloned for the Mole containers (Nuclear Option 0.35 and later).").Value;
                bool Has(string a, string b) => (a ?? "").IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0;
                var all = AllDefs(enc).Where(d => d != null && !(d is MissileDefinition) && !(d is AircraftDefinition) && d.unitPrefab != null).ToList();
                cdef = all.FirstOrDefault(d => d.jsonKey == cu)
                    ?? all.FirstOrDefault(d => Has(d.jsonKey, "munition") && Has(d.jsonKey, "container"))
                    ?? all.FirstOrDefault(d => Has(d.unitName, "munitions container"));
                if (cdef == null) { Log.LogWarning($"[Mole] no existe la unidad de carga {cu} ni otro contenedor de municiones."); return; }
                Log.LogInfo($"[Mole] contenedor base: {cdef.jsonKey} ({cdef.GetType().Name}, {cdef.unitPrefab.GetComponent<Unit>()?.GetType().Name}), {cdef.mass:0} kg, {cdef.width:0.#}x{cdef.length:0.#}x{cdef.height:0.#} m.");
            }
            else cdef = MoleDefFromMount(enc, mc, ck);
            if (cdef == null) return;

            var agm = FindMount(enc, "AGM-68"); var kp = FindMount(enc, "Kingpin");
            if (B("Mole", "Enabled468", true, "AVMH-468 Mole: 4 AGM-68.").Value && agm != null)
                MakeMole(enc, mc, cdef, "NA_AVMH468", "AVMH-468", "AVMH-468 Mole", agm.info.weaponPrefab,
                    B("Mole", "Missiles468", 4, "AGM-68 carried.").Value, 1, B("Mole", "Range468Meters", 15000f, "Engagement range (AGM-68 capability).").Value, false, 30f,
                    B("Mole", "Speed468Ms", 300f, "AGM-68 cruise speed after ignition.").Value, 60f,
                    "Air-droppable missile station. Holds {0} AGM-68 that cold-launch vertically, one at a time, at enemy vehicles within {1:0.#} km. No line of sight needed. Can be destroyed like any container.");
            if (B("Mole", "Enabled1524", true, "AVMH-1524 Mole: 15 Kingpin.").Value && kp != null)
                MakeMole(enc, mc, cdef, "NA_AVMH1524", "AVMH-1524", "AVMH-1524 Mole", kp.info.weaponPrefab,
                    B("Mole", "Missiles1524", 15, "AGR-24 Kingpin carried.").Value, B("Mole", "Salvo1524", 4, "Kingpins guided at once.").Value,
                    B("Mole", "Range1524Meters", 6000f, "Engagement range (Kingpin capability).").Value, true, 45f,
                    B("Mole", "Speed1524Ms", 650f, "Kingpin speed after ignition.").Value, 250f,
                    "Air-droppable missile station. Holds {0} laser-guided AGR-24 Kingpin that cold-launch vertically at enemy vehicles within {1:0.#} km, guiding up to {2} at once. Requires permanent line of sight: a missile loses guidance if sight is lost. Can be destroyed like any container.");
            if (cdef is VehicleDefinition && mc == null) PatchMoleSupply();
        }

        // Nuclear Option 0.34: el contenedor era un montaje de bodega que referencia su unidad.
        UnitDefinition MoleDefFromMount(Encyclopedia enc, WeaponMount mc, string ck)
        {
            var refs = new HashSet<UnityEngine.Object>(); var seen = new HashSet<object>();
            CollectRefs(mc, refs, seen, 0);
            if (mc.info != null) CollectRefs(mc.info, refs, seen, 0);
            foreach (var go in new[] { mc.prefab, mc.info?.weaponPrefab }.Where(g => g != null))
                foreach (var c in go.GetComponentsInChildren<Component>(true)) if (c != null) CollectRefs(c, refs, seen, 0);
            var defs = AllDefs(enc).Where(d => !(d is MissileDefinition) && d.unitPrefab != null && (refs.Contains(d) || refs.Contains(d.unitPrefab))).Distinct().ToList();
            Log.LogInfo($"[Mole] {ck}: componentes [{string.Join(", ", new[] { mc.prefab, mc.info?.weaponPrefab }.Where(g => g != null).SelectMany(g => g.GetComponentsInChildren<Component>(true)).Where(c => c != null && !(c is Transform) && !(c is Renderer) && !(c is MeshFilter)).Select(c => c.GetType().Name).Distinct())}]; unidades referenciadas: {string.Join(", ", defs.Select(d => $"{d.jsonKey} ({d.GetType().Name})"))}");
            var cdef = defs.FirstOrDefault();
            if (cdef == null) Log.LogWarning("[Mole] el montaje no referencia ninguna unidad: no puedo clonar el contenedor.");
            return cdef;
        }

        // Si el contenedor fuera un vehículo, la bodega pediría existencias al cuartel general: los Mole no las necesitan.
        internal static readonly HashSet<UnitDefinition> moleDefs = new HashSet<UnitDefinition>();
        static bool molePatched;
        void PatchMoleSupply()
        {
            if (molePatched) return; molePatched = true;
            var h = new Harmony("bluedragon.nuclearoption.pack.mole");
            void P(Type t, string name, string pre, string post)
            {
                var m = AccessTools.Method(t, name);
                if (m == null) { Log.LogWarning($"[Mole] no existe {t.Name}.{name}."); return; }
                h.Patch(m, pre != null ? new HarmonyMethod(typeof(MolePatches), pre) : null, post != null ? new HarmonyMethod(typeof(MolePatches), post) : null);
            }
            P(typeof(FactionHQ), "CanWithdrawVehicles", null, nameof(MolePatches.CanWithdrawPost));
            P(typeof(FactionHQ), "CanReserveVehicles", nameof(MolePatches.CanReservePre), null);
            P(typeof(FactionHQ), "WithdrawReservedVehicles", nameof(MolePatches.WithdrawPre), null);
            P(typeof(CargoManagerUI), "NeedAirbaseSupplyCheck", null, nameof(MolePatches.NeedSupplyPost));
            Log.LogInfo("[Mole] el contenedor es un vehículo: los Mole no consumen existencias del cuartel general.");
        }

        void MakeMole(Encyclopedia enc, WeaponMount mc, UnitDefinition cdef, string key, string shortName, string longName, GameObject missile, int count, int salvo, float range, bool los, float turn, float vmax, float accel, string desc)
        {
            var def = Instantiate(cdef); def.name = key; def.jsonKey = key; def.unitName = longName;
            def.unitPrefab = Instantiate(cdef.unitPrefab, holder.transform); def.unitPrefab.name = key;
            var info = mc != null && mc.info != null ? Instantiate(mc.info) : null;
            if (info != null) { info.name = "WI_" + key; info.weaponName = longName; info.shortName = shortName; info.description = string.Format(desc, count, range / 1000f, salvo); }
            var map = new Dictionary<UnityEngine.Object, UnityEngine.Object> { { cdef, def }, { cdef.unitPrefab, def.unitPrefab } };
            if (info != null) map[mc.info] = info;
            if (info != null && mc.info.weaponPrefab != null)
            {
                info.weaponPrefab = Instantiate(mc.info.weaponPrefab, holder.transform); info.weaponPrefab.name = key + "_cargo";
                map[mc.info.weaponPrefab] = info.weaponPrefab;
            }
            WeaponMount mount = null;
            if (mc != null)
            {
                mount = Instantiate(mc); mount.name = key + "_mount"; mount.jsonKey = key + "_mount"; mount.mountName = longName; mount.info = info;
                if (mc.prefab != null) { mount.prefab = Instantiate(mc.prefab, holder.transform); mount.prefab.name = key + "_mountprefab"; }
            }
            else
            {
                try { var fd = AccessTools.Field(typeof(UnitDefinition), "description"); if (fd != null && fd.FieldType == typeof(string)) fd.SetValue(def, string.Format(desc, count, range / 1000f, salvo)); } catch { }
            }
            var seen = new HashSet<object>();
            foreach (var go in new[] { def.unitPrefab, info?.weaponPrefab, mount?.prefab }.Where(g => g != null)) Remap(go, map);
            if (mount != null) Walk(mount, map, seen, 0); if (info != null) Walk(info, map, seen, 0); Walk(def, map, seen, 0);
            def.unitPrefab.GetComponent<Unit>().definition = def;
            var pod = def.unitPrefab.AddComponent<MolePod>();
            pod.missilePrefab = missile; pod.count = count; pod.salvo = salvo; pod.range = range; pod.needLos = los; pod.turnDeg = turn; pod.vmax = vmax; pod.accel = accel;
            pod.apex = B("Mole", "EjectHeightMeters", 15f, "Height the cold launch throws the missile above the container before ignition.").Value;
            added.Add(def); if (mount != null) added.Add(mount);
            pendingDefs.Add(def); moleDefs.Add(def);
            if (mount != null) Log.LogInfo($"[Mole] {longName} ({def.GetType().Name}) con {count} '{missile.name}', ofrecido en {OfferNextTo(enc, mc, mount)} bodegas.");
            else Log.LogInfo($"[Mole] {longName} ({def.GetType().Name}) con {count} '{missile.name}': disponible como carga en las bodegas donde quepa ({def.mass:0} kg).");
        }

        static readonly List<UnitDefinition> pendingDefs = new List<UnitDefinition>();

        // Montajes de 'family' (otra arma) que lanzan este arma: el montaje decide anclajes y tamaño.
        int MountsFrom(Encyclopedia enc, WeaponMount familyBase, MissileWeapon w, string key)
        {
            int offered = 0; bool first = true;
            foreach (var gm in enc.weaponMounts.Where(x => x != null && x.info == familyBase.info).ToList())
            {
                var mm = Instantiate(gm);
                mm.jsonKey = first ? key + "_mount" : key + "_" + gm.jsonKey; mm.name = mm.jsonKey;
                mm.info = w.info; mm.mountName = (gm.mountName ?? "").Replace(familyBase.info.weaponName ?? "\u0000", w.info.weaponName);
                if (gm.prefab != null)
                {
                    mm.prefab = Instantiate(gm.prefab, holder.transform); mm.prefab.name = mm.jsonKey + "_prefab";
                    Remap(mm.prefab, new Dictionary<UnityEngine.Object, UnityEngine.Object> { { gm.info, w.info }, { gm.info.weaponPrefab, w.prefab } });
                }
                offered += OfferNextTo(enc, gm, mm);
                if (first) { w.mount = mm; first = false; } else added.Add(mm);
            }
            return offered;
        }

        void BuildCentinel(Encyclopedia enc)
        {
            if (!B("Centinel", "Enabled", true, "RRCM-3 Centinel: high-altitude radar picket cruise missile.").Value) return;
            var bm = FindMount(enc, B("Centinel", "BaseWeapon", "AGM-99", "Cruise missile cloned (size, mounts).").Value);
            if (bm == null) { Log.LogWarning("[Centinel] sin misil base."); return; }
            var c = CloneWeapon(bm, "NA_RRCM3", "RRCM-3", "RRCM-3 Centinel");
            fBlast.SetValue(c.missile, 5f); c.info.nuclear = false;
            foreach (var sk in c.prefab.GetComponentsInChildren<MissileSeeker>(true)) sk.proximityFuse = false;
            c.prefab.AddComponent<NoGameDetonate>();
            var f = c.prefab.AddComponent<CentinelFlight>();
            f.alt = B("Centinel", "AltitudeMeters", 30000f, "Cruise altitude.").Value;
            f.speed = B("Centinel", "SpeedMs", 240f, "Cruise speed (subsonic).").Value;
            f.orbitR = B("Centinel", "LoiterRadiusMeters", 30000f, "Loiter radius around the marked target.").Value;
            f.endurance = B("Centinel", "EnduranceSeconds", 300f, "Flight endurance.").Value;
            var r = c.prefab.AddComponent<CentinelRadar>();
            r.range = B("Centinel", "RadarRangeMeters", 150000f, "Air/surface radar range.").Value;
            c.info.description = $"Subsonic high-altitude radar picket. Climbs to {f.alt / 1000f:0} km and either flies straight or, with a target marked, loiters {f.orbitR / 1000f:0} km around it. Its air-to-surface radar ({r.range / 1000f:0} km) shares every enemy contact it sees with your faction by data link, so other aircraft and missiles can be guided onto them indirectly. Endurance {f.endurance / 60f:0.#} min.";
            Add(c);
            int cn = OfferNextTo(enc, bm, c.mount) + Family(enc, c);
            var gpon = FindMount(enc, "GPO-N (1.5kt)");
            if (gpon != null) foreach (var gm in enc.weaponMounts.Where(x => x != null && x.info == gpon.info).ToList()) cn += OfferNextTo(enc, gm, c.mount);
            Log.LogInfo($"Centinel basado en '{bm.info.weaponName}' ofrecido en {cn} anclajes (familia {bm.info.weaponName} y GPO-N).");
            Reskin(c, Models.Centinel());
        }

        void BuildDandelion(Encyclopedia enc)
        {
            if (!B("Dandelion", "Enabled", true, "HSAAM-S20 Dandelion: hypersonic AAM that bursts into kinetic darts.").Value) return;
            var scythe = FindMount(enc, B("Dandelion", "GuidanceFrom", "AAM-29", "Radar AAM cloned for guidance, HUD and range.").Value);
            var tusko = FindMount(enc, B("Dandelion", "SizeFrom", "Tusko", "Weapon whose mounts (size and hardpoints) the Dandelion uses.").Value);
            var dartBase = FindMount(enc, "AGM-48");
            if (scythe == null || tusko == null || dartBase == null) { Log.LogWarning("[Dandelion] faltan armas base."); return; }
            float sRange = 0f;
            try { sRange = M(scythe).CalcRange(250f, 6000f, 6000f, 200000f, 0f, out _); } catch (Exception e) { Log.LogWarning("[Dandelion] CalcRange: " + e.Message); }
            float frac = B("Dandelion", "RangeVsScythe", 0.75f, "Powered range relative to the Scythe.").Value;
            float burn = B("Dandelion", "RangeMeters", 0f, "Powered range. 0 = Scythe range × RangeVsScythe (60 km if not computable).").Value;
            if (burn <= 0f) burn = sRange > 1000f ? sRange * frac : 60000f;

            var dart = CloneWeapon(dartBase, "NA_DANDELION_DART", "Dandelion dart", "Dandelion dart");
            KillMotors(dart.missile); SetMass(dart, B("Dandelion", "DartMassKg", 2f, "Mass of each 40 mm kinetic dart.").Value);
            MakeKinetic(dart); dart.info.hideInDisplay = true; added.Add(dart.def);
            Reskin(dart, Models.Dart40());

            var d = CloneWeapon(scythe, "NA_HSAAM_S20", "HSAAM-S20", "HSAAM-S20 Dandelion");
            fBlast.SetValue(d.missile, 1f);
            foreach (var sk in d.prefab.GetComponentsInChildren<MissileSeeker>(true)) sk.proximityFuse = false;
            ScaleFuel(d.missile, frac); // alcance del HUD aproximado al 75 % del Scythe
            var bus = d.prefab.AddComponent<DandelionBus>();
            bus.dartPrefab = dart.prefab; bus.burnRange = burn;
            bus.darts = B("Dandelion", "Darts", 20, "Number of kinetic darts.").Value;
            bus.vmax = B("Dandelion", "MaxSpeedMs", 1900f, "Hypersonic speed once a target is marked.").Value;
            bus.splitAt = B("Dandelion", "BurstDistanceMeters", 1500f, "Distance to the target at which it bursts.").Value;
            bus.spread = B("Dandelion", "NetRadiusMeters", 20f, "Radius of the spiral net of darts as it reaches the target.").Value;
            InertDart.hitRadius = B("Dandelion", "HitRadiusMeters", 5f, "A dart passing this close to the target's centre counts as a hit (aircraft size).").Value;
            d.prefab.AddComponent<NoGameDetonate>();
            d.info.description = $"Radar-guided hypersonic air-to-air missile the size of a Tusko, with {frac * 100f:0}% of the Scythe's range ({burn / 1000f:0} km powered). Once a target is marked it accelerates to Mach {bus.vmax / 343f:0.#}; {bus.splitAt / 1000f:0.#} km from the target it bursts into {bus.darts} 40 mm kinetic darts aimed at the intercept point, which fly on by inertia (pattern radius {bus.spread:0} m).";
            int n = MountsFrom(enc, tusko, d, "NA_HSAAM_S20");
            Add(d);
            Log.LogInfo($"Dandelion: guía de '{scythe.info.weaponName}' (alcance Scythe {sRange / 1000f:0.#} km → {burn / 1000f:0.#} km), montajes de '{tusko.info.weaponName}', ofrecido en {n} anclajes.");
            Reskin(d, Models.Dandelion(), tusko.info.weaponPrefab);
        }

        // ---------------- cañones: GAU-15X Repeater y SGAU-60 Splinter ----------------
        static readonly FieldInfo gFireRate = AccessTools.Field(typeof(Gun), "fireRate"), gMagCap = AccessTools.Field(typeof(Gun), "magazineCapacity"),
            gMags = AccessTools.Field(typeof(Gun), "magazines"), gGuided = AccessTools.Field(typeof(Gun), "guidedProjectile"),
            gSpread = AccessTools.Field(typeof(Gun), "bulletSpread"), gStartLoaded = AccessTools.Field(typeof(Gun), "startLoaded");

        // Sonido: copia los clips, el tono y el volumen de un cañón del juego (y el ajuste de sus fuentes de audio).
        static readonly string[] gunSoundFields = { "fireSounds", "fireStart", "fireSustained", "fireEnd", "volume", "pitch", "pitchVariation", "modifyPitch", "startPitchMultiplier", "pitchClimbRate", "startPitch" };
        static Gun[] allGuns;
        static Gun FindGun(string namePart)
        {
            if (allGuns == null)
            {
                allGuns = Resources.FindObjectsOfTypeAll<Gun>().Where(g => g != null && g.info != null).ToArray();
                Log.LogInfo("[Guns] cañones del juego: " + string.Join(", ", allGuns.Select(g => g.info.weaponName).Distinct().OrderBy(x => x)));
            }
            return allGuns.FirstOrDefault(g => g.info.weaponName.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0 && g.GetComponentsInParent<Transform>(true).All(t => t != holder.transform));
        }
        static void CopyGunSound(GameObject dstPrefab, string donorName, string who)
        {
            var src = FindGun(donorName);
            if (src == null) { Log.LogWarning($"[{who}] no encuentro el cañón '{donorName}' para el sonido."); return; }
            var srcSources = AccessTools.Field(typeof(Gun), "sources")?.GetValue(src) as AudioSource[];
            foreach (var g in dstPrefab.GetComponentsInChildren<Gun>(true))
            {
                foreach (var f in gunSoundFields) { var fi = AccessTools.Field(typeof(Gun), f); if (fi != null) fi.SetValue(g, fi.GetValue(src)); }
                var dst = AccessTools.Field(typeof(Gun), "sources")?.GetValue(g) as AudioSource[];
                var a = srcSources?.FirstOrDefault(x => x != null);
                if (a != null && dst != null)
                    foreach (var d in dst.Where(x => x != null))
                    {
                        d.volume = a.volume; d.minDistance = a.minDistance; d.maxDistance = a.maxDistance; d.rolloffMode = a.rolloffMode;
                        d.spatialBlend = a.spatialBlend; d.dopplerLevel = a.dopplerLevel; d.spread = a.spread; d.priority = a.priority;
                        if (a.outputAudioMixerGroup != null) d.outputAudioMixerGroup = a.outputAudioMixerGroup;
                        if (a.rolloffMode == AudioRolloffMode.Custom) d.SetCustomCurve(AudioSourceCurveType.CustomRolloff, a.GetCustomCurve(AudioSourceCurveType.CustomRolloff));
                    }
            }
            Log.LogInfo($"[{who}] sonido de '{src.info.weaponName}'.");
        }

        WeaponMount CloneGun(WeaponMount src, string key, string shortName, string longName, int rounds)
        {
            var info = Instantiate(src.info); info.name = "WI_" + key; info.weaponName = longName; info.shortName = shortName;
            var m = Instantiate(src); m.name = m.jsonKey = key; m.info = info; m.mountName = $"{longName} ({rounds} rounds)";
            m.prefab = Instantiate(src.prefab, holder.transform); m.prefab.name = key + "_prefab";
            Remap(m.prefab, new Dictionary<UnityEngine.Object, UnityEngine.Object> { { src.info, info } });
            foreach (var g in m.prefab.GetComponentsInChildren<Gun>(true)) { gMagCap.SetValue(g, rounds); gMags.SetValue(g, 0); }
            m.ammo = rounds;
            added.Add(m);
            return m;
        }

        void BuildGuns(Encyclopedia enc)
        {
            var pod = enc.weaponMounts.FirstOrDefault(x => x != null && x.jsonKey == B("Guns", "PodFrom", "gunpod_20mm", "Gun pod cloned for the new guns (container and hardpoints).").Value);
            var hmg = enc.weaponMounts.FirstOrDefault(x => x != null && x.jsonKey == "Gunpod12.7mm") ?? enc.weaponMounts.FirstOrDefault(x => x?.info != null && x.info.gun && x.info.weaponName.Contains("12.7"));
            if (pod == null || pod.prefab == null || pod.prefab.GetComponentInChildren<Gun>(true) == null || hmg == null) { Log.LogWarning("[Guns] falta el contenedor de 20 mm o la ametralladora de 12,7 mm."); return; }
            var p = pod.info; var q = hmg.info;
            Log.LogInfo($"[Guns] referencia 20mm: v0 {p.muzzleVelocity:0}, perforación {p.pierceDamage}, explosión {p.blastDamage}, masa/disparo {p.massPerRound}, arrastre {p.dragCoef}, grav {p.gravMult}; 12,7mm: v0 {q.muzzleVelocity:0}, perforación {q.pierceDamage}, explosión {q.blastDamage}, masa {q.massPerRound}, arrastre {q.dragCoef}.");

            if (B("Repeater", "Enabled", true, "GAU-15X Repeater: 12.7 mm, 10000 rpm gun pod firing half-second bursts.").Value)
            {
                int rounds = B("Repeater", "Rounds", 2500, "Rounds per pod.").Value;
                var r = CloneGun(pod, "NA_GAU15X", "GAU-15X", "GAU-15X Repeater", rounds);
                var ri = r.info;
                ri.muzzleVelocity = q.muzzleVelocity; ri.dragCoef = q.dragCoef; ri.gravMult = q.gravMult; ri.massPerRound = q.massPerRound;
                ri.pierceDamage = q.pierceDamage * B("Repeater", "DamageVs12_7", 1f, "Damage per round relative to the game's 12.7 mm machine gun.").Value;
                ri.blastDamage = 0f; ri.armorTierEffectiveness = q.armorTierEffectiveness;
                float rpm = B("Repeater", "RoundsPerMinute", 10000f, "Rate of fire.").Value;
                ri.fireInterval = 60f / rpm; ri.costPerRound = q.costPerRound;
                ri.description = $"12.7 mm (.50 BMG) rotary gun pod, {rpm:0} rounds per minute in half-second bursts (~{rpm / 120f:0} rounds each), {rounds} rounds. Non-explosive kinetic ammunition.";
                foreach (var g in r.prefab.GetComponentsInChildren<Gun>(true))
                {
                    gFireRate.SetValue(g, rpm);
                    var lim = g.gameObject.AddComponent<TriggerLimiter>(); lim.burstSeconds = B("Repeater", "BurstSeconds", 0.5f, "Each trigger pull fires a burst this long.").Value;
                }
                r.mass = Mathf.Max(pod.mass - pod.ammo * p.massPerRound, r.emptyMass) + rounds * ri.massPerRound;
                CopyGunSound(r.prefab, B("Repeater", "SoundFrom", "20mm Rotary Cannon", "Game gun whose sound it uses (part of its name).").Value, "Repeater");
                float pm = B("Repeater", "SoundPitch", 1.5f, "Speed (and pitch) of the firing sound relative to the donor gun.").Value;
                foreach (var g in r.prefab.GetComponentsInChildren<Gun>(true)) ScaleGunPitch(g, pm);
                Models.ReplaceMountModel(r.prefab, Models.RepeaterPod()); SetMuzzles(r.prefab, Models.RepeaterTip);
                foreach (var g in r.prefab.GetComponentsInChildren<Gun>(true)) g.gameObject.AddComponent<RotaryBarrels>();
                int rn = OfferNextTo(enc, pod, r);
                if (B("Guns", "AnyExternalHardpoint", true, "Offer the Repeater and Splinter on every external aircraft hardpoint, not only where the 20 mm pod goes.").Value) rn += OfferExternal(enc, r, false);
                Log.LogInfo($"[Repeater] {r.mountName} ofrecido en {rn} anclajes (masa {r.mass:0} kg).");
            }

            if (B("Splinter", "Enabled", true, "SGAU-60 Splinter: semi-automatic 40 mm gun whose shells burst into 60 kinetic pellets.").Value)
            {
                int rounds = B("Splinter", "Rounds", 150, "Shells per pod.").Value;
                var dartBase = FindMount(enc, "AGM-48");
                if (dartBase == null) { Log.LogWarning("[Splinter] sin base para el proyectil (AGM-48)."); return; }
                var shell = CloneWeapon(dartBase, "NA_SGAU60_SHELL", "Splinter shell", "SGAU-60 shell");
                KillMotors(shell.missile); SetMass(shell, 0.9f); MakeKinetic(shell); shell.info.hideInDisplay = true; added.Add(shell.def);
                foreach (var sk in shell.prefab.GetComponentsInChildren<MissileSeeker>(true)) sk.enabled = false;
                Reskin(shell, Models.Dart40());

                var sp = CloneGun(pod, "NA_SGAU60", "SGAU-60", "SGAU-60 Splinter", rounds);
                var si = sp.info;
                si.muzzleVelocity = B("Splinter", "ShellVelocityMs", 1400f, "Shell muzzle velocity.").Value;
                si.dragCoef = p.dragCoef; si.gravMult = p.gravMult; si.massPerRound = 0.9f; si.blastDamage = 0f;
                si.pierceDamage = q.pierceDamage * B("Splinter", "PelletDamageVs12_7", 0.5f, "Damage of each 8 mm pellet relative to a 12.7 mm round.").Value;
                float rpm = B("Splinter", "MaxShotsPerMinute", 150f, "Fastest semi-automatic rate.").Value;
                si.fireInterval = 60f / rpm;
                var sh = shell.prefab.AddComponent<SplinterShell>();
                sh.gunInfo = si;
                sh.pellets = B("Splinter", "Pellets", 60, "Pellets per shell.").Value;
                sh.burstBefore = B("Splinter", "BurstDistanceMeters", 100f, "Distance to the marked target at which the shell bursts.").Value;
                sh.netRadius = B("Splinter", "NetRadiusMeters", 6f, "Radius of the spiral of pellets at the target.").Value;
                sh.maxRange = B("Splinter", "MaxRangeMeters", 3000f, "With no target, the shell bursts after this distance.").Value;
                si.description = $"Semi-automatic 40 mm gun pod, {rounds} shells. With a target selected, each shell bursts {sh.burstBefore:0} m before reaching it into {sh.pellets} kinetic 8 mm pellets in a spiral {sh.netRadius * 2f:0} m wide; with no target it bursts after {sh.maxRange / 1000f:0.#} km. One shot per trigger pull.";
                foreach (var g in sp.prefab.GetComponentsInChildren<Gun>(true))
                {
                    gFireRate.SetValue(g, rpm); gGuided.SetValue(g, shell.def); gSpread?.SetValue(g, 0f);
                    var lim = g.gameObject.AddComponent<TriggerLimiter>(); lim.shotsPerPull = 1;
                }
                sp.mass = Mathf.Max(pod.mass - pod.ammo * p.massPerRound, sp.emptyMass) + rounds * si.massPerRound;
                CopyGunSound(sp.prefab, B("Splinter", "SoundFrom", "57mm", "Game gun whose sound it uses (part of its name).").Value, "Splinter");
                Models.ReplaceMountModel(sp.prefab, Models.SplinterPod()); SetMuzzles(sp.prefab, Models.SplinterTip);
                int sn = OfferNextTo(enc, pod, sp);
                if (B("Guns", "AnyExternalHardpoint", true, "").Value) sn += OfferExternal(enc, sp, false);
                Log.LogInfo($"[Splinter] {sp.mountName} ofrecido en {sn} anclajes (masa {sp.mass:0} kg).");
            }
            var fdb = FindMount(enc, "AGM-48");
            if (fdb != null) Safe("Sniper", () => BuildSniper(enc, pod, fdb));
            Safe("HEL", () => BuildHel(enc, pod));
        }

        static void ScaleGunPitch(Gun g, float k)
        {
            foreach (var f in new[] { "pitch", "startPitch" })
            {
                var fi = AccessTools.Field(typeof(Gun), f);
                if (fi != null && fi.FieldType == typeof(float)) fi.SetValue(g, (float)fi.GetValue(g) * k);
            }
        }

        // Lleva las bocas del cañón a la punta del modelo propio.
        static void SetMuzzles(GameObject prefab, Vector3 tip)
        {
            Transform model = prefab.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "NA_Model");
            if (model == null) return;
            foreach (var g in prefab.GetComponentsInChildren<Gun>(true))
                if (AccessTools.Field(typeof(Gun), "muzzles")?.GetValue(g) is Transform[] mz)
                    foreach (var t in mz) if (t != null) { t.position = model.TransformPoint(tip); t.rotation = model.rotation; }
        }

        // ---------------- HEL-L1: láser de alta energía ----------------
        void BuildHel(Encyclopedia enc, WeaponMount pod)
        {
            if (!B("HEL", "Enabled", true, "HEL-L1: high-energy laser pod on central external hardpoints.").Value) return;
            var h = CloneGun(pod, "NA_HELL1", "HEL-L1", "HEL-L1 laser", 100);
            h.mountName = "HEL-L1 laser";
            var hi = h.info; hi.blastDamage = 0f; hi.pierceDamage = 0f; hi.fireInterval = 0.1f;
            float range = B("HEL", "MaxRangeMeters", 10000f, "Maximum range of the beam.").Value;
            WideTargeting(enc, hi, range);
            float severe = B("HEL", "SevereDamageSeconds", 3f, "Seconds on the same part of a target to leave it badly damaged (red); after that it is destroyed.").Value;
            var lasers = Resources.FindObjectsOfTypeAll<Laser>();
            var donor = lasers.FirstOrDefault(x => x != null && x.name.IndexOf("EW1", StringComparison.OrdinalIgnoreCase) >= 0) ?? lasers.FirstOrDefault(x => x != null);
            foreach (var g in h.prefab.GetComponentsInChildren<Gun>(true))
            {
                var hp = g.gameObject.AddComponent<HelPod>();
                hp.range = range; hp.severeS = severe;
                hp.fullRange = B("HEL", "FullPowerRangeMeters", 5000f, "Up to this distance the beam does full damage; it fades to nothing at the maximum range.").Value;
                hp.coneDeg = B("HEL", "AimConeDegrees", 15f, "The beam reaches a selected target within this angle of the pod's axis (no moving parts).").Value;
                hp.capKJ = B("HEL", "CapacitorKJ", 9000f, "Energy stored in the pod's capacitor, kJ.").Value;
                hp.beamKW = B("HEL", "BeamPowerKW", 1500f, "Power drawn while firing, kW.").Value;
                hp.drawKW = B("HEL", "RechargeFromAircraftKW", 150f, "Power drawn from the aircraft's accumulator to recharge, kW.").Value;
                hp.rechargeS = B("HEL", "FullRechargeSeconds", 30f, "Seconds to recharge the capacitor from empty; the pod's own generator makes up what the aircraft does not supply.").Value;
                hp.earlyHPs = B("HEL", "DamageBeforeSevere", 75f, "Damage (out of 100 hit points) done to a part during the first SevereDamageSeconds on it.").Value / Mathf.Max(severe, 0.1f);
                hp.lateHPs = B("HEL", "DamagePerSecondAfter", 60f, "Damage per second (out of 100 hit points) once past SevereDamageSeconds.").Value;
                hp.armoredMult = B("HEL", "ArmoredTargetFactor", 0.35f, "Damage multiplier against armoured vehicles.").Value;
                hp.heatUpS = B("HEL", "HeatPerSecondFiring", 20f, "Heat gained per second of firing, % (100% = overheat).").Value;
                hp.coolS = B("HEL", "CoolingPerSecond", 4f, "Heat lost per second when not firing, %.").Value;
                hp.overheatHPs = B("HEL", "OverheatDamagePerSecond", 8f, "Damage per second to the part carrying the pod while overheated (out of 100 hit points); doubles at 150% heat.").Value;
                if (donor != null)
                {
                    hp.clipStart = Fx.Get<AudioClip>(donor, "fireStart"); hp.clipLoop = Fx.Get<AudioClip>(donor, "fireSustained"); hp.clipEnd = Fx.Get<AudioClip>(donor, "fireEnd");
                    hp.volume = Fx.Get<float>(donor, "volume"); hp.beamColor = Fx.Get<Color>(donor, "color");
                    var src = Fx.Get<AudioSource[]>(donor, "sources")?.FirstOrDefault(x => x != null) ?? donor.GetComponent<AudioSource>();
                    if (src != null) { hp.mixer = src.outputAudioMixerGroup; hp.minDist = src.minDistance; hp.maxDist = src.maxDistance; }
                }
                var lim = g.gameObject.AddComponent<TriggerLimiter>(); lim.hel = hp;
            }
            Models.ReplaceMountModel(h.prefab, Models.HelPod());
            var hk = h.prefab.GetComponentInChildren<HelPod>(true);
            hi.description = $"High-energy laser pod for central external hardpoints. Hold the trigger: the beam reaches a selected target within {hk.coneDeg:0}° of the pod's axis (otherwise straight ahead), full power up to {hk.fullRange / 1000f:0} km and fading out at {range / 1000f:0} km. Kept {severe:0} s on the same part of a target, it leaves it badly damaged; longer, it destroys it. A {hk.capKJ:0} kJ capacitor feeds {hk.beamKW:0} kW (about {hk.capKJ / hk.beamKW:0} s of fire) and recharges fully in {hk.rechargeS:0} s (from the aircraft's accumulator, up to {hk.drawKW:0} kW, and its own generator). Firing heats the pod ({hk.heatUpS:0}%/s, cools {hk.coolS:0}%/s): past 100% it starts damaging the part it hangs from.";
            h.mass = Mathf.Max(pod.mass - pod.ammo * pod.info.massPerRound, h.emptyMass) + B("HEL", "PodExtraMassKg", 400f, "Extra mass of the laser, capacitor and radiators, kg.").Value;
            Log.LogInfo($"[HEL] {h.mountName} ofrecido en {OfferExternal(enc, h, true)} anclajes centrales (masa {h.mass:0} kg; sonido {(donor != null ? donor.name : "ninguno")}).");
        }

        void BuildSniper(Encyclopedia enc, WeaponMount pod, WeaponMount dartBase)
        {
            if (!B("Sniper", "Enabled", true, "GAUSL-20 Sniper: railgun pod on central external hardpoints firing 20 mm hypersonic flechettes.").Value) return;
            int rounds = B("Sniper", "Rounds", 40, "Flechettes per pod.").Value;
            var fl = CloneWeapon(dartBase, "NA_GAUSL20_FLECHETTE", "Sniper flechette", "GAUSL-20 flechette");
            KillMotors(fl.missile); SetMass(fl, 2f); MakeKinetic(fl); fl.info.hideInDisplay = true; added.Add(fl.def);
            foreach (var sk in fl.prefab.GetComponentsInChildren<MissileSeeker>(true)) sk.enabled = false;
            Reskin(fl, Models.Flechette());

            var sn = CloneGun(pod, "NA_GAUSL20", "GAUSL-20", "GAUSL-20 Sniper", rounds);
            var si = sn.info;
            float speed = B("Sniper", "MuzzleVelocityMs", 3200f, "Flechette speed relative to the aircraft (Mach 9 ≈ 3100 m/s).").Value;
            si.muzzleVelocity = speed; si.dragCoef = 0f; si.gravMult = 0f; si.massPerRound = 2f; si.blastDamage = 0f; si.pierceDamage = 0f;
            WideTargeting(enc, si, 20000f);
            var ff = fl.prefab.AddComponent<SniperFlechette>();
            ff.gunInfo = si; ff.speed = speed;
            ff.range = B("Sniper", "MaxRangeMeters", 20000f, "Maximum range; past it the flechette is removed.").Value;
            ff.sideDeg = B("Sniper", "GimbalDegrees", 5f, "Gimbal freedom left, right and down, degrees.").Value;
            ff.upDeg = B("Sniper", "GimbalUpDegrees", 1.5f, "Gimbal freedom upwards (limited by the fuselage), degrees.").Value;
            ff.correctionG = B("Sniper", "CorrectionG", 10f, "Small in-flight correction toward the updated intercept point, g (0 = none).").Value;
            ff.rodKg = B("Sniper", "ImpactMassKg", 5f, "Mass that strikes the target (energy E=½mv²).").Value;
            ff.hitRadius = B("Sniper", "HitDistanceMeters", 5f, "Passing this close to the target's centre counts as a hit.").Value;
            float shotKJ = B("Sniper", "ShotEnergyKJ", 600f, "Energy per shot, kJ.").Value;
            float capKJ = B("Sniper", "PodCapacitorKJ", 3000f, "Energy stored in the pod's own capacitor, kJ.").Value;
            float drawKW = B("Sniper", "RechargeFromAircraftKW", 150f, "Power drawn from the aircraft's accumulator to recharge the pod, kW.").Value;
            float ownKW = B("Sniper", "OwnGeneratorKW", 25f, "Recharge without an aircraft accumulator, kW.").Value;
            si.fireInterval = 1f;
            si.description = $"Railgun pod for central external hardpoints firing 20 mm tungsten flechettes at {speed:0} m/s, {rounds} rounds, {range(ff.range)} range. With a target selected, its narrow gimbal (±{ff.sideDeg:0}°, {ff.upDeg:0.#}° up) aims at the intercept point: fired inside that angle, the flechette meets the target. Each shot takes {shotKJ:0} kJ from its {capKJ:0} kJ capacitor, recharged from the aircraft's accumulator ({drawKW:0} kW). Any target type; one shot per trigger pull; recoil shakes the aircraft slightly.";
            foreach (var g in sn.prefab.GetComponentsInChildren<Gun>(true))
            {
                gFireRate.SetValue(g, 60f); gGuided.SetValue(g, fl.def); gSpread?.SetValue(g, 0f);
                var pd = g.gameObject.AddComponent<SniperPod>();
                pd.shotKJ = shotKJ; pd.capKJ = capKJ; pd.drawKW = drawKW; pd.ownKW = ownKW; pd.speed = speed; pd.sideDeg = ff.sideDeg; pd.upDeg = ff.upDeg;
                pd.recoilMs = B("Sniper", "RecoilMs", 0.4f, "Speed the aircraft loses per shot, m/s.").Value;
                pd.shakeDegS = B("Sniper", "ShakeDegPerSecond", 2.5f, "Strength of the shake after each shot, deg/s.").Value;
                var lim = g.gameObject.AddComponent<TriggerLimiter>(); lim.shotsPerPull = 1; lim.energy = pd;
            }
            Models.ReplaceMountModel(sn.prefab, Models.SniperPod());
            CopyGunSound(sn.prefab, B("Sniper", "SoundFrom", "Railgun", "Game gun whose sound it uses (part of its name).").Value, "Sniper");
            sn.mass = Mathf.Max(pod.mass - pod.ammo * pod.info.massPerRound, sn.emptyMass) + B("Sniper", "PodExtraMassKg", 250f, "Extra mass of the rails and capacitor, kg.").Value + rounds * si.massPerRound;
            Log.LogInfo($"[Sniper] {sn.mountName} ofrecido en {OfferExternal(enc, sn, true)} anclajes centrales (masa {sn.mass:0} kg).");
        }
        static string range(float m) => $"{m / 1000f:0} km";

        // ---------------- KEW-AAM Saeta: dardo cinético aire-aire ----------------
        void BuildSaeta(Encyclopedia enc)
        {
            if (!B("Saeta", "Enabled", true, "KEW-AAM Saeta: kinetic air-to-air missile on Scimitar hardpoints.").Value) return;
            var sc = FindMount(enc, B("Saeta", "BaseWeapon", "AAM-36", "Air-to-air missile cloned (size, hardpoints, seeker and guidance).").Value);
            if (sc == null) { Log.LogWarning("[Saeta] sin misil base (AAM-36 Scimitar)."); return; }
            float cr = 0f;
            try { cr = M(sc).CalcRange(250f, 6000f, 6000f, 200000f, 0f, out _); } catch (Exception e) { Log.LogWarning($"[Saeta] CalcRange: {e.Message}"); }
            var w = CloneWeapon(sc, "NA_KEW_AAM", "Saeta", "KEW-AAM Saeta");
            MakeKinetic(w);
            var f = w.prefab.AddComponent<SaetaFlight>();
            f.vmax = B("Saeta", "MaxSpeedMs", 2401f, "Top speed (Mach 7 = 2401 m/s).").Value;
            f.burn = B("Saeta", "BurnSeconds", 6f, "Seconds of flight to reach top speed.").Value;
            float rr = B("Saeta", "RangeFraction", 0.8f, "Powered range as a fraction of the base missile's range.").Value;
            float rm = B("Saeta", "RangeMeters", 0f, "Powered range override (0 = automatic).").Value;
            f.range = rm > 0f ? rm : (cr > 1000f ? cr * rr : 0f); f.rangeRef = M(sc); f.rangeFrac = rr;
            f.maxG = B("Saeta", "CruiseMaxG", 60f, "Maximum lateral acceleration before the terminal phase, g.").Value;
            f.terminalG = B("Saeta", "TerminalMaxG", 120f, "Maximum lateral acceleration in the terminal phase, g.").Value;
            f.terminalRange = B("Saeta", "TerminalRangeMeters", 8000f, "Distance at which the terminal phase starts (seeker locked on the real target).").Value;
            f.maxTurnDeg = B("Saeta", "MaxTurnDegS", 40f, "Maximum turn rate at low speed, deg/s.").Value;
            f.rodKg = B("Saeta", "ImpactMassKg", 25f, "Mass that strikes the target (energy E=½mv²).").Value;
            f.trackTolerance = B("Saeta", "TrackToleranceMeters", 300f, "Terminal phase only if the seeker's aim point is this close to the real target (otherwise it is following chaff).").Value;
            f.hitRadius = B("Saeta", "HitDistanceMeters", 8f, "Passing this close to the target's centre counts as a hit.").Value;
            w.info.description = $"Kinetic air-to-air missile the size of the {sc.info.weaponName} with its seeker and guidance (data link, active radar terminal). No warhead: it reaches Mach {f.vmax / 343f:0.#} {f.burn:0} s after launch and destroys the target by impact energy (E=½mv²) of its {f.rodKg:0} kg tungsten nose. Powered range {(f.range > 0f ? $"{f.range / 1000f:0.#} km" : $"{rr * 100f:0}% of the {sc.info.weaponName}'s")}, then it coasts unguided.";
            Add(w);
            Log.LogInfo($"[Saeta] basada en '{sc.info.weaponName}' (alcance calculado {cr / 1000f:0.#} km, propulsado {f.range / 1000f:0.#} km) ofrecida en {OfferNextTo(enc, sc, w.mount) + Family(enc, w)} anclajes.");
            Reskin(w, Models.Saeta());
        }

        // ---------------- AVAACM: misiles de crucero lanzamisiles aire-aire ----------------
        void BuildAvaacm(Encyclopedia enc)
        {
            var tusko = FindMount(enc, B("AVAACM", "SizeFrom", "Tusko-B", "Weapon whose mounts (size and hardpoints) the AVAACM use.").Value);
            var body = FindMount(enc, B("AVAACM", "FlightBase", "AGM-99", "Cruise missile cloned for the flying body, HUD and effects.").Value);
            if (tusko == null || body == null) { Log.LogWarning("[AVAACM] faltan armas base (Tusko-B / AGM-99)."); return; }
            if (B("Sickle", "Enabled", true, "AVAACM-2M29 Sickle: high-altitude cruise missile carrying 2 AAM-29 Scythe.").Value)
                MakeAvaacm(enc, tusko, body, "NA_AVAACM_2M29", "2M29 Sickle", "AVAACM-2M29 Sickle", "Sickle", "AAM-29", 2,
                    30000f, 400f, 400f, 300f, 100000f, false, 0f, Models.Sickle());
            if (B("Sierra2", "Enabled", true, "AVAACM-4S Sierra 2: stealthy cruise missile carrying 4 IR missiles.").Value)
                MakeAvaacm(enc, tusko, body, "NA_AVAACM_4S", "4S Sierra 2", "AVAACM-4S Sierra 2", "Sierra2", "IRM-S2", 4,
                    10000f, 500f, 900f, 420f, 60000f, true, 30f, Models.Sierra2());
        }

        void MakeAvaacm(Encyclopedia enc, WeaponMount tusko, WeaponMount body, string key, string shortName, string longName, string sec,
            string childDef, int ammoDef, float altDef, float cruiseKmh, float dashKmh, float endDef, float radarDef, bool stealth, float warheadDef, ModelSpec model)
        {
            var child = FindMount(enc, B(sec, "Missile", childDef, "Air-to-air missile carried and launched.").Value);
            if (child == null) { Log.LogWarning($"[{sec}] no encuentro el misil '{childDef}'."); return; }
            float cr = 0f;
            try { cr = M(child).CalcRange(250f, 6000f, 6000f, 200000f, 0f, out _); } catch (Exception e) { Log.LogWarning($"[{sec}] CalcRange: {e.Message}"); }
            var w = CloneWeapon(body, key, shortName, longName);
            float warhead = B(sec, "WarheadKg", warheadDef, "Own explosive charge, kg TNT (0 = none).").Value;
            fBlast.SetValue(w.missile, Mathf.Max(warhead, 1f));
            w.info.nuclear = false; w.info.strategic = false; w.info.overHorizon = true;
            foreach (var sk in w.prefab.GetComponentsInChildren<MissileSeeker>(true)) sk.proximityFuse = false;
            w.prefab.AddComponent<NoGameDetonate>();
            SetMass(w, Mathf.Max(DefMass(tusko), 100f));
            var d = w.prefab.AddComponent<AvaacmDrone>();
            d.label = sec; d.stealth = stealth; d.warhead = warhead > 0f; d.ram = stealth;
            d.childPrefab = child.info.weaponPrefab;
            d.ammo = B(sec, "Missiles", ammoDef, "Missiles carried.").Value;
            d.cruiseAlt = B(sec, "CruiseAltitudeMeters", altDef, "Cruise altitude.").Value;
            d.cruiseSpeed = B(sec, "CruiseSpeedKmh", cruiseKmh, "Cruise speed, km/h.").Value / 3.6f;
            d.dashSpeed = B(sec, "DashSpeedKmh", dashKmh, "Pursuit / intercept speed, km/h.").Value / 3.6f;
            d.endurance = B(sec, "EnduranceSeconds", endDef, "Fuel endurance at cruise speed and altitude (the initial climb uses a booster).").Value;
            d.climbRate = B(sec, "BoostClimbRateMs", 200f, "Climb rate of the launch booster up to cruise altitude.").Value;
            float lr = B(sec, "LaunchRangeMeters", 0f, "Missile launch range. 0 = automatic from the carried missile's range.").Value;
            d.launchRange = lr > 0f ? lr : (cr > 1000f ? cr * (stealth ? 0.6f : 0.8f) : 0f);
            d.rangeRef = M(child); d.rangeFrac = stealth ? 0.6f : 0.8f; d.rangeFallback = stealth ? 6000f : 45000f;
            d.searchR = B(sec, "SearchRadiusMeters", stealth ? radarDef : 20000f, "After a kill: radius around it where it looks for the next enemy aircraft.").Value;
            d.loiterR = B(sec, "LoiterRadiusMeters", stealth ? 20000f : 6000f, "Orbit radius while loitering after a kill.").Value;
            d.guardR = B(sec, "GuardOrbitMeters", 20000f, "Orbit radius around a marked ground or naval unit.").Value;
            d.escortDist = B(sec, "EscortDistanceMeters", 1000f, "Distance kept from a marked friendly aircraft.").Value;
            d.weaveDeg = B(sec, "WeaveDegrees", 40f, "Unmarked launch: heading swing either side of the launch direction.").Value;
            d.weavePeriod = B(sec, "WeavePeriodSeconds", 60f, "Unmarked launch: period of the weave.").Value;
            d.dataLink = B(sec, "UseDataLink", true, "Also engage enemy aircraft that friendly sensors are tracking accurately.").Value;
            d.childFromLauncher = B(sec, "MissileOwnerIsLauncher", false, "Missiles it fires belong to the launching aircraft (true) or to itself (false).").Value;
            if (stealth)
            {
                d.lowAgl = B(sec, "LowLevelMeters", 60f, "Terrain-following height during the stealthy approach.").Value;
                d.evadeSeconds = B(sec, "EvadeSeconds", 10f, "Time it breaks away after firing before attacking again.").Value;
                d.pulseEvery = B(sec, "RadarPulseEverySeconds", 8f, "Radar silent approach: seconds between radar pulses when no friendly sensor tracks the target.").Value;
                d.pulseLength = B(sec, "RadarPulseSeconds", 2f, "Length of each radar pulse.").Value;
                d.ramRadius = B(sec, "RamRadiusMeters", 12f, "Out of missiles: detonates its charge this close to the target.").Value;
                d.gLimit = 60f;
            }
            var r = w.prefab.AddComponent<AvaacmRadar>();
            r.range = B(sec, "RadarRangeMeters", radarDef, "Own radar range.").Value;
            r.coneDeg = B(sec, "RadarConeDegrees", 60f, "Radar field of view, degrees either side of the nose.").Value;
            WideTargeting(enc, w.info, B("AVAACM", "MarkRangeMeters", 200000f, "Maximum range at which targets can be marked for the AVAACM.").Value);
            string cn = child.info.weaponName;
            w.info.description = stealth
                ? $"Stealthy subsonic jet cruise missile the size of a Tusko-B with its own radar ({r.range / 1000f:0} km) and {d.ammo} {cn}. Cruises at up to {d.cruiseAlt / 1000f:0} km and {d.cruiseSpeed * 3.6f:0} km/h ({d.endurance / 60f:0} min of fuel), up to {d.dashSpeed * 3.6f:0} km/h when intercepting. Behaves like the Sickle (marked enemy aircraft: hunts it; ground or naval unit: orbits {d.guardR / 1000f:0} km from it; friendly aircraft: escorts it at {d.escortDist / 1000f:0.#} km; no mark: weaves along the launch direction searching). When its radar finds an aircraft it drops to {d.lowAgl:0} m, follows the terrain with its radar off (pulsing it only when no friendly sensor tracks the target), fires once in range, breaks away and attacks again until the target is destroyed. Out of missiles it rams an aircraft it can catch, or dives at full speed on a ground target in reach (radars first), with its {warhead:0} kg charge; otherwise it loiters and self-destructs when out of fuel."
                : $"Subsonic jet cruise missile the size of a Tusko-B with its own radar ({r.range / 1000f:0} km) and {d.ammo} {cn}. A booster takes it to {d.cruiseAlt / 1000f:0} km, where it cruises at {d.cruiseSpeed * 3.6f:0} km/h with {d.endurance / 60f:0} min of fuel. Marked enemy aircraft: tracks it and fires when in range, again if the target evades; after the kill it loiters looking for enemy aircraft within {d.searchR / 1000f:0} km. Marked ground or naval unit (friend or foe): orbits {d.guardR / 1000f:0} km from it and engages enemy aircraft in range. Marked friendly aircraft: escorts it at {d.escortDist / 1000f:0.#} km. No mark: weaves along the launch direction searching. Out of missiles it keeps sharing radar contacts by data link until its fuel runs out.";
            int n = MountsFrom(enc, tusko, w, key);
            Add(w);
            if (B("AVAACM", "OnHeavyHardpoints", true, "Also offer the AVAACM on the large hardpoints that carry the quasi-ballistic missiles (Porcupine, Bomblet, HydraShock).").Value)
            {
                var heavy = MissileMounts(enc).Where(m => IsBallistic(m) && !m.info.nuclear && !m.info.strategic && !added.Contains(m)).OrderByDescending(m => DefMass(m)).FirstOrDefault();
                if (heavy != null) n += OfferByMass(enc, w, DefMass(heavy) * 0.6f);
            }
            Log.LogInfo($"[{sec}] {longName}: cuerpo de '{body.info.weaponName}', montajes de '{tusko.info.weaponName}', {d.ammo}x '{cn}' (alcance calculado {cr / 1000f:0.#} km), ofrecido en {n} anclajes.");
            Reskin(w, model, tusko.info.weaponPrefab);
            w.prefab.AddComponent<WingDeploy>();
            w.prefab.AddComponent<BayDoors>();
            if (B("AVAACM", "TwinRacks", true, "Also offer double racks (x2) on the external hardpoints.").Value)
                Log.LogInfo($"[{sec}] racks dobles en {TwinRacks(enc, w)} anclajes.");
        }

        // Marcado amplio: aire, tierra, mar, aliados y más allá del horizonte.
        void WideTargeting(Encyclopedia enc, WeaponInfo dst, float maxRange)
        {
            CopyAirTargeting(enc, dst);
            var tr = dst.targetRequirements;
            tr.lineOfSight = false; tr.minAltitude = -1000f; tr.maxAltitude = 100000f; tr.maxSpeed = Mathf.Max(tr.maxSpeed, 5000f);
            tr.minRange = 0f; tr.maxRange = Mathf.Max(tr.maxRange, maxRange); tr.minIR = 0f; tr.minRadar = 0f; tr.minValue = 0f; tr.minAlignment = -1f; tr.minOwnerSpeed = 0f;
            dst.targetRequirements = tr;
            Log.LogInfo($"[AVAACM] marcado de {dst.weaponName}: {Fmt(tr)}");
        }

        static bool IsBallistic(WeaponMount m) => m.info.weaponPrefab.GetComponentInChildren<BallisticMissileGuidance>(true) != null;

        MissileWeapon BuildMirv(Encyclopedia enc, out WeaponMount baseMount)
        {
            baseMount = string.IsNullOrEmpty(cMirvBase.Value)
                ? MissileMounts(enc).Where(IsBallistic).OrderByDescending(m => ((MissileDefinition)M(m).definition).mass).FirstOrDefault()
                : FindMount(enc, cMirvBase.Value);
            if (baseMount == null) { Log.LogWarning("No hay misil balístico base para el MIRV."); return null; }

            // vehículo de reentrada
            // los efectos de explosión salen del prefab: el RV se clona de la variante nuclear del balístico si existe
            var bm = baseMount;
            var rvBase = MissileMounts(enc).Where(m => IsBallistic(m) && m.info.nuclear && Yield(M(m)) >= 1e6f)
                .OrderBy(m => (m.info.weaponName ?? "").StartsWith(bm.info.weaponName ?? "\u0000") ? 0 : 1).ThenBy(m => Yield(M(m))).FirstOrDefault() ?? baseMount;
            Log.LogInfo($"RV del MIRV basado en '{rvBase.info.weaponName}'.");
            var rv = CloneWeapon(rvBase, "NA_MIRV_RV", "Mk21A", $"Mk21A RV ({Mathf.Min(cMirvRvKt.Value, 10f):0.#} kt)");
            fBlast.SetValue(rv.missile, Mathf.Min(cMirvRvKt.Value, 10f) * 1e6f); // máximo 10 kt por cabeza
            SetMass(rv, cMirvRvMass.Value);
            KillMotors(rv.missile);
            rv.info.hideInDisplay = true; rv.info.nuclear = true;
            Reskin(rv, Models.Rv());
            foreach (var g in rv.prefab.GetComponentsInChildren<BallisticMissileGuidance>(true))
                AccessTools.Field(typeof(BallisticMissileGuidance), "airburstHeight")?.SetValue(g, cMirvBurst.Value);
            rv.prefab.AddComponent<AirburstFuse>().height = cMirvBurst.Value;
            added.Add(rv.def); // el RV no necesita montaje

            // bus
            var bus = CloneWeapon(baseMount, "NA_TRIDENT2", "UGM-133N", $"UGM-133N Trident II ({cMirvCount.Value}x{Mathf.Min(cMirvRvKt.Value, 10f):0.#} kt MIRV)");
            fBlast.SetValue(bus.missile, 1f);
            bus.info.nuclear = true;
            bus.info.description = $"Ballistic missile carrying {cMirvCount.Value} independently targetable {Mathf.Min(cMirvRvKt.Value, 10f):0.#} kt reentry vehicles. The bus releases them during descent; each one airbursts about {cMirvBurst.Value:0} m above the ground.";
            var mb = bus.prefab.AddComponent<MirvBus>();
            mb.rvPrefab = rv.prefab; mb.count = cMirvCount.Value; mb.spread = cMirvSpread.Value;
            Add(bus);
            Log.LogInfo($"MIRV basado en '{baseMount.info.weaponName}' ofrecido en {OfferNextTo(enc, baseMount, bus.mount) + Family(enc, bus)} anclajes.");

            mirvMount = bus.mount; mirvWeapon = bus; mirvMinMass = DefMass(baseMount) * 0.6f;
            ApplyExtraHardpoints(enc);
            Log.LogInfo($"MIRV en anclajes grandes: {OfferByMass(enc, bus, DefMass(baseMount) * 0.6f)}.");
            return bus;
        }

        WeaponMount mirvMount;
        MissileWeapon mirvWeapon; float mirvMinMass;
        void ApplyExtraHardpoints(Encyclopedia enc)
        {
            if (mirvMount == null) return;
            foreach (var entry in cMirvAircraft.Value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = entry.Split(':'); if (kv.Length != 2) continue;
                var ac = enc.aircraft.FirstOrDefault(a => a != null && a.jsonKey == kv[0].Trim());
                var wm = ac?.unitPrefab?.GetComponentInChildren<WeaponManager>(true);
                if (wm == null) continue;
                foreach (var s in kv[1].Split(','))
                    if (int.TryParse(s.Trim(), out int idx) && idx >= 0 && idx < wm.hardpointSets.Length)
                    {
                        var hs = wm.hardpointSets[idx];
                        if (hs.weaponOptions.Any(o => o != null && o.info == mirvMount.info)) continue;
                        var d = mirvWeapon != null ? DonorFor(enc, hs, mirvMinMass) : null;
                        var c = d != null ? DonorClone(mirvWeapon, d) : null;
                        hs.weaponOptions.Add(c ?? mirvMount);
                    }
            }
        }

        // Anula la aerodinámica y el control del misil base en esta instancia (sin sustentación, resistencia ni par):
        // para los misiles cuyo vuelo integra el mod, así el juego no les añade fuerzas entre paso y paso.
        static readonly string[] aeroZero = { "finArea", "currentFinArea", "supersonicDrag", "torque", "maxTurnRate", "uprightPreference" };
        internal static void NeutralizeAero(Missile m)
        {
            if (m == null) return;
            foreach (var f in aeroZero) { var fi = AccessTools.Field(typeof(Missile), f); if (fi != null && fi.FieldType == typeof(float)) fi.SetValue(m, 0f); }
            foreach (var f in new[] { "liftCurve", "dragCurve" }) AccessTools.Field(typeof(Missile), f)?.SetValue(m, AnimationCurve.Constant(0f, 100f, 0f));
            if (m.rb != null) { m.rb.linearDamping = 0f; m.rb.angularDamping = 0f; m.rb.useGravity = false; }
        }

        internal static void KillMotors(Missile m)
        {
            if (!(fMotors.GetValue(m) is Array motors)) return;
            foreach (var mo in motors)
            {
                if (mo == null) continue;
                var t = mo.GetType();
                t.GetField("thrust")?.SetValue(mo, 0f);
                t.GetField("fuelMass")?.SetValue(mo, 0f);
            }
        }

        static void ScaleFuel(Missile m, float mult)
        {
            if (!(fMotors.GetValue(m) is Array motors)) return;
            foreach (var mo in motors)
            {
                if (mo == null) continue;
                var t = mo.GetType();
                var ff = t.GetField("fuelMass"); if (ff != null) ff.SetValue(mo, (float)ff.GetValue(mo) * mult);
                var fb = t.GetField("burnTime"); if (fb != null && fb.FieldType == typeof(float)) fb.SetValue(mo, (float)fb.GetValue(mo) * mult);
            }
        }

        static void ScaleMotors(Missile m, float thrustMult)
        {
            if (!(fMotors.GetValue(m) is Array motors)) return;
            foreach (var mo in motors)
            {
                if (mo == null) continue;
                var t = mo.GetType();
                var ft = t.GetField("thrust"); if (ft != null) ft.SetValue(mo, (float)ft.GetValue(mo) * thrustMult);
                t.GetField("topSpeed")?.SetValue(mo, 299792450f);
            }
        }

        void BuildTel(Encyclopedia enc, MissileWeapon mirv)
        {
            var baseVeh = enc.vehicles.FirstOrDefault(v => v?.unitPrefab != null &&
                v.unitPrefab.GetComponentsInChildren<Weapon>(true).Any(x => x.info == mirv.baseInfo));
            if (baseVeh == null) { Log.LogWarning("Ningún vehículo terrestre lanza el balístico base: sin TEL."); return; }
            var def = Instantiate(baseVeh); def.name = "NA_TEL_TRIDENT"; def.jsonKey = "NA_TEL_TRIDENT";
            def.unitName = baseVeh.unitName + " (Trident II MIRV)";
            def.unitPrefab = Instantiate(baseVeh.unitPrefab, holder.transform); def.unitPrefab.name = def.jsonKey;
            Remap(def.unitPrefab, new Dictionary<UnityEngine.Object, UnityEngine.Object>
                { { mirv.baseInfo, mirv.info }, { baseVeh, def }, { baseVeh.unitPrefab, def.unitPrefab } });
            added.Add(def);
            Log.LogInfo($"TEL creado a partir de '{baseVeh.unitName}'.");
        }

        // ---------------- cinéticas ----------------
        void BuildKinetics(Encyclopedia enc)
        {
            var avBase = string.IsNullOrEmpty(cKinAvBase.Value)
                ? MissileMounts(enc).Where(m => !m.info.nuclear && !m.info.strategic && !IsBallistic(m) && Yield(M(m)) < 500f)
                    .OrderByDescending(m => TopSpeed(M(m))).FirstOrDefault()
                : FindMount(enc, cKinAvBase.Value);
            if (avBase != null)
            {
                var av = CloneWeapon(avBase, "NA_KEW_AV", "KEW-AV", "KEW-AV Lanza");
                SetMass(av, cKinAvMass.Value + Fuel(av.missile));
                ScaleMotors(av.missile, 1f);
                var ks = av.prefab.AddComponent<KineticSprint>();
                ks.vmax = cKinAvSpeed.Value; ks.accel = cKinAvAccel.Value; ks.range = cKinAvRange.Value;
                ks.turnDeg = Config.Bind("Lance", "MaxTurnDegS", 40f, "Maximum turn rate at low speed, deg/s (no angle of attack).").Value;
                ks.maxG = Config.Bind("Lance", "CruiseMaxG", 60f, "Maximum lateral acceleration before the terminal phase, g.").Value;
                ks.terminalG = Config.Bind("Lance", "TerminalMaxG", 120f, "Maximum lateral acceleration in the terminal phase, g.").Value;
                ks.terminalRange = Config.Bind("Lance", "TerminalRangeMeters", 6000f, "Distance to the target at which the terminal phase starts.").Value;
                ks.hitRadius = Config.Bind("Lance", "HitDistanceMeters", 3.5f, "Passing this close to the target's centre counts as a hit (vehicle size).").Value;
                if (fSupDrag != null) fSupDrag.SetValue(av.missile, (float)fSupDrag.GetValue(av.missile) * 0.3f);
                fPierce.SetValue(av.missile, (float)fPierce.GetValue(av.missile) * cKinAvPierce.Value);
                MakeKinetic(av);
                av.info.description = $"Kinetic anti-vehicle missile with {avBase.info.weaponName} guidance. A {cKinAvMass.Value:0} kg inert penetrator accelerated to Mach {cKinAvSpeed.Value / 343f:0.#}; damage comes from E=½mv² on impact. Range {cKinAvRange.Value / 1000f:0} km.";
                Add(av);
                Log.LogInfo($"KEW-AV basado en '{avBase.info.weaponName}' ofrecido en {OfferNextTo(enc, avBase, av.mount) + Family(enc, av)} anclajes.");
                Reskin(av, Models.Lanza());
                if (Config.Bind("Lance", "TwinRacks", true, "Also offer double racks (x2) wherever a single Lanza goes on an external hardpoint.").Value)
                    Log.LogInfo($"[Lanza] racks dobles en {TwinRacks(enc, av)} anclajes.");
            }
            else Log.LogWarning("Sin base para KEW-AV.");

            var tacBase = MissileMounts(enc).Where(IsBallistic).OrderByDescending(m => ((MissileDefinition)M(m).definition).mass).FirstOrDefault();
            if (tacBase != null)
            {
                var tac = CloneWeapon(tacBase, "NA_KEW_TAC", "KEW-T", "KEW-T Martillo");
                MakeKinetic(tac);
                // vuelo guiado por TwoStageKew: los motores del juego se apagan
                float m0 = (float)fMass.GetValue(tac.missile);
                // masa y motores del prefab intactos: el juego calcula con ellos el alcance del HUD; en vuelo manda TwoStageKew
                var ts = tac.prefab.AddComponent<TwoStageKew>();
                ts.apogee = cHamApogee.Value; ts.a1 = cHamBoost.Value; ts.a2 = cHamTerminal.Value;
                ts.vmin = cHamMin.Value; ts.vmax = cHamMax.Value; ts.rodMass = cKinTacMass.Value;
                tac.info.nuclear = false;
                tac.info.description = $"Two-stage kinetic bombardment missile. The main stage climbs to {cHamApogee.Value / 1000f:0} km and separates; the second stage fires during descent, driving a {cKinTacMass.Value:0} kg tungsten rod to at least Mach {cHamMin.Value / 343f:0}. No explosive: damage comes from E=½mv².";
                Add(tac);
                Log.LogInfo($"KEW-T basado en '{tacBase.info.weaponName}' ofrecido en {OfferNextTo(enc, tacBase, tac.mount) + Family(enc, tac) + OfferByMass(enc, tac, DefMass(tacBase) * 0.6f)} anclajes.");
                Reskin(tac, Models.Martillo());
                if (ModelsOn) tac.prefab.AddComponent<StageDrop>().apogee = cHamApogee.Value;
            }
        }

        void BuildSpike(Encyclopedia enc)
        {
            var carBase = FindMount(enc, cSpikeBase.Value);
            var subBase = FindMount(enc, cSpikeSubBase.Value);
            if (carBase == null || subBase == null) { Log.LogWarning("Spike: no encuentro el misil base o el de los submisiles."); return; }
            var sub = CloneWeapon(subBase, "NA_SPIKE_SUB", "Linchpin", "AGR-L Linchpin (submissile)");
            ScaleMotors(sub.missile, cSpikeSubThrust.Value);
            float fuel = Fuel(sub.missile), fm = Mathf.Clamp01(cSpikeSubFuel.Value);
            ScaleFuel(sub.missile, fm);
            SetMass(sub, Mathf.Max(5f, (float)fMass.GetValue(sub.missile) - fuel * (1f - fm)));
            sub.info.hideInDisplay = true;
            Reskin(sub, Models.Linchpin());
            added.Add(sub.def);
            var car = CloneWeapon(carBase, "NA_SPIKE", "MAGM-1010", "MAGM-1010 Spike");
            car.info.description = $"Air-to-ground missile that flies intact until targets are within {cSpikeRange.Value / 1000f:0.#} km (Linchpin range), waits {cSpikeConfirm.Value:0.#} s to gather more and splits into {cSpikeCount.Value} submissiles. With a locked target it attacks that target and ground units within {cSpikeRadius.Value:0} m of it; without a lock, targets inside a {cSpikeCone.Value:0}° forward cone. Submissiles are shared out when there are fewer targets than submissiles. Self-destructs after {cSpikeMaxFlight.Value / 1000f:0.#} km without targets.";
            SubFuse.radius = cSpikeRadius.Value; SubFuse.fuse = cSpikeFuse.Value;
            SubFuse.turnDeg = Config.Bind("Spike", "SubmissileTurnRateDegS", 60f, "Linchpin guidance turn rate, deg/s.").Value;
            var sc = car.prefab.AddComponent<SpikeCarrier>();
            sc.subPrefab = sub.prefab; sc.count = cSpikeCount.Value; sc.delay = cSpikeDelay.Value;
            sc.radius = cSpikeRadius.Value; sc.range = cSpikeRange.Value; sc.halfCone = cSpikeCone.Value * 0.5f;
            sc.confirm = cSpikeConfirm.Value; sc.maxFlight = cSpikeMaxFlight.Value;
            Add(car);
            Log.LogInfo($"Spike basado en '{carBase.info.weaponName}' con submisiles '{subBase.info.weaponName}' ofrecido en {OfferNextTo(enc, carBase, car.mount) + Family(enc, car)} anclajes.");
        }

        static void MakeKinetic(MissileWeapon w)
        {
            fBlast.SetValue(w.missile, 0f);
            fImpactFuse?.SetValue(w.missile, true);
            foreach (var s in w.prefab.GetComponentsInChildren<MissileSeeker>(true)) s.proximityFuse = false;
            foreach (var g in w.prefab.GetComponentsInChildren<BallisticMissileGuidance>(true))
                AccessTools.Field(typeof(BallisticMissileGuidance), "airburstHeight")?.SetValue(g, 0f);
            w.info.nuclear = false;
            Kinetic.Add(w.info);
        }

        // ---------------- registro (encyclopedia + red) ----------------
        static void Register(Encyclopedia enc)
        {
            if (added.Count == 0) return;
            var taken = new HashSet<int>(Resources.FindObjectsOfTypeAll<NetworkIdentity>().Where(n => n != null && n.PrefabHash != 0).Select(n => n.PrefabHash));
            int next = 1;
            foreach (var d in added.OrderBy(KeyOf, StringComparer.Ordinal))
            {
                switch (d)
                {
                    case MissileDefinition md: enc.missiles.Add(md); Encyclopedia.Lookup[md.jsonKey] = md; break;
                    case VehicleDefinition vd when !pendingDefs.Contains(vd): enc.vehicles.Add(vd); Encyclopedia.Lookup[vd.jsonKey] = vd; break;
                    case UnitDefinition od when pendingDefs.Contains(od): AddDefToEncyclopedia(enc, od); Encyclopedia.Lookup[od.jsonKey] = od; break;
                    case WeaponMount wm: enc.weaponMounts.Add(wm); Encyclopedia.WeaponLookup[wm.jsonKey] = wm; wm.Initialize(); break;
                }
                if (d is UnitDefinition ud)
                {
                    var ni = ud.unitPrefab.GetComponent<NetworkIdentity>();
                    if (ni != null) { while (taken.Contains(next)) next++; ni.PrefabHash = next; taken.Add(next); }
                    ud.CacheMass();
                }
                d.LookupIndex = enc.IndexLookup.Count;
                enc.IndexLookup.Add(d);
            }
        }

        static string KeyOf(INetworkDefinition d) => d is UnitDefinition u ? u.jsonKey : ((WeaponMount)d).jsonKey;

        // ---------------- dump ----------------
        void Dump(Encyclopedia enc)
        {
            var sb = new StringBuilder();
            sb.AppendLine("== MONTAJES DE ARMAS ==  key | montaje | arma | flags | blastYield(kg TNT) | kt | pierce | masa | vmax | guía");
            foreach (var m in enc.weaponMounts.Where(x => x != null)) try
            {
                var i = m.info; var mi = i?.weaponPrefab != null ? i.weaponPrefab.GetComponent<Missile>() : null;
                string flags = i == null ? "-" : string.Join(",", new[] { i.nuclear ? "nuclear" : null, i.strategic ? "strategic" : null, i.missile ? "missile" : null, i.bomb ? "bomb" : null, i.glideBomb ? "glide" : null, i.gun ? "gun" : null }.Where(s => s != null));
                string extra = mi == null ? "" :
                    $"{Yield(mi):0.##} | {Yield(mi) / 1e6f:0.####} | {(float)fPierce.GetValue(mi):0.##} | {DefMass(m):0.#} | {TopSpeed(mi):0} | {string.Join("+", mi.GetComponentsInChildren<MissileSeeker>(true).Select(s => s.GetType().Name))}";
                sb.AppendLine($"{m.jsonKey} | {m.mountName} | {i?.weaponName} | {flags} | {extra}");
            } catch (Exception e) { sb.AppendLine($"{m.jsonKey} | ERROR {e.Message}"); }
            sb.AppendLine("\n== AVIONES: anclajes (índice: nombre -> opciones) ==");
            foreach (var ac in enc.aircraft.Where(a => a != null))
            {
                sb.AppendLine($"[{ac.jsonKey}] {ac.unitName}");
                var wm = ac.unitPrefab?.GetComponentInChildren<WeaponManager>(true);
                if (wm?.hardpointSets == null) continue;
                for (int k = 0; k < wm.hardpointSets.Length; k++)
                    sb.AppendLine($"   {k}: {wm.hardpointSets[k]?.name} -> {string.Join(", ", (wm.hardpointSets[k]?.weaponOptions ?? new List<WeaponMount>()).Where(o => o != null).Select(o => o.jsonKey))}");
            }
            sb.AppendLine("\n== VEHÍCULOS / BARCOS CON ARMAS DE MISIL ==");
            foreach (var u in enc.vehicles.Cast<UnitDefinition>().Concat(enc.ships))
            {
                if (u == null || u.unitPrefab == null) continue;
                var ws = u.unitPrefab.GetComponentsInChildren<Weapon>(true).Where(x => x != null && x.info != null).Select(x => x.info.weaponName).Distinct().ToArray();
                if (ws != null && ws.Length > 0) sb.AppendLine($"[{u.jsonKey}] {u.unitName}: {string.Join(", ", ws)}");
            }
            var path = Path.Combine(Paths.BepInExRootPath, "BlueDragonsPack_dump.txt");
            File.WriteAllText(path, sb.ToString());
            Log.LogInfo("Dump escrito en " + path);
        }
    }

    // ---------------- cinética: E = ½·m·v² ----------------
    static class Kinetics
    {
        static readonly FieldInfo fInfo = AccessTools.Field(typeof(Missile), "info");
        static readonly FieldInfo fBlast = AccessTools.Field(typeof(Missile), "blastYield");

        static bool Is(Missile m) => fInfo.GetValue(m) is WeaponInfo wi && Plugin.Kinetic.Contains(wi);

        // En el simulador local: calcula la energía y la codifica en la magnitud de 'normal' para que viaje por la RPC.
        public static void DetonatePre(Missile __instance, ref Vector3 normal)
        {
            if (__instance == null || __instance.disabled || !Is(__instance) || __instance.rb == null) return;
            Vector3 v = __instance.rb.linearVelocity;
            var tgt = __instance.targetID.TryGetUnit(out var u) ? u : null;
            if (tgt != null && tgt.rb != null) v -= tgt.rb.linearVelocity;
            float e = 0.5f * __instance.rb.mass * v.sqrMagnitude * Plugin.KineticEnergyMult;
            float tnt = e / Plugin.J_PER_KG_TNT;
            var n = normal.sqrMagnitude > 1e-8f ? normal.normalized : -v.normalized;
            normal = n * (1f + tnt);
            Plugin.Log.LogInfo($"[Cinética] {__instance.name}: m={__instance.rb.mass:0} kg v={v.magnitude:0} m/s E={e:0.###e0} J = {tnt:0.#} kg TNT ({tnt / 1e6f:0.####} kt)");
        }

        public static void RpcDetonatePre(Missile __instance, ref Vector3 normal)
        {
            if (!Is(__instance)) return;
            float mag = normal.magnitude;
            if (mag <= 1.0001f) return;
            fBlast.SetValue(__instance, mag - 1f);
            normal /= mag;
        }
    }

    // ---------------- MIRV ----------------
    public class MirvBus : MonoBehaviour
    {
        public GameObject rvPrefab;
        public int count = 6;
        public float spread = 1500f;
        Missile m; bool released; float apogee = float.MinValue;

        void Awake() { m = GetComponent<Missile>(); }

        void FixedUpdate()
        {
            if (released || m == null || m.disabled || !m.IsServer || m.rb == null || m.timeSinceSpawn < 5f) return;
            float y = m.GlobalPosition().y;
            if (y > apogee) apogee = y;
            if (m.rb.linearVelocity.y >= 0f) return;
            var guid = GetComponentInChildren<BallisticMissileGuidance>();
            if (guid == null) return;
            var aim = (GlobalPosition)Plugin.fKnownPos.GetValue(guid);
            float h = y - aim.y;
            if (h > 0.6f * (apogee - aim.y)) return; // libera al pasar el 60 % de la caída
            Release(aim, h);
        }

        void Release(GlobalPosition aim, float h)
        {
            released = true;
            float vy = m.rb.linearVelocity.y;
            float tFall = (vy + Mathf.Sqrt(vy * vy + 2f * 9.81f * Mathf.Max(h, 1f))) / 9.81f; // caída balística sin rozamiento
            Vector3 toAim = aim - m.GlobalPosition(); toAim.y = 0f;
            Vector3 busImpactOffset = m.rb.linearVelocity * tFall; busImpactOffset.y = 0f; // dónde caería el bus
            for (int i = 0; i < count; i++)
            {
                Vector3 off = i == 0 ? Vector3.zero : Quaternion.Euler(0f, 360f * (i - 1) / Mathf.Max(1, count - 1), 0f) * Vector3.forward * spread;
                Vector3 correction = (toAim + off - busImpactOffset) / Mathf.Max(tFall, 1f);
                Vector3 vel = m.rb.linearVelocity + correction;
                Vector3 pos = transform.position + UnityEngine.Random.insideUnitSphere * 3f;
                var rv = NetworkSceneSingleton<Spawner>.i.SpawnMissile(rvPrefab, pos, Quaternion.LookRotation(vel), vel, null, m);
                if (rv != null) Plugin.RvAim[rv] = aim + off;
            }
            Plugin.Log.LogInfo($"[MIRV] {count} cabezas liberadas a {h:0} m sobre el blanco, t≈{tFall:0}s.");
        }
    }

    // MAGM-1010 Spike: vuela entero hasta tener objetivos al alcance de un Linchpin, espera para reunir más y se divide.
    public class SpikeCarrier : MonoBehaviour
    {
        public GameObject subPrefab;
        public int count = 10;
        public float delay = 1.5f, radius = 1000f, range = 10000f, halfCone = 30f, confirm = 2f, maxFlight = 30000f;
        Missile m; bool split; float seenAt = -1f, nextScan, flown; GlobalPosition last; bool hasLast;
        static readonly List<Unit> buf = new List<Unit>();
        static readonly MethodInfo mDetonate = AccessTools.Method(typeof(Missile), "Detonate", new[] { typeof(Vector3), typeof(bool), typeof(bool) });

        void Awake() { m = GetComponent<Missile>(); }

        bool Valid(Unit u) =>
            u != null && !u.disabled && u.NetworkHQ != null && u.NetworkHQ != m.NetworkHQ &&
            !(u is Missile) && !(u is Aircraft) && !(u is Ship) && !(u is Scenery) && u.speed < 60f;

        void FixedUpdate()
        {
            if (split || m == null || m.disabled || !m.IsServer) return;
            GlobalPosition p = m.GlobalPosition();
            if (hasLast) flown += (p - last).magnitude; // coordenadas globales: inmunes al origen flotante
            last = p; hasLast = true;
            if (m.timeSinceSpawn < delay) return;
            if (flown >= maxFlight) { split = true; Explode(); return; }
            if (Time.time < nextScan) return;
            nextScan = Time.time + 0.25f;
            try
            {
                var targets = Find();
                if (targets.Count == 0) { seenAt = -1f; return; }       // sin objetivos al alcance: sigue entero
                if (seenAt < 0f) { seenAt = Time.time; Plugin.Log.LogInfo($"[Spike] objetivo a alcance de Linchpin tras {flown / 1000f:0.#} km; esperando {confirm:0.#} s."); }
                if (Time.time - seenAt < confirm) return;               // espera a ver si aparecen más
                split = true;
                Split(targets);
            }
            catch (Exception e) { split = true; Plugin.Log.LogError("[Spike] " + e); }
        }

        List<Unit> Find()
        {
            var targets = new List<Unit>();
            GlobalPosition here = m.GlobalPosition();
            if (m.targetID.TryGetUnit(out var marked) && marked != null && !marked.disabled)
            {
                GlobalPosition c = marked.GlobalPosition();
                if ((c - here).magnitude > range) return targets;     // blanco marcado aún fuera de alcance
                BattlefieldGrid.GetUnitsInRangeNonAlloc(c, radius, buf);
                targets.Add(marked);
                targets.AddRange(buf.Where(u => u != marked && Valid(u)).OrderBy(u => (u.GlobalPosition() - c).sqrMagnitude).Take(count - 1));
                return targets;
            }
            Vector3 fwd = m.transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) return targets;
            fwd.Normalize();
            BattlefieldGrid.GetUnitsInRangeNonAlloc(here, range, buf);
            targets.AddRange(buf.Where(Valid).Where(u =>
            {
                Vector3 d = u.GlobalPosition() - here; d.y = 0f;
                return d.sqrMagnitude > 1f && d.magnitude <= range && Vector3.Angle(fwd, d) <= halfCone;
            }).OrderBy(u => (u.GlobalPosition() - here).sqrMagnitude).Take(count));
            return targets;
        }

        void Split(List<Unit> targets)
        {
            Unit owner = m.owner != null ? m.owner : (Unit)m;
            Vector3 right = m.transform.right, up = m.transform.up;
            var salvo = new SubFuse.Salvo { hq = m.NetworkHQ, pool = targets, center = targets[0].GlobalPosition() };
            for (int i = 0; i < count; i++)
            {
                Unit t = targets[i % targets.Count]; // si faltan objetivos, se reparten entre los que hay
                float a = 360f * i / count * Mathf.Deg2Rad;
                Vector3 side = right * Mathf.Cos(a) + up * Mathf.Sin(a);
                Vector3 pos = m.transform.position + side * 2f;
                Vector3 vel = m.rb.linearVelocity + side * 12f;
                Vector3 toT = t.GlobalPosition() - m.GlobalPosition();
                Quaternion rot = Quaternion.RotateTowards(m.transform.rotation, Quaternion.LookRotation(toT), 45f);
                var s = NetworkSceneSingleton<Spawner>.i.SpawnMissile(subPrefab, pos, rot, rot * Vector3.forward * vel.magnitude, t, owner);
                if (s != null) { var f = s.gameObject.AddComponent<SubFuse>(); f.salvo = salvo; f.target = t; salvo.Assign(t, 1); }
            }
            Plugin.Log.LogInfo($"[Spike] dividido tras {flown / 1000f:0.#} km en {count} Linchpin hacia {targets.Count} objetivo(s).");
            m.Networkdisabled = true;
            Destroy(m.gameObject, 0.2f);
        }

        void Explode()
        {
            Plugin.Log.LogInfo($"[Spike] {flown / 1000f:0.#} km sin objetivos: autodestrucción.");
            try { mDetonate?.Invoke(m, new object[] { Vector3.up, false, false }); }
            catch (Exception e) { Plugin.Log.LogWarning("[Spike] autodestrucción fallida: " + e.Message); m.Networkdisabled = true; Destroy(m.gameObject, 0.2f); }
        }
    }

    // Submisil Linchpin: si su objetivo cae, busca otro cerca del punto de ataque; si no hay ninguno, se autodestruye.
    public class SubFuse : MonoBehaviour
    {
        public class Salvo
        {
            public object hq; public List<Unit> pool; public GlobalPosition center;
            public readonly Dictionary<Unit, int> load = new Dictionary<Unit, int>();
            public void Assign(Unit u, int d) { if (u == null) return; load.TryGetValue(u, out int n); load[u] = Mathf.Max(0, n + d); }
            public int Load(Unit u) => u != null && load.TryGetValue(u, out int n) ? n : 0;
        }

        internal static float radius = 1000f, fuse = 3f, turnDeg = 60f;
        static readonly MethodInfo mDetonate = AccessTools.Method(typeof(Missile), "Detonate", new[] { typeof(Vector3), typeof(bool), typeof(bool) });
        static readonly MethodInfo mSetTarget = AccessTools.Method(typeof(Missile), "SetTarget", new[] { typeof(Unit) });
        static readonly List<Unit> buf = new List<Unit>();

        public Salvo salvo; public Unit target;
        Missile m; float lost = -1f; bool dead;

        void Awake() { m = GetComponent<Missile>(); }

        bool Alive(Unit u) => u != null && !u.disabled;
        bool Valid(Unit u) =>
            Alive(u) && u.NetworkHQ != null && !ReferenceEquals(u.NetworkHQ, salvo.hq) &&
            !(u is Missile) && !(u is Aircraft) && !(u is Ship) && !(u is Scenery) && u.speed < 60f;

        void FixedUpdate()
        {
            if (dead || m == null || m.disabled || !m.IsServer || salvo == null) return;
            if (Alive(target))
            {
                lost = -1f;
                if (m.timeSinceSpawn > 0.3f && m.rb != null) Fx.Steer(m, target, turnDeg, Mathf.Max(m.rb.linearVelocity.magnitude, 150f));
                return;
            }
            if (target != null) { salvo.Assign(target, -1); target = null; }
            var next = Pick();
            if (next != null) { Retarget(next); return; }
            if (lost < 0f) lost = Time.time;
            if (Time.time - lost >= fuse) Explode();
        }

        // primero los objetivos de la salva menos cargados; si no, cualquiera válido cerca del punto de ataque
        Unit Pick()
        {
            Unit best = salvo.pool.Where(Valid).OrderBy(salvo.Load).ThenBy(u => (u.GlobalPosition() - m.GlobalPosition()).sqrMagnitude).FirstOrDefault();
            if (best != null) return best;
            BattlefieldGrid.GetUnitsInRangeNonAlloc(salvo.center, radius, buf);
            best = buf.Where(Valid).OrderBy(salvo.Load).ThenBy(u => (u.GlobalPosition() - salvo.center).sqrMagnitude).FirstOrDefault();
            if (best != null) salvo.pool.Add(best);
            return best;
        }

        void Retarget(Unit u)
        {
            target = u; salvo.Assign(u, 1);
            try
            {
                if (mSetTarget != null) mSetTarget.Invoke(m, new object[] { u });
                else foreach (var s in GetComponentsInChildren<MissileSeeker>(true)) Plugin.fSeekerTarget?.SetValue(s, u);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Spike] no pude reasignar objetivo: " + e.Message); }
        }

        void Explode()
        {
            dead = true;
            try { mDetonate?.Invoke(m, new object[] { Vector3.up, false, false }); }
            catch (Exception e) { Plugin.Log.LogWarning("[Spike] Linchpin: autodestrucción fallida: " + e.Message); m.Networkdisabled = true; Destroy(m.gameObject, 0.2f); }
        }

        void OnDestroy() { if (salvo != null && target != null) salvo.Assign(target, -1); }
    }

    static class Fx
    {
        public static T Get<T>(object o, string f) { var fi = o == null ? null : AccessTools.Field(o.GetType(), f); return fi != null && fi.GetValue(o) is T v ? v : default; }
        public static void Set(object o, string f, object v) { var fi = o == null ? null : AccessTools.Field(o.GetType(), f); fi?.SetValue(o, v); }
        static readonly MethodInfo mDetonate = AccessTools.Method(typeof(Missile), "Detonate", new[] { typeof(Vector3), typeof(bool), typeof(bool) });
        public static void Detonate(Missile m, Vector3 normal)
        {
            try { mDetonate.Invoke(m, new object[] { normal, false, false }); }
            catch (Exception e) { Plugin.Log.LogWarning("Detonate falló: " + e.Message); Remove(m); }
        }
        public static void Remove(Missile m) { m.Networkdisabled = true; UnityEngine.Object.Destroy(m.gameObject, 0.2f); }
        // Guiado propio: alinea velocidad y morro (sin ángulo de ataque) y gira hacia el punto de intercepción.
        public static void Steer(Missile m, Unit t, float turnDeg, float speed)
        {
            var rb = m.rb; Vector3 v = rb.linearVelocity; float s = v.magnitude;
            if (s < 1f) return;
            Vector3 rel = t.GlobalPosition() - m.GlobalPosition();
            Vector3 tv = t.rb != null ? t.rb.linearVelocity : Vector3.zero;
            float tgo = rel.magnitude / Mathf.Max(speed, 50f);
            Vector3 aim = rel + tv * tgo;
            Vector3 dir = Vector3.RotateTowards(v / s, aim.normalized, turnDeg * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f);
            rb.linearVelocity = dir * speed;
            rb.rotation = Quaternion.LookRotation(dir); rb.angularVelocity = Vector3.zero;
        }

        // Navegación proporcional (N = 4) con límite de aceleración lateral; si el error de rumbo es grande
        // (> 35°), primero persecución con adelanto. Devuelve la nueva velocidad, sin ángulo de ataque.
        public static Vector3 PN(Vector3 v, float speed, Vector3 rel, Vector3 tv, float aMax, float maxTurnDeg, float dt, float N = 4f)
        {
            float s = Mathf.Max(v.magnitude, 1f); Vector3 dir = v / s;
            float rate = Mathf.Min(maxTurnDeg * Mathf.Deg2Rad, aMax / Mathf.Max(speed, 1f));
            float closing = Mathf.Max(speed - Vector3.Dot(tv, rel.normalized), 100f);
            Vector3 lead = (rel + tv * (rel.magnitude / closing)).normalized;
            if (Vector3.Angle(dir, lead) > 35f) return Vector3.RotateTowards(dir, lead, rate * dt, 0f) * speed;
            Vector3 vr = tv - dir * speed;                                   // velocidad del blanco respecto al misil
            Vector3 omega = Vector3.Cross(rel, vr) / Mathf.Max(rel.sqrMagnitude, 1f); // giro de la línea de mira
            Vector3 a = N * Vector3.Cross(omega, dir * speed);
            a -= Vector3.Project(a, dir);
            a = Vector3.ClampMagnitude(a, rate * speed);
            return (dir * speed + a * dt).normalized * speed;
        }

        // Impacto por el punto más cercano de este paso en el sistema del blanco (a varios km/s se atravesaría).
        public static bool Hit(Missile m, Vector3 v, Unit t, float radius, float dt)
        {
            if (t == null || t.disabled) return false;
            Vector3 rel = t.GlobalPosition() - m.GlobalPosition(), vr = v - (t.rb != null ? t.rb.linearVelocity : Vector3.zero);
            float tc = Mathf.Clamp(Vector3.Dot(rel, vr) / Mathf.Max(vr.sqrMagnitude, 1f), 0f, dt);
            if ((rel - vr * tc).magnitude > radius) return false;
            m.transform.position += v * tc; m.rb.position = m.transform.position; m.rb.linearVelocity = v;
            Plugin.Log.LogInfo($"[{m.name}] impacto contra {t.unitName} a {vr.magnitude:0} m/s relativos (paso a {(rel - vr * tc).magnitude:0.#} m).");
            Detonate(m, -vr.normalized);
            return true;
        }

        // Choque con terreno u objetos en el tramo de este paso.
        public static bool HitWorld(Missile m, Vector3 v, float dt)
        {
            if (!Physics.Raycast(m.transform.position, v, out var hit, v.magnitude * dt, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (hit.collider.GetComponentInParent<Missile>() == m) return false;
            m.transform.position = hit.point; m.rb.position = hit.point; m.rb.linearVelocity = v;
            Detonate(m, hit.normal);
            return true;
        }

        public static float Agl(Missile m)
        {
            float alt = m.GlobalPosition().y;
            if (Physics.Raycast(m.transform.position, Vector3.down, out var hit, 20000f, ~0, QueryTriggerInteraction.Ignore))
                alt = Mathf.Min(alt, hit.distance);
            return alt;
        }
    }

    // Espoleta de radioaltímetro para los RV del MIRV.
    public class AirburstFuse : MonoBehaviour
    {
        public float height = 75f;
        Missile m; bool done;
        void Awake() { m = GetComponent<Missile>(); }
        void FixedUpdate()
        {
            if (done || m == null || m.disabled || !m.IsServer || m.rb == null || m.timeSinceSpawn < 1f) return;
            float vy = m.rb.linearVelocity.y;
            if (vy >= 0f || m.GlobalPosition().y > 30000f) return;
            float agl = Fx.Agl(m);
            if (agl > height - vy * Time.fixedDeltaTime * 1.5f) return; // anticipa un paso para no saltarse la franja
            done = true;
            Plugin.Log.LogInfo($"[MIRV] RV detonado a {agl:0} m AGL, v={m.rb.linearVelocity.magnitude:0} m/s.");
            Fx.Detonate(m, Vector3.up);
        }
    }

    // KEW-AV Lanza: motor cinético hasta vmax; se retira al superar el alcance.
    // KEW-AV Lanza: motor cinético hasta vmax con guiado propio; sin objetivo o pasado el alcance apaga el motor y sigue por inercia.
    public class KineticSprint : MonoBehaviour
    {
        public float vmax = 1900f, accel = 200f, range = 30000f, turnDeg = 30f, minSpeed = 30f, maxG = 60f, terminalG = 120f, terminalRange = 6000f, hitRadius = 3.5f;
        Missile m; float flown, slowFor; GlobalPosition last; bool has, hadTarget, burnout, init, done; Vector3 vel;
        void Awake() { m = GetComponent<Missile>(); }
        void FixedUpdate()
        {
            if (done || m == null || m.disabled || !m.IsServer || m.rb == null) return;
            var p = m.GlobalPosition(); if (has) flown += (p - last).magnitude; last = p; has = true;
            if (m.timeSinceSpawn < 0.3f) return;
            float dt = Time.fixedDeltaTime; var rb = m.rb;
            if (!init)
            {
                init = true; vel = rb.linearVelocity; if (vel.sqrMagnitude < 1f) vel = transform.forward * 50f;
                Plugin.NeutralizeAero(m); rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            }
            Vector3 v = vel; float s = v.magnitude;
            bool tgt = m.targetID.TryGetUnit(out var t) && t != null && !t.disabled;
            if (tgt) hadTarget = true;
            if (tgt && Fx.Hit(m, v, t, hitRadius, dt)) { done = true; return; }
            if (Fx.HitWorld(m, v, dt)) { done = true; return; }
            if (!burnout && (flown > range || (hadTarget && !tgt)))
            {
                burnout = true;
                Plugin.Log.LogInfo($"[Lanza] motor apagado ({(flown > range ? "alcance" : "objetivo perdido")}) a {s:0} m/s: vuelo por inercia.");
            }
            if (burnout)
            {
                // inercia: gravedad y rozamiento leve; el morro sigue la trayectoria como una flecha
                v += Physics.gravity * dt; v -= v * (0.02f * dt);
                slowFor = v.magnitude < minSpeed ? slowFor + dt : 0f;
                if (slowFor > 2f || m.timeSinceSpawn > 90f) { Plugin.Log.LogInfo("[Lanza] sin energía."); done = true; Fx.Remove(m); return; }
            }
            else
            {
                float ns = Mathf.Min(s + accel * dt, vmax);
                if (tgt)
                {
                    Vector3 rel = t.GlobalPosition() - p, tv = t.rb != null ? t.rb.linearVelocity : Vector3.zero;
                    v = Fx.PN(v, ns, rel, tv, (rel.magnitude < terminalRange ? terminalG : maxG) * 9.81f, turnDeg, dt);
                }
                else v = v / Mathf.Max(s, 1f) * ns;
            }
            vel = v; rb.linearVelocity = v;
            if (v.sqrMagnitude > 1f) { rb.rotation = Quaternion.LookRotation(v); rb.angularVelocity = Vector3.zero; }
        }
    }

    // Separación visual de la etapa principal del Martillo (en todos los clientes).
    public class StageDrop : MonoBehaviour
    {
        public float apogee = 70000f;
        Missile m; bool dropped; GlobalPosition last; bool has; Vector3 vel;
        void Awake() { m = GetComponent<Missile>(); }
        void Update()
        {
            if (dropped || m == null) return;
            var p = m.GlobalPosition();
            if (has && Time.deltaTime > 0f) vel = Vector3.Lerp(vel, (p - last) / Time.deltaTime, 0.3f);
            last = p; has = true;
            if (p.y < apogee * 0.95f && !(m.timeSinceSpawn > 30f && vel.y < 0f)) return;
            dropped = true;
            var st = transform.Find("NA_Model/stage");
            if (st == null) return;
            st.SetParent(null, true);
            var rb = st.gameObject.AddComponent<Rigidbody>();
            rb.mass = 1500f; rb.linearDamping = 0.05f; rb.angularDamping = 0.05f;
            rb.linearVelocity = vel * 0.97f; rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 0.4f;
            Destroy(st.gameObject, 20f);
        }
    }

    // KEW-T Martillo: etapa 1 sube hasta el apogeo y se separa; etapa 2 acelera en el descenso hasta >= Mach 10.
    public class TwoStageKew : MonoBehaviour
    {
        public float apogee = 70000f, a1 = 45f, a2 = 120f, vmin = 3430f, vmax = 4500f, rodMass = 4000f, turnDeg = 12f;
        Missile m; BallisticMissileGuidance g; int phase; bool reachedMin;
        const float G = 9.81f;
        void Awake() { m = GetComponent<Missile>(); g = GetComponentInChildren<BallisticMissileGuidance>(true); if (m != null) Plugin.KillMotors(m); }

        GlobalPosition Aim()
        {
            if (m.targetID.TryGetUnit(out var u) && u != null) return u.GlobalPosition();
            return g != null ? (GlobalPosition)Plugin.fKnownPos.GetValue(g) : m.GlobalPosition() + transform.forward * 50000f;
        }

        void FixedUpdate()
        {
            if (m == null || m.disabled || !m.IsServer || m.rb == null || m.timeSinceSpawn < 0.5f) return;
            float dt = Time.fixedDeltaTime;
            var rb = m.rb; Vector3 v = rb.linearVelocity;
            GlobalPosition here = m.GlobalPosition();
            Vector3 to = Aim() - here; Vector3 toH = to; toH.y = 0f; float dh = toH.magnitude;
            Vector3 dirH = dh > 1f ? toH / dh : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

            if (phase == 0)
            {
                float vyUp = Mathf.Max(0f, v.y);
                if (here.y + vyUp * vyUp / (2f * G) >= apogee) { phase = 1; Separate(here); }
                else
                {
                    float tApo = Mathf.Sqrt(2f * Mathf.Max(apogee - here.y, 1000f) / G) + vyUp / G;
                    float vxDes = Mathf.Clamp((dh - apogee) / Mathf.Max(tApo, 10f), 0f, 3000f); // deja ~1 apogeo de distancia para el picado
                    Vector3 vH = v; vH.y = 0f;
                    Vector3 aH = Vector3.ClampMagnitude(dirH * vxDes - vH, a1 * 0.6f);
                    float aV = Mathf.Sqrt(Mathf.Max(0f, a1 * a1 - aH.sqrMagnitude));
                    v += (aH + Vector3.up * aV) * dt;
                }
            }
            else if (phase == 1)
            {
                if (v.y < 0f) { phase = 2; Plugin.Log.LogInfo($"[Martillo] 2ª etapa encendida a {here.y / 1000f:0.#} km, {dh / 1000f:0.#} km del blanco."); }
            }
            if (phase == 2)
            {
                float s = v.magnitude;
                Vector3 dir = Vector3.RotateTowards(v / Mathf.Max(s, 1f), to.normalized, turnDeg * Mathf.Deg2Rad * dt, 0f);
                if (s < vmax) s += a2 * dt;
                if (s >= vmin) reachedMin = true;
                if (reachedMin) s = Mathf.Max(s, vmin);
                v = dir * Mathf.Min(s, vmax);
            }
            rb.linearVelocity = v;
            if (v.sqrMagnitude > 1f) { rb.rotation = Quaternion.LookRotation(v); rb.angularVelocity = Vector3.zero; }
        }

        void Separate(GlobalPosition here)
        {
            Plugin.SetRuntimeMass(m, rodMass);
            Plugin.Log.LogInfo($"[Martillo] separación de la etapa principal a {here.y / 1000f:0.#} km, v={m.rb.linearVelocity.magnitude:0} m/s.");
        }
    }

    // ---------------- modelos procedurales ----------------
    // Geometría en metros: +Z = morro. Cada pieza pertenece a un grupo ("core"/"stage") y tiene un color.
    internal class MeshBuild
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();

        // Cuerpo de revolución: perfil (z, r) de cola a morro.
        public void LatheAt(Vector3 off, float[] zr, int seg = 16)
        {
            int b0 = v.Count; Lathe(zr, seg);
            for (int i = b0; i < v.Count; i++) v[i] += off;
        }

        public void Lathe(float[] zr, int seg = 24)
        {
            for (int i = 0; i + 3 < zr.Length; i += 2)
            {
                float z1 = zr[i], r1 = zr[i + 1], z2 = zr[i + 2], r2 = zr[i + 3];
                if (r1 <= 0f && r2 <= 0f) continue;
                int b = v.Count;
                for (int k = 0; k <= seg; k++)
                {
                    float a = 2f * Mathf.PI * k / seg; float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    var rad = new Vector3(c, s, 0f);
                    var nn = (rad * (z2 - z1) - Vector3.forward * (r2 - r1)).normalized;
                    v.Add(new Vector3(c * r1, s * r1, z1)); n.Add(nn); uv.Add(new Vector2((float)k / seg, 0f));
                    v.Add(new Vector3(c * r2, s * r2, z2)); n.Add(nn); uv.Add(new Vector2((float)k / seg, 1f));
                }
                for (int k = 0; k < seg; k++)
                {
                    int p = b + 2 * k;
                    t.Add(p); t.Add(p + 3); t.Add(p + 1);
                    t.Add(p); t.Add(p + 2); t.Add(p + 3);
                }
            }
        }

        // Aleta trapezoidal plana: raíz [zr0, zr1] en radio r0, punta [zt0, zt1] en r0 + span.
        public void Fin(float angDeg, float r0, float span, float zr0, float zr1, float zt0, float zt1, float th)
        {
            var q = Quaternion.AngleAxis(angDeg, Vector3.forward);
            Vector3 R(float z, float r, float side) => q * new Vector3(r, side * th * 0.5f, z);
            var a = new[] { R(zr0, r0, -1), R(zr1, r0, -1), R(zt1, r0 + span, -1), R(zt0, r0 + span, -1) };
            var b2 = new[] { R(zr0, r0, 1), R(zr1, r0, 1), R(zt1, r0 + span, 1), R(zt0, r0 + span, 1) };
            Quad(a[0], a[3], a[2], a[1]); Quad(b2[0], b2[1], b2[2], b2[3]);
            for (int i = 0; i < 4; i++) { int j = (i + 1) % 4; Quad(a[i], a[j], b2[j], b2[i]); }
        }

        void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
        {
            var nn = Vector3.Cross(p1 - p0, p2 - p0).normalized;
            int b = v.Count;
            v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
            for (int i = 0; i < 4; i++) n.Add(nn);
            uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.one); uv.Add(Vector2.up);
            t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
        }

        // Caja (placa) centrada en c con tamaños sx, sy, sz.
        public void Plate(Vector3 c, float sx, float sy, float sz)
        {
            Vector3 P(float x, float y, float z) => c + new Vector3(x * sx * 0.5f, y * sy * 0.5f, z * sz * 0.5f);
            Quad(P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));   // arriba
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1)); // abajo
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));   // delante
            Quad(P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1)); // detrás
            Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1));   // derecha
            Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1)); // izquierda
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    internal class ModelSpec
    {
        public string name; public float length; public float maxScale; // 0 = sin límite al encajar en montajes
        public bool trueSize; // en los montajes, a tamaño real (no se encaja en la malla original)
        public readonly Dictionary<string, MeshBuild> parts = new Dictionary<string, MeshBuild>(); // clave "grupo|r,g,b,metal"
        public MeshBuild P(string group, Color c, float metal = 0.2f)
        {
            string k = $"{group}|{c.r:0.###},{c.g:0.###},{c.b:0.###},{metal:0.##}";
            if (!parts.TryGetValue(k, out var mb)) parts[k] = mb = new MeshBuild();
            return mb;
        }
    }

    internal static class Models
    {
        static readonly Color White = new Color(0.86f, 0.87f, 0.85f), Grey = new Color(0.55f, 0.57f, 0.58f), Dark = new Color(0.16f, 0.17f, 0.18f),
            Gun = new Color(0.30f, 0.31f, 0.33f), Black = new Color(0.06f, 0.06f, 0.07f), Glass = new Color(0.12f, 0.16f, 0.22f),
            Tungsten = new Color(0.42f, 0.42f, 0.44f), Orange = new Color(0.85f, 0.38f, 0.08f), Olive = new Color(0.36f, 0.38f, 0.30f);

        static void Fins(MeshBuild mb, int n, float off, float r0, float span, float zr0, float zr1, float zt0, float zt1, float th)
        { for (int i = 0; i < n; i++) mb.Fin(off + 360f * i / n, r0, span, zr0, zr1, zt0, zt1, th); }

        // AGR-L Linchpin: 1,8 m, Ø12 cm, cúpula IR, canards y aletas en cruz.
        public static ModelSpec Linchpin()
        {
            var s = new ModelSpec { name = "Linchpin", length = 1.8f };
            s.P("core", Olive).Lathe(new[] { -0.9f, 0.045f, -0.86f, 0.06f, 0.55f, 0.06f, 0.70f, 0.056f });
            s.P("core", Black, 0.5f).Lathe(new[] { -0.93f, 0f, -0.93f, 0.032f, -0.9f, 0.045f });
            s.P("core", Glass, 0.9f).Lathe(new[] { 0.70f, 0.056f, 0.78f, 0.05f, 0.84f, 0.036f, 0.88f, 0.018f, 0.9f, 0f });
            s.P("core", Orange).Lathe(new[] { 0.40f, 0.0605f, 0.45f, 0.0605f });
            Fins(s.P("core", Dark), 4, 45f, 0.055f, 0.11f, -0.88f, -0.60f, -0.86f, -0.74f, 0.006f);
            Fins(s.P("core", Dark), 4, 45f, 0.055f, 0.045f, 0.30f, 0.44f, 0.34f, 0.42f, 0.004f);
            return s;
        }

        // KEW-AV Lanza: dardo hipersónico de 4,2 m, ojiva larga, aletas en flecha muy barridas.
        public static ModelSpec Lanza()
        {
            var s = new ModelSpec { name = "Lanza", length = 4.3f };
            s.P("core", Gun, 0.4f).Lathe(new[] { -2.1f, 0.085f, -2.0f, 0.11f, 0.30f, 0.11f });
            s.P("core", Orange).Lathe(new[] { 0.30f, 0.111f, 0.42f, 0.111f });
            s.P("core", Gun, 0.4f).Lathe(new[] { 0.42f, 0.11f, 0.60f, 0.11f });
            s.P("core", Tungsten, 0.85f).Lathe(new[] { 0.60f, 0.11f, 0.90f, 0.106f, 1.20f, 0.095f, 1.50f, 0.078f, 1.75f, 0.055f, 1.95f, 0.03f, 2.15f, 0f });
            s.P("core", Black, 0.5f).Lathe(new[] { -2.15f, 0f, -2.15f, 0.06f, -2.1f, 0.085f });
            Fins(s.P("core", Dark), 4, 45f, 0.1f, 0.22f, -2.05f, -1.30f, -2.05f, -1.85f, 0.012f);
            Fins(s.P("core", Dark), 4, 45f, 0.105f, 0.03f, -1.25f, 0.20f, -1.0f, -0.05f, 0.008f);
            return s;
        }

        // KEW-T Martillo: propulsor de 11 m con cofia; dentro, la flecha de tungsteno ("core") que queda tras la separación.
        public static ModelSpec Martillo()
        {
            var s = new ModelSpec { name = "Martillo", length = 11.5f };
            var st = s.P("stage", White, 0.1f);
            st.Lathe(new[] { -5.5f, 0.42f, -5.4f, 0.45f, 1.5f, 0.45f });
            s.P("stage", Black, 0.2f).Lathe(new[] { 1.5f, 0.452f, 2.0f, 0.452f });
            st.Lathe(new[] { 2.0f, 0.45f, 2.8f, 0.44f, 3.6f, 0.39f, 4.4f, 0.30f, 5.0f, 0.19f, 5.5f, 0.07f, 5.75f, 0f });
            s.P("stage", Black, 0.6f).Lathe(new[] { -5.85f, 0f, -5.85f, 0.32f, -5.5f, 0.42f });
            Fins(s.P("stage", Dark), 4, 45f, 0.44f, 0.75f, -5.45f, -3.8f, -5.4f, -4.8f, 0.04f);
            // flecha: barra de 4,9 m con punta cónica y aletas de cola (oculta dentro de la cofia hasta la separación)
            var c = s.P("core", Tungsten, 0.85f);
            c.Lathe(new[] { -0.4f, 0f, -0.4f, 0.13f, 3.6f, 0.15f, 4.2f, 0.09f, 4.5f, 0f });
            Fins(s.P("core", Dark, 0.6f), 4, 0f, 0.12f, 0.2f, -0.4f, 0.5f, -0.4f, 0.0f, 0.015f);
            return s;
        }

        // Mk21A RV: cono de reentrada de 1,75 m con punta roma y base metálica.
        // Portador cuasibalístico de 8 m: cuerpo, ojiva, aletas cortas y franjas (1-3) según la variante.
        public static ModelSpec Qbm(string name, int bands)
        {
            var s = new ModelSpec { name = name, length = 8.2f };
            var w = s.P("core", White, 0.1f);
            w.Lathe(new[] { -4.0f, 0.40f, -3.9f, 0.45f, 1.6f, 0.45f });
            w.Lathe(new[] { 1.6f, 0.45f, 2.3f, 0.44f, 3.0f, 0.37f, 3.6f, 0.26f, 4.0f, 0.12f, 4.2f, 0f });
            for (int i = 0; i < bands; i++) s.P("core", Black, 0.2f).Lathe(new[] { 0.6f + 0.35f * i, 0.452f, 0.78f + 0.35f * i, 0.452f });
            s.P("core", Black, 0.6f).Lathe(new[] { -4.3f, 0f, -4.3f, 0.3f, -4.0f, 0.40f });
            Fins(s.P("core", Dark), 4, 45f, 0.44f, 0.45f, -3.95f, -2.9f, -3.9f, -3.5f, 0.035f);
            return s;
        }

        // Dardo cinético de la HydraShock: 1,3 m.
        public static ModelSpec HydraDart()
        {
            var s = new ModelSpec { name = "HydraDart", length = 1.3f };
            s.P("core", Tungsten, 0.6f).Lathe(new[] { -0.65f, 0f, -0.65f, 0.035f, 0.35f, 0.045f, 0.55f, 0.025f, 0.65f, 0f });
            Fins(s.P("core", Dark), 4, 45f, 0.03f, 0.07f, -0.64f, -0.38f, -0.64f, -0.55f, 0.004f);
            return s;
        }

        // Minibomba de la Bomblet: 0,9 m con morro redondo y cola en cruz.
        public static ModelSpec Bomblet()
        {
            var s = new ModelSpec { name = "Bomblet", length = 0.95f };
            s.P("core", Olive).Lathe(new[] { -0.45f, 0.03f, -0.30f, 0.07f, 0.25f, 0.08f, 0.38f, 0.07f, 0.45f, 0.045f, 0.49f, 0f });
            Fins(s.P("core", Dark), 4, 0f, 0.035f, 0.09f, -0.46f, -0.22f, -0.46f, -0.36f, 0.004f);
            return s;
        }

        // Proyectil de la Porcupine: 0,8 m, morro romo con espoleta y corona de púas.
        public static ModelSpec Quill()
        {
            var s = new ModelSpec { name = "Quill", length = 0.85f };
            s.P("core", Dark, 0.3f).Lathe(new[] { -0.4f, 0.05f, -0.35f, 0.10f, 0.30f, 0.10f, 0.38f, 0.07f, 0.40f, 0.02f });
            s.P("core", Grey, 0.7f).Lathe(new[] { 0.40f, 0.012f, 0.45f, 0.012f, 0.46f, 0f });
            Fins(s.P("core", Grey, 0.5f), 8, 0f, 0.09f, 0.06f, -0.38f, -0.18f, -0.42f, -0.36f, 0.004f);
            Fins(s.P("core", Grey, 0.5f), 6, 30f, 0.095f, 0.035f, 0.05f, 0.11f, 0.13f, 0.15f, 0.004f);
            return s;
        }

        // ECMCM-200 Angel: crucero de 3,6 m con alas rectas, cola en V y torreta láser dorsal.
        public static ModelSpec Angel()
        {
            var s = new ModelSpec { name = "Angel", length = 3.6f };
            var b = s.P("core", Grey, 0.3f);
            b.Lathe(new[] { -1.8f, 0.10f, -1.7f, 0.17f, 1.0f, 0.18f, 1.4f, 0.16f, 1.65f, 0.11f, 1.78f, 0.05f, 1.8f, 0f });
            s.P("core", Black, 0.5f).Lathe(new[] { -1.85f, 0f, -1.85f, 0.07f, -1.8f, 0.10f });
            s.P("core", Dark, 0.3f).Fin(45f, 0.15f, 0.3f, -1.75f, -1.25f, -1.75f, -1.55f, 0.015f);
            s.P("core", Dark, 0.3f).Fin(135f, 0.15f, 0.3f, -1.75f, -1.25f, -1.75f, -1.55f, 0.015f);
            s.P("core", Black, 0.4f).LatheAt(new Vector3(0f, -0.17f, 0f), new[] { -0.9f, 0f, -0.9f, 0.07f, 0.2f, 0.08f, 0.35f, 0f });   // toma de aire ventral
            s.P("core", Glass, 0.9f).LatheAt(new Vector3(0f, 0.18f, 0f), new[] { 0.3f, 0f, 0.3f, 0.07f, 0.45f, 0.08f, 0.6f, 0.05f, 0.66f, 0f }); // torreta láser
            FoldingWing(s, 0.2f, 2.6f);
            return s;
        }

        // ECMCM-300 Guardian: célula del Angel con radomo dorsal, pods de interferencia en las puntas y dispensadores ventrales.
        // Ala de una pieza que gira sobre un pivote dorsal (como las bombas planeadoras del juego):
        // grupo "wing" dibujado desplegado; va plegada a lo largo del fuselaje hasta que WingDeploy la gira 90°.
        static void FoldingWing(ModelSpec s, float y, float span, bool pods = false)
        {
            var w = s.P("wing", Dark, 0.3f);
            w.Plate(new Vector3(0f, y + 0.03f, 0f), span, 0.035f, 0.34f);
            s.P("wing", Black, 0.5f).Plate(new Vector3(0f, y, 0f), 0.12f, 0.06f, 0.12f);                // pivote
            if (pods)
                foreach (float x in new[] { -span * 0.5f, span * 0.5f })
                    s.P("wing", Dark, 0.4f).LatheAt(new Vector3(x, y + 0.03f, 0f), new[] { -0.4f, 0f, -0.35f, 0.055f, 0.3f, 0.055f, 0.42f, 0f }); // pods ECM
        }

        public static ModelSpec Guardian()
        {
            var s = new ModelSpec { name = "Guardian", length = 3.6f };
            var b = s.P("core", Grey, 0.3f);
            b.Lathe(new[] { -1.8f, 0.10f, -1.7f, 0.17f, 1.0f, 0.18f, 1.4f, 0.16f, 1.65f, 0.11f, 1.78f, 0.05f, 1.8f, 0f });
            s.P("core", Black, 0.5f).Lathe(new[] { -1.85f, 0f, -1.85f, 0.07f, -1.8f, 0.10f });
            s.P("core", Dark, 0.3f).Fin(45f, 0.15f, 0.3f, -1.75f, -1.25f, -1.75f, -1.55f, 0.015f);
            s.P("core", Dark, 0.3f).Fin(135f, 0.15f, 0.3f, -1.75f, -1.25f, -1.75f, -1.55f, 0.015f);
            s.P("core", Black, 0.4f).LatheAt(new Vector3(0f, -0.17f, 0f), new[] { -0.9f, 0f, -0.9f, 0.07f, 0.2f, 0.08f, 0.35f, 0f });
            s.P("core", White, 0.1f).LatheAt(new Vector3(0f, 0.2f, 0f), new[] { -0.6f, 0f, -0.55f, 0.1f, 0.2f, 0.12f, 0.45f, 0.08f, 0.6f, 0f });       // radomo
            FoldingWing(s, 0.34f, 2.6f, pods: true);
            foreach (float x in new[] { -0.09f, 0.09f })
                s.P("core", Black, 0.3f).LatheAt(new Vector3(x, -0.15f, -0.9f), new[] { -0.35f, 0f, -0.35f, 0.05f, 0.35f, 0.05f, 0.35f, 0f }); // bengalas
            return s;
        }

        // RRCM-3 Centinel: crucero de 4,5 m con alas largas rectas y radar ventral tipo canoa.
        public static ModelSpec Centinel()
        {
            var s = new ModelSpec { name = "Centinel", length = 4.5f };
            s.P("core", Grey, 0.3f).Lathe(new[] { -2.25f, 0.12f, -2.1f, 0.22f, 1.4f, 0.23f, 1.8f, 0.19f, 2.1f, 0.11f, 2.25f, 0f });
            s.P("core", Black, 0.5f).Lathe(new[] { -2.3f, 0f, -2.3f, 0.09f, -2.25f, 0.12f });
            s.P("core", Dark, 0.3f).Fin(0f, 0.2f, 1.7f, -0.3f, 0.35f, -0.15f, 0.2f, 0.03f);
            s.P("core", Dark, 0.3f).Fin(180f, 0.2f, 1.7f, -0.3f, 0.35f, -0.15f, 0.2f, 0.03f);
            Fins(s.P("core", Dark, 0.3f), 3, 90f, 0.2f, 0.38f, -2.2f, -1.6f, -2.2f, -1.95f, 0.02f);
            s.P("core", White, 0.1f).LatheAt(new Vector3(0f, -0.25f, 0f), new[] { -1.3f, 0f, -1.2f, 0.09f, 1.0f, 0.1f, 1.2f, 0f });   // radar ventral
            return s;
        }

        // HSAAM-S20 Dandelion: misil de 5,2 m, ojiva larga, contenedor de dardos marcado y aletas de cola.
        public static ModelSpec Dandelion()
        {
            var s = new ModelSpec { name = "Dandelion", length = 5.2f };
            s.P("core", White, 0.2f).Lathe(new[] { -2.6f, 0.15f, -2.5f, 0.19f, 0.4f, 0.19f });
            s.P("core", Grey, 0.6f).Lathe(new[] { 0.4f, 0.191f, 1.4f, 0.191f });                                      // sección de dardos
            for (int i = 0; i < 3; i++) s.P("core", Black, 0.3f).Lathe(new[] { 0.5f + 0.32f * i, 0.192f, 0.56f + 0.32f * i, 0.192f });
            s.P("core", White, 0.2f).Lathe(new[] { 1.4f, 0.19f, 1.8f, 0.18f, 2.2f, 0.14f, 2.5f, 0.08f, 2.6f, 0f });
            s.P("core", Black, 0.5f).Lathe(new[] { -2.65f, 0f, -2.65f, 0.11f, -2.6f, 0.15f });
            Fins(s.P("core", Dark, 0.3f), 4, 45f, 0.18f, 0.28f, -2.55f, -1.8f, -2.55f, -2.25f, 0.02f);
            Fins(s.P("core", Dark, 0.3f), 4, 45f, 0.18f, 0.05f, -1.6f, 0.3f, -1.4f, 0.1f, 0.01f);
            return s;
        }

        // Dardo de 40 mm: varilla de 0,6 m con punta y aletas.
        public static ModelSpec Dart40()
        {
            var s = new ModelSpec { name = "Dart40", length = 0.6f };
            s.P("core", Tungsten, 0.8f).Lathe(new[] { -0.3f, 0f, -0.3f, 0.015f, 0.2f, 0.02f, 0.3f, 0f });
            Fins(s.P("core", Dark), 4, 45f, 0.015f, 0.02f, -0.3f, -0.18f, -0.3f, -0.24f, 0.002f);
            return s;
        }

        // Aplasta en vertical las piezas añadidas desde 'from' (sección facetada y ancha de crucero furtivo).
        static void Squash(MeshBuild mb, int from, float sy)
        {
            for (int i = from; i < mb.v.Count; i++)
            {
                var v = mb.v[i]; mb.v[i] = new Vector3(v.x, v.y * sy, v.z);
                var n = mb.n[i]; mb.n[i] = new Vector3(n.x, n.y / sy, n.z).normalized;
            }
        }

        // Adaptador de rack doble: viga oscura sobre los dos misiles.
        internal static void Adapter(Transform parent, Vector3 center, Vector3 size, Material baseMat)
        {
            if (baseMat == null || !Plugin.ModelsOn) return;
            var s = new ModelSpec { name = "Adapter" + size.x.ToString("0.00") };
            s.P("core", Dark, 0.3f).Plate(Vector3.zero, size.x, size.y, size.z);
            var go = Build(s, parent, baseMat); go.name = "NA_Adapter"; go.transform.localPosition = center;
        }

        // Sustituye el modelo visible de un montaje de cañón (contenedor) por uno propio, colgado del mismo punto.
        internal static void ReplaceMountModel(GameObject prefab, ModelSpec spec)
        {
            if (!Plugin.ModelsOn) return;
            var root = prefab.transform; Bounds? bb = null; Material mat = null;
            foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!r.enabled || mf == null || mf.sharedMesh == null) continue;
                if (mat == null) mat = r.sharedMaterial;
                var mb = mf.sharedMesh.bounds; var l2 = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var c = l2.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                    if (bb == null) bb = new Bounds(c, Vector3.zero); else { var x = bb.Value; x.Encapsulate(c); bb = x; }
                }
                r.enabled = false;
            }
            if (bb == null || mat == null) return;
            var sb = SpecBounds(spec);
            var go = Build(spec, root, mat); go.name = "NA_Model";
            go.transform.localPosition = new Vector3(bb.Value.center.x, bb.Value.max.y - sb.max.y, bb.Value.center.z - sb.center.z);
            Plugin.Log.LogInfo($"[Modelos] {spec.name}: contenedor sustituido ({sb.size.z:0.0} m; original {bb.Value.size.z:0.0} m).");
        }

        // GAUSL-20 Sniper: contenedor aerodinámico con condensadores laterales y semitorreta frontal (grupo "gimbal").
        internal static readonly Vector3 SniperPivot = new Vector3(0f, 0f, 1.45f), SniperTip = new Vector3(0f, 0f, 2.45f);
        public static ModelSpec SniperPod()
        {
            var s = new ModelSpec { name = "SniperPod", length = 4.2f, trueSize = true };
            s.P("core", Gun, 0.35f).Lathe(new[] { -1.75f, 0f, -1.7f, 0.1f, -1.4f, 0.2f, 1.1f, 0.21f, 1.35f, 0.17f });
            s.P("core", Dark, 0.3f).Lathe(new[] { -1.8f, 0f, -1.8f, 0.08f, -1.75f, 0.1f });
            foreach (float x in new[] { -1f, 1f })
            {
                s.P("core", Dark, 0.25f).Plate(new Vector3(x * 0.2f, -0.02f, -0.3f), 0.08f, 0.16f, 1.6f);               // condensadores laterales
                for (int i = 0; i < 6; i++) s.P("core", Black, 0.4f).Plate(new Vector3(x * 0.245f, -0.02f, -0.95f + i * 0.26f), 0.01f, 0.14f, 0.05f);
            }
            s.P("core", Black, 0.3f).Plate(new Vector3(0f, 0.2f, -0.1f), 0.12f, 0.03f, 1.2f);                            // raíl de anclaje
            var g = s.P("gimbal", Grey, 0.5f); g.LatheAt(SniperPivot, new[] { -0.15f, 0f, -0.1f, 0.13f, 0.06f, 0.14f, 0.15f, 0.05f });
            s.P("gimbal", Black, 0.6f).LatheAt(SniperPivot, new[] { 0.1f, 0.045f, 0.9f, 0.04f, 1.0f, 0.03f });          // cañón de raíles
            s.P("gimbal", Tungsten, 0.8f).LatheAt(SniperPivot, new[] { 0.95f, 0.032f, 1.0f, 0.032f });
            return s;
        }

        // Cuerpo común de los contenedores de cañón (3 m, como el de 20 mm del juego), con carenado delantero y raíl de anclaje.
        static void GunPodBody(ModelSpec s)
        {
            s.P("core", Gun, 0.35f).Lathe(new[] { -1.5f, 0f, -1.45f, 0.1f, -1.2f, 0.19f, 0.9f, 0.2f, 1.2f, 0.15f, 1.3f, 0.1f });
            s.P("core", Dark, 0.3f).Lathe(new[] { -1.55f, 0f, -1.55f, 0.07f, -1.5f, 0.1f });
            s.P("core", Black, 0.3f).Plate(new Vector3(0f, 0.19f, -0.15f), 0.12f, 0.03f, 1.1f);
            s.P("core", Dark, 0.3f).Plate(new Vector3(0f, -0.16f, -0.2f), 0.1f, 0.08f, 0.9f);                      // tapa de munición
        }

        // GAU-15X Repeater: rotatorio de 6 cañones (grupo "barrels", gira sobre el eje del contenedor).
        internal static readonly Vector3 RepeaterTip = new Vector3(0f, 0f, 2.15f);
        public static ModelSpec RepeaterPod()
        {
            var s = new ModelSpec { name = "RepeaterPod", length = 3.7f, trueSize = true };
            GunPodBody(s);
            var b = s.P("barrels", Black, 0.6f);
            b.LatheAt(new Vector3(0f, 0f, 1.28f), new[] { 0f, 0.085f, 0.14f, 0.085f, 0.18f, 0.06f });                 // cubo
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad; var o = new Vector3(Mathf.Cos(a) * 0.05f, Mathf.Sin(a) * 0.05f, 1.4f);
                b.LatheAt(o, new[] { 0f, 0.013f, 0.75f, 0.013f, 0.75f, 0.006f }, 8);
            }
            foreach (float z in new[] { 1.62f, 2.05f })
                s.P("barrels", Gun, 0.5f).LatheAt(new Vector3(0f, 0f, z), new[] { 0f, 0.07f, 0.04f, 0.07f });          // abrazaderas
            return s;
        }

        // SGAU-60 Splinter: un único cañón de 40 mm con camisa y freno de boca.
        internal static readonly Vector3 SplinterTip = new Vector3(0f, 0f, 2.7f);
        public static ModelSpec SplinterPod()
        {
            var s = new ModelSpec { name = "SplinterPod", length = 4.2f, trueSize = true };
            GunPodBody(s);
            s.P("barrel", Gun, 0.45f).LatheAt(new Vector3(0f, 0f, 1.25f), new[] { 0f, 0.075f, 0.35f, 0.07f, 0.4f, 0.04f });   // camisa
            s.P("barrel", Black, 0.6f).LatheAt(new Vector3(0f, 0f, 1.6f), new[] { 0f, 0.034f, 0.95f, 0.03f });
            s.P("barrel", Dark, 0.5f).LatheAt(new Vector3(0f, 0f, 2.5f), new[] { 0f, 0.05f, 0.2f, 0.05f, 0.2f, 0.02f });       // freno de boca
            return s;
        }

        // HEL-L1: contenedor aerodinámico con radiadores, condensadores y una lente semiesférica fija delante (grupo "lens").
        internal static readonly Vector3 HelLens = new Vector3(0f, 0f, 2.0f);
        public static ModelSpec HelPod()
        {
            var s = new ModelSpec { name = "HelPod", length = 4.3f, trueSize = true };
            s.P("core", White, 0.25f).Lathe(new[] { -2.1f, 0f, -2.05f, 0.12f, -1.7f, 0.23f, 1.5f, 0.24f, 1.85f, 0.2f, 1.95f, 0.15f });
            s.P("core", Dark, 0.3f).Lathe(new[] { -2.15f, 0f, -2.15f, 0.09f, -2.1f, 0.12f });
            s.P("core", Black, 0.5f).Lathe(new[] { 1.9f, 0.165f, 1.98f, 0.165f, 1.98f, 0.13f });                       // bisel de la lente
            foreach (float x in new[] { -1f, 1f })
            {
                s.P("core", Grey, 0.3f).Plate(new Vector3(x * 0.23f, -0.03f, 0.1f), 0.08f, 0.18f, 2.0f);                 // condensadores
                for (int i = 0; i < 8; i++) s.P("core", Dark, 0.6f).Plate(new Vector3(x * 0.27f, -0.03f, -1.55f + i * 0.13f), 0.012f, 0.16f, 0.05f);   // radiador
            }
            s.P("core", Black, 0.3f).Plate(new Vector3(0f, 0.23f, -0.1f), 0.12f, 0.03f, 1.3f);
            s.P("lens", Glass, 0.95f).LatheAt(HelLens, new[] { -0.04f, 0.13f, 0.03f, 0.125f, 0.07f, 0.1f, 0.1f, 0.065f, 0.12f, 0.03f, 0.125f, 0f });
            return s;
        }

        // Flecha de tungsteno de 20 mm del Sniper.
        public static ModelSpec Flechette()
        {
            var s = new ModelSpec { name = "Flechette", length = 0.9f };
            s.P("core", Tungsten, 0.85f).Lathe(new[] { -0.45f, 0.008f, 0.3f, 0.01f, 0.45f, 0f });
            Fins(s.P("core", Dark, 0.3f), 4, 45f, 0.008f, 0.02f, -0.45f, -0.3f, -0.45f, -0.4f, 0.002f);
            return s;
        }

        // Célula común de los AVAACM: crucero furtivo de 6 m, sección hexagonal aplanada, cono, alas y colas negros,
        // toma dorsal y bodega ventral con compuertas ("doorL"/"doorR") y la carga visible ("load0".."load3").
        internal const float AvBayHx = 0.21f, AvBayY = -0.172f, AvBayZ0 = -1.9f, AvBayZ1 = 1.2f;
        static ModelSpec Avaacm(string name, Color skin, int loads, float loadLen, float loadR)
        {
            var s = new ModelSpec { name = name, length = 6f, trueSize = true };
            var b = s.P("core", skin, 0.2f); int i0 = b.v.Count;
            b.Lathe(new[] { -3.0f, 0.21f, -2.75f, 0.34f, 1.4f, 0.36f, 1.9f, 0.33f }, 6);
            Squash(b, i0, 0.55f);
            var nose = s.P("core", Black, 0.45f); i0 = nose.v.Count;
            nose.Lathe(new[] { 1.9f, 0.33f, 2.4f, 0.25f, 2.75f, 0.14f, 3.0f, 0f }, 6);              // cono negro
            Squash(nose, i0, 0.55f);
            var nz = s.P("core", Black, 0.5f); i0 = nz.v.Count;
            nz.Lathe(new[] { -3.05f, 0f, -3.05f, 0.15f, -3.0f, 0.21f }, 6);
            Squash(nz, i0, 0.55f);
            s.P("core", Black, 0.3f).Plate(new Vector3(0f, 0.17f, -1.0f), 0.26f, 0.04f, 0.6f);          // toma de aire dorsal
            s.P("core", Black, 0.3f).Fin(55f, 0.15f, 0.36f, -2.95f, -2.2f, -2.95f, -2.65f, 0.015f);      // colas en V negras
            s.P("core", Black, 0.3f).Fin(125f, 0.15f, 0.36f, -2.95f, -2.2f, -2.95f, -2.65f, 0.015f);
            // ala plegable negra
            s.P("wing", Black, 0.3f).Plate(new Vector3(0f, 0.215f, 0.1f), 2.9f, 0.035f, 0.42f);
            s.P("wing", Black, 0.5f).Plate(new Vector3(0f, 0.19f, 0.1f), 0.12f, 0.06f, 0.12f);
            // bodega: interior oscuro, carga y compuertas
            float bl = AvBayZ1 - AvBayZ0, bz = (AvBayZ0 + AvBayZ1) / 2f;
            s.P("core", Black, 0.1f).Plate(new Vector3(0f, AvBayY + 0.07f, bz), AvBayHx * 2f, 0.01f, bl);
            int cols = loads <= 2 ? loads : 2, rows = loads <= 2 ? 1 : 2;
            for (int i = 0; i < loads; i++)
            {
                float x = cols == 1 ? 0f : (i % 2 == 0 ? -1f : 1f) * AvBayHx * 0.5f;
                float z = rows == 1 ? bz : bz + ((i / 2) == 0 ? 1f : -1f) * bl * 0.25f;
                s.P("load" + i, White, 0.2f).LatheAt(new Vector3(x, AvBayY + 0.03f + loadR, z), new[] { -loadLen / 2f, 0f, -loadLen / 2f + 0.05f, loadR, loadLen / 2f - 0.25f, loadR, loadLen / 2f, 0f }, 8);
            }
            s.P("doorL", skin, 0.2f).Plate(new Vector3(-AvBayHx / 2f, AvBayY, bz), AvBayHx, 0.012f, bl);
            s.P("doorR", skin, 0.2f).Plate(new Vector3(AvBayHx / 2f, AvBayY, bz), AvBayHx, 0.012f, bl);
            s.P("core", Black, 0.2f).Plate(new Vector3(0f, AvBayY - 0.006f, bz), 0.02f, 0.004f, bl);    // junta de compuertas
            return s;
        }

        // AVAACM-2M29 Sickle: radar dorsal plano; 2 Scythe en la bodega.
        public static ModelSpec Sickle()
        {
            var s = Avaacm("Sickle", Gun, 2, 2.9f, 0.085f);
            s.P("core", White, 0.1f).Plate(new Vector3(0f, 0.18f, 0.9f), 0.4f, 0.02f, 0.9f);            // antena radar dorsal
            return s;
        }

        // AVAACM-4S Sierra 2: más oscuro, torreta EO/IR en la barbilla; 4 IRM-S2 en la bodega (2 x 2).
        public static ModelSpec Sierra2()
        {
            var s = Avaacm("Sierra2", Dark, 4, 1.45f, 0.06f);
            s.P("core", Glass, 0.9f).LatheAt(new Vector3(0f, -0.15f, 1.65f), new[] { -0.09f, 0f, -0.08f, 0.07f, 0.08f, 0.07f, 0.09f, 0f });
            s.P("core", Grey, 0.3f).Plate(new Vector3(0f, 0.18f, 0.9f), 0.34f, 0.02f, 0.7f);             // antena radar dorsal
            return s;
        }

        // KEW-AAM Saeta: dardo aire-aire de 3,7 m; ojiva de tungsteno muy afilada, tracas a lo largo del cuerpo
        // (sustentación sin ángulo de ataque) y cuatro aletas de control en delta recortado.
        public static ModelSpec Saeta()
        {
            var s = new ModelSpec { name = "Saeta", length = 3.7f };
            s.P("core", White, 0.3f).Lathe(new[] { -1.85f, 0.07f, -1.75f, 0.085f, 0.55f, 0.085f });
            s.P("core", Orange).Lathe(new[] { 0.55f, 0.086f, 0.65f, 0.086f });
            s.P("core", Tungsten, 0.85f).Lathe(new[] { 0.65f, 0.085f, 0.95f, 0.08f, 1.25f, 0.066f, 1.5f, 0.045f, 1.7f, 0.022f, 1.85f, 0f });
            s.P("core", Black, 0.5f).Lathe(new[] { -1.88f, 0f, -1.88f, 0.05f, -1.85f, 0.07f });
            Fins(s.P("core", Gun, 0.3f), 4, 45f, 0.08f, 0.035f, -1.2f, 0.45f, -0.95f, 0.2f, 0.008f);    // tracas
            Fins(s.P("core", Dark, 0.3f), 4, 45f, 0.08f, 0.16f, -1.82f, -1.25f, -1.82f, -1.6f, 0.01f);  // aletas de cola
            return s;
        }

        public static ModelSpec Rv()
        {
            var s = new ModelSpec { name = "Mk21A", length = 1.75f };
            s.P("core", Dark, 0.15f).Lathe(new[] { -0.84f, 0.27f, 0.70f, 0.08f, 0.80f, 0.05f, 0.85f, 0.028f, 0.875f, 0f });
            s.P("core", Grey, 0.8f).Lathe(new[] { -0.875f, 0f, -0.875f, 0.22f, -0.84f, 0.27f });
            return s;
        }

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static Shader lit; static bool loggedShader; static Texture2D metal;

        // Textura de metal cepillado gris (procedural, 256x256).
        static Texture2D MetalTex()
        {
            if (metal != null) return metal;
            const int N = 256;
            metal = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "NA_BrushedMetal", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var rnd = new System.Random(1234);
            var row = new float[N];
            for (int y = 0; y < N; y++) row[y] = (float)rnd.NextDouble();
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float streak = 0.5f * row[y] + 0.25f * row[(y + 1) % N] + 0.25f * row[(y + N - 1) % N]; // vetas a lo largo
                    float grain = (float)rnd.NextDouble();
                    float panel = (x % 64 == 0 || y % 128 == 0) ? 0.82f : 1f;                             // juntas de paneles
                    byte g = (byte)Mathf.Clamp(255f * panel * (0.80f + 0.14f * streak + 0.06f * grain), 0f, 255f);
                    px[y * N + x] = new Color32(g, g, g, 255);
                }
            metal.SetPixels32(px); metal.Apply(true, true);
            return metal;
        }
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, Bounds> specBounds = new Dictionary<string, Bounds>();

        internal static readonly Quaternion Folded = Quaternion.Euler(0f, 90f, 0f);

        static Bounds SpecBounds(ModelSpec s)
        {
            if (specBounds.TryGetValue(s.name, out var b)) return b;
            bool first = true;
            foreach (var p in s.parts)
            {
                if (p.Key.StartsWith("core") == false && s.parts.Keys.Any(k => k.StartsWith("core"))) { } // se incluyen todas las piezas
                bool wing = p.Key.StartsWith("wing|");
                foreach (var v0 in p.Value.v)
                {
                    var v = wing ? Folded * v0 : v0;   // el ala cuenta plegada: así viaja en el anclaje
                    if (first) { b = new Bounds(v, Vector3.zero); first = false; } else b.Encapsulate(v);
                }
            }
            specBounds[s.name] = b; return b;
        }

        static bool IsFx(Renderer r)
        {
            var mt = r.sharedMaterial;
            if (mt == null) return true;
            string sh = mt.shader != null ? mt.shader.name : "";
            return mt.renderQueue >= 3000 || sh.IndexOf("Particle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   sh.IndexOf("Additive", StringComparison.OrdinalIgnoreCase) >= 0 || sh.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static Material Mat(Material baseMat, string key)
        {
            if (mats.TryGetValue(key, out var m)) return m;
            var p = key.Split('|')[1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            // metal gris: solo se conserva la luminosidad de cada pieza (más clara u oscura)
            float lum = Mathf.Clamp(0.3f * p[0] + 0.59f * p[1] + 0.11f * p[2], 0.22f, 0.8f);
            var c = new Color(lum, lum, lum * 1.02f);
            // material limpio de URP/Lit: los shaders del juego usan máscaras que, sin sus UV, dan un brillo verde
            if (lit == null) lit = new[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit", "Standard" }
                .Select(Shader.Find).FirstOrDefault(x => x != null && x.isSupported);
            if (!loggedShader) { loggedShader = true; Plugin.Log.LogInfo($"[Modelos] shader del juego '{baseMat.shader?.name}', usado '{(lit != null ? lit.name : baseMat.shader?.name + " (copia)")}'."); }
            if (lit != null) m = new Material(lit);
            else
            {
                m = new Material(baseMat);
                foreach (var prop in new[] { "_BaseMap", "_MainTex" }) if (m.HasProperty(prop)) m.SetTexture(prop, Texture2D.whiteTexture);
            }
            m.name = "NA_" + key;
            foreach (var prop in new[] { "_BaseMap", "_MainTex" }) if (m.HasProperty(prop)) { m.SetTexture(prop, MetalTex()); m.SetTextureScale(prop, new Vector2(3f, 1f)); }
            foreach (var prop in new[] { "_BaseColor", "_Color" }) if (m.HasProperty(prop)) m.SetColor(prop, c);
            m.DisableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            // metal mate: con mucho metálico/pulido el reflejo del entorno del juego sale verde y brillante
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.3f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.25f);
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
            if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
            mats[key] = m; return m;
        }

        static GameObject Build(ModelSpec spec, Transform parent, Material baseMat)
        {
            var root = new GameObject("NA_Model");
            root.transform.SetParent(parent, false);
            foreach (var kv in spec.parts)
            {
                string group = kv.Key.Split('|')[0];
                var g = root.transform.Find(group);
                if (g == null)
                {
                    g = new GameObject(group).transform; g.SetParent(root.transform, false);
                    if (group == "wing") g.localRotation = Folded;   // plegada hasta el lanzamiento
                }
                string mk = spec.name + "/" + kv.Key;
                if (!meshes.TryGetValue(mk, out var mesh)) meshes[mk] = mesh = kv.Value.ToMesh("NA_" + mk);
                var go = new GameObject("part");
                go.transform.SetParent(g, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = Mat(baseMat, kv.Key);
            }
            return root;
        }

        // Sustituye la malla del misil (prefab del arma): tamaño real, centrado en la malla original.
        public static void ApplyToMissile(GameObject prefab, ModelSpec spec, HashSet<Mesh> originals, bool fit = false)
        {
            var root = prefab.transform; var w2l = root.worldToLocalMatrix;
            Bounds? bb = null; Material baseMat = null;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || mf.sharedMesh == null || IsFx(r)) continue;
                originals.Add(mf.sharedMesh);
                if (baseMat == null) baseMat = r.sharedMaterial;
                var mb = mf.sharedMesh.bounds; var l2 = w2l * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var c = l2.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                    if (bb == null) bb = new Bounds(c, Vector3.zero); else { var x = bb.Value; x.Encapsulate(c); bb = x; }
                }
                r.enabled = false;
            }
            if (baseMat == null) { Plugin.Log.LogWarning($"[Modelos] {prefab.name}: sin malla original."); return; }
            var model = Build(spec, root, baseMat);
            model.transform.localPosition = bb?.center ?? Vector3.zero;
            if (fit && bb.HasValue)
            {
                // arma que va en un anclaje: cabe en la malla original y se cuelga por arriba (lado del pilón)
                var o = bb.Value; var sb = SpecBounds(spec);
                float sc = Mathf.Min(o.size.z / Mathf.Max(sb.size.z, 0.01f), Mathf.Min(o.size.y / Mathf.Max(sb.size.y, 0.01f), o.size.x / Mathf.Max(sb.size.x, 0.01f)));
                model.transform.localScale = Vector3.one * sc;
                model.transform.localPosition = new Vector3(o.center.x, o.max.y - sb.max.y * sc, o.center.z - sb.center.z * sc);
            }
            Plugin.Log.LogInfo($"[Modelos] {prefab.name}: modelo {spec.name} ({spec.length:0.##} m; original {(bb?.size.z ?? 0f):0.##} m).");
        }

        // En los montajes (raíles, contenedores), sustituye cada malla igual a la del misil por el modelo escalado a su tamaño.
        public static int ApplyToMount(GameObject mountPrefab, ModelSpec spec, HashSet<Mesh> originals)
        {
            int n = 0; var rootT = mountPrefab.transform;
            foreach (var mf in mountPrefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || mf.sharedMesh == null || !originals.Contains(mf.sharedMesh)) continue;
                var mb = mf.sharedMesh.bounds;
                Vector3 ax = mf.transform.InverseTransformDirection(rootT.forward).normalized;
                Vector3 up = mf.transform.InverseTransformDirection(rootT.up).normalized;
                Vector3 side = Vector3.Cross(up, ax).normalized;
                float Ext(Vector3 d) => Mathf.Abs(mb.extents.x * d.x) + Mathf.Abs(mb.extents.y * d.y) + Mathf.Abs(mb.extents.z * d.z);
                float len = 2f * Ext(ax), hUp = Ext(up), wid = 2f * Ext(side);
                var bb = SpecBounds(spec);
                // escala que cabe en la malla original en largo, alto y ancho; se cuelga por arriba (lado del pilón)
                float sc = Mathf.Min(len / Mathf.Max(bb.size.z, 0.01f), Mathf.Min(2f * hUp / Mathf.Max(bb.size.y, 0.01f), wid / Mathf.Max(bb.size.x, 0.01f)));
                if (spec.maxScale > 0f) sc = Mathf.Min(sc, spec.maxScale);
                if (spec.trueSize) sc = 1f;
                var model = Build(spec, mf.transform, r.sharedMaterial);
                model.transform.localRotation = Quaternion.LookRotation(ax, up);
                model.transform.localScale = Vector3.one * sc;
                model.transform.localPosition = mb.center + up * (hUp - bb.max.y * sc) - ax * (bb.center.z * sc);
                r.enabled = false; n++;
            }
            return n;
        }
    }

    // ECMCM-200 Angel: sigue o rodea a la aeronave escoltada y derriba con láser los misiles enemigos que vienen hacia ella o hacia sí mismo.
    public class AngelDrone : MonoBehaviour
    {
        internal bool allowDetonate; bool warned;
        // Ninguna lógica del misil base (espoletas, autodestrucción del buscador, fallo de blanco) puede hacer estallar al dron;
        // solo la intercepción deliberada del Guardian. Si choca con el terreno, desaparece sin explotar.
        public static bool DetonatePre(Missile __instance, bool hitTerrain)
        {
            if (__instance == null) return true;
            var d = __instance.GetComponent<AngelDrone>(); var ng = __instance.GetComponent<NoGameDetonate>();
            if (d == null && ng == null) return true;
            if ((d != null && d.allowDetonate) || (ng != null && ng.allow)) return true;
            if (!__instance.IsServer) return false;
            if (d != null && !d.warned) { d.warned = true; Plugin.Log.LogInfo($"[Angel] detonación del misil base bloqueada en {__instance.name} (terreno: {hitTerrain})."); }
            if (ng != null && !ng.warned) { ng.warned = true; Plugin.Log.LogInfo($"[NoDetonate] detonación del misil base bloqueada en {__instance.name} (terreno: {hitTerrain})."); }
            if (hitTerrain) Fx.Remove(__instance);
            return false;
        }

        public float groundR = 1000f, groundAlt = 1000f;
        public float vmax = 343f, fuel = 120f, follow = 100f, orbitR = 250f, cap = 2000f, recharge = 120f, range = 2500f, beamKW = 400f, killBase = 250f;
        internal static readonly HashSet<Missile> live = new HashSet<Missile>();
        static readonly Dictionary<Unit, List<AngelDrone>> wings = new Dictionary<Unit, List<AngelDrone>>();
        int Slot()
        {
            if (esc == null) return 0;
            if (!wings.TryGetValue(esc, out var l)) wings[esc] = l = new List<AngelDrone>();
            l.RemoveAll(x => x == null || x.m == null || x.m.disabled || x.esc != esc);
            if (!l.Contains(this)) l.Add(this);
            return l.IndexOf(this);
        }
        void OnDestroy() { if (esc != null && wings.TryGetValue(esc, out var l)) l.Remove(this); }
        public bool laser = true;
        internal GlobalPosition? intercept;
        internal Unit Escort => esc != null && !esc.disabled ? esc : null;
        internal float FuelLeft => fuel;
        Missile m; Unit esc; float charge, dwell, need, glide, nextScan, lastLog; Missile lasing; LineRenderer beam;
        GlobalPosition lastEscPos; bool hasEsc;
        static readonly List<Unit> buf = new List<Unit>();
        static readonly FieldInfo fSelfDes = typeof(Missile).GetField("selfDestructAtSpeed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        void Awake()
        {
            m = GetComponent<Missile>(); charge = cap;
            if (m != null)
            {
                Plugin.KillMotors(m); if (fSelfDes != null && fSelfDes.FieldType == typeof(float)) fSelfDes.SetValue(m, 0f);
                // desde 0.35 el umbral de autodestrucción por velocidad está en el buscador, no en el misil
                foreach (var sk in GetComponentsInChildren<MissileSeeker>(true))
                {
                    var f = AccessTools.Field(sk.GetType(), "selfDestructAtSpeed");
                    if (f != null && f.FieldType == typeof(float)) f.SetValue(sk, 0f);
                }
            }
        }

        Unit PickEscort()
        {
            // cualquier unidad aliada marcada: avión, helicóptero, misil (otro Angel/Guardian incluido), vehículo, barco o edificio
            if (m.targetID.TryGetUnit(out var t) && t != null && t != m && !t.disabled && t.NetworkHQ != null && ReferenceEquals(t.NetworkHQ, m.NetworkHQ)) return t;
            return m.owner is Aircraft o && !o.disabled ? o : null;
        }

        void FixedUpdate()
        {
            if (m == null || m.disabled || !m.IsServer || m.rb == null) { Beam(null); return; }
            float dt = Time.fixedDeltaTime;
            if (esc == null || esc.disabled) { var e = PickEscort(); if (e != null && e != esc) { esc = e; Plugin.Log.LogInfo($"[Angel] escoltando a {esc.unitName}."); } }
            if (esc != null && !esc.disabled) { lastEscPos = esc.GlobalPosition(); hasEsc = true; }
            Fly(dt);
            if (laser && Plugin.AutoSystems) Laser(dt);
        }

        void Fly(float dt)
        {
            var rb = m.rb; Vector3 v = rb.linearVelocity; float s = v.magnitude;
            if (m.timeSinceSpawn < 0.5f) return;
            if (fuel <= 0f)
            {
                // sin combustible: planea y desaparece
                glide += dt;
                if (s > 1f) { rb.rotation = Quaternion.LookRotation(v); rb.angularVelocity = Vector3.zero; }
                if (glide > 3f) { Plugin.Log.LogInfo("[Angel] sin combustible."); Fx.Remove(m); m = null; }
                return;
            }
            GlobalPosition here = m.GlobalPosition();
            Vector3 vDes;
            if (intercept.HasValue) vDes = (intercept.Value - here).normalized * vmax;
            else if (!hasEsc) vDes = (s > 1f ? v / s : transform.forward) * vmax * 0.6f;
            else
            {
                GlobalPosition ep = esc != null && !esc.disabled ? esc.GlobalPosition() : lastEscPos;
                Vector3 ev = esc != null && !esc.disabled && esc.rb != null ? esc.rb.linearVelocity : Vector3.zero;
                float es = ev.magnitude;
                bool air = esc is Aircraft || esc is Missile; // aviones, helicópteros y misiles; el resto, terrestre o naval
                if (air && es >= 140f && es <= vmax * 1.05f)
                {
                    // seguimiento: a 'follow' m por detrás y algo por encima
                    // formación: cada dron del mismo escoltado ocupa su puesto (detrás, luego escalonados a izquierda y derecha)
                    int i = Slot(), k = (i + 1) / 2; float side = i == 0 ? 0f : (i % 2 == 1 ? -1f : 1f);
                    Vector3 fw = ev / es, rt = Vector3.Cross(Vector3.up, fw).normalized;
                    Vector3 slot = (ep - here) - fw * (follow + 25f * k) + rt * side * 60f * k + Vector3.up * (15f + 10f * k);
                    vDes = ev + Vector3.ClampMagnitude(slot * 0.6f, 150f);
                }
                else
                {
                    // órbita alrededor (aeronave lenta, en tierra o demasiado rápida para seguirla de cerca)
                    Vector3 rel = here - ep; rel.y = 0f;
                    if (rel.sqrMagnitude < 1f) rel = transform.right;
                    float d = rel.magnitude; Vector3 rh = rel / d;
                    Vector3 tang = Vector3.Cross(Vector3.up, rh);
                    float sp = Mathf.Clamp(es > vmax ? vmax : 170f, 140f, vmax);
                    // aéreo lento: órbita cercana; objetivo terrestre o naval: merodeo a groundR de radio y groundAlt de altura
                    int i = Slot(); float rOrb = (air ? orbitR : groundR) + 80f * i, hOrb = (air ? 120f : groundAlt) + 40f * i;   // órbitas escalonadas
                    vDes = tang * sp + rh * (rOrb - d) * 0.5f + Vector3.up * ((ep.y + hOrb - here.y) * 0.4f) + ev * (es > vmax ? 1f : 0f);
                }
            }
            if (vDes.magnitude > vmax) vDes = vDes.normalized * vmax;
            if (vDes.magnitude < 120f) vDes = (vDes.sqrMagnitude > 1f ? vDes.normalized : transform.forward) * 120f;
            // separación: no ocupar el mismo sitio que otro dron
            if (esc != null && wings.TryGetValue(esc, out var mates))
                foreach (var o in mates)
                {
                    if (o == null || o == this || o.m == null) continue;
                    Vector3 away = here - o.m.GlobalPosition(); float dd = away.magnitude;
                    if (dd < 40f && dd > 0.1f) vDes += away / dd * (40f - dd) * 2f;
                }
            Vector3 nv = v + Vector3.ClampMagnitude(vDes - v, 90f * dt); // ~9 g de maniobra
            rb.linearVelocity = nv;
            if (nv.sqrMagnitude > 1f) { rb.rotation = Quaternion.LookRotation(nv); rb.angularVelocity = Vector3.zero; }
            fuel -= dt * Mathf.Lerp(0.35f, 1f, nv.magnitude / vmax); // consumo ~ empuje
        }

        bool Hostile(Missile x) => x != null && x != m && !x.disabled && x.NetworkHQ != null && !ReferenceEquals(x.NetworkHQ, m.NetworkHQ);

        bool Threat(Missile x, GlobalPosition here)
        {
            if (x.targetID.TryGetUnit(out var t) && t != null && (t == m || t == esc)) return true;
            // sin objetivo conocido: munición que pasará cerca del escoltado o de sí mismo
            if (x.rb == null) return false;
            foreach (var p in new[] { here, hasEsc ? lastEscPos : here })
            {
                Vector3 rel = p - x.GlobalPosition(); Vector3 vr = x.rb.linearVelocity - (p.Equals(here) ? m.rb.linearVelocity : (esc?.rb != null ? esc.rb.linearVelocity : Vector3.zero));
                float tc = Vector3.Dot(rel, vr) / Mathf.Max(vr.sqrMagnitude, 1f);
                if (tc > 0f && tc < 12f && (rel - vr * tc).magnitude < 80f) return true;
            }
            return false;
        }

        void Laser(float dt)
        {
            charge = Mathf.Min(cap, charge + recharge * dt);
            GlobalPosition here = m.GlobalPosition();
            if (lasing != null && (!Hostile(lasing) || (lasing.GlobalPosition() - here).magnitude > range)) { lasing = null; dwell = 0f; }
            if (lasing == null && Time.time >= nextScan)
            {
                nextScan = Time.time + 0.2f;
                live.RemoveWhere(x => x == null || x.disabled);
                var cands = new HashSet<Missile>(live.Where(Hostile));
                BattlefieldGrid.GetUnitsInRangeNonAlloc(here, range, buf);
                foreach (var u in buf) if (u is Missile mx && Hostile(mx)) cands.Add(mx);
                lasing = cands.Where(x => (x.GlobalPosition() - here).magnitude <= range && Threat(x, here))
                    .OrderBy(x => TimeToImpact(x)).FirstOrDefault();
                if (lasing != null)
                {
                    dwell = 0f;
                    need = Mathf.Clamp(killBase + (lasing.rb != null ? lasing.rb.mass : 100f), 150f, 1500f);
                }
            }
            if (lasing == null || charge <= 1f) { Beam(null); if (lasing != null && Time.time - lastLog > 5f) { lastLog = Time.time; Plugin.Log.LogInfo("[Angel] condensador vacío."); } return; }
            float e = Mathf.Min(beamKW * dt, charge);
            charge -= e; dwell += e;
            Beam(lasing);
            if (dwell >= need)
            {
                Plugin.Log.LogInfo($"[Angel] {lasing.name} destruido a {(lasing.GlobalPosition() - here).magnitude:0} m ({need:0} kJ; quedan {charge:0}/{cap:0} kJ).");
                var dir = (lasing.GlobalPosition() - here).normalized;
                Fx.Detonate(lasing, -dir);
                lasing = null; dwell = 0f; Beam(null);
            }
        }

        float TimeToImpact(Missile x)
        {
            var t = x.targetID.TryGetUnit(out var u) && u != null ? u : (Unit)m;
            float d = (t.GlobalPosition() - x.GlobalPosition()).magnitude;
            return d / Mathf.Max(x.rb != null ? x.rb.linearVelocity.magnitude : 300f, 50f);
        }

        void Beam(Missile x)
        {
            if (x == null) { if (beam != null) beam.enabled = false; return; }
            if (beam == null)
            {
                beam = gameObject.AddComponent<LineRenderer>();
                beam.positionCount = 2; beam.useWorldSpace = true; beam.startWidth = 0.15f; beam.endWidth = 0.08f;
                var sh = new[] { "Universal Render Pipeline/Particles/Unlit", "Universal Render Pipeline/Unlit", "Sprites/Default" }.Select(Shader.Find).FirstOrDefault(z => z != null && z.isSupported);
                if (sh != null) { var mat = new Material(sh); var col = new Color(1f, 0.25f, 0.1f, 1f); foreach (var p in new[] { "_BaseColor", "_Color" }) if (mat.HasProperty(p)) mat.SetColor(p, col); beam.material = mat; }
                beam.startColor = beam.endColor = new Color(1f, 0.25f, 0.1f, 1f);
            }
            beam.enabled = true;
            beam.SetPosition(0, transform.position + transform.up * 0.25f);
            beam.SetPosition(1, x.transform.position);
        }

        public static void SpawnPost(Missile __result) { if (__result != null) live.Add(__result); }
    }

    // Estación de misiles desplegable: dispara en vertical contra vehículos enemigos en alcance.
    public class MolePod : MonoBehaviour
    {
        public GameObject missilePrefab; public int count = 4, salvo = 1; public float range = 15000f, turnDeg = 30f, vmax = 300f, accel = 60f, apex = 15f; public bool needLos;
        Unit u; float settled, nextScan, nextShot; int left = -1; readonly List<Missile> active = new List<Missile>();
        static readonly List<Unit> buf = new List<Unit>();

        void Awake() { u = GetComponent<Unit>(); }
        bool Server() => u != null && u.IsServer;
        internal Vector3 Top => transform.position + transform.up * ((u != null && u.definition != null && u.definition.height > 0.5f ? u.definition.height : 2.6f) + 1.5f);

        internal bool Los(Unit t)
        {
            Vector3 a = Top, b = t.transform.position + Vector3.up * 1.5f;
            foreach (var h in Physics.RaycastAll(a, b - a, (b - a).magnitude, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
            {
                var hu = h.collider.GetComponentInParent<Unit>();
                if (hu == u) continue;
                return hu == t;
            }
            return true;
        }

        bool Valid(Unit t) => t is GroundVehicle && !t.disabled && t.NetworkHQ != null && !ReferenceEquals(t.NetworkHQ, u.NetworkHQ);

        void FixedUpdate()
        {
            if (u == null || u.disabled || missilePrefab == null || !Server() || !Plugin.AutoSystems) return;
            if (left < 0) left = count;
            // desplegado: quieto y apoyado en el suelo
            bool still = u.speed < 0.5f && Physics.Raycast(transform.position + Vector3.up, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore);
            settled = still ? settled + Time.fixedDeltaTime : 0f;
            if (settled < 3f || left <= 0) return;
            active.RemoveAll(x => x == null || x.disabled);
            if (active.Count >= salvo || Time.time < nextShot || Time.time < nextScan) return;
            nextScan = Time.time + 1f;
            GlobalPosition here = u.GlobalPosition();
            BattlefieldGrid.GetUnitsInRangeNonAlloc(here, range, buf);
            var engaged = new HashSet<Unit>(active.Select(a => a.GetComponent<VlsGuide>()?.target).Where(t => t != null));
            var tgt = buf.Where(t => Valid(t) && (t.GlobalPosition() - here).magnitude <= range && (!needLos || Los(t)))
                .OrderBy(t => engaged.Contains(t) ? 1 : 0).ThenBy(t => (t.GlobalPosition() - here).sqrMagnitude).FirstOrDefault();
            if (tgt == null) return;
            var rot = Quaternion.LookRotation(Vector3.up, transform.forward);
            var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile(missilePrefab, Top, rot, Vector3.up * Mathf.Sqrt(2f * 9.81f * apex), tgt, u);
            if (m == null) return;
            var g = m.gameObject.AddComponent<VlsGuide>(); g.target = tgt; g.pod = needLos ? this : null; g.turnDeg = turnDeg; g.vmax = vmax; g.accel = accel; g.apex = apex; g.range = range;
            active.Add(m); left--; nextShot = Time.time + (salvo > 1 ? 1.5f : 3f);
            Plugin.Log.LogInfo($"[Mole] {u.unitName}: lanzado contra {tgt.unitName} a {(tgt.GlobalPosition() - here).magnitude / 1000f:0.#} km (quedan {left}).");
        }
    }

    // Lanzamiento en frío: expulsión hasta 10-20 m sobre el contenedor, giro hacia el blanco casi en suspensión,
    // encendido del motor y guiado. Con 'pod' exige línea de visión desde el contenedor (láser).
    public class VlsGuide : MonoBehaviour
    {
        public Unit target; public MolePod pod; public float turnDeg = 30f, vmax = 300f, accel = 60f, apex = 15f, range = 15000f;
        Missile m; int phase; bool lost; Vector3 vel; float y0, flown; GlobalPosition last; bool has;
        const float G = 9.81f;
        internal static readonly HashSet<Missile> cold = new HashSet<Missile>();
        public static void NotYetPost(Missile __instance, ref bool __result) { if (__result && cold.Contains(__instance)) __result = false; }
        void Awake()
        {
            m = GetComponent<Missile>(); if (m == null) return;
            Plugin.KillMotors(m); // la propulsión la lleva este componente
            cold.Add(m);
            foreach (var sk in GetComponentsInChildren<MissileSeeker>(true))   // sin autodestrucción por baja velocidad
            {
                var f = AccessTools.Field(sk.GetType(), "selfDestructAtSpeed");
                if (f != null && f.FieldType == typeof(float)) f.SetValue(sk, 0f);
            }
        }
        void OnDestroy() { if (m != null) cold.Remove(m); }

        Vector3 AimDir()
        {
            Vector3 rel = target.GlobalPosition() + Vector3.up * 1f - m.GlobalPosition();
            Vector3 tv = target.rb != null ? target.rb.linearVelocity : Vector3.zero;
            return (rel + tv * (rel.magnitude / Mathf.Max(vmax * 0.7f, 50f))).normalized;
        }

        void FixedUpdate()
        {
            if (m == null || m.disabled || !m.IsServer || m.rb == null) return;
            var rb = m.rb; float dt = Time.fixedDeltaTime;
            var p = m.GlobalPosition(); if (has) flown += (p - last).magnitude; last = p;
            if (!has) { has = true; y0 = p.y; vel = Vector3.up * Mathf.Sqrt(2f * G * apex); }
            switch (phase)
            {
                case 0: // expulsión: sube por inercia hasta ~apex m
                    vel += Vector3.down * G * dt;
                    rb.linearVelocity = vel; rb.rotation = Quaternion.LookRotation(Vector3.up, transform.up); rb.angularVelocity = Vector3.zero;
                    if (vel.y <= 0.5f) { phase = 1; vel = Vector3.zero; }
                    return;
                case 1: // en el ápice: se orienta hacia el blanco manteniendo la altura
                    if (target == null || target.disabled) { lost = true; phase = 2; cold.Remove(m); return; }
                    var want = Quaternion.LookRotation(AimDir());
                    rb.linearVelocity = Vector3.down * 0.5f; rb.angularVelocity = Vector3.zero;
                    rb.rotation = Quaternion.RotateTowards(rb.rotation, want, 270f * dt);
                    if (Quaternion.Angle(rb.rotation, want) < 3f)
                    {
                        phase = 2; rb.linearVelocity = rb.rotation * Vector3.forward * 30f; cold.Remove(m);
                        Plugin.Log.LogInfo($"[Mole] {m.name}: motor encendido a {p.y - y0:0} m sobre el contenedor.");
                    }
                    return;
            }
            // motor encendido
            Vector3 v = rb.linearVelocity; float s = v.magnitude;
            bool burning = flown < range * 1.2f;
            float ns = burning ? Mathf.Min(s + accel * dt, vmax) : s;
            if (!lost && (target == null || target.disabled)) lost = true;
            if (!lost && pod != null && (!pod || !pod.isActiveAndEnabled || !pod.Los(target)))
            { lost = true; Plugin.Log.LogInfo("[Mole] Kingpin sin línea de visión: pierde la guía."); }
            if (!lost) { Fx.Steer(m, target, turnDeg, ns); return; }
            if (s > 1f) { rb.linearVelocity = v / s * ns; rb.rotation = Quaternion.LookRotation(v); rb.angularVelocity = Vector3.zero; }
        }
    }

    // ECMCM-300 Guardian: señuelo de escolta. Imita la firma radar/IR del escoltado, lanza bengalas, interfiere
    // misiles de guiado activo, radares y aviones, guarda reserva para amenazas inminentes y, si hace falta y llega a tiempo,
    // intercepta el misil con su propio cuerpo.
    public class GuardianSuite : MonoBehaviour
    {
        internal static GameObject flarePrefab;
        public int flares = 120; public float cap = 1340f, recharge = 120f, reserveFrac = 0.4f, jamKW = 50f, jamIntensity = 1f,
            jamRange = 20000f, radarRange = 15000f, flareSeduce = 0.35f;
        Missile m; AngelDrone drone; float charge, nextScan, nextFlare, lastRcs; IRSource ir;
        Unit jamTarget; Missile intercepting; readonly Dictionary<Missile, float> engagedSince = new Dictionary<Missile, float>();
        readonly HashSet<Missile> rolled = new HashSet<Missile>(), jammedLogged = new HashSet<Missile>();
        Unit lastJamLogged;
        static readonly List<Unit> buf = new List<Unit>();

        void Awake() { m = GetComponent<Missile>(); drone = GetComponent<AngelDrone>(); charge = cap; }

        Unit Esc => drone != null ? drone.Escort : null;
        bool Hostile(Unit x) => x != null && !x.disabled && x.NetworkHQ != null && !ReferenceEquals(x.NetworkHQ, m.NetworkHQ);
        static Unit TargetOf(Missile x) => x.targetID.TryGetUnit(out var t) ? t : Fx.Get<Unit>(x, "target");

        void FixedUpdate()
        {
            if (m == null || m.disabled || !m.IsServer || !Plugin.AutoSystems) return;
            float dt = Time.fixedDeltaTime;
            charge = Mathf.Min(cap, charge + recharge * dt);
            Mimic();
            if (intercepting != null) { Intercept(); return; }
            if (jamTarget != null) Jam(jamTarget, dt, imminent: false);
            if (Time.time < nextScan) return;
            nextScan = Time.time + 0.2f;
            Think();
        }

        // firma: RCS e IR del escoltado
        void Mimic()
        {
            var e = Esc; if (e == null || e.disabled || Time.time - lastRcs < 1f) return;
            lastRcs = Time.time;
            try
            {
                m.RCS = e.RCS;
                var src = e.GetIRSource();
                if (ir == null) { ir = new IRSource(transform, 1f, false); m.AddIRSource(ir); }
                if (src != null) ir.intensity = src.intensity;
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[Guardian] firma: " + ex.Message); lastRcs = float.MaxValue; }
        }

        void Think()
        {
            var e = Esc; GlobalPosition here = m.GlobalPosition();
            float reserve = cap * reserveFrac;
            AngelDrone.live.RemoveWhere(x => x == null || x.disabled);
            var threats = AngelDrone.live.Where(x => Hostile(x) && x != m && (x.GlobalPosition() - here).magnitude <= radarRange).ToList();
            // 1) amenaza inminente para el escoltado: bengalas, interferencia y, si no basta, intercepción
            var toEsc = threats.Where(x => e != null && TargetOf(x) == e).OrderBy(x => Tti(x, e)).ToList();
            foreach (var x in toEsc.Where(x => Tti(x, e) < 10f || (x.GlobalPosition() - e.GlobalPosition()).magnitude < 5000f))
            {
                if (!engagedSince.ContainsKey(x)) engagedSince[x] = Time.time;
                Counter(x, true);
                if (Time.time - engagedSince[x] > 1.5f && Tti(x, e) < 7f && TargetOf(x) == e && CanIntercept(x, e))
                {
                    intercepting = x; jamTarget = null;
                    Plugin.Log.LogInfo($"[Guardian] {x.name} sigue hacia {e.unitName} (impacto en {Tti(x, e):0.#} s): voy a interceptarlo.");
                    return;
                }
            }
            if (toEsc.Count > 0 && charge < reserve) { jamTarget = toEsc[0]; return; }
            // 2) misiles contra sí mismo (su supervivencia va después)
            foreach (var x in threats.Where(x => TargetOf(x) == m && Tti(x, m) < 8f)) if (charge > reserve) Counter(x, false);
            if (charge <= reserve) { jamTarget = null; return; }
            // 3) fuentes de radar enemigas (aire, tierra, mar); 4) aviones enemigos cercanos
            BattlefieldGrid.GetUnitsInRangeNonAlloc(here, jamRange, buf);
            jamTarget = buf.Where(u => Hostile(u) && !(u is Missile) && Safe(() => u.HasRadarEmission()))
                           .OrderBy(u => (u.GlobalPosition() - here).sqrMagnitude).FirstOrDefault()
                        ?? buf.Where(u => Hostile(u) && u is Aircraft && (u.GlobalPosition() - here).magnitude < radarRange)
                           .OrderBy(u => (u.GlobalPosition() - here).sqrMagnitude).FirstOrDefault();
            if (jamTarget != null && jamTarget != lastJamLogged)
            {
                lastJamLogged = jamTarget;
                Plugin.Log.LogInfo($"[Guardian] interfiriendo {jamTarget.unitName} a {(jamTarget.GlobalPosition() - here).magnitude / 1000f:0.#} km. Condensador {charge:0}/{cap:0} kJ.");
            }
        }

        static bool Safe(Func<bool> f) { try { return f(); } catch { return false; } }

        float Tti(Missile x, Unit t)
        {
            Vector3 rel = t.GlobalPosition() - x.GlobalPosition();
            Vector3 vr = (x.rb != null ? x.rb.linearVelocity : Vector3.zero) - (t.rb != null ? t.rb.linearVelocity : Vector3.zero);
            float closing = Vector3.Dot(vr, rel.normalized);
            return closing > 1f ? rel.magnitude / closing : 999f;
        }

        void Counter(Missile x, bool forEscort)
        {
            var sk = Fx.Get<MissileSeeker>(x, "seeker");
            if (sk is IRSeeker irs)
            {
                if (flares > 0 && Time.time >= nextFlare)
                {
                    nextFlare = Time.time + 0.6f; flares -= 2; PopFlares();
                    if (!rolled.Contains(x) || UnityEngine.Random.value < 0.15f)
                    {
                        rolled.Add(x);
                        if (UnityEngine.Random.value < flareSeduce * (1f - Mathf.Clamp01(AccessTools.Field(irs.GetType(), "flareRejectionCurrent") != null ? Fx.Get<float>(irs, "flareRejectionCurrent") : Fx.Get<float>(irs, "flareRejection"))))
                        {
                            x.SetTarget(m); if (ir != null) Fx.Set(irs, "IRTarget", ir);
                            Plugin.Log.LogInfo($"[Guardian] {x.name} (IR) atraído por bengalas/firma. Bengalas: {flares}.");
                        }
                    }
                }
            }
            else if (sk is ARHSeeker || sk is SARHSeeker)
            {
                Jam(x, 0.2f, imminent: forEscort);
                if (Fx.Get<bool>(sk, "isJammed") && jammedLogged.Add(x))
                    Plugin.Log.LogInfo($"[Guardian] {x.name} (radar) interferido. Condensador {charge:0}/{cap:0} kJ.");
            }
        }

        void Jam(Unit t, float dt, bool imminent)
        {
            if (t == null || t.disabled) { if (t == jamTarget) jamTarget = null; return; }
            float reserve = imminent ? 0f : cap * reserveFrac;
            float e = jamKW * dt;
            if (charge - e < reserve) { if (t == jamTarget) jamTarget = null; return; }
            float d = (t.GlobalPosition() - m.GlobalPosition()).magnitude;
            if (d > jamRange) { if (t == jamTarget) jamTarget = null; return; }
            charge -= e;
            float fall = Mathf.Sqrt(Mathf.Clamp01(1f - d / jamRange));
            try { t.Jam(new Unit.JamEventArgs { jammingUnit = m, jamAmount = jamIntensity * dt * fall }); }
            catch (Exception ex) { Plugin.Log.LogWarning("[Guardian] Jam: " + ex.Message); jamTarget = null; }
        }

        void PopFlares()
        {
            if (flarePrefab == null) return;
            var e = Esc as Aircraft;
            for (int i = 0; i < 2; i++)
                try
                {
                    var f = Instantiate(flarePrefab, transform.position, transform.rotation);
                    var fl = f.GetComponent<IRFlare>();
                    Vector3 v = (m.rb != null ? m.rb.linearVelocity : Vector3.zero) + UnityEngine.Random.insideUnitSphere * 15f + Vector3.down * 10f;
                    if (fl != null && e != null) fl.LaunchFlare(e, transform, v);
                }
                catch (Exception ex) { Plugin.Log.LogWarning("[Guardian] bengala: " + ex.Message); flarePrefab = null; return; }
        }

        bool CanIntercept(Missile x, Unit e)
        {
            if (drone == null || drone.FuelLeft <= 0f || x.rb == null) return false;
            float tti = Tti(x, e); Vector3 p0 = x.GlobalPosition() - m.GlobalPosition(), vm = x.rb.linearVelocity;
            for (float t = 0.25f; t < tti * 0.95f; t += 0.25f)
                if ((p0 + vm * t).magnitude <= (drone.vmax + 30f) * t * 0.85f) return true;
            return false;
        }

        void Intercept()
        {
            var x = intercepting; var e = Esc;
            if (x == null || x.disabled || x.rb == null || (e != null && TargetOf(x) != e)) { intercepting = null; drone.intercept = null; return; }
            Vector3 rel = x.GlobalPosition() - m.GlobalPosition();
            if (rel.magnitude < 25f)
            {
                Plugin.Log.LogInfo($"[Guardian] {x.name} interceptado: el Guardian se sacrifica.");
                Fx.Detonate(x, -rel.normalized);
                if (drone != null) drone.allowDetonate = true;
                Fx.Detonate(m, rel.normalized); intercepting = null; return;
            }
            // punto de intercepción: primera posición futura del misil alcanzable a velocidad máxima
            Vector3 vm = x.rb.linearVelocity; float best = -1f;
            for (float t = 0.1f; t < 20f; t += 0.1f) if ((rel + vm * t).magnitude <= (drone.vmax + 30f) * t) { best = t; break; }
            drone.intercept = m.GlobalPosition() + rel + vm * Mathf.Max(best, 0f);
            Counter(x, true);
        }
    }

    // Despliegue del ala plegable (en todos los equipos): gira 90° sobre su pivote poco después del lanzamiento.
    public class WingDeploy : MonoBehaviour
    {
        public float delay = 0.35f, time = 0.6f;
        Missile m; readonly List<Transform> wings = new List<Transform>();
        void Start()
        {
            m = GetComponent<Missile>();
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "wing" && t.parent != null && t.parent.name == "NA_Model") wings.Add(t);
        }
        void Update()
        {
            if (m == null || wings.Count == 0) return;
            float k = Mathf.Clamp01((m.timeSinceSpawn - delay) / time);
            k = k * k * (3f - 2f * k);
            var q = Quaternion.Slerp(Models.Folded, Quaternion.identity, k);
            foreach (var w in wings) if (w != null) w.localRotation = q;
            if (k >= 1f) enabled = false;
        }
    }

    // Marca: la lógica del misil base no puede hacerlo estallar (solo el mod, con 'allow').
    public class NoGameDetonate : MonoBehaviour { public bool allow; internal bool warned; }

    // RRCM-3 Centinel: sube a 30 km, sigue recto o merodea a 30 km del blanco marcado durante su autonomía.
    public class CentinelFlight : MonoBehaviour
    {
        public float alt = 30000f, speed = 240f, orbitR = 30000f, endurance = 300f;
        Missile m; float t, glide; Unit tgt; GlobalPosition? center; bool logged;
        void Awake() { m = GetComponent<Missile>(); if (m != null) Plugin.KillMotors(m); }
        void FixedUpdate()
        {
            if (m == null || m.disabled || !m.IsServer || m.rb == null) return;
            float dt = Time.fixedDeltaTime; t += dt;
            var rb = m.rb; Vector3 v = rb.linearVelocity;
            if (t > endurance)
            {
                glide += dt;
                if (v.sqrMagnitude > 1f) { rb.rotation = Quaternion.LookRotation(v); rb.angularVelocity = Vector3.zero; }
                if (glide > 3f) { Plugin.Log.LogInfo("[Centinel] autonomía agotada."); Fx.Remove(m); m = null; }
                return;
            }
            if (m.timeSinceSpawn < 0.5f) return;
            if (tgt == null && m.targetID.TryGetUnit(out var u) && u != null) tgt = u;
            if (tgt != null && !tgt.disabled) center = tgt.GlobalPosition();
            GlobalPosition here = m.GlobalPosition();
            Vector3 fwd = v; fwd.y = 0f; if (fwd.sqrMagnitude < 1f) { fwd = transform.forward; fwd.y = 0f; }
            fwd.Normalize();
            Vector3 hdir = fwd;
            if (center.HasValue)
            {
                Vector3 rel = here - center.Value; rel.y = 0f; float d = rel.magnitude;
                if (d > orbitR * 1.15f) hdir = -rel / d;                                       // aproximación
                else
                {
                    if (!logged) { logged = true; Plugin.Log.LogInfo($"[Centinel] merodeando a {orbitR / 1000f:0} km del blanco a {here.y / 1000f:0.#} km de altura."); }
                    Vector3 rh = rel / Mathf.Max(d, 1f), tang = Vector3.Cross(Vector3.up, rh);
                    hdir = (tang + rh * ((orbitR - d) / orbitR) * 2f).normalized;              // órbita
                }
            }
            float climb = Mathf.Clamp((alt - here.y) * 0.02f, -40f, 60f);
            Vector3 vDes = hdir * Mathf.Sqrt(Mathf.Max(speed * speed - climb * climb, 100f)) + Vector3.up * climb;
            Vector3 nv = v + Vector3.ClampMagnitude(vDes - v, 25f * dt);
            rb.linearVelocity = nv;
            if (nv.sqrMagnitude > 1f) { rb.rotation = Quaternion.LookRotation(nv); rb.angularVelocity = Vector3.zero; }
        }
    }

    // Radar aire-superficie del Centinel: detector del juego (comparte contactos con la facción, data link).
    public class CentinelRadar : TargetDetector
    {
        public float range = 150000f, interval = 2f;
        static readonly List<Unit> buf = new List<Unit>();
        static readonly FieldInfo fInterval = AccessTools.Field(typeof(TargetDetector), "checkInterval");
        int found;

        protected override void Awake()
        {
            attachedUnit = GetComponent<Unit>(); scanner = transform; shared = true; activated = true;
            visualRange = range; maxSpeed = 1000f; rotators = new Rotator[0];
            fInterval?.SetValue(this, interval);
            if (attachedUnit != null) attachedUnit.radar = this;
            base.Awake();
        }

        public override float GetRadarRange() => range;

        protected override void TargetSearch()
        {
            var u = attachedUnit as Missile;
            if (u == null || u.disabled || !u.IsServer || !Plugin.AutoSystems || u.GlobalPosition().y < 3000f) return;
            GlobalPosition here = u.GlobalPosition(); int n = 0;
            BattlefieldGrid.GetUnitsInRangeNonAlloc(here, range, buf);
            foreach (var t in buf)
            {
                if (t == null || t.disabled || t == u || t.NetworkHQ == null || ReferenceEquals(t.NetworkHQ, u.NetworkHQ) || t is Missile) continue;
                Vector3 a = transform.position, b = t.transform.position + Vector3.up * 2f;
                bool blocked = false;
                foreach (var h in Physics.RaycastAll(a, b - a, (b - a).magnitude, ~0, QueryTriggerInteraction.Ignore))
                { var hu = h.collider.GetComponentInParent<Unit>(); if (hu != t && hu != u) { blocked = true; break; } }
                if (blocked) continue;
                DetectTarget(t); n++;
            }
            if (n != found) { found = n; Plugin.Log.LogInfo($"[Centinel] radar: {n} contactos enemigos compartidos."); }
        }
    }

    // HSAAM-S20 Dandelion: con blanco, acelera a hipersónico y a 2 km se abre en 20 dardos que vuelan por inercia.
    public class DandelionBus : MonoBehaviour
    {
        public GameObject dartPrefab; public int darts = 20; public float vmax = 1900f, accel = 200f, burnRange = 60000f, splitAt = 2000f, spread = 12f, turnDeg = 25f;
        Missile m; float flown; GlobalPosition last; bool has, done, init; Vector3 vel;
        void Awake() { m = GetComponent<Missile>(); if (m != null) Plugin.KillMotors(m); }
        void FixedUpdate()
        {
            if (done || m == null || m.disabled || !m.IsServer || m.rb == null) return;
            var p = m.GlobalPosition(); if (has) flown += (p - last).magnitude; last = p; has = true;
            if (m.timeSinceSpawn < 0.4f) return;
            var rb = m.rb;
            if (!init) { init = true; vel = rb.linearVelocity; if (vel.sqrMagnitude < 1f) vel = transform.forward * 50f; Plugin.NeutralizeAero(m); rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; }
            rb.linearVelocity = vel; // la velocidad la lleva el mod, no la física del misil base
            Vector3 v = vel; float s = v.magnitude, dt = Time.fixedDeltaTime;
            bool burning = flown < burnRange;
            bool hasT = m.targetID.TryGetUnit(out var t) && t != null && !t.disabled;
            float ns = burning ? Mathf.Min(s + accel * dt, hasT ? vmax : 600f) : s;
            if (!hasT) { if (s > 1f) { vel = v / s * ns; rb.linearVelocity = vel; rb.rotation = Quaternion.LookRotation(vel); rb.angularVelocity = Vector3.zero; } return; }
            float d = (t.GlobalPosition() - p).magnitude;
            if (d <= splitAt) { done = true; Split(t, Mathf.Max(ns, 300f)); return; }
            Fx.Steer(m, t, turnDeg, ns); vel = rb.linearVelocity;
        }

        void Split(Unit t, float speed)
        {
            // punto de intercepción con la velocidad de los dardos (iterativo)
            Vector3 rel = t.GlobalPosition() - m.GlobalPosition(), tv = t.rb != null ? t.rb.linearVelocity : Vector3.zero, aim = rel;
            for (int i = 0; i < 4; i++) aim = rel + tv * (aim.magnitude / speed);
            Vector3 fwd = aim.normalized, right = Vector3.Cross(Vector3.up, fwd).normalized; if (right.sqrMagnitude < 0.5f) right = transform.right;
            Vector3 up = Vector3.Cross(fwd, right);
            Unit owner = m.owner != null ? m.owner : (Unit)m;
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
            for (int i = 0; i < darts; i++)
            {
                // espiral (girasol) vista desde el blanco: la red se abre con la distancia y llega con el radio fijado
                float r = spread * Mathf.Sqrt((i + 0.5f) / darts), a = i * 137.508f * Mathf.Deg2Rad;
                Vector3 off = (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r;
                Vector3 dir = (aim + off).normalized;
                Vector3 pos = transform.position + fwd * (2f + 0.3f * i) + off * (2f / Mathf.Max(aim.magnitude, 1f));
                var dm = NetworkSceneSingleton<Spawner>.i.SpawnMissile(dartPrefab, pos, Quaternion.LookRotation(dir), dir * speed, null, owner);
                if (dm != null) { var d = dm.gameObject.AddComponent<InertDart>(); d.target = t; d.launchVel = dir * speed; }
            }
            Plugin.Log.LogInfo($"[Dandelion] abierto a {rel.magnitude:0} m de {t.unitName}: {darts} dardos a {speed:0} m/s hacia el punto de intercepción.");
            Fx.Remove(m);
        }
    }

    // Dardo cinético: sin guía ni motor. Su trayectoria la integra el mod (gravedad y rozamiento leve) para que
    // la aerodinámica y el buscador del misil base no lo desvíen, y detecta el impacto contra el blanco en
    // coordenadas relativas (a ~2 km/s un dardo recorre ~40 m por paso de física y atravesaría al avión).
    public class InertDart : MonoBehaviour
    {
        internal static float hitRadius = 5f;
        public Unit target; public Vector3 launchVel;
        Missile m; Vector3 vel; bool init, done;
        void Awake()
        {
            m = GetComponent<Missile>();
            if (m != null) Plugin.KillMotors(m);
            foreach (var s in GetComponentsInChildren<MissileSeeker>(true)) s.enabled = false;
            // sin colisionadores: al nacer juntos se empujaban unos a otros y salían despedidos; el impacto lo calcula el mod
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }
        void FixedUpdate()
        {
            if (done || m == null || m.disabled || !m.IsServer || m.rb == null) return;
            float dt = Time.fixedDeltaTime;
            if (!init) { init = true; if (m.rb.linearVelocity.sqrMagnitude > 1f && launchVel.sqrMagnitude < 1f) launchVel = m.rb.linearVelocity; vel = launchVel; Plugin.NeutralizeAero(m); }
            // impacto contra el blanco: punto más cercano del segmento de este paso en el sistema del blanco
            if (target != null && !target.disabled)
            {
                Vector3 rel = target.GlobalPosition() - m.GlobalPosition();
                Vector3 vr = vel - (target.rb != null ? target.rb.linearVelocity : Vector3.zero);
                float tc = Mathf.Clamp(Vector3.Dot(rel, vr) / Mathf.Max(vr.sqrMagnitude, 1f), 0f, dt);
                if ((rel - vr * tc).magnitude <= hitRadius)
                {
                    done = true;
                    m.transform.position += vel * tc; m.rb.position = m.transform.position; m.rb.linearVelocity = vel;
                    Fx.Detonate(m, -vr.normalized);
                    return;
                }
            }
            // terreno u otros objetos en el tramo de este paso
            if (Physics.Raycast(m.transform.position, vel, out var hit, vel.magnitude * dt, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<Missile>() != m)
            {
                done = true; m.transform.position = hit.point; m.rb.position = hit.point; m.rb.linearVelocity = vel;
                Fx.Detonate(m, hit.normal); return;
            }
            vel += Physics.gravity * dt;
            vel -= vel * (0.002f * dt);  // rozamiento leve de un dardo de 40 mm
            m.rb.linearVelocity = vel;
            if (vel.sqrMagnitude > 1f) { m.rb.rotation = Quaternion.LookRotation(vel); m.rb.angularVelocity = Vector3.zero; }
            if (m.timeSinceSpawn > 8f || vel.magnitude < 50f) { done = true; Fx.Remove(m); }
        }
    }

    public enum SubMode { Kinetic, Bomb, Pattern }

    // Portador cuasibalístico: sube hasta el apogeo, se coloca sobre el blanco y se divide en caída libre a la altura fijada.
    public class QbmCarrier : MonoBehaviour
    {
        public GameObject subPrefab; public int count = 10; public SubMode mode;
        public float split = 30000f, apogee = 36000f, a1 = 45f, radius = 3000f, vmax = 2060f, accel = 150f, turn = 20f;
        Missile m; BallisticMissileGuidance g; int phase; bool done;
        const float G = 9.81f;
        static readonly List<Unit> buf = new List<Unit>();

        public void Set(GameObject p, int n, SubMode md, float s, float a) { subPrefab = p; count = n; mode = md; split = s; apogee = Mathf.Max(a, s + 2000f); }
        void Awake() { m = GetComponent<Missile>(); g = GetComponentInChildren<BallisticMissileGuidance>(true); if (m != null) Plugin.KillMotors(m); }

        Unit Marked() => m.targetID.TryGetUnit(out var u) && u != null && !u.disabled ? u : null;
        GlobalPosition Aim()
        {
            var u = Marked(); if (u != null) return u.GlobalPosition();
            return g != null ? (GlobalPosition)Plugin.fKnownPos.GetValue(g) : m.GlobalPosition() + transform.forward * 50000f;
        }

        void FixedUpdate()
        {
            if (done || m == null || m.disabled || !m.IsServer || m.rb == null || m.timeSinceSpawn < 0.5f) return;
            float dt = Time.fixedDeltaTime; var rb = m.rb; Vector3 v = rb.linearVelocity;
            GlobalPosition here = m.GlobalPosition(), aim = Aim();
            Vector3 toH = aim - here; toH.y = 0f; float dh = toH.magnitude;
            Vector3 dirH = dh > 1f ? toH / dh : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 vH = v; vH.y = 0f;
            float splitY = aim.y + split;
            if (phase == 0)
            {
                float vyUp = Mathf.Max(0f, v.y);
                if (here.y + vyUp * vyUp / (2f * G) >= apogee) { phase = 1; Plugin.Log.LogInfo($"[QBM] fin de propulsión a {here.y / 1000f:0.#} km, {dh / 1000f:0.#} km del blanco."); }
                else
                {
                    float tUp = Mathf.Sqrt(2f * Mathf.Max(apogee - here.y, 1000f) / G) + vyUp / G;
                    float tFall = Mathf.Sqrt(2f * Mathf.Max(apogee - splitY, 100f) / G);
                    Vector3 aH = Vector3.ClampMagnitude(dirH * (dh / Mathf.Max(tUp + tFall, 10f)) - vH, a1 * 0.6f);
                    v += (aH + Vector3.up * Mathf.Sqrt(Mathf.Max(0f, a1 * a1 - aH.sqrMagnitude))) * dt;
                }
            }
            else
            {
                float hRel = here.y - splitY;
                if (v.y < 0f && hRel <= 0f) { done = true; Split(aim, dh); return; }
                // caída libre; solo corrige la horizontal para llegar sobre el blanco a la altura de separación
                float t = hRel > 0f ? (v.y + Mathf.Sqrt(Mathf.Max(0f, v.y * v.y + 2f * G * hRel))) / G : 1f;
                v += Vector3.ClampMagnitude(dirH * (dh / Mathf.Max(t, 1f)) - vH, 15f * dt);
            }
            rb.linearVelocity = v;
            if (v.sqrMagnitude > 1f) { rb.rotation = Quaternion.LookRotation(v); rb.angularVelocity = Vector3.zero; }
        }

        bool Valid(Unit u) => u != null && !u.disabled && u.NetworkHQ != null && !ReferenceEquals(u.NetworkHQ, m.NetworkHQ) &&
            !(u is Missile) && !(u is Aircraft) && !(u is Scenery) && u.speed < 60f;

        void Split(GlobalPosition aim, float dh)
        {
            var marked = Marked();
            GlobalPosition center = marked != null ? marked.GlobalPosition() : aim;
            var salvo = new SubFuse.Salvo { hq = m.NetworkHQ, pool = new List<Unit>(), center = center };
            if (mode != SubMode.Pattern)
            {
                BattlefieldGrid.GetUnitsInRangeNonAlloc(center, radius, buf);
                if (marked != null) salvo.pool.Add(marked);
                salvo.pool.AddRange(buf.Where(u => u != marked && Valid(u)).OrderBy(u => (u.GlobalPosition() - center).sqrMagnitude).Take(count));
            }
            Unit owner = m.owner != null ? m.owner : (Unit)m;
            Vector3 v = m.rb.linearVelocity;
            for (int i = 0; i < count; i++)
            {
                Unit t = salvo.pool.Count > 0 ? salvo.pool[i % salvo.pool.Count] : null;
                Vector3 pos = transform.position + UnityEngine.Random.insideUnitSphere * 4f;
                Vector3 vel = v + UnityEngine.Random.insideUnitSphere * 15f;
                var s = NetworkSceneSingleton<Spawner>.i.SpawnMissile(subPrefab, pos, Quaternion.LookRotation(vel), vel, t, owner);
                if (s == null) continue;
                var sm = s.gameObject.AddComponent<Submunition>();
                sm.mode = mode; sm.salvo = salvo; sm.radius = radius; sm.vmax = vmax; sm.accel = accel; sm.turnDeg = turn;
                if (t != null) { sm.target = t; salvo.Assign(t, 1); }
                if (mode == SubMode.Pattern)
                {
                    float r = radius * Mathf.Sqrt((i + 0.5f) / count), a = i * 137.508f * Mathf.Deg2Rad; // girasol: reparto uniforme
                    sm.point = center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                }
            }
            Plugin.Log.LogInfo($"[QBM] {name}: dividido a {(m.GlobalPosition().y - aim.y) / 1000f:0.#} km sobre el blanco ({dh / 1000f:0.#} km en horizontal) en {count} submuniciones {mode}" +
                (mode == SubMode.Pattern ? "." : $" hacia {salvo.pool.Count} objetivo(s)."));
            Fx.Remove(m);
        }
    }

    // Submunición: dardo cinético, minibomba planeadora o proyectil-mina (Porcupine).
    public class Submunition : MonoBehaviour
    {
        internal static float mineLife = 600f, trigger = 2f;
        public SubMode mode; public SubFuse.Salvo salvo; public Unit target; public GlobalPosition point;
        public float radius = 3000f, vmax = 2060f, accel = 150f, turnDeg = 20f;
        public bool mine, allow; bool fired;
        Missile m; float nextScan, mineT;
        static readonly List<Unit> buf = new List<Unit>();
        static int mines;

        void Awake() { m = GetComponent<Missile>(); }
        bool Alive(Unit u) => u != null && !u.disabled;
        bool Enemy(Unit u) => Alive(u) && u.NetworkHQ != null && !ReferenceEquals(u.NetworkHQ, salvo?.hq) && !(u is Missile);
        bool Valid(Unit u) => Enemy(u) && !(u is Aircraft) && !(u is Scenery) && u.speed < 60f;

        void FixedUpdate()
        {
            if (m == null || !m.IsServer || fired) return;
            if (mine)
            {
                mineT += Time.fixedDeltaTime;
                if (mineT >= mineLife) Fire("tiempo agotado");
                else if (Time.time >= nextScan) { nextScan = Time.time + 0.2f; if (EnemyNear()) Fire("contacto"); }
                return;
            }
            if (m.disabled || m.rb == null || m.timeSinceSpawn < 0.3f) return;
            var rb = m.rb; Vector3 v = rb.linearVelocity; float s = v.magnitude;
            if (mode == SubMode.Pattern)
            {
                Vector3 rel = point - m.GlobalPosition();
                if (s > 1f)
                {
                    Vector3 dir = Vector3.RotateTowards(v / s, rel.normalized, turnDeg * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f);
                    rb.linearVelocity = dir * s; rb.rotation = Quaternion.LookRotation(dir); rb.angularVelocity = Vector3.zero;
                }
                return;
            }
            if (!Alive(target))
            {
                if (target != null) { salvo.Assign(target, -1); target = null; }
                if (Time.time >= nextScan) { nextScan = Time.time + 0.5f; target = Pick(); if (target != null) salvo.Assign(target, 1); }
            }
            if (Alive(target)) Fx.Steer(m, target, turnDeg, mode == SubMode.Kinetic ? Mathf.Min(s + accel * Time.fixedDeltaTime, vmax) : s);
            else if (s > 1f) { rb.rotation = Quaternion.LookRotation(v); rb.angularVelocity = Vector3.zero; } // sin objetivo: caída por inercia
        }

        Unit Pick()
        {
            var best = salvo.pool.Where(Valid).OrderBy(salvo.Load).ThenBy(u => (u.GlobalPosition() - m.GlobalPosition()).sqrMagnitude).FirstOrDefault();
            if (best != null) return best;
            BattlefieldGrid.GetUnitsInRangeNonAlloc(salvo.center, radius, buf);
            best = buf.Where(Valid).OrderBy(salvo.Load).ThenBy(u => (u.GlobalPosition() - salvo.center).sqrMagnitude).FirstOrDefault();
            if (best != null) salvo.pool.Add(best);
            return best;
        }

        bool EnemyNear()
        {
            foreach (var c in Physics.OverlapSphere(transform.position, trigger, ~0, QueryTriggerInteraction.Ignore))
            {
                var u = c.GetComponentInParent<Unit>();
                if (u != null && u != m && Enemy(u)) return true;
            }
            return false;
        }

        // Llamado desde el prefijo de Missile.Detonate: decide si el impacto detona o deja una mina.
        internal bool OnDetonate()
        {
            if (mode != SubMode.Pattern || allow) return true;
            if (!m.IsServer) return false;               // el servidor decide; los clientes reciben la RPC
            if (EnemyNear()) { allow = true; return true; }
            if (!mine)
            {
                mine = true; mines++;
                var rb = m.rb; if (rb != null) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.isKinematic = true; }
                m.enabled = false;
                if (mines % 10 == 1) Plugin.Log.LogInfo($"[Porcupine] mina en el suelo ({mines} en total).");
            }
            return false;
        }

        void Fire(string why)
        {
            fired = true; allow = true; mine = false;
            m.enabled = true;
            transform.position += Vector3.up * 0.5f;
            if (m.rb != null) m.rb.position = transform.position;
            Plugin.Log.LogInfo($"[Porcupine] mina detonada ({why}).");
            Fx.Detonate(m, Vector3.up);
        }

        void OnDestroy() { if (salvo != null && target != null) salvo.Assign(target, -1); }

        public static bool DetonatePre(Missile __instance)
        {
            var s = __instance != null ? __instance.GetComponent<Submunition>() : null;
            return s == null || s.OnDetonate();
        }
    }

    static class Mirv
    {
        public static void GuidanceInitPost(BallisticMissileGuidance __instance)
        {
            var mis = Plugin.fSeekerMissile.GetValue(__instance) as Missile;
            if (mis == null || !Plugin.RvAim.TryGetValue(mis, out var aim)) return;
            Plugin.RvAim.Remove(mis);
            Plugin.fKnownPos.SetValue(__instance, aim);
            Plugin.fKnownVel.SetValue(__instance, Vector3.zero);
            Plugin.fErr?.SetValue(__instance, Vector3.zero);
            Plugin.fSeekerTarget?.SetValue(__instance, null);
            mis.SetAimpoint(aim, Vector3.zero);
        }
    }

    // AVAACM (Sickle / Sierra 2): misil de crucero con radar propio que lanza misiles aire-aire.
    // Marca: avión enemigo = caza; unidad terrestre o naval (de cualquier bando) = órbita de guardia; avión aliado = escolta; sin marca = barrido en zigzag.
    public class AvaacmDrone : MonoBehaviour
    {
        public string label = "AVAACM";
        public GameObject childPrefab; public int ammo = 2;
        public float cruiseAlt = 30000f, cruiseSpeed = 111f, dashSpeed = 111f, endurance = 300f, climbRate = 200f, gLimit = 30f;
        public float launchRange = 40000f, refireDelay = 2f, searchR = 20000f, loiterR = 6000f, guardR = 20000f, escortDist = 1000f;
        public float weaveDeg = 40f, weavePeriod = 60f;
        public bool stealth, ram, warhead, dataLink = true, childFromLauncher;
        public Missile rangeRef; public float rangeFrac = 0.8f, rangeFallback = 45000f;
        public float lowAgl = 60f, evadeSeconds = 10f, pulseEvery = 8f, pulseLength = 2f, accurateM = 1500f, ramRadius = 12f;

        enum Mark { None, EnemyAir, Ground, FriendAir }
        class Track { public GlobalPosition pos; public Vector3 vel; public float time; }

        Missile m; AvaacmRadar radar; NoGameDetonate ng;
        bool init, boosting = true, done; Mark mark; Unit marked, target, kami; bool kamiAir;
        GlobalPosition? center; Vector3 launchDir; float t0, fuel, glide, nextThink, nextPulse, pulseUntil, evadeUntil, lastSeen, lastLog;
        int sPhase; float breakSide = 1f; string state = "";
        readonly Dictionary<Unit, Track> tracks = new Dictionary<Unit, Track>();
        readonly Dictionary<Unit, Missile> inFlight = new Dictionary<Unit, Missile>();
        float nextShot; int fired; BayDoors doors;
        static readonly List<Unit> buf = new List<Unit>();

        void Awake()
        {
            m = GetComponent<Missile>(); radar = GetComponent<AvaacmRadar>(); ng = GetComponent<NoGameDetonate>();
            if (m != null) Plugin.KillMotors(m);
            fuel = endurance;
        }

        void Log(string s) => Plugin.Log.LogInfo($"[{label}] {s}");
        void State(string s) { if (s != state) { state = s; Log(s); } }

        // ---- contactos ----
        internal void Saw(Unit u)
        {
            if (u == null || m == null) return;
            if (!tracks.TryGetValue(u, out var t)) tracks[u] = t = new Track();
            t.pos = u.GlobalPosition(); t.vel = u.rb != null ? u.rb.linearVelocity : Vector3.zero; t.time = Time.time;
        }

        bool Hostile(Unit u) => u != null && !u.disabled && u != m && u.NetworkHQ != null && m.NetworkHQ != null && !ReferenceEquals(u.NetworkHQ, m.NetworkHQ);
        bool FriendTracks(Unit u) { try { return m.NetworkHQ != null && m.NetworkHQ.IsTargetPositionAccurate(u, accurateM); } catch { return false; } }

        // Posición conocida: radar propio reciente, sensores aliados, o estima por la última traza.
        bool Known(Unit u, out GlobalPosition p, out Vector3 v)
        {
            v = Vector3.zero; p = default;
            if (u == null) return false;
            tracks.TryGetValue(u, out var tr);
            if (tr != null && Time.time - tr.time < 3f) { v = tr.vel; p = tr.pos + tr.vel * (Time.time - tr.time); return true; }
            if (FriendTracks(u)) { p = u.GlobalPosition(); v = u.rb != null ? u.rb.linearVelocity : Vector3.zero; return true; }
            if (u == marked && mark != Mark.None && tr == null) { p = u.GlobalPosition(); v = u.rb != null ? u.rb.linearVelocity : Vector3.zero; return true; } // la marca del lanzador
            if (tr != null && Time.time - tr.time < 30f) { v = tr.vel; p = tr.pos + tr.vel * (Time.time - tr.time); return true; }
            return false;
        }

        IEnumerable<Unit> AirContacts(GlobalPosition here)
        {
            var seen = new HashSet<Unit>();
            foreach (var kv in tracks) if (kv.Key != null && kv.Key is Aircraft && Hostile(kv.Key) && Time.time - kv.Value.time < 10f && seen.Add(kv.Key)) yield return kv.Key;
            if (!dataLink || radar == null) yield break;
            BattlefieldGrid.GetUnitsInRangeNonAlloc(here, radar.range, buf);
            foreach (var u in buf.ToArray()) if (u is Aircraft && Hostile(u) && !seen.Contains(u) && FriendTracks(u) && seen.Add(u)) yield return u;
        }

        float Dist(Unit u, GlobalPosition here) => Known(u, out var p, out _) ? (p - here).magnitude : float.MaxValue;
        float HDist(GlobalPosition a, GlobalPosition b) { var r = a - b; r.y = 0f; return r.magnitude; }

        // ---- disparo ----
        bool Busy(Unit u) { if (inFlight.TryGetValue(u, out var f) && f != null && !f.disabled) return true; return false; }

        void CheckEvaded()
        {
            foreach (var kv in inFlight.ToList())
                if (kv.Value == null || kv.Value.disabled)
                {
                    inFlight.Remove(kv.Key);
                    if (kv.Key != null && !kv.Key.disabled) Log($"{kv.Key.unitName} ha eludido el misil.");
                    else if (kv.Key != null) Log($"{kv.Key.unitName} destruido.");
                }
        }

        bool TryFire(Unit u, GlobalPosition here)
        {
            if (!Plugin.AutoSystems || ammo <= 0 || childPrefab == null || u == null || u.disabled || Time.time < nextShot || Busy(u)) return false;
            if (!Known(u, out var tp, out var tv)) return false;
            Vector3 rel = tp - here; float d = rel.magnitude;
            if (d > launchRange) return false;
            Vector3 dir = (rel + tv * (d / 900f)).normalized;
            float sp = Mathf.Max(m.rb.linearVelocity.magnitude, 180f);
            if (doors == null) doors = GetComponent<BayDoors>();
            Unit owner = childFromLauncher && m.owner != null && !m.owner.disabled ? m.owner : (Unit)m;
            Missile c = null;
            try { c = NetworkSceneSingleton<Spawner>.i.SpawnMissile(childPrefab, transform.position - transform.up * 1.4f + dir * 2f, Quaternion.LookRotation(dir), dir * sp - transform.up * 15f, u, owner); }
            catch (Exception e) { Plugin.Log.LogWarning($"[{label}] fallo al lanzar: {e.Message}"); }
            nextShot = Time.time + refireDelay;
            if (c == null) return false;
            inFlight[u] = c; ammo--; doors?.Fire(fired++);
            Log($"lanza {childPrefab.name} contra {u.unitName} a {d / 1000f:0.#} km (quedan {ammo}).");
            return true;
        }

        // ---- vuelo ----
        float TerrainY(GlobalPosition here, Vector3 worldPos)
        {
            float best = 0f;
            foreach (float k in new[] { 0f, 2f, 5f })
            {
                Vector3 p = worldPos + new Vector3(m.rb.linearVelocity.x, 0f, m.rb.linearVelocity.z) * k;
                if (Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out var hit, 20000f, ~0, QueryTriggerInteraction.Ignore))
                {
                    var hu = hit.collider.GetComponentInParent<Unit>(); if (hu == m) continue;
                    best = Mathf.Max(best, here.y - (worldPos.y - hit.point.y));
                }
            }
            return best;
        }

        Vector3 HDir(GlobalPosition to, GlobalPosition here)
        {
            Vector3 r = to - here; r.y = 0f;
            if (r.sqrMagnitude > 1f) return r.normalized;
            Vector3 f = m.rb.linearVelocity; f.y = 0f; return f.sqrMagnitude > 1f ? f.normalized : Vector3.forward;
        }

        Vector3 OrbitDir(GlobalPosition c, float R, GlobalPosition here)
        {
            Vector3 rel = here - c; rel.y = 0f; float d = rel.magnitude;
            if (d > R * 1.15f) return -rel / d;
            Vector3 rh = rel / Mathf.Max(d, 1f), tang = Vector3.Cross(Vector3.up, rh);
            return (tang + rh * ((R - d) / R) * 2f).normalized;
        }

        void Fly(Vector3 hdir, float altY, float speed, bool terrain, GlobalPosition here, float dt)
        {
            var rb = m.rb; Vector3 v = rb.linearVelocity;
            float wantY = terrain ? TerrainY(here, transform.position) + lowAgl : altY;
            float err = wantY - here.y;
            // descenso limitado para nivelar sin pasarse: v = sqrt(2 a h), con a = 20 m/s²
            float above = Mathf.Max(here.y - wantY, 0f), maxDesc = Mathf.Min(terrain ? 150f : 60f, Mathf.Sqrt(2f * 20f * above) + 3f);
            float climb = boosting ? Mathf.Clamp(err * 0.05f, -60f, climbRate)
                : Mathf.Clamp(err * (terrain ? 0.25f : 0.03f), -maxDesc, terrain ? 120f : speed * 0.5f);
            // suelo de seguridad: nunca por debajo de 30 m sobre el terreno o el mar
            float floorY = terrain ? wantY - lowAgl : (here.y < 4000f ? TerrainY(here, transform.position) : -1e6f);
            if (here.y < floorY + 30f) climb = Mathf.Max(climb, 40f);
            float hs = boosting ? speed : Mathf.Sqrt(Mathf.Max(speed * speed - climb * climb, 100f));
            Vector3 vDes = hdir * hs + Vector3.up * climb;
            Vector3 nv = v + Vector3.ClampMagnitude(vDes - v, (boosting ? 80f : gLimit) * dt);
            rb.linearVelocity = nv;
            if (nv.sqrMagnitude > 1f) { rb.rotation = Quaternion.LookRotation(nv); rb.angularVelocity = Vector3.zero; }
            if (!boosting) fuel -= dt * Mathf.Pow(Mathf.Max(nv.magnitude / cruiseSpeed, 0.5f), 1.5f) * (here.y < 3000f ? 1.3f : 1f);
        }

        void Detonate(Vector3 normal)
        {
            done = true;
            if (ng != null) ng.allow = true;
            if (warhead) Fx.Detonate(m, normal); else Fx.Remove(m);
        }

        // ---- lógica ----
        void FixedUpdate()
        {
            if (done || m == null || m.disabled || !m.IsServer || m.rb == null) return;
            float dt = Time.fixedDeltaTime;
            if (m.timeSinceSpawn < 0.5f) return;
            GlobalPosition here = m.GlobalPosition();
            if (!init) Init(here);
            if (here.y < -1f) { Log($"impacto contra el mar ({here.y:0} m)."); Detonate(Vector3.up); return; }
            if (fuel <= 0f) { OutOfFuel(dt); return; }
            if (boosting && here.y >= cruiseAlt * 0.95f) { boosting = false; Log($"altura de crucero alcanzada ({here.y / 1000f:0.#} km)."); }
            CheckEvaded();
            if (Time.time >= nextThink) { nextThink = Time.time + 0.5f; Think(here); }

            // radar: siempre encendido salvo en la aproximación sigilosa del Sierra 2
            bool silent = stealth && !boosting && kami == null && target != null && (mark != Mark.FriendAir || EscortNear(target, here));
            if (radar != null) radar.on = !silent || Time.time < pulseUntil;

            if (kami != null) { Kamikaze(here, dt); return; }
            if (stealth && target != null && (mark != Mark.FriendAir || EscortNear(target, here)) && !boosting) { Sneak(here, dt); return; }

            // vuelo de crucero
            float alt = cruiseAlt, spd = cruiseSpeed; Vector3 hd;
            if (target != null) TryFire(target, here);
            switch (mark)
            {
                case Mark.Ground:
                    if (marked != null && !marked.disabled) center = marked.GlobalPosition();
                    hd = center.HasValue ? OrbitDir(center.Value, guardR, here) : HDir(here + launchDir, here);
                    State($"guardia en órbita a {guardR / 1000f:0} km de {(marked != null ? marked.unitName : "la marca")}");
                    break;
                case Mark.FriendAir when marked != null && !marked.disabled:
                    hd = Escort(here, ref alt, ref spd);
                    break;
                default:
                    if (target != null && Known(target, out var tp, out var tv))
                    {
                        float d = (tp - here).magnitude;
                        hd = HDir(tp + tv * Mathf.Min(d / 300f, 60f), here);
                        if (ammo == 0 || HDist(tp, here) < launchRange * 0.3f) hd = OrbitDir(tp, Mathf.Min(launchRange * 0.4f, 15000f), here); // sin misiles o muy cerca: lo sigue rondando
                        State($"persiguiendo a {target.unitName}");
                    }
                    else if (center.HasValue) { hd = OrbitDir(center.Value, loiterR, here); State($"merodeando ({loiterR / 1000f:0} km) en busca de aviones enemigos"); }
                    else
                    {
                        float a = weaveDeg * Mathf.Sin(2f * Mathf.PI * (Time.time - t0) / Mathf.Max(weavePeriod, 5f));
                        hd = Quaternion.AngleAxis(a, Vector3.up) * launchDir;
                        State("barrido en zigzag en la dirección de lanzamiento");
                    }
                    break;
            }
            Fly(hd, alt, spd, false, here, dt);
        }

        void Init(GlobalPosition here)
        {
            init = true; t0 = Time.time;
            if (launchRange <= 0f)
            {
                float r = 0f;
                if (rangeRef != null) try { r = rangeRef.CalcRange(Mathf.Max(m.rb.linearVelocity.magnitude, 150f), cruiseAlt, Mathf.Min(cruiseAlt, 8000f), 200000f, 0f, out _) * rangeFrac; } catch { }
                launchRange = r > 1000f ? r : rangeFallback;
                Log($"alcance de lanzamiento {launchRange / 1000f:0.#} km{(r > 1000f ? "" : " (valor por defecto)")}.");
            }
            launchDir = m.rb.linearVelocity; launchDir.y = 0f; if (launchDir.sqrMagnitude < 1f) { launchDir = transform.forward; launchDir.y = 0f; }
            launchDir.Normalize();
            if (m.targetID.TryGetUnit(out var u) && u != null && u != m && !u.disabled)
            {
                marked = u;
                bool air = u is Aircraft || u is Missile;
                mark = air ? (Hostile(u) ? Mark.EnemyAir : Mark.FriendAir) : Mark.Ground;
                if (mark == Mark.EnemyAir) target = u;
                if (mark == Mark.Ground) center = u.GlobalPosition();
            }
            Log($"lanzado: {(mark == Mark.None ? "sin marca" : mark + " " + marked.unitName)}, {ammo} misiles, {fuel / 60f:0.#} min de combustible.");
        }

        bool EscortNear(Unit t, GlobalPosition here) =>
            marked != null && !marked.disabled && Known(t, out var p, out _) && (p - marked.GlobalPosition()).magnitude < 15000f;

        Vector3 Escort(GlobalPosition here, ref float alt, ref float spd)
        {
            GlobalPosition ep = marked.GlobalPosition(); Vector3 ev = marked.rb != null ? marked.rb.linearVelocity : Vector3.zero;
            Vector3 fw = ev; fw.y = 0f; fw = fw.sqrMagnitude > 1f ? fw.normalized : launchDir;
            Vector3 rt = Vector3.Cross(Vector3.up, fw);
            GlobalPosition slot = ep - fw * (escortDist * 0.7f) + rt * (escortDist * 0.7f);
            alt = ep.y; float d = HDist(slot, here);
            spd = Mathf.Clamp(new Vector2(ev.x, ev.z).magnitude + d * 0.05f, cruiseSpeed * 0.6f, dashSpeed);
            State($"escoltando a {marked.unitName} a {escortDist / 1000f:0.#} km");
            return d > 50f ? HDir(slot, here) : fw;
        }

        void Think(GlobalPosition here)
        {
            if (target != null && (target.disabled || !Known(target, out _, out _)))
            {
                if (mark != Mark.Ground) center = tracks.TryGetValue(target, out var tr) ? tr.pos : target.GlobalPosition();
                Log(target.disabled ? $"objetivo {target.unitName} destruido." : $"contacto con {target.unitName} perdido.");
                target = null; sPhase = 0; if (mark == Mark.EnemyAir) mark = Mark.None;
            }
            if (target == null)
            {
                var cands = AirContacts(here).Where(u => !u.disabled);
                if (mark == Mark.Ground && !stealth) cands = cands.Where(u => Dist(u, here) <= launchRange);
                else if (mark == Mark.FriendAir) cands = cands.Where(u => stealth ? EscortNear(u, here) : Dist(u, here) <= launchRange);
                else if (center.HasValue && mark != Mark.Ground) cands = cands.Where(u => Known(u, out var p, out _) && HDist(p, center.Value) <= searchR);
                target = cands.OrderBy(u => Dist(u, here)).FirstOrDefault();
                if (target != null) { Log($"nuevo objetivo: {target.unitName} a {Dist(target, here) / 1000f:0.#} km."); sPhase = 0; }
            }
            // Sierra 2 sin misiles: embestida o picado
            if (ram && ammo <= 0 && kami == null && inFlight.Count == 0) PickKamikaze(here);
        }

        // ---- Sierra 2: aproximación sigilosa a ras de suelo ----
        void Sneak(GlobalPosition here, float dt)
        {
            if (!Known(target, out var tp, out var tv)) { Fly(OrbitDir(center ?? here, loiterR, here), cruiseAlt, cruiseSpeed, false, here, dt); return; }
            // pulso de radar solo si ningún sensor aliado sigue al blanco
            if (Time.time >= nextPulse && !FriendTracks(target)) { nextPulse = Time.time + pulseEvery; pulseUntil = Time.time + pulseLength; }
            Vector3 toT = HDir(tp, here);
            if (sPhase == 0)
            {
                State($"aproximación sigilosa a ras de suelo hacia {target.unitName}");
                if (Busy(target) || (ammo > 0 && TryFire(target, here)))
                {
                    sPhase = 1; evadeUntil = Time.time + evadeSeconds; breakSide = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                }
                float d = (tp - here).magnitude;
                Fly(HDir(tp + tv * Mathf.Min(d / dashSpeed, 30f), here), 0f, dashSpeed, true, here, dt);
            }
            else
            {
                State("rotura y evasión tras el disparo");
                Fly(Quaternion.AngleAxis(130f * breakSide, Vector3.up) * toT, 0f, dashSpeed, true, here, dt);
                if (Time.time > evadeUntil && !Busy(target)) { sPhase = 0; Log($"{target.unitName} sigue activo: nuevo ataque."); }
            }
        }

        // ---- Sierra 2 sin misiles ----
        void PickKamikaze(GlobalPosition here)
        {
            float reach = fuel / Mathf.Pow(dashSpeed / cruiseSpeed, 1.5f); // segundos a velocidad máxima
            foreach (var u in AirContacts(here).OrderBy(x => Dist(x, here)))
                if (Known(u, out var p, out var v) && Intercept(p - here, v, dashSpeed, out float ti) && ti < reach * 0.9f)
                { kami = u; kamiAir = true; Log($"sin misiles: embestida contra {u.unitName} (intercepción en {ti:0} s)."); return; }
            if (radar == null) return;
            BattlefieldGrid.GetUnitsInRangeNonAlloc(here, Mathf.Min(radar.range, reach * dashSpeed), buf);
            var g = buf.Where(u => Hostile(u) && !(u is Aircraft) && !(u is Missile) && Known(u, out _, out _))
                .OrderBy(u => (u.radar is Radar || u.GetComponentInChildren<Radar>(true) != null) ? 0 : 1).ThenBy(u => (u.GlobalPosition() - here).sqrMagnitude).FirstOrDefault();
            if (g != null) { kami = g; kamiAir = false; Log($"sin misiles: picado contra {g.unitName}{(g.radar is Radar ? " (radar)" : "")}."); }
        }

        static bool Intercept(Vector3 rel, Vector3 tv, float s, out float t)
        {
            float a = Vector3.Dot(tv, tv) - s * s, b = 2f * Vector3.Dot(rel, tv), c = Vector3.Dot(rel, rel);
            t = -1f;
            if (Mathf.Abs(a) < 1e-3f) { if (b < 0f) t = -c / b; return t > 0f; }
            float disc = b * b - 4f * a * c; if (disc < 0f) return false;
            float sq = Mathf.Sqrt(disc), t1 = (-b - sq) / (2f * a), t2 = (-b + sq) / (2f * a);
            t = Mathf.Min(t1, t2); if (t <= 0f) t = Mathf.Max(t1, t2);
            return t > 0f;
        }

        void Kamikaze(GlobalPosition here, float dt)
        {
            if (kami.disabled) { Log($"{kami.unitName} ya destruido."); kami = null; return; }
            var rb = m.rb; Vector3 v = rb.linearVelocity;
            // impacto: punto más cercano de este paso en el sistema del blanco
            Vector3 rel = kami.GlobalPosition() - here, vr = v - (kami.rb != null ? kami.rb.linearVelocity : Vector3.zero);
            float tc = Mathf.Clamp(Vector3.Dot(rel, vr) / Mathf.Max(vr.sqrMagnitude, 1f), 0f, dt * 2f);
            if ((rel - vr * tc).magnitude <= (kamiAir ? ramRadius : ramRadius + 6f)) { Log($"impacto contra {kami.unitName}."); Detonate(-vr.normalized); return; }
            if (!kamiAir && Physics.Raycast(transform.position, v, out var hit, v.magnitude * dt * 2f + 5f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<Unit>() != m)
            { Log($"impacto en {hit.collider.name} junto a {kami.unitName} ({rel.magnitude:0} m)."); Detonate(hit.normal); return; }
            float s = Mathf.Min(v.magnitude + 40f * dt, dashSpeed);
            Fx.Steer(m, kami, kamiAir ? 25f : 35f, Mathf.Max(s, 120f));
            fuel -= dt * Mathf.Pow(Mathf.Max(s / cruiseSpeed, 0.5f), 1.5f);
            State(kamiAir ? $"embistiendo a {kami.unitName}" : $"picado contra {kami.unitName}");
        }

        void OutOfFuel(float dt)
        {
            if (warhead) { Log("sin combustible: autodestrucción."); Detonate(Vector3.up); return; }
            glide += dt; var rb = m.rb;
            if (rb.linearVelocity.sqrMagnitude > 1f) { rb.rotation = Quaternion.LookRotation(rb.linearVelocity); rb.angularVelocity = Vector3.zero; }
            if (glide > 3f) { Log("sin combustible."); done = true; Fx.Remove(m); }
        }
    }

    // Radar de los AVAACM: busca en un cono frontal, comparte los contactos con la facción (data link) y avisa al dron.
    public class AvaacmRadar : TargetDetector
    {
        public float range = 100000f, coneDeg = 60f, interval = 1f;
        public bool on = true;
        static readonly List<Unit> buf = new List<Unit>();
        static readonly FieldInfo fInterval = AccessTools.Field(typeof(TargetDetector), "checkInterval");
        AvaacmDrone drone; int found;

        protected override void Awake()
        {
            attachedUnit = GetComponent<Unit>(); scanner = transform; shared = true; activated = true;
            visualRange = range; maxSpeed = 1000f; rotators = new Rotator[0];
            fInterval?.SetValue(this, interval);
            if (attachedUnit != null) attachedUnit.radar = this;
            drone = GetComponent<AvaacmDrone>();
            base.Awake();
        }

        public override float GetRadarRange() => range;

        protected override void TargetSearch()
        {
            activated = on;
            var u = attachedUnit as Missile;
            if (!on || u == null || u.disabled || !u.IsServer || !Plugin.AutoSystems || u.timeSinceSpawn < 1f) return;
            GlobalPosition here = u.GlobalPosition(); int n = 0;
            Vector3 fw = transform.forward; fw.y = 0f; fw = fw.sqrMagnitude > 0.01f ? fw.normalized : Vector3.forward;
            BattlefieldGrid.GetUnitsInRangeNonAlloc(here, range, buf);
            foreach (var t in buf)
            {
                if (t == null || t.disabled || t == u || t.NetworkHQ == null || ReferenceEquals(t.NetworkHQ, u.NetworkHQ) || t is Missile) continue;
                Vector3 rel = t.GlobalPosition() - here; Vector3 h = rel; h.y = 0f;
                if (h.sqrMagnitude > 1f && Vector3.Angle(fw, h) > coneDeg) continue;
                Vector3 a = transform.position, b = t.transform.position + Vector3.up * 2f;
                bool blocked = false;
                foreach (var hh in Physics.RaycastAll(a, b - a, (b - a).magnitude, ~0, QueryTriggerInteraction.Ignore))
                { var hu = hh.collider.GetComponentInParent<Unit>(); if (hu != t && hu != u) { blocked = true; break; } }
                if (blocked) continue;
                DetectTarget(t); drone?.Saw(t); n++;
            }
            if (n != found) { found = n; Plugin.Log.LogInfo($"[{drone?.label}] radar: {n} contactos enemigos."); }
        }
    }

    // Compuertas de la bodega de los AVAACM: se abren al lanzar y se cierran a los 2,5 s; la carga lanzada desaparece.
    public class BayDoors : MonoBehaviour
    {
        Transform dl, dr; readonly Dictionary<int, Transform> loads = new Dictionary<int, Transform>();
        float openUntil = -1f, k; Vector3 pl, pr;
        void Start()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.parent == null || t.parent.name != "NA_Model") continue;
                if (t.name == "doorL") dl = t; else if (t.name == "doorR") dr = t;
                else if (t.name.StartsWith("load") && int.TryParse(t.name.Substring(4), out int i)) loads[i] = t;
            }
            pl = new Vector3(-Models.AvBayHx, Models.AvBayY, 0f); pr = new Vector3(Models.AvBayHx, Models.AvBayY, 0f);
        }
        public void Fire(int i)
        {
            openUntil = Time.time + 2.5f;
            if (loads.TryGetValue(i, out var t) && t != null) t.gameObject.SetActive(false);
        }
        void Update()
        {
            if (dl == null && dr == null) return;
            float target = Time.time < openUntil ? 1f : 0f;
            if (Mathf.Approximately(k, target)) return;
            k = Mathf.MoveTowards(k, target, Time.deltaTime / 0.4f);
            Hinge(dl, pl, -100f * k); Hinge(dr, pr, 100f * k);
        }
        static void Hinge(Transform t, Vector3 pivot, float a)
        {
            if (t == null) return;
            var q = Quaternion.AngleAxis(a, Vector3.forward);
            t.localRotation = q; t.localPosition = pivot - q * pivot;
        }
    }

    // KEW-AAM Saeta: el buscador y el guiado del Scimitar fijan el punto de puntería (data link y radar activo);
    // el vuelo es propio: acelera hasta Mach 7 en 6 s, gira sin ángulo de ataque con límite de g, e impacta por punto más cercano.
    public class SaetaFlight : MonoBehaviour
    {
        public float vmax = 2401f, burn = 6f, range = 0f, maxG = 60f, terminalG = 120f, terminalRange = 8000f, trackTolerance = 150f, maxTurnDeg = 40f, rodKg = 25f, hitRadius = 8f, rangeFrac = 0.8f;
        bool wasTerminal;
        public Missile rangeRef; static float cachedRange;
        static readonly FieldInfo fAim = AccessTools.Field(typeof(Missile), "aimPoint"), fTVel = AccessTools.Field(typeof(Missile), "targetVel");
        Missile m; float flown, v0 = -1f; GlobalPosition last; bool has, coast, done; Vector3 vel;
        void Awake() { m = GetComponent<Missile>(); if (m != null) Plugin.KillMotors(m); }
        void FixedUpdate()
        {
            if (done || m == null || m.disabled || !m.IsServer || m.rb == null) return;
            float dt = Time.fixedDeltaTime; var rb = m.rb; GlobalPosition here = m.GlobalPosition();
            if (has) flown += (here - last).magnitude; last = here; has = true;
            if (m.timeSinceSpawn < 0.15f) return;
            if (v0 < 0f)
            {
                vel = rb.linearVelocity; if (vel.sqrMagnitude < 1f) vel = transform.forward * 50f;
                v0 = vel.magnitude; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                Plugin.NeutralizeAero(m); rb.mass = rodKg;
                if (range <= 0f)
                {
                    if (cachedRange <= 0f && rangeRef != null)
                        try { cachedRange = rangeRef.CalcRange(250f, 6000f, 6000f, 200000f, 0f, out _) * rangeFrac; } catch { }
                    range = cachedRange > 1000f ? cachedRange : 24000f;
                    Plugin.Log.LogInfo($"[Saeta] alcance propulsado {range / 1000f:0.#} km.");
                }
            }
            Vector3 v = vel; float s = v.magnitude;
            bool tgt = m.targetID.TryGetUnit(out var t) && t != null && !t.disabled;
            if (tgt && Fx.Hit(m, v, t, hitRadius, dt)) { done = true; return; }
            if (Fx.HitWorld(m, v, dt)) { done = true; return; }
            if (here.y < -1f) { done = true; Fx.Remove(m); return; }
            if (!coast && (flown > range || !tgt))
            {
                coast = true;
                Plugin.Log.LogInfo($"[Saeta] fin del vuelo propulsado ({(tgt ? "alcance" : "blanco perdido")}) a {s:0} m/s.");
            }
            if (!coast)
            {
                float ns = Mathf.Lerp(v0, vmax, Mathf.Clamp01(m.timeSinceSpawn / Mathf.Max(burn, 0.1f)));
                // punto de puntería del buscador del Scimitar (enlace de datos / radar activo); en la fase terminal,
                // si el buscador sigue al blanco (no a un señuelo), la posición real del blanco
                var ap = (GlobalPosition)fAim.GetValue(m); var tv = (Vector3)fTVel.GetValue(m);
                Vector3 tr = t.GlobalPosition() - here; Vector3 ttv = t.rb != null ? t.rb.linearVelocity : Vector3.zero;
                bool noAim = ap.x == 0f && ap.y == 0f && ap.z == 0f;
                bool onTarget = noAim || (ap - t.GlobalPosition()).magnitude < trackTolerance;
                bool terminal = tr.magnitude < terminalRange && onTarget;
                Vector3 r = terminal || noAim ? tr : ap - here; Vector3 rv = terminal || noAim ? ttv : tv;
                if (terminal && !wasTerminal) { wasTerminal = true; Plugin.Log.LogInfo($"[Saeta] fase terminal a {tr.magnitude:0} m de {t.unitName}."); }
                v = r.sqrMagnitude > 1f ? Fx.PN(v, ns, r, rv, (terminal ? terminalG : maxG) * 9.81f, maxTurnDeg, dt) : v / s * ns;
            }
            else
            {
                v += Physics.gravity * dt; v -= v * (0.03f * dt);
                if (m.timeSinceSpawn > 60f || v.magnitude < 250f) { done = true; Fx.Remove(m); return; }
            }
            vel = v; rb.linearVelocity = v; rb.rotation = Quaternion.LookRotation(v); rb.angularVelocity = Vector3.zero;
        }
    }

    // Gatillo de los cañones del pack: ráfagas de duración fija (Repeater) o un disparo por pulsación (Splinter).
    public class TriggerLimiter : MonoBehaviour
    {
        public float burstSeconds; public int shotsPerPull; public SniperPod energy; public HelPod hel;
        float pullStart = -10f, lastPull = -10f; int shots, ammoBefore;
        // Registro de los cañones del pack en escena: los proyectiles buscan aquí su cañón (por nombre del arma),
        // porque en vuelo el WeaponInfo del cañón no siempre es el mismo objeto que el del prefab.
        internal static readonly List<Gun> live = new List<Gun>();
        void Awake() { var g = GetComponent<Gun>(); if (g != null) live.Add(g); }
        internal static Gun FindGun(Unit owner, WeaponInfo info)
        {
            live.RemoveAll(g => g == null);
            string n = info != null ? info.weaponName : null;
            return live.FirstOrDefault(g => g.attachedUnit == owner && g.info != null && g.info.weaponName == n)
                ?? live.FirstOrDefault(g => g.info != null && g.info.weaponName == n);
        }
        internal float LastPull => lastPull;
        static readonly FieldInfo fTicks = AccessTools.Field(typeof(Gun), "ticksSinceTriggerPull");
        static readonly Dictionary<Gun, TriggerLimiter> cache = new Dictionary<Gun, TriggerLimiter>();
        static TriggerLimiter Of(Gun g)
        {
            if (!cache.TryGetValue(g, out var l)) { l = g.GetComponent<TriggerLimiter>(); cache[g] = l; }
            return l;
        }
        bool Active => (burstSeconds <= 0f || Time.time - pullStart < burstSeconds) && (shotsPerPull <= 0 || shots < shotsPerPull) && (energy == null || energy.CanFire);

        public static void FirePre(Gun __instance)
        {
            var l = Of(__instance); if (l == null) return;
            if (Time.time - l.lastPull > 0.12f) { l.pullStart = Time.time; l.shots = 0; }   // nueva pulsación
            l.lastPull = Time.time;
        }
        public static void FixedPre(Gun __instance)
        {
            var l = Of(__instance); if (l == null) return;
            if (l.hel != null) { fTicks.SetValue(__instance, 2); return; }                 // el láser no dispara balas
            l.ammoBefore = __instance.ammo;
            bool active = l.Active;
            if (active && l.burstSeconds > 0f) fTicks.SetValue(__instance, 0);        // la ráfaga sigue aunque se suelte el gatillo
            else if (!active) fTicks.SetValue(__instance, 2);                          // ráfaga o disparo ya hechos: espera a soltar
        }
        public static void FixedPost(Gun __instance)
        {
            var l = Of(__instance); if (l == null || l.hel != null) return;
            int d = Mathf.Max(0, l.ammoBefore - __instance.ammo);
            l.shots += d; if (d > 0) l.energy?.OnShots(d);
        }
        void OnDestroy() { live.Remove(GetComponent<Gun>()); foreach (var k in cache.Where(kv => kv.Value == this).Select(kv => kv.Key).ToList()) cache.Remove(k); }
    }

    // Proyectil de 40 mm del Splinter: balística como la de las balas del juego (para que la mira acierte) y, a la distancia
    // fijada del blanco, se abre en perdigones de 8 mm en espiral, simulados por el sistema de balas del juego.
    public class SplinterShell : MonoBehaviour
    {
        public WeaponInfo gunInfo; public int pellets = 60; public float burstBefore = 100f, netRadius = 6f, maxRange = 3000f, hitRadius = 2.5f;
        static readonly FieldInfo fBsInfo = AccessTools.Field(typeof(BulletSim), "weaponInfo");
        Missile m; Vector3 vel; bool init, done; float flown;
        void Awake()
        {
            m = GetComponent<Missile>(); if (m != null) Plugin.KillMotors(m);
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }
        void FixedUpdate()
        {
            if (done || m == null || m.disabled || !m.IsServer || m.rb == null) return;
            float dt = Time.fixedDeltaTime;
            if (!init) { init = true; vel = m.rb.linearVelocity; Plugin.NeutralizeAero(m); }
            // misma balística que BulletSim: gravedad × gravMult y arrastre |v|·v·drag/v0
            vel.y -= 9.81f * dt * gunInfo.gravMult;
            vel -= vel.magnitude * vel * (gunInfo.dragCoef * dt / Mathf.Max(gunInfo.muzzleVelocity, 1f));
            bool tgt = m.targetID.TryGetUnit(out var t) && t != null && !t.disabled;
            if (tgt && Fx.Hit(m, vel, t, hitRadius, dt)) { done = true; return; }
            if (Fx.HitWorld(m, vel, dt)) { done = true; return; }
            flown += vel.magnitude * dt;
            if (tgt)
            {
                Vector3 rel = t.GlobalPosition() - m.GlobalPosition(), vr = vel - (t.rb != null ? t.rb.linearVelocity : Vector3.zero);
                float closing = Vector3.Dot(rel, vr.normalized);
                if (closing > 0f && rel.magnitude <= burstBefore) { Burst(t); return; }   // solo si el blanco está delante y se acerca
            }
            if (flown > maxRange || m.timeSinceSpawn > 15f) { Burst(tgt ? t : null); return; }
            m.rb.linearVelocity = vel; if (vel.sqrMagnitude > 1f) { m.rb.rotation = Quaternion.LookRotation(vel); m.rb.angularVelocity = Vector3.zero; }
        }

        void Burst(Unit t)
        {
            done = true;
            try
            {
                var owner = m.owner;
                Gun gun = TriggerLimiter.FindGun(owner, gunInfo);
                if (gun == null) { Plugin.Log.LogWarning("[Splinter] sin cañón de origen: el proyectil se pierde."); return; }
                // Los perdigones siguen la trayectoria del proyectil y se abren por inercia (como los dardos del Dandelion):
                // la red alcanza su radio a la distancia del blanco medida sobre esa trayectoria, sin guiado hacia él.
                float s = vel.magnitude; Vector3 fwd = vel / Mathf.Max(s, 1f);
                float ahead = t != null ? Vector3.Dot(t.GlobalPosition() - m.GlobalPosition(), fwd) : 0f;
                float dist = ahead > 10f ? ahead : burstBefore;
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized; if (right.sqrMagnitude < 0.5f) right = transform.right;
                Vector3 up = Vector3.Cross(fwd, right);
                var bs = BulletSim.Create(owner, gun, null);
                fBsInfo?.SetValue(bs, gunInfo);
                var muzzle = new GameObject("SplinterMuzzle").transform; muzzle.position = transform.position;
                for (int i = 0; i < pellets; i++)
                {
                    float r = netRadius * Mathf.Sqrt((i + 0.5f) / pellets), a = i * 137.508f * Mathf.Deg2Rad;   // espiral de girasol
                    Vector3 dir = (fwd * dist + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r).normalized;
                    muzzle.rotation = Quaternion.LookRotation(dir);
                    // AddBullet recibe la velocidad completa del perdigón; sin blanco de espoleta (no son explosivos)
                    bs.AddBullet(muzzle, dir * s, 0f, 3f, i % 4 == 0, 0.6f, new Color(1f, 0.8f, 0.4f), 0f, null);
                }
                Destroy(muzzle.gameObject);
                Plugin.Log.LogInfo($"[Splinter] abierto{(t != null ? $" a {(t.GlobalPosition() - m.GlobalPosition()).magnitude:0} m de " + t.unitName : " sin blanco")}: {pellets} perdigones a {s:0} m/s, red de {netRadius * 2f:0} m a {dist:0} m.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Splinter] fallo al abrir: {e.Message}"); }
            finally { Fx.Remove(m); }
        }
    }

    // Cañones giratorios del Repeater: aceleran al disparar y se frenan al soltar.
    public class RotaryBarrels : MonoBehaviour
    {
        Gun gun; Transform barrels; int last; float w, lastShot = -10f;
        void Start()
        {
            gun = GetComponent<Gun>(); if (gun != null) last = gun.ammo;
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "barrels" && t.parent != null && t.parent.name == "NA_Model") { barrels = t; break; }
        }
        void Update()
        {
            if (gun == null || barrels == null) return;
            if (gun.ammo < last) lastShot = Time.time; last = gun.ammo;
            bool on = Time.time - lastShot < 0.12f;
            w = Mathf.MoveTowards(w, on ? 2400f : 0f, (on ? 9000f : 1200f) * Time.deltaTime);
            if (w > 0f) barrels.Rotate(0f, 0f, w * Time.deltaTime, Space.Self);
        }
    }

    // HEL-L1: láser de alta energía. Mientras se mantiene el gatillo, el haz va desde la lente al blanco marcado si está
    // dentro del cono (o recto al frente) y quema la pieza que toca: daño creciente con el tiempo sobre la misma pieza.
    // Condensador propio recargado por el avión; el disparo calienta el contenedor y, pasado el 100%, daña su anclaje.
    public class HelPod : MonoBehaviour
    {
        public float range = 10000f, fullRange = 5000f, coneDeg = 15f, severeS = 3f, capKJ = 9000f, beamKW = 1500f, drawKW = 150f, ownKW = 30f,
            earlyHPs = 25f, lateHPs = 60f, armoredMult = 0.35f, rechargeS = 30f, heatUpS = 20f, coolS = 4f, overheatHPs = 8f, volume = 1f, minDist = 30f, maxDist = 3000f;
        public AudioClip clipStart, clipLoop, clipEnd; public UnityEngine.Audio.AudioMixerGroup mixer; public Color beamColor;
        static readonly FieldInfo fTarget = AccessTools.Field(typeof(Weapon), "currentTarget");
        Gun gun; TriggerLimiter lim; Transform model, lens; Material lensMat; LineRenderer beam; AudioSource loop;
        float charge, heat, dwell, pending, overPending, nextApply, nextOver; Component dwellPart; bool firing, psLooked, warnedEmpty; int heatStage; PowerSupply ps;

        void Start()
        {
            gun = GetComponent<Gun>(); lim = GetComponent<TriggerLimiter>(); charge = capKJ;
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "NA_Model") { model = t; break; }
            if (model != null) foreach (Transform c in model) if (c.name == "lens") lens = c;
            var r = lens != null ? lens.GetComponentInChildren<Renderer>() : null;
            if (r != null) { lensMat = r.material; lensMat.EnableKeyword("_EMISSION"); }
            if (clipLoop != null)
            {
                loop = gameObject.AddComponent<AudioSource>();
                loop.clip = clipLoop; loop.loop = true; loop.playOnAwake = false; loop.spatialBlend = 1f; loop.dopplerLevel = 0f;
                loop.volume = volume > 0f ? volume : 1f; loop.minDistance = minDist; loop.maxDistance = maxDist; loop.outputAudioMixerGroup = mixer;
            }
        }
        Vector3 Origin => model != null ? model.TransformPoint(Models.HelLens + new Vector3(0f, 0f, 0.15f)) : transform.position + transform.forward * 2f;
        Vector3 Axis => model != null ? model.forward : transform.forward;
        bool Local => gun != null && gun.attachedUnit != null && GameManager.IsLocalAircraft(gun.attachedUnit);
        void Msg(string t) { if (Local) { try { SceneSingleton<GameplayUI>.i?.GameMessage(t); } catch { } } Plugin.Log.LogInfo("[HEL] " + t); }

        void FixedUpdate()
        {
            if (gun == null || gun.attachedUnit == null) return;
            float dt = Time.fixedDeltaTime;
            if (charge < capKJ)
            {
                if (!psLooked) { psLooked = true; ps = gun.attachedUnit.GetComponentInChildren<PowerSupply>(); }
                // ritmo fijo: lleno en rechargeS segundos; lo que no da el acumulador del avión lo pone el generador propio
                float rate = Mathf.Min(capKJ / Mathf.Max(rechargeS, 1f), (capKJ - charge) / dt);
                float got = ps != null ? ps.DrawPower(Mathf.Min(drawKW, rate)) : 0f;
                charge = Mathf.Min(capKJ, charge + rate * dt);
            }
            bool want = lim != null && Time.time - lim.LastPull < 0.15f && !gun.attachedUnit.disabled;
            bool can = charge >= beamKW * dt;
            if (want && !can && !warnedEmpty) { warnedEmpty = true; Msg("HEL-L1: capacitor empty"); }
            if (!want) warnedEmpty = false;
            bool now = want && can;
            if (now != firing) Sound(now);
            firing = now;
            if (firing) { charge -= beamKW * dt; heat = Mathf.Min(150f, heat + heatUpS * dt); }
            else heat = Mathf.Max(0f, heat - coolS * dt);
            int stage = heat >= 100f ? 2 : heat >= 75f ? 1 : 0;
            if (stage > heatStage) Msg(stage == 2 ? "HEL-L1 OVERHEATING: damaging its mount" : "HEL-L1: heat 75%");
            else if (stage < heatStage && stage == 0) Msg("HEL-L1: cooled down");
            heatStage = stage;
            bool server = gun.attachedUnit.IsServer;
            if (heat > 100f && server)
            {
                overPending += overheatHPs * (1f + (heat - 100f) / 50f) * dt;
                if (Time.time >= nextOver)
                {
                    nextOver = Time.time + 0.25f;
                    var hp = Fx.Get<Hardpoint>(gun, "hardpoint"); var part = hp != null ? Fx.Get<UnitPart>(hp, "part") : null;
                    if (part != null) Burn(part, overPending, gun.attachedUnit);
                    overPending = 0f;
                }
            }
            if (firing) Lase(dt, server); else { dwell = 0f; dwellPart = null; pending = 0f; if (beam != null) beam.enabled = false; }
        }

        void Lase(float dt, bool server)
        {
            Vector3 o = Origin, dir = Axis;
            var t = fTarget?.GetValue(gun) as Unit;
            if (t != null && !t.disabled)
            {
                Vector3 d = (t.transform.position - o).normalized;
                if (Vector3.Angle(d, Axis) <= coneDeg) dir = d;
            }
            Vector3 end = o + dir * range; Collider hitC = null; float dist = range;
            foreach (var h in Physics.RaycastAll(o, dir, range, ~0, QueryTriggerInteraction.Ignore).OrderBy(x => x.distance))
            {
                var hu = h.collider.GetComponentInParent<Unit>();
                if (hu == gun.attachedUnit) continue;
                hitC = h.collider; end = h.point; dist = h.distance; break;
            }
            Beam(o, end);
            var dmg = hitC != null ? hitC.GetComponentInParent<IDamageable>() : null;
            var key = dmg as Component;
            if (key == null) { dwell = 0f; dwellPart = null; pending = 0f; return; }
            if (key != dwellPart) { dwellPart = key; dwell = 0f; pending = 0f; }
            dwell += dt;
            float f = dist <= fullRange ? 1f : Mathf.Clamp01((range - dist) / Mathf.Max(range - fullRange, 1f));
            var u = dmg.GetUnit();
            if (u != null && u.definition != null && u.definition.armorTier >= 2f) f *= armoredMult;
            pending += (dwell <= severeS ? earlyHPs : lateHPs) * f * dt;
            if (server && Time.time >= nextApply)
            {
                nextApply = Time.time + 0.1f;
                Burn(dmg, pending, gun.attachedUnit);
                pending = 0f;
            }
        }

        // Daño de fuego que, tras la armadura de la pieza, quita "hp" puntos de vida (sobre 100).
        static void Burn(IDamageable d, float hp, Unit owner)
        {
            if (d == null || hp <= 0f) return;
            try
            {
                var ap = d.GetArmorProperties();
                float raw = ap != null ? ap.fireArmor + hp * Mathf.Max(ap.fireTolerance, 0.01f) : hp;
                d.TakeDamage(0f, 0f, 1f, raw, 0f, owner != null ? owner.persistentID : PersistentID.None);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[HEL] daño: " + e.Message); }
        }

        void Beam(Vector3 a, Vector3 b)
        {
            if (beam == null)
            {
                beam = gameObject.AddComponent<LineRenderer>();
                beam.positionCount = 2; beam.useWorldSpace = true; beam.startWidth = 0.12f; beam.endWidth = 0.06f;
                var col = beamColor.a > 0.01f ? beamColor : new Color(1f, 0.3f, 0.1f, 1f); col.a = 1f;
                var sh = new[] { "Universal Render Pipeline/Particles/Unlit", "Universal Render Pipeline/Unlit", "Sprites/Default" }.Select(Shader.Find).FirstOrDefault(z => z != null && z.isSupported);
                if (sh != null) { var mat = new Material(sh); foreach (var p in new[] { "_BaseColor", "_Color" }) if (mat.HasProperty(p)) mat.SetColor(p, col); beam.material = mat; }
                beam.startColor = beam.endColor = col;
            }
            beam.enabled = true; beam.SetPosition(0, a); beam.SetPosition(1, b);
        }

        void Sound(bool on)
        {
            if (loop == null) return;
            if (on) { if (clipStart != null) loop.PlayOneShot(clipStart); loop.Play(); }
            else { loop.Stop(); if (clipEnd != null) loop.PlayOneShot(clipEnd); }
        }

        void Update()
        {
            if (lensMat == null) return;
            float hot = Mathf.Clamp01(heat / 100f);
            var c = new Color(1f, 0.25f, 0.05f) * (hot * hot * 2f) + (firing ? new Color(1f, 0.6f, 0.4f) * 1.5f : Color.black);
            lensMat.SetColor("_EmissionColor", c);
        }
    }

    static class MolePatches
    {
        static bool IsMole(object d) => d is UnitDefinition u && Plugin.moleDefs.Contains(u);
        public static void CanWithdrawPost(VehicleDefinition def, ref bool __result) { if (IsMole(def)) __result = true; }
        public static bool CanReservePre(VehicleDefinition def, ref bool __result, ref FactionHQ.RuntimeSupply newPending)
        {
            if (!IsMole(def)) return true;
            newPending = default; __result = true; return false;
        }
        public static void WithdrawPre(object[] __args)
        {
            if (__args.Length > 0 && __args[0] is System.Collections.IDictionary d)
                foreach (var k in d.Keys.Cast<object>().Where(IsMole).ToList()) d.Remove(k);
        }
        public static void NeedSupplyPost(UnitDefinition item, ref bool __result) { if (IsMole(item)) __result = false; }
    }

    // Contenedor del Sniper: condensador propio que se recarga del acumulador del avión, semitorreta que sigue el punto
    // de intercepción dentro de su ángulo, retroceso y temblor leve al disparar.
    public class SniperPod : MonoBehaviour
    {
        public float shotKJ = 600f, capKJ = 3000f, drawKW = 150f, ownKW = 25f, speed = 3200f, sideDeg = 5f, upDeg = 1.5f, recoilMs = 0.4f, shakeDegS = 2.5f;
        static readonly FieldInfo fTarget = AccessTools.Field(typeof(Weapon), "currentTarget"), fMuzzles = AccessTools.Field(typeof(Gun), "muzzles");
        float charge, shakeT; bool psLooked; Gun gun; PowerSupply ps; Transform model, gimbal; Vector3 lastW; int lastLog = -1;
        internal bool CanFire => charge >= shotKJ;
        void Start()
        {
            gun = GetComponent<Gun>(); charge = capKJ;
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "NA_Model") { model = t; break; }
            if (model != null)
            {
                foreach (Transform c in model) if (c.name == "gimbal") gimbal = c;
                if (fMuzzles?.GetValue(gun) is Transform[] mz) foreach (var mzt in mz) if (mzt != null) mzt.position = model.TransformPoint(Models.SniperTip);
            }
        }
        Rigidbody Rb => gun != null && gun.attachedUnit != null && gun.attachedUnit.LocalSim ? gun.attachedUnit.rb : null;
        internal void OnShots(int n)
        {
            charge = Mathf.Max(0f, charge - n * shotKJ);
            var rb = Rb; if (rb == null) return;
            rb.AddForce(-transform.forward * recoilMs * n, ForceMode.VelocityChange);
            shakeT = 0.45f;
        }
        void FixedUpdate()
        {
            if (gun == null) return;
            float dt = Time.fixedDeltaTime;
            if (charge < capKJ)
            {
                if (!psLooked) { psLooked = true; ps = gun.attachedUnit != null ? gun.attachedUnit.GetComponentInChildren<PowerSupply>() : null; }
                float need = (capKJ - charge) / dt, got = 0f;
                if (ps != null) got = ps.DrawPower(Mathf.Min(drawKW, need));
                if (got < 0.01f) got = Mathf.Min(ownKW, need);
                charge = Mathf.Min(capKJ, charge + got * dt);
                int shotsReady = Mathf.FloorToInt(charge / shotKJ);
                if (shotsReady != lastLog && shotsReady == 1) Plugin.Log.LogInfo($"[Sniper] condensador: {charge:0} kJ (1 disparo).");
                lastLog = shotsReady;
            }
            var rb = Rb;
            if (rb != null && (shakeT > 0f || lastW != Vector3.zero))
            {
                // temblor: velocidad angular aleatoria que se deshace en el paso siguiente (no acumula giro)
                shakeT -= dt;
                Vector3 w = shakeT > 0f ? UnityEngine.Random.onUnitSphere * (shakeDegS * Mathf.Deg2Rad * (shakeT / 0.45f)) : Vector3.zero;
                rb.AddTorque(w - lastW, ForceMode.VelocityChange); lastW = w;
            }
        }
        void Update()
        {
            if (gimbal == null || gun == null) return;
            Vector3 want = Vector3.forward;
            var t = fTarget?.GetValue(gun) as Unit;
            if (t != null && !t.disabled && gun.attachedUnit != null)
            {
                Vector3 pw = model.TransformPoint(Models.SniperPivot);
                Vector3 own = gun.attachedUnit.rb != null ? gun.attachedUnit.rb.linearVelocity : Vector3.zero;
                Vector3 dirW = SniperFlechette.InterceptDir(t.transform.position - pw, (t.rb != null ? t.rb.linearVelocity : Vector3.zero) - own, speed);
                want = SniperFlechette.Clamp(model.InverseTransformDirection(dirW), sideDeg, upDeg, out _);
            }
            var q = Quaternion.Slerp(gimbal.localRotation, Quaternion.LookRotation(want), Time.deltaTime * 6f);
            gimbal.localRotation = q; gimbal.localPosition = Models.SniperPivot - q * Models.SniperPivot;
        }
    }

    // Flecha de 20 mm del Sniper: sale hacia el punto de intercepción si cae dentro del ángulo de la semitorreta;
    // vuelo recto hipersónico con una corrección pequeña, impacto por punto más cercano y alcance máximo.
    public class SniperFlechette : MonoBehaviour
    {
        public WeaponInfo gunInfo; public float speed = 3200f, range = 20000f, sideDeg = 5f, upDeg = 1.5f, correctionG = 10f, rodKg = 5f, hitRadius = 5f;
        Missile m; Vector3 vel; bool init, done, inCone; float flown;
        void Awake()
        {
            m = GetComponent<Missile>(); if (m != null) Plugin.KillMotors(m);
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }
        internal static Vector3 InterceptDir(Vector3 rel, Vector3 relVel, float s)
        {
            float a = Vector3.Dot(relVel, relVel) - s * s, b = 2f * Vector3.Dot(rel, relVel), c = Vector3.Dot(rel, rel), t = rel.magnitude / s;
            if (Mathf.Abs(a) > 1e-3f) { float d = b * b - 4f * a * c; if (d >= 0f) { float sq = Mathf.Sqrt(d), t1 = (-b - sq) / (2f * a), t2 = (-b + sq) / (2f * a); t = t1 > 0f ? (t2 > 0f ? Mathf.Min(t1, t2) : t1) : t2; if (t <= 0f) t = rel.magnitude / s; } }
            return (rel + relVel * t).normalized;
        }
        // Limita una dirección (en ejes del contenedor) al ángulo de la semitorreta.
        internal static Vector3 Clamp(Vector3 d, float side, float up, out bool inside)
        {
            d.Normalize();
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, pitch = Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            float cy = Mathf.Clamp(yaw, -side, side), cp = Mathf.Clamp(pitch, -side, up);
            inside = d.z > 0f && Mathf.Approximately(cy, yaw) && Mathf.Approximately(cp, pitch);
            float ry = cy * Mathf.Deg2Rad, rp = cp * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(ry) * Mathf.Cos(rp), Mathf.Sin(rp), Mathf.Cos(ry) * Mathf.Cos(rp));
        }
        void FixedUpdate()
        {
            if (done || m == null || m.disabled || !m.IsServer || m.rb == null) return;
            float dt = Time.fixedDeltaTime; var rb = m.rb;
            bool tgt = m.targetID.TryGetUnit(out var t) && t != null && !t.disabled;
            if (!init)
            {
                init = true; Plugin.NeutralizeAero(m); rb.mass = rodKg;
                var owner = m.owner; Vector3 own = owner != null && owner.rb != null ? owner.rb.linearVelocity : Vector3.zero;
                var gun = TriggerLimiter.FindGun(owner, gunInfo);
                Transform frame = gun != null ? gun.transform : transform;
                Vector3 fwd = frame.forward;
                if (tgt)
                {
                    Vector3 dirW = InterceptDir(t.GlobalPosition() - m.GlobalPosition(), (t.rb != null ? t.rb.linearVelocity : Vector3.zero) - own, speed);
                    fwd = frame.TransformDirection(Clamp(frame.InverseTransformDirection(dirW), sideDeg, upDeg, out inCone));
                }
                vel = fwd * speed + own;
                Plugin.Log.LogInfo($"[Sniper] disparo{(tgt ? $" a {t.unitName} ({(t.GlobalPosition() - m.GlobalPosition()).magnitude / 1000f:0.#} km, {(inCone ? "dentro" : "fuera")} del ángulo)" : " sin objetivo")}.");
            }
            if (tgt && Fx.Hit(m, vel, t, hitRadius, dt)) { done = true; return; }
            if (Fx.HitWorld(m, vel, dt)) { done = true; return; }
            if (m.GlobalPosition().y < -1f) { done = true; Fx.Remove(m); return; }
            flown += vel.magnitude * dt;
            if (flown > range) { done = true; Fx.Remove(m); return; }
            if (tgt && inCone && correctionG > 0f)
            {
                Vector3 rel = t.GlobalPosition() - m.GlobalPosition();
                vel = Fx.PN(vel, vel.magnitude, rel, t.rb != null ? t.rb.linearVelocity : Vector3.zero, correctionG * 9.81f, 20f, dt);
            }
            rb.linearVelocity = vel; if (vel.sqrMagnitude > 1f) { rb.rotation = Quaternion.LookRotation(vel); rb.angularVelocity = Vector3.zero; }
        }
    }
}
