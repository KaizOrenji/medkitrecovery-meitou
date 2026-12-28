using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.FirstAid;
using Meitou.Simulation.Items;

namespace KenshiPorts.MedkitRecovery;

/// <summary>Independent rewrite from the acquired MedkitRecovery 0.2.1 behaviour specification.</summary>
public sealed class RecoveryMod : IMod
{
    public RecoverySettings Settings { get; } = new();
    public void Initialize(ModContext context)
    {
        context.AddTranslations("fr_FR", new Dictionary<string, string>
        {
            ["Enable faster recovery"] = "Activer la guérison accélérée",
            [RecoverySettings.RecoveryHint] = "Les trousses standard et avancées accordent au patient blessé un facteur de récupération organique de 2 ou 4 jusque sa guérison. La vitesse de pose des bandages reste identique."
        });
        context.AddSettings(Settings);
        RecoveryPatches.Settings = Settings;
        RecoveryPatches.Install(context.Harmony);
        context.AddSystem("recovery-state", _ => new RecoveryStateSystem(), SystemAnchor.End);
    }
}

public sealed class RecoverySettings
{
    int _enabled = 1;
    public const string RecoveryHint = "Standard and advanced medkits grant the injured patient 2x or 4x organic recovery until healed. Bandaging speed is unchanged.";

    [Setting("Enable faster recovery", Hint = RecoveryHint)]
    public bool Enabled { get => Volatile.Read(ref _enabled) != 0; set => Volatile.Write(ref _enabled, value ? 1 : 0); }
}

public static class RecoveryPatches
{
    public const string SaveKey = "MedkitRecovery.factor.v1";
    sealed class Treatment(RaceData race, int factor) { public RaceData Race = race; public int Factor = factor; }
    static readonly ConditionalWeakTable<MedicalState, Treatment> s_treatments = new();
    [ThreadStatic] static (MedicalState Body, RaceData Race)? s_patient;
    public static RecoverySettings Settings { get; set; } = new();

    public static int FactorFor(string record) => record switch { "515-gamedata.base" => 2, "1359-gamedata.base" => 4, _ => 1 };
    public static bool Injured(MedicalState body, RaceData race)
    {
        if(body.Dead)return false;
        // Same short-circuit order and criteria as Any, without allocating a race-capturing predicate on every treated scan.
        var parts=body.Parts;
        for(int i=0;i<parts.Count;i++)
        {
            var p=parts[i];
            if(!p.IsRobotic(race) && p.Limb == LimbState.Original && (p.Flesh < p.MaxHp - .0001f || p.Stun > .0001f))return true;
        }
        return false;
    }
    public static int Factor(MedicalState body)
    {
        if (!s_treatments.TryGetValue(body, out var treatment)) return 1;
        if (Injured(body, treatment.Race)) return treatment.Factor;
        s_treatments.Remove(body);
        return 1;
    }
    public static void Consumed(MedicalState body, RaceData race, string record, float before, float after, bool robotKit)
    {
        if (!Settings.Enabled || robotKit || !float.IsFinite(before) || !float.IsFinite(after) || before <= 0 || after >= before) return;
        int factor = FactorFor(record);
        if (factor == 1 || !Injured(body, race)) return;
        var treatment = s_treatments.GetValue(body, _ => new(race, factor));
        treatment.Race = race;
        treatment.Factor = Math.Max(treatment.Factor, factor);
    }

