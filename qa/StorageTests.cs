using System.Security.Cryptography;
using CodexVault;
using System.Text.Json;

static partial class RevisionTests
{
    static async Task StorageTests(IProgress<Step> p){
        var root=Lab("Storage");var src=Sources.Resolve(Path.Combine(root,"test"),null);
        var v=new Vault(Path.Combine(root,"vault"));
        var backup=new Backup(v,src);
        string chat=Path.Combine(src.Home,"sessions",Guid.NewGuid()+".jsonl");
        Put(chat,User("每次需要核对。"));
        string img=Path.Combine(src.Home,"generated_images","shared.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(img)!);File.WriteAllBytes(img,RandomNumberGenerator.GetBytes(6<<20));
        string shared=ReleasePackage.Digest(img);
        var old=(await backup.Create([],p,default)).Version;v.ExportKey(Path.Combine(root,"test-key.txt"));
        string unique=Path.Combine(src.Home,"generated_images","only-old.bin");
        File.WriteAllBytes(unique,RandomNumberGenerator.GetBytes(2<<20));
        File.AppendAllText(chat,User("请先确定合适的标题。"));
        var mid=(await backup.Create([],p,default)).Version;
        File.Move(unique,Path.Combine(root,"not-in-source.bin"));
        File.AppendAllText(chat,User("之后每次发布务必由我确认。"));
        var last=(await backup.Create([],p,default)).Version;
        var lastOnly=(await backup.Create([],p,default,true,revisions:new(){{"个人偏好","多问一次"}})).Version;
        var versions=await v.List(default);
        Check(versions.Count==4&&versions[0].Id==lastOnly.Id,"fixture with full and memory-only versions");
        var stats=await Storage.Measure(v,default);
        Check(stats.Disk>0&&stats.Packed>0&&stats.Deduplication>=10<<20,"engine stats reflect shared data");
        Check(stats.Disk==Directory.GetFiles(v.Repo,"*",SearchOption.AllDirectories).Sum(x=>new FileInfo(x).Length),"actual archive file lengths");
        var delta=await Storage.Compare(v,mid.Id,last.Id,default);
        Check(delta.Changed>0&&delta.Removed>0&&delta.Files.Count>0,"actual per-file diff for version pair");
        await Refuse(()=>Storage.Preview(v,[last.Id],default),"newest complete backup protected even with later memory-only version");
        await Refuse(()=>Storage.Preview(v,[lastOnly.Id],default),"newest version protected");
        await Refuse(()=>Storage.Preview(v,[mid.Id,mid.Id],default),"repeated ID refused");
        await Refuse(()=>Storage.Preview(v,["not-a-version"],default),"untrusted ID refused");
        var preview=await Storage.Preview(v,[mid.Id],default);
        Check(preview.Reclaim>=2<<20&&preview.Reclaim<5<<20&&preview.Keep==3,"dry-run estimate excludes shared data");
        Check((await v.List(default)).Count==4,"dry-run never removes versions");
        await Storage.Protect(v,old.Id,true,default);
        Check(Storage.Pins(new Vault(v.Root)).Contains(old.Id),"pin survives restart");
        var copy=await v.CopyTo(Directory.CreateDirectory(Path.Combine(root,"copied")).FullName,src,p,default);
        Check(Storage.Pins(copy).SetEquals([old.Id]),"copied archive retains pins");
        await Refuse(()=>Storage.Preview(v,[old.Id],default),"pinned version cannot enter cleanup plan");
        bool committed=false;
        await Refuse(()=>Storage.Clean(v,preview,p,default,()=>committed=true),"stale preview blocked after pin change");
        Check(!committed,"review invalidated before removal");
        preview=await Storage.Preview(v,[mid.Id],default);
        await Refuse(()=>Storage.Clean(v,preview with{Remove=[old.Id]},p,default,()=>committed=true),"altered selection blocked");
        await Refuse(()=>Storage.Clean(v,preview,p,new CancellationToken(true),()=>committed=true),"cleanup cancellation before irreversible step");
        Check(!committed&&(await v.List(default)).Count==4,"cancel preserves all versions");
        await Storage.Clean(v,preview,p,default,()=>committed=true);await v.Check(p,default);
        Check(committed&&(await v.List(default)).Count==3&&Storage.Pins(v).Contains(old.Id),"only chosen version removed and full check succeeds");
        Check(Storage.Used(v,default)<stats.Disk,"disk usage reduced");
        foreach(var snap in new[]{old,last}){
            var dest=await new Restore(v).Export(snap,Take.Everything,root,p,default);
            Check(ReleasePackage.Digest(Path.Combine(dest,Backup.ProfileDir,".codex","generated_images","shared.bin"))==shared,
                (snap==old?"protected":"latest")+" version restores shared bytes");
        }
        string docs=await new Restore(v).Export(lastOnly,Take.Habits,root,p,default);
        Check(File.ReadAllText(Path.Combine(docs,"02_个人偏好.md")).Contains("多问一次"),"saved memory-only version still recoverable");
        await Storage.Protect(v,old.Id,false,default);
        Check(Storage.Pins(v).Count==0,"explicit unpin succeeds");
    }
}
