using CodexVault;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static partial class RevisionTests
{
    static void Check(bool ok,string name){
        if(!ok)throw new InvalidOperationException("FAIL "+name);
        Console.WriteLine("PASS  "+name);
    }
    static async Task Refuse(Func<Task> action,string name){
        try{await action();}catch(Exception e)when(e is IOException or InvalidDataException or CryptographicException or OperationCanceledException or UnauthorizedAccessException or HttpRequestException or JsonException){Check(true,name);return;}
        throw new InvalidOperationException("FAIL  "+name);
    }
    static string Lab(string name){
        string folder=Path.GetFullPath("work/results/"+name+"-"+Guid.NewGuid().ToString("N"));
        if(Path.Exists(folder)||!Format.Within(folder,Path.GetFullPath("work/results")))throw new IOException();
        Directory.CreateDirectory(folder);return folder;
    }
    static void Put(string path,string value){
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,value);
    }
    static string User(string text)=>JsonSerializer.Serialize(new {type="response_item",payload=new{type="message",role="user",content=new[]{new{type="input_text",text}}}})+"\n";
    public static async Task Run(string group,IProgress<Step> p){
        switch(group){
            case "updates":await UpdateTests(p);break;
            case "chats":await ChatTests(p);break;
            case "storage":await StorageTests(p);break;
            case "auto":await AutoTests(p);break;
            case "keys":await Keys(p);break;
            case "integrity":await IntegrityTests(p);break;
            default:throw new ArgumentException(group);
        }
    }
    static async Task Keys(IProgress<Step> p){
        var dir=Lab("key");
        var src=Sources.Resolve(Path.Combine(dir,"user 甲"),null);
        string session=Path.Combine(src.Home,"sessions",Guid.NewGuid()+".jsonl");
        Put(session,User("每次先把结论写在前面。"));
        var a=new Vault(Path.Combine(dir,"first"));var b=new Vault(Path.Combine(dir,"second"));
        var v1=(await new Backup(a,src).Create([],p,default)).Version;
        await new Backup(b,src).Create([],p,default);
        string key=Path.Combine(dir,"first.txt"),other=Path.Combine(dir,"second.txt");
        a.ExportKey(key);b.ExportKey(other);
        var same=new Vault(a.Root);
        Check(same.Unlocked,"device can already auto unlock");
        var proof=await same.VerifyKey(key,default);
        Check(proof.Current(same)&&!proof.Current(b),"actual file independently unlocks only the correct archive");
        await Refuse(()=>same.VerifyKey(other,default),"wrong real key refused even when device is unlocked");
        var fake=Path.Combine(dir,"invalid.txt");
        Put(fake,"xxx");await Refuse(()=>same.VerifyKey(fake,default),"invalid format refused");
        Put(fake,new string('x',1024));await Refuse(()=>same.VerifyKey(fake,default),"oversized key refused");
        await Refuse(()=>same.VerifyKey(fake+".missing",default),"missing file refused");
        string temp=Path.Combine(dir,"copy.txt");File.Copy(key,temp);
        var second=await same.VerifyKey(temp,default);File.Move(temp,temp+".old");
        Check(!second.Current(same),"removed copy no longer shows valid");
        File.Copy(other,temp);Check(!second.Current(same),"different same-size file no longer shows valid");
        var offline=Path.Combine(dir,"no-device");
        Directory.Move(Path.Combine(a.Root,"设备解锁"),offline);
        var locked=new Vault(a.Root);
        Check(!locked.Unlocked,"separate profile starts locked");
        var verified=await locked.VerifyKey(key,default);
        Check(verified.Current(locked)&&!locked.Unlocked&&!Directory.Exists(Path.Combine(a.Root,"设备解锁")),"verification does not remember key or change unlock");
        Directory.Move(offline,Path.Combine(a.Root,"设备解锁"));
        Check((await new Vault(a.Root).List(default)).Single().Id==v1.Id,"auto unlock remains intact after wrong and successful tests");
        string dest=await new Restore(a).Export(v1,Take.Everything,dir,p,default);
        Put(session,User("以后请保持字号一致。"));
        var v2=(await new Backup(a,src).Create([],p,default)).Version;
        Check(Restore.Matches(dest,a.Fingerprint,v1),"extraction matches original snapshot");
        Check(!Restore.Matches(dest,a.Fingerprint,v2)&&!Restore.Matches(dest,b.Fingerprint,v1),"previous extraction rejected for new selection and other library");
        File.AppendAllText(Path.Combine(dest,Backup.ArchiveFile)," ");
        Check(!Restore.Matches(dest,a.Fingerprint,v1),"changed restore manifest cannot be reused");
    }
}