    public static void Install(Harmony harmony)
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var drain = typeof(FirstAidSystem).GetMethod("Drain", flags, null,
            [typeof(World), typeof(int), typeof(ValueTuple<ItemInstance, Inventory>), typeof(float), typeof(float), typeof(bool), typeof(int)], null)
            ?? throw new MissingMethodException("Meitou 0.53.0 FirstAidSystem.Drain signature missing.");
        harmony.Patch(drain, prefix: H(nameof(DrainBegin)), postfix: H(nameof(DrainEnd)));
        harmony.Patch(typeof(FirstAidSystem).GetMethod(nameof(FirstAidSystem.Apply))!, prefix: H(nameof(AidBegin)), finalizer: H(nameof(AidEnd)));
        harmony.Patch(typeof(MedicalState).GetMethod(nameof(MedicalState.Tick))!, prefix: H(nameof(TickBegin)), finalizer: H(nameof(TickEnd)));
        harmony.Patch(typeof(MedicalState).GetMethod(nameof(MedicalState.Recover))!, prefix: H(nameof(RecoverBegin)), postfix: H(nameof(RecoverEnd)));
        harmony.Patch(typeof(MedicalState).GetMethod(nameof(MedicalState.WriteSave), [typeof(IDictionary<string, float>), typeof(IDictionary<string, bool>), typeof(IDictionary<string, string>), typeof(IDictionary<string, int>)])!, postfix: H(nameof(Write)));
        harmony.Patch(typeof(MedicalState).GetMethod(nameof(MedicalState.ReadSave), [typeof(RaceData), typeof(IReadOnlyDictionary<string, float>), typeof(IReadOnlyDictionary<string, bool>), typeof(IReadOnlyDictionary<string, string>), typeof(Func<string, BodyPartTemplate>), typeof(IReadOnlyDictionary<string, int>)])!, postfix: H(nameof(Read)));
    }
    static HarmonyMethod H(string method) => new(typeof(RecoveryPatches), method);
    public static void AidBegin(World world, in Effect effect, out (MedicalState Body, RaceData Race)? __state)
    {
        __state = s_patient;
        s_patient = null;
        if (effect.Kind == FirstAidSystem.EffectTreat && effect.Target >= 0 && effect.Target < world.Characters.HighWater
            && world.Characters.Cold(effect.Target) is { Medical: { } body, Race: { } race }) s_patient = (body, race);
    }
    public static Exception? AidEnd(Exception? __exception, (MedicalState Body, RaceData Race)? __state) { s_patient = __state; return __exception; }
    public static void DrainBegin((ItemInstance Item, Inventory Owner) kit, out (float Charges, int Quantity) __state) =>
        __state = (kit.Item.Charges, kit.Item.Quantity);
    public static void DrainEnd((ItemInstance Item, Inventory Owner) kit, bool robotKit, (float Charges, int Quantity) __state)
    {
        if (s_patient is { } patient)
        {
            // Native Drain refills charges when a consumed unit is removed from a stack.
            float after = kit.Item.Quantity < __state.Quantity ? 0f : kit.Item.Charges;
            Consumed(patient.Body, patient.Race, kit.Item.Record, __state.Charges, after, robotKit);
        }
    }
    public static void TickBegin(MedicalState __instance, ref MedicalContext ctx, out MedicalContext __state)
    {
        __state = ctx;
        int factor = Factor(__instance);
        if (Settings.Enabled && factor > 1) ctx = ctx with { HealMult = ctx.HealMult * factor };
    }
    public static Exception? TickEnd(MedicalState __instance, ref MedicalContext ctx, MedicalContext __state, Exception? __exception)
    {
        ctx = __state;
        Factor(__instance);
        return __exception;
    }
    public static void RecoverBegin(MedicalState __instance, out int __state) => __state = Settings.Enabled ? Factor(__instance) : 1;
    public static void RecoverEnd(MedicalState __instance, float hours, in MedicalContext ctx, int __state)
    {
        if (__state > 1 && hours > 0 && !__instance.Dead)
        {
            // Native 0.27 Recover uses race heal rate; no global HealingRate slider exists in this API. It does not apply the on-screen bed or captivity multipliers. Add only the missing treated organic health component.
            float seconds = hours / MedicalState.GameHoursPerSecond;
            foreach (var part in __instance.Parts)
            {
                if (part.IsRobotic(ctx.Race)) continue;
                float heal = ctx.Race.HealRate;
                float rate = part.Limb == LimbState.Stump ? heal * 2 : Math.Max(part.MaxHp, .01f) / 100 * heal;
                float extra = Math.Min(part.Bandage, seconds * .05f * ctx.Constants.HealRateMult * rate * (__state - 1));
                if (extra <= 0) continue;
                part.Bandage -= extra;
                part.Flesh = Math.Min(part.MaxHp, part.Flesh + extra);
            }
        }
        Factor(__instance);
    }
    public static void Write(MedicalState __instance, IDictionary<string, float> floats)
    {
        int factor = Factor(__instance);
        if (factor > 1) floats[SaveKey] = factor;
        else floats.Remove(SaveKey);
    }
    public static void Read(RaceData race, IReadOnlyDictionary<string, float> floats, MedicalState __result)
    {
        float factor = floats.GetValueOrDefault(SaveKey, 1);
        if (factor is 2 or 4 && Injured(__result, race)) s_treatments.GetValue(__result, _ => new(race, (int)factor));
    }
}

/// <summary>Medical fields carry persistence; the world's mod hash also includes the pending factor of every current character.</summary>
public sealed class RecoveryStateSystem : ITickSystem, IStateHashed
{
    World? _world;
    public void Inputs(World world, IReadOnlyList<SimCommand> commands) => _world = world;
    public void Hash(ref StateHasher hash)
    {
        if (_world is not { } world) return;
        for (int slot = 0; slot < world.Characters.HighWater; slot++)
            if (world.Characters.Cold(slot)?.Medical is { } body && RecoveryPatches.Factor(body) is var factor && factor > 1)
            {
                hash.Add(world.Characters.IdOf(slot));
                hash.Add(factor);
            }
    }
}

