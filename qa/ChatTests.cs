using CodexVault;
using System.Text.Json;
using System.Text;
using ZstdSharp;

static partial class RevisionTests
{
    static async Task ChatTests(IProgress<Step> p){
        string root=Lab("chat"),profile=Path.Combine(root,"user"),home=Path.Combine(profile,".codex");
        var src=new Sources(profile,home);var v=new Vault(Path.Combine(root,"backup"));
        string a=Guid.NewGuid().ToString(),b=Guid.NewGuid().ToString(),c=Guid.NewGuid().ToString(),cli=Guid.NewGuid().ToString();
        string reply=User("We finished violet.").Replace("\"user\"","\"assistant\"");
        string same=User("我喜欢使用简洁界面和自然留白。");
        Put(Path.Combine(home,"sessions",a+".jsonl"),same+User("请把标题从春天改成秋天。")+User("密码 abcdefg1234567")+reply);
        string z=Path.Combine(home,"archived_sessions",b+".jsonl.zst");
        Directory.CreateDirectory(Path.GetDirectoryName(z)!);
        using(var compressor=new Compressor(3))File.WriteAllBytes(z,compressor.Wrap(Encoding.UTF8.GetBytes(same+User("以后不要使用简洁界面和自然留白。")+reply.Replace("violet","yellow"))).ToArray());
        Put(Path.Combine(home,"sessions",c+".jsonl"),User("我希望用中文。"));
        Put(Path.Combine(home,"sessions",Guid.NewGuid()+".jsonl"),"{\"type\":\"session_meta\",\"payload\":{\"source\":{\"subagent\":{}}}}\n"+User("private bot marker"));
        Put(Path.Combine(home,"sessions",Guid.NewGuid()+".jsonl"),"malformed\n");
        Put(Path.Combine(home,"history.jsonl"),JsonSerializer.Serialize(new{session_id=cli,text="one sided CLI"}));
        using(var db=new Database(Path.Combine(home,"state_5.sqlite"),true)){
            db.All("CREATE TABLE threads (id TEXT, name TEXT, title TEXT, cwd TEXT,archived INT, updated_at INT, source TEXT, creator_account_id TEXT, creator_user_id TEXT)");
            db.All($"INSERT INTO threads VALUES ('{a}','图稿 A','','X01',0,1781211000,'vscode','TEST-A','creator-1'),('{b}','图稿 B','','X02',1,1731221000,'vscode','TEST-B','creator-2')");
        }
        var local=ChatCatalog.Local(src,p,default);
        void Verify(ChatCatalog data,string test){
            Check(data.Raw==5&&data.Background==1&&data.Rows.Count(x=>x.Readable)==2,test+" readable, background and raw separated");
            Check(data.Rows.Count==5&&data.Rows.Count(x=>x.Inputs>0&&x.Answers==0)==2,test+" CLI and user-only explicitly marked");
            Check(data.Rows.Count(x=>x.Incomplete)==1&&data.Warnings>=1,test+" unreadable log marked");
            Check(data.Filter("YELLOW","X02",null,null,1,null).Single().Id==b,test+" compressed archive, project and full text");
            Check(data.Filter("violet",null,new DateTime(2026,1,1),new DateTime(2026,12,31),2,null).Single().Id==a,test+" inclusive date and active chat");
            Check(data.Filter("",null,null,null,0,ChatCatalog.AccountId("TEST-A","creator-1")).Single().Id==a&&data.Rows.Single(x=>x.Id==b).Account!=data.Rows.Single(x=>x.Id==a).Account,test+" creator account grouping");
            Check(data.Filter("",null,null,null,0,"").Count()==3,test+" unsupported attribution remains unknown");
            Check(data.Rows.All(x=>!x.Body.Contains("abcdefg1234567")&&!x.Body.Contains("private bot marker")&&!x.Body.Contains("TEST-A")),test+" private markers and background text not displayed");
        }
        Verify(local,"local");
        Check(!Directory.Exists(Path.Combine(home,Portable.Dir))&&!File.Exists(Path.Combine(home,ChatCatalog.Index)),"browsing creates no plaintext mirror");
        var s=(await new Backup(v,src).Create([],p,default)).Version;
        var hist=await ChatCatalog.History(v,s,p,default);Verify(hist,"archive");
        var selected=hist.Rows.Single(x=>x.Id==b);
        string one=ChatCatalog.Export([selected],root,src,v,default);
        Check(Directory.GetFiles(one).Length==1&&File.ReadAllText(Directory.GetFiles(one)[0]).Contains("yellow"),"extract exactly one archived conversation");
        string many=ChatCatalog.Export(hist.Rows,root,src,v,default);
        Check(Directory.GetFiles(many).Length==5,"batch export");
        await Refuse(()=>Task.FromResult(ChatCatalog.Export([selected],home,src,v,default)),"no export into active Codex folder");
        await Refuse(()=>Task.FromResult(ChatCatalog.Export([selected],root,src,v,new CancellationToken(true))),"cancel export safely");
        using var work=new WorkFolder();
        var book=await MemoryBook.Read(v,work.Root,s,default);
        var items=book.Items();
        var habit=items.Single(x=>x.Original.Text.StartsWith("我喜欢使用"));
        var correction=items.Single(x=>x.Original.Category==8);
        Check(habit.Threads.Length==2,"same preference merged with both sources");
        Check(items.Any(x=>MemoryBook.Conflict(x,habit)),"conflicting wording flagged");
        Check(correction.Threads.Single()==a&&book.Pages["纠错记录"].Contains("修改后"),"correction links to original and keeps before/after");
        var changes=new Dictionary<string,Decision>{
            [habit.Id]=new("喜欢简单清晰的界面","",true,false,DateTimeOffset.Now),
            [correction.Id]=new("海报主标题用秋天","活动设计",false,false,DateTimeOffset.Now),
            [items.Single(x=>x.Text.StartsWith("以后不要")).Id]=new("无需再提", "",false,true,DateTimeOffset.Now)
        };
        var saved=await new Backup(v,src).Create([],p,default,true,revisions:[],choices:changes,expectedVersion:s.Id);
        var edited=await MemoryBook.Read(v,work.Root,saved.Version,default);
        Check(edited.Pages["新账号交接说明"].Contains("★ 长期偏好")&&edited.Pages["新账号交接说明"].Contains("仅限 活动设计"),"scope and importance applied");
        Check(edited.Brief().Contains("喜欢简单")&&!edited.Brief().Contains("活动设计"),"brief excludes project-only preferences");
        Check(!edited.Pages.Values.Any(x=>x.Contains("以后不要使用")||x.Contains("修改后  秋天")),"ignored observation and superseded correction removed from generated pages");
        Check(MemoryBook.PrivacyCount("example@example.org\n"+home)==2,"handoff privacy review");
        var sameAgain=await new Backup(v,src).Create([],p,default,true);
        Check(sameAgain.Unchanged,"unchanged review refresh reuses version");
        var next=(await new Backup(v,src).Create([],p,default)).Version;
        var updated=await MemoryBook.Read(v,work.Root,next,default);
        Check(updated.Decisions.Count==3&&updated.Items().Count(x=>x.Hidden)==1&&!updated.Pages.Values.Any(x=>x.Contains("以后不要使用")),"manual decisions survive next full backup");
        var original=await MemoryBook.Read(v,work.Root,s,default);
        Check(original.Decisions.Count==0&&original.Pages.Values.Any(x=>x.Contains("以后不要使用")),"prior account handoff remains intact");
        await Refuse(()=>ChatCatalog.History(v,saved.Version,p,default),"memory-only version cannot masquerade as a chat archive");
    }
}
