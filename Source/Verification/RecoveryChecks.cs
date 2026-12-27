using System.Numerics;
using System.Reflection;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.FirstAid;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

static class RecoveryChecks
{
    static int s_passed;
    static Type s_patch=null!;
    static ModHost s_host=null!;
    static GameDatabase s_db=null!;
    static PopulationData s_population=null!;
    static readonly RaceData Race=new(){HealRate=1};
    static readonly GameConstants Constants=GameConstants.From(null);
    static readonly BodyOptions Options=new();
    static void Check(bool okay,string message){if(!okay)throw new Exception("FAIL: "+message);Console.WriteLine("PASS: "+message);s_passed++;}
    static int Factor(MedicalState body)=>(int)s_patch.GetMethod("Factor")!.Invoke(null,[body])!;
    static void Consumed(MedicalState body,string record,float before=100,float after=99,bool robot=false)=>
        s_patch.GetMethod("Consumed")!.Invoke(null,[body,Race,record,before,after,robot]);
    static MedicalState Body(bool robot=false)=>new(new[]{new HealthPart(new BodyPartTemplate{StringId="chest"},100,100){Flesh=20,Bandage=80,Stun=10},
        new HealthPart(new BodyPartTemplate{StringId="arm"},100,100){Flesh=20,Bandage=80,Limb=robot?LimbState.Replaced:LimbState.Original}}){Blood=80,Hunger=2};
    public static void Run(string root)
    {
        s_db=new();var data=new FcsFile();
        foreach(string id in new[]{"209-gamedata.base","515-gamedata.base","1359-gamedata.base","unknown-kit"})
        {var r=new FcsRecord{Type=(int)FcsRecordType.Item,StringId=id,Name=id};r.Ints["item function"]=1;r.Floats["charges"]=1000;r.Floats["quality"]=100;data.Records.Add(r);}
        s_db.Apply(data,"fixtures.mod");var infos=new List<ModInfo>();
        foreach(string name in new[]{"MedkitRecovery-Meitou"})
        {string path=Path.Combine(root,"Ports-experimentaux",name,name+".mod");s_db.Apply(FcsReader.ReadFile(path),name+".mod");infos.Add(new(name,path,ModSource.Local));}
        s_population=new PopulationData{Db=s_db,Sites=[],Factions=[]};
        s_host=ModHost.Load(new ModHostOptions(infos,s_db,s_population,()=>null,GameVersion:new CodeModVersion(0,53,0)));
        foreach(var notice in s_host.Notices)Console.WriteLine(notice);
        Check(s_host.Mods.Count==1&&s_host.Notices.Count==0,"MedkitRecovery loads its real Harmony hooks");
        s_patch=s_host.Mods.Single(m=>m.Info.Name=="MedkitRecovery-Meitou").Assemblies.Single().GetType("KenshiPorts.MedkitRecovery.RecoveryPatches")!;
        Activation(); Rates(); Persistence(root); Offscreen(); GlobalRateConsistency(root); EndOfInjury();
        Console.WriteLine($"ALL {s_passed} MEDKIT RECOVERY CHECKS PASSED; real medical save round-trip and engine calls, not full campaign acceptance.");
    }
    static void Activation()
    {
        foreach(var (id,expected) in new[]{("209-gamedata.base",1),("515-gamedata.base",2),("1359-gamedata.base",4),("unknown-kit",1)})
        {
            var patient=Body();patient.Parts[0].Bandage=0;patient.Parts[1].Bandage=0;
            var doctor=new CharacterCold{IsPlayer=true,Race=Race,Stats=new CharacterStats(),Medical=Body(),Inventory=new Inventory()};
            var kit=new ItemInstance{Record=id,Type=FcsRecordType.Item,ItemFunction=1,Charges=1000,MaxCharges=1000,Quantity=1,Section="main",Width=1,Height=1};
            doctor.Inventory.Items.Add(kit);
            var aid=new FirstAidSystem(Constants,Options,new ItemFactory(s_db,Constants),new FirstAidSettings{AutoNpcs=false});
            using var world=new World(new WorldSettings{PublishSnapshots=false},new Flat(),[aid]);
            var pid=world.Characters.Spawn(new CharacterHot{Alive=true},new CharacterCold{Race=Race,Stats=new CharacterStats(),Medical=patient},0);
            var did=world.Characters.Spawn(new CharacterHot{Alive=true},doctor,0);
            world.Commands.Enqueue(new TreatOrder([did],pid){Tick=0});
            for(int i=0;i<3;i++)world.RunTick();
            Check(kit.Charges<1000&&Factor(patient)==expected,$"Actual kit consumption activates {expected}x on the injured NPC patient for {id}");
            Check(Factor(doctor.Medical!)==1,"The kit owner/doctor is not mistaken for the patient");
        }
        var untouched=Body();
        Consumed(untouched,"1359-gamedata.base",100,100);Consumed(untouched,"1359-gamedata.base",0,-1);Consumed(untouched,"1359-gamedata.base",float.NaN,0);
        Check(Factor(untouched)==1,"Carrying, empty kits, unchanged charges and invalid consumption do not activate recovery");
        Consumed(untouched,"1359-gamedata.base",100,99,true);
        Check(Factor(untouched)==1,"Robot repair consumption never activates organic recovery");
        Consumed(untouched,"515-gamedata.base");Consumed(untouched,"1359-gamedata.base");Consumed(untouched,"515-gamedata.base");Consumed(untouched,"1359-gamedata.base");
        Check(Factor(untouched)==4,"Best treatment wins; repeated advanced kits do not multiply 4x into 16x");
    }
    static void Rates()
    {
        foreach(var (record,factor) in new[]{("515-gamedata.base",2),("1359-gamedata.base",4)})
        {
            foreach(float bed in new[]{1f,8f})
            {
                var baseline=Body(robot:true);var treated=Body(robot:true);
                Consumed(treated,record);
                var ctx=new MedicalContext(Constants,Options,Race){Bed=bed==1?BedKind.None:BedKind.Bed,BedFactor=bed,HealMult=1};
                baseline.Tick(1,ctx);treated.Tick(1,ctx);
                float normal=baseline.Parts[0].Flesh-20,boost=treated.Parts[0].Flesh-20;
                Check(normal>0&&Math.Abs(boost/normal-factor)<.002,$"Real MedicalState.Tick multiplies only organic recovery by {factor}, including bed factor {bed}");
                Check(Math.Abs(baseline.Parts[1].Flesh-treated.Parts[1].Flesh)<.0001,"Robotic part repair rate is unchanged");
                Check(Math.Abs(baseline.Blood-treated.Blood)<.0001&&Math.Abs(baseline.Hunger-treated.Hunger)<.0001,
                    "Blood regeneration and hunger rates are unchanged");
                Check(Math.Abs(ctx.HealMult-1)<.0001,"The readonly caller medical context is restored after the scoped patch");
            }
        }
    }
    static void Persistence(string root)
    {
        var body=Body();Consumed(body,"1359-gamedata.base");
        var record=new FcsRecord{Type=16,StringId="recovery-test",Name="medical fixture"};
        body.WriteSave(record.Floats,record.Bools,record.Strings);
        Check(record.Floats.GetValueOrDefault("MedkitRecovery.factor.v1")==4,"The real medical WriteSave emits the dedicated persistent factor field");
        var file=new FcsFile();file.Records.Add(record);string path=Path.Combine(root,"Verifications","recovery-save-roundtrip.mod");
        FcsWriter.WriteFile(file,path);var read=FcsReader.ReadFile(path).Records.Single();
        var restored=MedicalState.ReadSave(Race,read.Floats,read.Bools,read.Strings,id=>new BodyPartTemplate{StringId=id});
        Check(Factor(restored)==4,"A binary FCS write/read and actual MedicalState.ReadSave restore the unfinished treatment");
        Check(Factor(Body())==1,"A fresh world/medical state does not inherit another save's recovery factor");
        read.Floats["MedkitRecovery.factor.v1"]=float.NaN;
        var invalid=MedicalState.ReadSave(Race,read.Floats,read.Bools,read.Strings,id=>new BodyPartTemplate{StringId=id});
        Check(Factor(invalid)==1,"Malformed saved factors are rejected rather than applied to health");
    }
    static void Offscreen()
    {
        var baseline=Body(robot:true);var treated=Body(robot:true);Consumed(treated,"1359-gamedata.base");
        var ctx=new MedicalContext(Constants,Options,Race);
        float hours=MedicalState.GameHoursPerSecond;
        baseline.Recover(hours,ctx);treated.Recover(hours,ctx);
        Check(Math.Abs((treated.Parts[0].Flesh-20)/(baseline.Parts[0].Flesh-20)-4)<.002,
            "The separate real off-screen Recover path also applies 4x organic healing");
        Check(Math.Abs(treated.Parts[1].Flesh-baseline.Parts[1].Flesh)<.0001&&Math.Abs(treated.Blood-baseline.Blood)<.0001,
            "Off-screen robotic recovery and blood stay identical to vanilla");
    }
    static void GlobalRateConsistency(string root)
    {
        static float Delta(MedicalState body)=>body.Parts[0].Flesh-20;
        foreach(float slider in new[]{.25f,1f,2.5f})
        foreach(var (record,factor) in new[]{("515-gamedata.base",2),("1359-gamedata.base",4)})
        foreach(var (label,bed,captive) in new[]{("normal",1f,1f),("bed",8f,1f),("captivity",1f,2f)})
        {
            var options=new BodyOptions{HealingRate=slider};
            var context=new MedicalContext(Constants,options,Race){Bed=bed==1?BedKind.None:BedKind.Bed,BedFactor=bed,HealMult=captive};
            var nativeOn=Body(robot:true); var modOn=Body(robot:true); var nativeOff=Body(robot:true); var modOff=Body(robot:true);
            Consumed(modOn,record); Consumed(modOff,record);
            nativeOn.Tick(1,context); modOn.Tick(1,context); nativeOff.Recover(MedicalState.GameHoursPerSecond,context); modOff.Recover(MedicalState.GameHoursPerSecond,context);
            float on=Delta(modOn)/Delta(nativeOn), off=Delta(modOff)/Delta(nativeOff);
            Check(Math.Abs(on-factor)<.004,$"Slider {slider}, {label}: on-screen ratio {on:F4} matches {factor}x");
            Check(Math.Abs(off-factor)<.004,$"Slider {slider}, {label}: off-screen ratio {off:F4} matches {factor}x");
            Check(Math.Abs(Delta(nativeOn)/Delta(nativeOff)-bed*captive)<.004,$"Slider {slider}, {label}: native bed/captivity is on-screen only; no extra off-screen scaling");
            Check(Math.Abs(nativeOff.Parts[1].Flesh-modOff.Parts[1].Flesh)<.0001&&Math.Abs(nativeOff.Blood-modOff.Blood)<.0001&&Math.Abs(nativeOn.Parts[1].Flesh-modOn.Parts[1].Flesh)<.0001,"Robot and blood unchanged on/off screen");
        }
        var saved=Body(); Consumed(saved,"1359-gamedata.base");
        var rec=new FcsRecord{Type=16,StringId="slider-persist",Name="slider test"}; saved.WriteSave(rec.Floats,rec.Bools,rec.Strings);
        var data=new FcsFile(); data.Records.Add(rec); string path=Path.Combine(root,"Verifications","slider-save-roundtrip.mod"); FcsWriter.WriteFile(data,path);
        var loaded=FcsReader.ReadFile(path).Records.Single(); var restored=MedicalState.ReadSave(Race,loaded.Floats,loaded.Bools,loaded.Strings,id=>new BodyPartTemplate{StringId=id});
        Check(Factor(restored)==4,"Save/load preserves best tier independently of the global slider");
        var changed=new MedicalContext(Constants,new BodyOptions{HealingRate=.25f},Race); var baseline=Body();
        baseline.Recover(MedicalState.GameHoursPerSecond,changed); restored.Recover(MedicalState.GameHoursPerSecond,changed);
        Check(Math.Abs(Delta(restored)/Delta(baseline)-4)<.004,"Restored treatment observes changed global slider and remains 4x");
        var higher=new MedicalContext(Constants,new BodyOptions{HealingRate=2.5f},Race); var prior=restored.Parts[0].Flesh; var native=Body();
        native.Recover(MedicalState.GameHoursPerSecond,higher); restored.Recover(MedicalState.GameHoursPerSecond,higher);
        Check(Math.Abs((restored.Parts[0].Flesh-prior)/Delta(native)-4)<.004,"Changing slider again during treatment immediately uses the new global rate");
    }
    static void EndOfInjury()
    {
        var body=Body(robot:true);Consumed(body,"1359-gamedata.base");
        body.Parts[0].Flesh=body.Parts[0].MaxHp;body.Parts[0].Stun=0;
        Check(Factor(body)==1,"A damaged prosthesis does not keep the organic treatment alive forever");
        body.Parts[0].Flesh=20;body.Parts[0].Bandage=80;
        Check(Factor(body)==1,"A new injury without new treatment does not receive the previous bonus");
        Consumed(body,"1359-gamedata.base");body.Parts[0].Limb=LimbState.Stump;
        Check(Factor(body)==1,"Missing organic limbs/stumps do not keep a completed treatment active");
        var healthy=Body();foreach(var p in healthy.Parts){p.Flesh=p.MaxHp;p.Stun=0;}
        Consumed(healthy,"1359-gamedata.base");Check(Factor(healthy)==1,"No injury means no treatment state even after a reported drain");
    }
    sealed class Flat:IWalkability{public float GroundHeight(float x,float z)=>0;public bool IsWalkable(float x,float z)=>true;public PathResult FindPath(Vector3 from,Vector3 to)=>new([from,to]);}
}

