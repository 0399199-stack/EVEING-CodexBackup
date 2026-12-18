using CodexVault;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ZstdSharp;



Console.OutputEncoding=Encoding.UTF8;
if(args is ["--upgrade-ready",_]){PreviousBuild.Ready(args);await Task.Delay(1100);return;}
var ui=new ConsoleSteps();
var ct=CancellationToken.None;
if(args is ["v12",var group]){await RevisionTests.Run(group,ui);return;}
if(args is ["verify"]){await VerificationCases.Run(ui);return;}
if(args is ["extra"] or ["net"] or ["verify-v1",_] or ["verify-v1",_,"1.1.0" or "1.1.1"]){await Cases.Run(args,ui);return;}
if(args.Length!=0)throw new ArgumentException("Unknown test group.");
string testDir=Path.GetFullPath("work/results");
Directory.CreateDirectory(testDir);
void Assert(bool test,string message){
    if(!test)throw new Exception("FAIL  "+message);
    Console.WriteLine("PASS  "+message);
}
async Task Reject(Func<Task> task,string reason){
    bool rejected=false;
    try{await task();}catch(Exception e)when(e is IOException or InvalidDataException or OperationCanceledException){rejected=true;}
    Assert(rejected,reason);
}
string Sha(string f){using var s=File.OpenRead(f);return Convert.ToHexString(SHA256.HashData(s));}
string test=Path.Combine(testDir,"case-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..5]);
string root=Path.Combine(test,"备份测试 [私有]");
Directory.CreateDirectory(test);
string profile=Path.Combine(test,"旧电脑"), home=Path.Combine(profile,".codex");
string extra=Path.Combine(test,"我的项目");
Directory.CreateDirectory(extra);
var source=new Sources(profile,home);
string id1=Guid.NewGuid().ToString(),id2=Guid.NewGuid().ToString(),bot=Guid.NewGuid().ToString();
void Write(string path,string data){
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,data,new UTF8Encoding(false));
}
string Event(string role,string text)=>JsonSerializer.Serialize(new{type="response_item",payload=new{type="message",role,content=new[]{new {type="input_text",text}}}})+"\n";
string raw="sessions/2026/12/01/rollout-2026-12-01-"+id1+".jsonl";
string arch="archived_sessions/rollout-2026-11-08-"+id2+".jsonl.zst";
string a=Path.Combine(home,raw),z=Path.Combine(home,arch);
Write(a,Event("user","以后所有项目请先给我确认预览再制作")+Event("assistant","不要把我的回答当成长期偏好")+Event("developer","不可采用的开发者提示"));
Write(Path.Combine(home,"sessions/rollout-2026-11-02-"+bot+".jsonl"),Event("user","以后所有文档都必须包含虚构词XYZ"));
Directory.CreateDirectory(Path.GetDirectoryName(z)!);
using(var c=new Compressor(3))File.WriteAllBytes(z,c.Wrap(Encoding.UTF8.GetBytes(Event("user","把海报主题从蓝天改成海洋，其他内容不变")+Event("user","以后必须使用密码 abcdefg1234567")+Event("assistant","已改成海洋"))).ToArray());
Write(Path.Combine(home,"memories/memory_summary.md"),"这是旧版记忆");
Write(Path.Combine(home,"memories_v2/memory_summary.md"),"### 动画计划\n- example.md — 画面衔接保持自然");
Write(Path.Combine(home,"memories_v2/extensions/ad_hoc/notes/a.md"),"菜单只按当天的确认版定价。");
Write(Path.Combine(home,"AGENTS.md"),"简洁优先，精准修改\n默认偏好现代、极简、明亮、干净\ndemo-review");
Write(Path.Combine(home,"skills/demo-design/SKILL.md"),"测试规则");
Write(Path.Combine(profile,".agents/skills/demo-review/SKILL.md"),"测试规则");
Write(Path.Combine(home,"auth.json"),"SECRET-IN-AUTH");
Write(Path.Combine(home,"browser/cache/credentials.txt"),"SECRET-IN-BROWSER");
Write(Path.Combine(home,"skills/private/.env"),"SECRET-IN-ENV");
Write(Path.Combine(extra,"合约 [2].txt"),"示例");
Write(Path.Combine(extra,".env"),"SECRET-IN-ENV");
Write(Path.Combine(extra,"tokens.json"),"SECRET-IN-TOKEN");
Write(Path.Combine(extra,"Codex恢复钥匙","账号.txt"),"SECRET-IN-KEY");
Write(Path.Combine(extra,".git","config"),"GIT-PRIVATE");
Assert(!Portable.Clean("密码 abcdefg1234567  token=tttttest  "+new string('a',64)).Contains("abcdefg"),"credential text removed");
Write(Path.Combine(home,"generated_images/原图.png"),"sample");
string img=Path.Combine(home,"generated_images","noise.png");
File.WriteAllBytes(img,RandomNumberGenerator.GetBytes(6*1024*1024));
using var db=new Database(Path.Combine(home,"state_5.sqlite"),true);
db.All("PRAGMA journal_mode=WAL");
db.All("CREATE TABLE threads(id TEXT PRIMARY KEY, title TEXT, cwd TEXT, archived INT, updated_at INT,source TEXT,rollout_path TEXT)");
foreach(var pair in new[]{(id1,a),(id2,z),(bot,"no-data")})
    db.All($"INSERT INTO threads VALUES('{pair.Item1}','习惯修正','{profile}',{(pair.Item1==id2?1:0)},1794000000,'{(pair.Item1==bot?"subagent":"vscode")}','{pair.Item2}')");
