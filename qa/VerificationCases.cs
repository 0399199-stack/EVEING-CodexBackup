using System.Security.Cryptography;
using CodexVault;

static class VerificationCases
{
    sealed class OnRead(Action action):IProgress<Step>{
        public void Report(Step step){if(step.Detail.Contains("每个数据块"))action();}
    }
    public static async Task Run(IProgress<Step> progress){
        var ct=CancellationToken.None;
        void Assert(bool ok,string label){
            if(!ok)throw new Exception("FAIL "+label);
            Console.WriteLine("PASS  "+label);
        }
        string root=Path.GetFullPath("work/results/verify-"+Guid.NewGuid().ToString("N")[..8]);
        if(Path.Exists(root)||!Format.Within(root,Path.GetFullPath("work/results")))throw new IOException("test only");
        string prefs=Path.Combine(root,"local-settings","preferences.json");
        var config=Settings.Read(prefs);
        Assert(!config.VerifyAfterBackup,"new user keeps basic check only");
        config.VerifyAfterBackup=true;config.Save(prefs);
        Assert(Settings.Read(prefs).VerifyAfterBackup,"verification switch persists");
        var src=Sources.Resolve(Path.Combine(root,"private-name"),null);
        var pics=Directory.CreateDirectory(Path.Combine(src.Home,"generated_images"));
        File.WriteAllBytes(Path.Combine(pics.FullName,"private.png"),RandomNumberGenerator.GetBytes(2*1024*1024));
        File.WriteAllText(Path.Combine(src.Home,"AGENTS.md"),"Synthetic reference never to be stored in verification logs.");
        var v=new Vault(Path.Combine(root,"history"));
        var first=await new Backup(v,src).Create([],progress,ct);
        v.ExportKey(Path.Combine(root,"test-key.txt"));
        var id=v.Fingerprint;
        async Task<VerificationJournal> Read(Vault vault){
            var journal=new VerificationJournal(prefs,vault,vault.Fingerprint);
            journal.Load(vault,await vault.List(ct),true);return journal;
        }
        var book=await Read(v);
        Assert(book.Last==null&&book.Health==ArchiveHealth.Unchecked,"basic index check does not imply a full read");
        string[] packs=Directory.GetFiles(Path.Combine(v.Repo,"data"),"*",SearchOption.AllDirectories);
        var healthy=await book.Verify(v,false,progress,ct);
        Assert(healthy.Outcome==CheckOutcome.Passed&&healthy.Errors==0&&healthy.BrokenPacks==0&&book.Health==ArchiveHealth.Healthy,"engine summary reports healthy archive");
        Assert(healthy.Packs==packs.Length&&healthy.Packs>0&&healthy.Versions==1,"pack count from engine matches synthetic files");
        Assert(!healthy.Automatic&&healthy.ElapsedMs>0&&healthy.Finished>=healthy.Started&&book.Saved,"manual check records duration and end time");
        var restart=await Read(new Vault(v.Root));
        Assert(restart.Health==ArchiveHealth.Healthy&&restart.Last!.Started==healthy.Started,"full check restored across restart");
        var copy=await v.CopyTo(Path.Combine(root,"copied"),src,progress,ct);
        Assert(copy.Fingerprint==id&&(await Read(copy)).Last==null,"identical copy in another folder cannot inherit a passing record");
        var edited=await new Backup(v,src).Create([],progress,ct,true,revisions:new(){{"沟通与工作习惯","先核对内容。"}},expectedVersion:first.Version.Id);
        var updated=await Read(v);
        Assert(edited.Version.Id!=first.Version.Id&&updated.Health==ArchiveHealth.Unchecked&&updated.Last!.Outcome==CheckOutcome.Passed,"new memory-only version invalidates prior pass without losing its report");
        var full=await updated.Verify(v,true,progress,ct);
        Assert(full.Outcome==CheckOutcome.Passed&&full.Automatic&&full.Versions==2&&full.Scope!=healthy.Scope,"automatic full check covers both current versions");
        Assert((await Read(v)).Entries.Count==2,"history distinguishes version scopes");
        string pack=packs.MaxBy(p=>new FileInfo(p).Length)!;
        if(!Format.Within(pack,v.Repo)||!Format.Within(v.Repo,root))throw new IOException("fixture only");
        void Touch()=>File.SetLastWriteTimeUtc(pack,File.GetLastWriteTimeUtc(pack).AddSeconds(5));
        Touch();
        Assert((await Read(v)).Health==ArchiveHealth.Unchecked,"changed pack metadata invalidates previous pass");
        var changed=await updated.Verify(v,false,new OnRead(Touch),ct);
        Assert(changed.Outcome==CheckOutcome.Changed&&(await Read(v)).Health==ArchiveHealth.Unchecked,"change during read is inconclusive even after zero engine errors");
        var previous=await updated.Verify(v,false,progress,ct);
        Assert(previous.Outcome==CheckOutcome.Passed,"fresh read restores healthy status");
        using var stop=new CancellationTokenSource();
        bool interrupted=false;
        var cancelled=await updated.Verify(v,false,new OnRead(()=>{
            var mid=new VerificationJournal(prefs,v,id);
            mid.Load(v,[],false);
            interrupted=mid.Last?.Outcome==CheckOutcome.Interrupted&&mid.Last.Finished==null&&mid.Health==ArchiveHealth.Unchecked;
            stop.Cancel();
        }),stop.Token);
        Assert(interrupted,"in-progress journal on disk cannot be mistaken for completed after a crash");
        Assert(cancelled.Outcome==CheckOutcome.Cancelled&&cancelled.Errors==null&&(await Read(v)).Health==ArchiveHealth.Unchecked,"cancelled manual check clears prior healthy state without reporting corruption");
        var detached=Path.GetFullPath(Path.Combine(root,"disconnected"));
        if(!Format.Within(detached,root)||!Format.Within(v.Repo,root))throw new IOException("fixture only");
        try{
            var offline=await updated.Verify(v,true,new OnRead(()=>Directory.Move(v.Repo,detached)),ct);
            Assert(offline.Outcome==CheckOutcome.Offline&&(offline.BrokenPacks is null or 0)&&updated.Health==ArchiveHealth.Unchecked,"drive loss after backup does not report a broken pack");
        }finally{if(Directory.Exists(detached)&&!Directory.Exists(v.Repo))Directory.Move(detached,v.Repo);}
        Assert((await Read(v)).Last?.Outcome==CheckOutcome.Offline,"incomplete disconnect report persists after reconnect");
        using(var bad=new FileStream(pack,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
            bad.Position=2048;int b=bad.ReadByte();bad.Position=2048;bad.WriteByte((byte)(b^0x55));
        }
        var failed=await updated.Verify(v,false,progress,ct);
        Assert(failed.Outcome==CheckOutcome.Issues&&failed.Errors>0&&failed.BrokenPacks==1,"actual isolated data corruption returns engine error and one affected pack");
        var after=await Read(v);
        Assert(after.Health==ArchiveHealth.Issues&&after.Last!.ElapsedMs>0,"abnormal state and duration persist after restart");
        Assert((await Read(copy)).Health==ArchiveHealth.Unchecked,"archive switch isolates failed checks");
        var ok=await new VerificationJournal(prefs,copy,copy.Fingerprint).Verify(copy,false,progress,ct);
        Assert(ok.Outcome==CheckOutcome.Passed&&(await Read(v)).Health==ArchiveHealth.Issues,"switching back retrieves original failure");
        var directory=Path.Combine(Path.GetDirectoryName(prefs)!,"Verification");
        string records=string.Join("",Directory.GetFiles(directory,"*.json",SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert(!records.Contains("private-name")&&!records.Contains(root)&&!records.Contains("Synthetic reference")&&
            !records.Contains(File.ReadAllText(Path.Combine(root,"test-key.txt")).Trim())&&!records.Contains(first.Version.Id)&&
            !records.Contains(Path.GetFileName(pack))&&!records.Contains("restic"),"reports contain no paths, conversation, key, identifiers or raw errors");
        string latest=Directory.GetFiles(directory,"*.json",SearchOption.AllDirectories).MaxBy(Path.GetFileName)!;
        if(!Format.Within(latest,root))throw new IOException("fixture only");
        File.WriteAllText(latest,"{");
        var malformed=await Read(copy);
        Assert(malformed.ReadError&&malformed.Health==ArchiveHealth.Unchecked,"damaged report cannot mark the archive healthy");
        await malformed.Verify(copy,false,progress,ct);
        Assert((await Read(copy)).Health==ArchiveHealth.Healthy,"new successful read supersedes unreadable old report");
        Console.WriteLine("ALL VERIFICATION TESTS PASSED");
    }
}
