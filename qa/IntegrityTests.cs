using CodexVault;
using System.Text.Json;
using System.Text;
using ZstdSharp;
using System.Security.Cryptography;

static partial class RevisionTests
{
    static async Task IntegrityTests(IProgress<Step> p){
        var dir=Lab("integrity");
        var src=Sources.Resolve(Path.Combine(dir,"用户..A & B"),null);
        var v=new Vault(Path.Combine(dir,"archive"));
        var backup=new Backup(v,src);
        string Local(string name)=>Path.Combine(src.Home,name);
        string rules=Local("AGENTS.override.md");
        Put(rules,"请用简洁的中文。");
        Check(Sources.Pick(src.Home)==src.Home,"override alone is a valid source");
        Put(Local(@"memories_v2\note.MD"),"确认长期要求");
        var inventory=Inventory.Scan(src);
        Check(inventory.MemoryCount==1&&inventory.CanPreview,"mixed case memory extension");
        Check(inventory.MemoryMatches(0),"legacy lower-case-only memory count accepted");
        string id=Guid.NewGuid().ToString(), bot=Guid.NewGuid().ToString();
        string session=@"sessions\"+id+".jsonl",asset=@"generated_images\demo.bin";
        string project=Path.Combine(dir,"工程 # [4]"),projectFile=Path.Combine(project,"分镜.txt");
        var when=DateTime.UtcNow.AddDays(-2);
        void Change(string color){
            void Replace(string file,string body){Put(file,body);File.SetLastWriteTimeUtc(file,when);}
            Replace(Local(session),User("以后所有设计请先确认"+color+"色标题再导出海报。"));
            Replace(Local(asset),"image"+color);
            Replace(rules,"规则"+color);
            Replace(projectFile,"project"+color);
        }
        Change("红");
        Put(Local(@"sessions\"+bot+".jsonl"),"{\"type\":\"session_meta\",\"payload\":{\"source\":{\"subagent\" : {}}}}\n"+User("以后全部项目必须沿用后台任务虚构偏好。"));
        Put(Local("history.jsonl"),"{\"session_id\":\""+bot+"\",\"text\":\"以后所有任务请沿用虚构规则。\"}\n");
        var firstBook=MemoryBook.Preview(src,new(),null,default,p);
        Check(firstBook.Sources[id].Notes.Any(x=>x.Text.Contains("红色标题")),"initial preference is present");
        Check(!firstBook.Sources.ContainsKey(bot)&&ChatCatalog.Local(src,p,default).Background==1,"subagent cannot become a preference through history");
        string shared=Local(@"generated_images\shared.bin");
        File.WriteAllBytes(shared,RandomNumberGenerator.GetBytes(2<<20));
        var first=await backup.Create([project],p,default);
        Change("蓝");
        var now=MemoryBook.Preview(src,new(),firstBook,default,p);
        Check(now.Sources[id].Notes.Any(x=>x.Text.Contains("蓝色标题")),"same-size same-mtime preference refreshed");
        var second=await backup.Create([project],p,default);
        Check(second.Version.Added<first.Version.Added/4,"content recheck still deduplicates unchanged chunks");
        string folder=await new Restore(v).Export(second.Version,Take.Everything,dir,p,default);
        string home=Path.Combine(folder,Backup.ProfileDir,".codex");
        Check(File.ReadAllText(Path.Combine(home,session))==File.ReadAllText(Local(session)),"same metadata corrected log restored");
        Check(File.ReadAllText(Path.Combine(home,asset))=="image蓝","same metadata corrected image restored");
        Check(File.ReadAllText(Path.Combine(home,"AGENTS.override.md"))=="规则蓝","same metadata corrected override restored");
        Check(File.ReadAllText(Directory.GetFiles(Path.Combine(folder,"另选工程"),"分镜.txt",SearchOption.AllDirectories).Single())=="project蓝","same metadata corrected project restored");
        Check(File.ReadAllText(Path.Combine(folder,MemoryBook.Dir,"06_平面设计规范.md")).Contains("蓝色标题"),"updated correction reaches extracted memory");
        var older=await new Restore(v).Export(first.Version,Take.Everything,dir,p,default);
        Check(File.ReadAllText(Path.Combine(older,Backup.ProfileDir,".codex",asset))=="image红","previous snapshot still contains original bytes");
        void Confirm()=>RestoreCheck.Check(folder,v,second.Version,null,default);
        Confirm();
        Check(Restore.Matches(folder,v.Fingerprint,second.Version),"legal consecutive periods in source and authentic extraction");
        var next=Sources.Resolve(Path.Combine(dir,"new PC"),null);
        Directory.CreateDirectory(next.Profile);
        var saved=Path.Combine(home,session);
        var time=File.GetLastWriteTimeUtc(saved);
        Put(saved,User("以后所有设计请先确认红色标题再导出海报。"));
        File.SetLastWriteTimeUtc(saved,time);
        await Refuse(()=>Task.Run(Confirm),"edited log with same length and mtime fails recheck");
        await Refuse(()=>Task.Run(()=>Restore.ApplyNew(folder,next,p,default)),"edited log blocked before import");
        Check(!Directory.Exists(next.Home),"rejected import leaves profile empty");
        File.Copy(Local(session),saved,true);
        var image=Path.Combine(home,asset);
        var held=Path.Combine(dir,"holding.bin");
        File.Move(image,held);
        await Refuse(()=>Task.Run(Confirm),"missing image detected");
        File.Move(held,image);
        var extra=Path.Combine(home,"config.toml");
        Put(extra,"[added]");
        await Refuse(()=>Task.Run(Confirm),"unexpected settings detected");
        File.Move(extra,Path.Combine(dir,"unused.toml"));
        await Refuse(()=>Task.Run(()=>RestoreCheck.Check(folder,v,second.Version,null,new CancellationToken(true))),"cancelled content read does not pass");
        Confirm();
        Restore.ApplyNew(folder,next,p,default);
        Check(RestoreCheck.Check(folder,v,second.Version,next,default).Documents==1,"restored files rechecked before clean import");
        Check(File.ReadAllText(Path.Combine(next.Home,session))==File.ReadAllText(Local(session)),"final clean profile has the corrected log");
        Put(Local(session),User("以后每次请检查旧稿。")+"{\"type\":\"event_msg\"");
        Check(ChatCatalog.Local(src,p,default).Rows.Single(x=>x.Id==id).Incomplete,"truncated last JSON line visibly marked");
        MixedSources(p);
        LargeLines(p);
        var damaged=Sources.Resolve(Lab("broken-index"),null);
        Put(Path.Combine(damaged.Home,"sessions","legacy.jsonl"),User("以后请优先使用中文交流。"));
        Put(Path.Combine(damaged.Home,"thread_history_1.sqlite"),"not sqlite");
        var fallback=ChatCatalog.Local(damaged,p,default);
        Check(fallback.Rows.Single().Body.Contains("中文交流")&&fallback.Warnings>0,"unreadable database warns and falls back to raw logs");
        var book=MemoryBook.Preview(damaged,new(),null,default,p);
        Check(book.Sources.Count==1&&book.ParseWarnings>0,"memory preview tolerates unreadable chat index with warning");
    }

    static void MixedSources(IProgress<Step> p){
        var src=Sources.Resolve(Lab("out-of-sync"),null);
        string H(string name)=>Path.Combine(src.Home,name);
        Directory.CreateDirectory(H("sessions"));
        string Call(string text)=>JsonSerializer.Serialize(new{type="userMessage",text});
        string a=Guid.NewGuid().ToString(), b=Guid.NewGuid().ToString(), c=Guid.NewGuid().ToString(), d=Guid.NewGuid().ToString();
        string Old="以后请使用深红色海报标题。", New="以后请改成浅蓝色海报标题。";
        File.WriteAllText(H("sessions/"+a+".jsonl"),User(Old)+User("制作完成").Replace("\"user\"","\"assistant\"")+User(New)+User("更新完成").Replace("\"user\"","\"assistant\""));
        File.WriteAllText(H("sessions/"+b+".jsonl"),User(Old));
        File.WriteAllText(H("sessions/"+c+".jsonl"),"{\"type\":\"session_meta\",\"payload\":{\"source\":{\"subagent\":{}}}}\n"+User("以后请使用后台生成的规则。"));
        File.WriteAllText(H("sessions/"+d+".jsonl"),User("旧版日志"));
        using var db=new Database(H("state_5.sqlite"),true);
        db.All("CREATE TABLE threads(id TEXT PRIMARY KEY, title TEXT, cwd TEXT, archived INT, updated_at INT, source TEXT)");
        using var hist=new Database(H("thread_history_1.sqlite"),true);
        hist.All("CREATE TABLE thread_items (thread_id TEXT, item_type TEXT, item_json TEXT,rollout_ordinal INTEGER)");
        foreach(var id in new[]{a,b,c,d}){
         db.All($"INSERT INTO threads VALUES('{id}','project','demo',0,1710000000,'vscode')");
         hist.All($"INSERT INTO thread_items VALUES('{id}','userMessage','{Call(Old)}',1)");
        }
        hist.All($"INSERT INTO thread_items VALUES('{b}','agentMessage','{Call("只有DB含回复")}',2)");
        var ch=ChatCatalog.Local(src,p,default);
        Check(ch.Rows.Single(x=>x.Id==a).Answers==2&&ch.Rows.Single(x=>x.Id==a).Inputs==2,"incomplete thread DB does not hide longer local chat");
        Check(ch.Rows.Single(x=>x.Id==b).Answers==1,"complete DB with shorter raw log is still usable");
        Check(!ch.Rows.Any(x=>x.Id==c),"exclude background raw metadata even when index omits it");
        var mb=MemoryBook.Preview(src,new(),null,default,p);
        Check(mb.Sources[a].Notes.Any(x=>x.Text.Contains("浅蓝色")),"raw correction not lost when DB has older rows");
        Check(!mb.Sources.ContainsKey(c),"background DB omitted from preferences");
        hist.All($"INSERT INTO thread_items VALUES('{d}','userMessage','{Call(New)}',2)");
        for(int n=2;n<=4;n++)hist.All($"INSERT INTO thread_items VALUES('{a}','agentMessage','{Call("版本"+n)}',{n})");
        File.WriteAllText(H("sessions/"+b+".jsonl"),User(New)+User("额外说明"));
        var both=ChatCatalog.Local(src,p,default);
        Check(!both.Rows.Single(r=>r.Id==a).Incomplete&&both.Filter("",null,null,null,5,null).Any(r=>r.Id==a),"crossed sources differ and are filterable without a parse error");
        var untitled=both.Rows.Single(r=>r.Id==a) with { Title="" };
        Check(untitled.Label==Old,"unlabeled chat title uses first user text after source notices");
        var upd=MemoryBook.Preview(src,new(),mb,default,p);
        Check(upd.Sources[b].Notes.Any(x=>x.Text.Contains("浅蓝色"))&&upd.Sources[b].Notes.Any(x=>x.Text.Contains("深红色")),"preferences unique to either source both retained for review");
        Check(upd.Sources[d].Notes.Any(x=>x.Text.Contains("浅蓝色")),"new DB feedback reflected despite unchanged metadata and raw transcript");
    }

    static void LargeLines(IProgress<Step> p){
        var src=Sources.Resolve(Lab("large-lines"),null);
        string folder=Directory.CreateDirectory(Path.Combine(src.Home,"sessions")).FullName;
        string run=new('A',65536);
        foreach(bool compressed in new[]{false,true}){
            string path=Path.Combine(folder,Guid.NewGuid()+".jsonl"+(compressed?".zst":""));
            using(var fs=File.Create(path))
            using(var zip=compressed?new CompressionStream(fs):null)
            using(var w=new StreamWriter(zip??(Stream)fs,new UTF8Encoding(false))){
                w.Write("{\"type\":\"message\",\"role\":\"user\",\"content\":[{\"type\":\"input_text\",\"text\":\"start\"},{\"type\":\"input_image\",\"image_url\":");
                w.Write(new string(' ',131072-110));
                w.Write("\"data:image/png;base64,");
                for(int i=0;i<256;i++)w.Write(run);
                w.Write("\"},{\"type\":\"input_text\",\"text\":\"end\"}]}\n");
                w.Write("{\"type\":\"function_call_output\",\"output\":\"");
                for(int i=0;i<96;i++)w.Write(run);
                w.Write("\"}\n");
                w.Write(User("reply").Replace("\"user\"","\"assistant\"").TrimEnd());
            }
        }
        var chats=ChatCatalog.Local(src,p,default);
        Check(chats.Rows.Count==2&&chats.Rows.All(c=>c.Readable&&!c.Incomplete),"large plain and compressed attached chats readable without false warnings");
        Check(chats.Rows.All(c=>c.Label=="start"),"plain and compressed logs without titles use the first message");
        Check(chats.Rows.All(c=>c.Body.Contains("start")&&c.Body.Contains("[图片]")&&c.Body.Contains("end")&&c.Body.Contains("reply")&&c.Body.Length<500),"text before and after embedded images and final unterminated line retained");
        Put(Path.Combine(folder,"limit.jsonl"),User(new string('x',5<<20))+User("remaining text"));
        var limited=ChatCatalog.Local(src,p,default).Rows.Single(c=>c.Incomplete);
        Check(limited.Body.Contains("remaining text")&&limited.Inputs==1,"oversized plain text marked partial without losing later messages");
    }
}