db.All("CREATE TABLE remote_control_enrollments(data TEXT)");db.All("INSERT INTO remote_control_enrollments VALUES('SAMPLE')");
using var settings=new Database(Path.Combine(home,".codex-global-state.sqlite"),true);
settings.All("CREATE TABLE settings(key TEXT PRIMARY KEY,value TEXT)");
settings.All("INSERT INTO settings VALUES('local-projects','{}'),('chatgpt-conversation-resume-tokens-v1','TEST-A'),('plugin-oauth','TEST-B')");
var v=new Vault(root);
var back=new Backup(v,source);
await Reject(()=>back.Create([test],ui,ct),"recursive backup prevented");
await Reject(()=>back.Create([Path.Combine(extra,"Codex恢复钥匙")],ui,ct),"key directory excluded");
var first=await back.Create([extra],ui,ct);
Assert(first.Info.Records==3&&first.Info.Compressed==1&&first.Info.ChatTexts==2&&first.Info.Background==1,"ordinary + archived Zstandard + bot separated");
Console.WriteLine($"first id={first.Version.Id[..8]}, raw={first.Version.Bytes}, packed={first.Version.Added}");
var again=await back.Create([extra],ui,ct);
Console.WriteLine($"repeat packed={again.Version.Added} raw={again.Version.Bytes} reused={again.Reused}");
Assert(again.Version.Added<first.Version.Added/8&&again.Reused==2,"incremental no duplication");
var steady=await back.Create([],ui,ct,true);
Assert(steady.Unchanged,"no extra memory version when unchanged");
var edits=new Dictionary<string,string>{{"沟通与工作习惯","我的修订仅限报价完毕后再确认。"}};
var edit=await back.Create([],ui,ct,true,revisions:edits,expectedVersion:again.Version.Id);
Assert(edit.Version.Tags.Contains(Backup.MindTag),"manual revision stored as new version");
File.AppendAllText(a,Event("user","以后每次更新先保留历史版本再修改"));
var update=await back.Create([],ui,ct,true);
Assert(update.Reused==1&&!update.Unchanged,"only changed chat indexed");
using(var work=new WorkFolder()){
    var book=await MemoryBook.Read(v,work.Root,update.Version,ct);
    var text=string.Join("",book.Pages.Values);
    Assert(text.Contains("菜单只按当天")&&text.Contains("修改前")&&text.Contains("修改后"),"manual local memory + before/after correction");
    Assert(text.Contains("先保留")&&text.Contains("我的修订仅限")&&text.Contains("蓝天改成海洋")&&text.Contains("极简"),"manual and automatic memory coexist");
    Assert(!text.Contains("abcdefg")&&!text.Contains("不可采用")&&!text.Contains("虚构词XYZ")&&!text.Contains("我的回答"),"user-only memory and filtering");
    var old=await MemoryBook.Read(v,work.Root,first.Version,ct);
    Assert(old.Edits.Count==0&&!old.Pages.Values.Any(s=>s.Contains("先保留")),"old version unchanged");
}
var second=await back.Create([],ui,ct);
Assert(second.Version.Added<first.Version.Added/8,"changed files reuse older data");
await v.Check(ui,ct);
var restore=new Restore(v);
await Reject(()=>restore.Export(first.Version,Take.Habits,root,ui,ct),"do not restore inside repository");
string output=await restore.Export(first.Version,Take.Everything,test,ui,ct);
var rehome=Path.Combine(output,Backup.ProfileDir,".codex");
Assert(File.Exists(Path.Combine(rehome,raw))&&Sha(z)==Sha(Path.Combine(rehome,arch))&&Sha(img)==Sha(Path.Combine(rehome,"generated_images","noise.png")),"restored archive and image hashes");
Assert(!File.ReadAllText(Path.Combine(rehome,raw)).Contains("先保留"),"earlier chat preserved");
Assert(!Directory.EnumerateFiles(output,"*",SearchOption.AllDirectories).Any(f=>Path.GetFileName(f) is "auth.json" or ".env" or "credentials.txt"),"credentials excluded");
Assert(!Directory.EnumerateFiles(output,"*",SearchOption.AllDirectories).Any(f=>Path.GetFileName(f) is "tokens.json" or "账号.txt" or "config"),"extended file filters");
using(var clean=new Database(Path.Combine(output,Backup.DataDir,".codex-global-state.sqlite")))
    Assert(clean.All("SELECT key FROM settings").Single()[0]=="local-projects"&&settings.All("SELECT key FROM settings").Count==3,"project-only restored global DB, original unchanged");
