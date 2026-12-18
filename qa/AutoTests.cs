using CodexVault;
static partial class RevisionTests
{
    static async Task AutoTests(IProgress<Step> p){
        string root=Lab("auto"),prefs=Path.Combine(root,"settings","prefs.json");
        var cfg=new Settings();var src=Sources.Resolve(Path.Combine(root,"profile"),null);var v=new Vault(Path.Combine(root,"vault"));
        Check(cfg.Automatic==null&&cfg.ReminderDays==0&&!cfg.CheckOnLaunch,"new settings make no scheduled or network calls");
        Put(Path.Combine(src.Home,"AGENTS.md"),"请先说明测试范围。");
        Put(Path.Combine(src.Home,"sessions",Guid.NewGuid()+".jsonl"),User("以后每次按阶段交付。"));
        await new Backup(v,src).Create([],p,default);cfg.Remember(v);cfg.LastSource=src.Home;
        var now=new DateTime(2026,12,21,9,20,0,DateTimeKind.Local);
        AutoPlan Plan(Trigger kind)=>AutoPlan.Bind(kind,560,DayOfWeek.Monday,false,v,src,cfg);
        var daily=Plan(Trigger.Daily);
        var record=new AutoRecord();
        Check(daily.Slot(now.AddMinutes(-1),100,true,record)==null&&daily.Slot(now,100,true,record)!=null,"specified local time reached");
        var weekly=Plan(Trigger.Weekly);
        Check(weekly.Slot(now,100,true,record)!=null&&weekly.Slot(now.AddDays(1),100,true,record)==null,"weekly selected weekday only");
        var boot=Plan(Trigger.Startup);
        Check(boot.Slot(now,3600000,true,record)==boot.Slot(now.AddHours(1),7200000,true,record)&&boot.Slot(now.AddDays(1),3600000,true,record)!=boot.Slot(now,3600000,true,record),"one startup slot per boot");
        Check(Automatic.Remind(7,now.AddDays(-8),now)&&!Automatic.Remind(0,now.AddDays(-12),now),"stale backup reminder follows preference");
        cfg.Automatic=daily;cfg.Save(prefs);
        Check(Settings.Read(prefs).Automatic==daily,"local scheduling preferences persist");
        var runner=new Automatic(prefs,daily);
        var before=await v.List(default);
        var both=await Task.WhenAll(runner.Tick(src,now,100,true,p,default),runner.Tick(src,now,100,true,p,default));
        Check(both.Count(x=>x?.Result==AutoOutcome.Completed)==1&&(await v.List(default)).Count==before.Count+1,"two triggers start only one incremental backup");
        Check(await new Automatic(prefs,daily).Tick(src,now.AddHours(4),100,true,p,default)==null,"restart does not repeat a daily backup");
        var failed=await runner.Tick(src,now.AddDays(1),100,false,p,default);
        Check(failed?.Result==AutoOutcome.Unavailable&&runner.Read().Result==AutoOutcome.Unavailable,"offline notification saved for inspection");
        Check(!daily.Safe(v,src with{Home=Path.Combine(root,"other")},cfg),"different user source blocked");
        cfg.Images=false;Check(!daily.Safe(v,src,cfg),"changed scope must be reviewed");cfg.Images=true;
        Check(!(daily with{Volume="DEADBEEF"}).Safe(v,src,cfg)&&!(daily with{Root=Path.Combine(root,"different")}).Safe(v,src,cfg),"wrong disk or moved folder blocked");
        var arrival=Plan(Trigger.Connect);cfg.Automatic=arrival;cfg.VerifyAfterBackup=true;cfg.Save(prefs);
        runner=new Automatic(prefs,arrival);
        await runner.Tick(src,now,100,false,p,default);
        var ready=await runner.Tick(src,now.AddMinutes(2),100,true,p,default);
        Check(ready?.Result==AutoOutcome.Completed,"matched external archive arrival creates version");
        var journal=new VerificationJournal(prefs,v,v.Fingerprint);journal.Load(v,await v.List(default),true);
        Check(journal.Health==ArchiveHealth.Healthy&&journal.Last!.Automatic,"optional read-back also verifies scheduled backups");
        Check(await runner.Tick(src,now.AddMinutes(3),100,true,p,default)==null,"connected disk not repeatedly backed up");
        await runner.Tick(src,now.AddMinutes(4),100,false,p,default);
        string original=Path.Combine(root,"original");
        Directory.Move(v.Root,original);
        var impostor=new Vault(v.Root);await new Backup(impostor,src).Create([],p,default);
        string fakeId=impostor.Fingerprint;
        var replaced=await runner.Tick(src,now.AddMinutes(5),100,true,p,default);
        Check(replaced?.Result==AutoOutcome.Unavailable&&impostor.Fingerprint==fakeId&&(await impostor.List(default)).Count==1,"different vault at same path never receives a backup");
        cfg.Automatic=null;cfg.Save(prefs);
        Check(await runner.Tick(src,now,100,false,p,default)==null,"disabled from another instance");
    }
}