Assert(Directory.EnumerateFiles(output,"合约*.txt",SearchOption.AllDirectories).Any(),"extra project restored");
var isolated=Path.Combine(profile,"本地临时文件","新用户");
Directory.CreateDirectory(isolated);
var dest=new Sources(isolated,Path.Combine(isolated,".codex"));
Restore.ApplyNew(output,dest,ui,ct);
using(var copy=new Database(Path.Combine(dest.Home,"state_5.sqlite"))){
    Assert(copy.All("select count(*) from threads")[0][0]=="3","live WAL snapshot restore");
    Assert(copy.All("select count(*) from remote_control_enrollments")[0][0]=="0","old pairing not installed");
    Assert(copy.All("select rollout_path from threads where id='"+id1+"'")[0][0].StartsWith(dest.Home),"fresh profile path adaptation");
}
await Reject(()=>Task.Run(()=>Restore.ApplyNew(output,dest,ui,ct)),"existing profile preserved");
var mem=await restore.Export(update.Version,Take.Habits,test,ui,ct);
Assert(Directory.GetFiles(mem).Length==11&&File.ReadAllText(Path.Combine(mem,"00_新账号交接说明.md")).Contains("我的修订仅限"),"separate Markdown export");
var chat=await restore.Export(second.Version,Take.Conversation,test,ui,ct);
Assert(File.Exists(Path.Combine(chat,"聊天索引.txt")),"separate text restore");
var justMemory=await restore.Export(second.Version,Take.MemoryFiles,test,ui,ct);
Assert(File.Exists(Path.Combine(justMemory,"memories_v2","memory_summary.md"))&&File.Exists(Path.Combine(justMemory,"memories","memory_summary.md")),"restore both memory stores");
await Reject(()=>Task.Run(()=>v.ExportKey(Path.Combine(root,"bad.txt"))),"no key inside repo");
string keyFile=Path.Combine(test,"demo-key.txt");v.ExportKey(keyFile);
string device=Directory.GetFiles(Path.Combine(root,"设备解锁"),"*.bin").Single();
File.Move(device,device+".old");
var nextVault=new Vault(root);
Assert(!nextVault.Unlocked,"machine change requires key");
string bad=Path.Combine(test,"bad.txt");Write(bad,new string('B',64));
await Reject(()=>nextVault.Unlock(bad,ct),"wrong key rejected");
await nextVault.Unlock(keyFile,ct);
Assert((await new Vault(root).List(ct)).Count==5,"correct key unlocks every version");
var blank=new Backup(nextVault,new Sources(Path.Combine(test,"blank"),Path.Combine(test,"blank",".codex")));
var revised=await blank.Create([],ui,ct,true,revisions:new(){{"沟通与工作习惯","新的修订只保留最后确认项。"}},expectedVersion:second.Version.Id);
var editedFolder=await new Restore(nextVault).Export(revised.Version,Take.Habits,test,ui,ct);
string fromNew=File.ReadAllText(Path.Combine(editedFolder,"00_新账号交接说明.md"));
Assert(fromNew.Contains("新的修订")&&!fromNew.Contains("我的修订仅限"),"replace personal correction without old computer");
await Reject(()=>blank.Create([],ui,ct,true,revisions:edits,expectedVersion:second.Version.Id),"conflicting edit rejected");
var undone=await blank.Create([],ui,ct,true,revisions:new(){{"沟通与工作习惯",""}},expectedVersion:revised.Version.Id);
var rolledBack=await new Restore(nextVault).Export(undone.Version,Take.Habits,test,ui,ct);
Assert(!File.ReadAllText(Path.Combine(rolledBack,"00_新账号交接说明.md")).Contains("新的修订"),"revoke edit without deleting the previous version");
await Reject(()=>blank.Create([],ui,ct,true,revisions:new(){{"沟通与工作习惯","password=12345678"}}),"credentials refused by personal editor");
File.Delete(keyFile);
var canceller=new CancellationTokenSource();canceller.Cancel();
await Reject(()=>back.Create([],ui,canceller.Token),"cancellation safe");
using(var stream=new MemoryStream()){
    using(var tw=new System.Formats.Tar.TarWriter(stream,leaveOpen:true)){
        var entry=new System.Formats.Tar.PaxTarEntry(System.Formats.Tar.TarEntryType.RegularFile,"../unexpected.txt"){DataStream=new MemoryStream([42])};
        tw.WriteEntry(entry);
    }
    stream.Position=0;
    await Reject(()=>Task.Run(()=>Restore.Unpack(stream,test,first.Version,ui,ct)),"unsafe tar traversal rejected");
}
using(var hold=v.Lock())await Reject(()=>back.Create([],ui,ct),"concurrent operation blocked");
var packs=Directory.GetFiles(Path.Combine(root,"Vault","data"),"*",SearchOption.AllDirectories);
var large=packs.OrderByDescending(x=>new FileInfo(x).Length).First();
if(!Format.Within(large,test)||!Format.Within(test,testDir)||!Path.GetFileName(test).StartsWith("case-"))throw new IOException("synthetic repository only");
using(var damaged=new FileStream(large,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
    damaged.Position=2048;int aByte=damaged.ReadByte();damaged.Position=2048;damaged.WriteByte((byte)(aByte^0x55));
}
await Reject(()=>nextVault.Check(ui,ct),"damaged pack rejected by full verification");
await Reject(()=>new Restore(nextVault).Export(first.Version,Take.Everything,test,ui,ct),"damaged file cannot be restored as valid");
Assert(!Directory.GetDirectories(test,".Codex-提取中-*").Any()&&Sha(img)==Sha(Path.Combine(rehome,"generated_images","noise.png")),"failed extraction cleanup and earlier restored file preserved");
Console.WriteLine("ALL SUITE TESTS PASSED");

class ConsoleSteps : IProgress<Step>{
    string last=""; long time;
    public void Report(Step s){
        if(s.Title==last&&Environment.TickCount64-time<15000)return;
        last=s.Title;time=Environment.TickCount64;
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} {s.Title}  {(s.Fraction<0?"":s.Fraction.ToString("P0"))}");
    }
}
