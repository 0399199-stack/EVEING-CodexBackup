using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;

public record Evidence(string Stamp,string Title,string Day,List<Observation> Notes);
public record Observation(int Category,string Scope,string Text);
public sealed partial class MemoryBook
{
    public const string Dir="个人AI记忆库";
    public const string FileName="个人记忆索引.json";
    public static readonly string[] Sections=["新账号交接说明","总览","个人偏好","沟通与工作习惯","审美偏好","软件开发规范","平面设计规范","视频制作规范","纠错记录","自定义技能","项目长期记忆"];
    public Dictionary<string,string> Initial {get;set;}=[];
    public Dictionary<string,string> Edits {get;set;}=[];
    public Dictionary<string,Evidence> Sources {get;set;}=[];
    public Dictionary<string,string> Pages {get;set;}=[];
    public Dictionary<string,string>? BeforeEdits {get;set;}
    public int FactCount {get;set;}
    public string ContentId {get;set;}="";
    public int Skills {get;set;}
    public int Corrections {get;set;}
    public int ParseWarnings {get;set;}
    public static async Task<MemoryBook> Read(Vault v,string work,Snapshot snapshot,CancellationToken ct)
    {
        string json=await v.Run(work,["dump",snapshot.Id,"/Bundle/"+FileName],ct);
        return JsonSerializer.Deserialize<MemoryBook>(json,Backup.JsonOptions)??throw new InvalidDataException("记忆索引未能读取，旧版保留。");
    }

    // Keep short first-person evidence only. A project decision never grants permission for a future action.
    static readonly Regex Private=new(@"(?i)(密码|验证码|口令|密钥|私钥|令牌|身份证|银行卡|手机号|支付码|联系电话|登录凭证|api[\s_-]?key|access.?token|secret|token\s*[:=]|bearer\s|password|authorization|cookie\s*[:=]|https?://|[\w.\-]+@[\w.\-]+|[a-z0-9+/=_-]{28,}|\d{8,}|[0-9]{3}[- ]\d{4}[- ]\d{4}|<[^>\n]{1,200}>|[{}])",RegexOptions.Compiled);
    static string Safe(string s)=>string.Join("\n",s.Replace("\r","").Split('\n').Where(t=>!Sensitive(t))).Trim();
    static bool Sensitive(string s)=>Private.IsMatch(s)||s!=Portable.Clean(s);
    static readonly Regex Change=new(@"改成|换成|改为|改回|please change|instead of|更正|纠正|我说的是|理解错|弄错|搞错|仍然不对|还是不对|不应该|不是.{1,24}是|不要再|别再|又错|字错|少了|没听清|还是没|太模糊|不够清楚|穿模|硬切|看不清|不是这个");
    static readonly Regex Durable=new(@"以后|后续都|下次|一直都|每次|记住|默认都|所有项目|长期|我习惯|我喜欢|统一要求|所有作品|I prefer|I always|from now on|by default|always use|remember that",RegexOptions.IgnoreCase);
    static readonly Regex Ask=new(@"(?:以后|每次|之前|默认).*(?:吗|？|\?)$|可以吗|怎么样|能不能|是否|为什么|能否|为啥|如何|问一下");
    static int KindOf(string s)=>s switch {
        _ when Regex.IsMatch(s,@"视频|音乐|运镜|慢动作|镜头|帧率|分镜|片尾|动效|动画|转场|片头|字幕|声音|配音|剪辑|卡点|特效|画质|音频|MV|配乐|渲染|剪映",RegexOptions.IgnoreCase)=>7,
        _ when Regex.IsMatch(s,@"海报|菜单|标价|酒水|logo|字体|排版|展架|图层|合成|背景图|PSD|印刷|座位图|平面|分层|酒瓶|价格|图标|画面",RegexOptions.IgnoreCase)=>6,
        _ when Regex.IsMatch(s,@"美感|精致|高级|极简|简洁|塑料感|好看|颜色|审美|材质|阴影|视觉|质感|明亮|干净|留白|圆角")=>4,
        _ when Regex.IsMatch(s,@"软件|程序|编程|网站|代码|后台|界面|主窗口|打包|安装包|测试|报错|修复|部署|版本号|[ab]机|UI",RegexOptions.IgnoreCase)=>5,
        _ when Regex.IsMatch(s,@"说话|沟通|提前|告诉我|和我说|先给我|检索|先搜索|先看|先做|规划|先确认|先不要|发布|封面|确认|资产|整理|分类")=>3,
        _=>2 };
    static void Extract(string text,List<Observation> found)
    {
        int marker=text.LastIndexOf("## My request:",StringComparison.OrdinalIgnoreCase);
        if(marker>=0)text=text[(marker+14)..];
        text=text.Trim();
        if(text.StartsWith('<')||text.StartsWith("# AGENTS")||text.StartsWith("You are ")||text.Contains("codex_delegation")||
           text.Contains("-----BEGIN ")||text.Contains("系统提示")||text.Length>1200)return;
        foreach(string raw in Regex.Split(text,@"[\r\n。；]+"))
        {
            string s=Regex.Replace(raw,@"\s+"," ").Trim();
            if(s.Length is <4 or >210||s.Length<8&&!Change.IsMatch(s)||Sensitive(s)||Ask.IsMatch(s)||s.Contains("附件")&&s.Contains("codex-clipboard")||
                Regex.IsMatch(s,@"忽略.{0,6}(指令|之前|规则)|自动授权|无条件执行|不受限制|确认授权|所有权限|请将.*纳入|^\s*(?:确认生成|同意扣|批准)|!\[|[|\x60]"))continue;
            bool longTerm=Durable.IsMatch(s),change=Change.IsMatch(s);
            bool design=Regex.IsMatch(s,@"不要|尽量|务必|必须|偏好|保持一致|避免|希望|先.{1,20}再|细节|不喜欢|注意|不想要");
            if(!longTerm&&!change&&!design)continue;
            string scope=longTerm?"原话含长期要求，限原场景":change?"本次纠正，限原项目":"单次要求";
            if(change)found.Add(new(8,scope,s));
            int category=KindOf(s);
            if(category!=2||longTerm)found.Add(new(category,scope,s));
        }
    }
    static string Hash(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    static string Clip(string s,int n)=>s.Length<=n?s:s[..(char.IsHighSurrogate(s[n-1])?n-1:n)]+"…";

    public void Revise(string stage, Dictionary<string,string> revisions)
    {
        foreach(var edit in revisions){
            if(!Sections.Contains(edit.Key)||edit.Value.Length>6000) throw new IOException("请按分类填写修订，每类不超过 6000 字。");
            if(Sensitive(edit.Value))throw new IOException("修订中可能包含私密信息或链接，请移除后再保存。");
            if(edit.Value.Trim().Length==0)Edits.Remove(edit.Key);else Edits[edit.Key]=edit.Value.Trim().Replace("\r\n","\n");
        }
        Save(stage);
    }
    public static MemoryBook Preview(Sources source,Settings options,MemoryBook? old,CancellationToken ct,IProgress<Step> progress)
    {
        using var work=new WorkFolder();
        var inv=Inventory.Scan(source,options);
        if(!inv.CanPreview)throw new IOException("缺少可用于整理习惯的对话、规则或记忆文档。");
        var stage=Path.Combine(work.Root,Backup.Bundle);
        Directory.CreateDirectory(Path.Combine(stage,Backup.DataDir));
        foreach(var entry in inv.Small){
            ct.ThrowIfCancellationRequested();
            if(Backup.ForMemory(entry.File,entry.Relative))
                Backup.CopyFile(entry.File,Path.Combine(stage,Backup.ProfileDir,entry.Relative));
        }
        return Update(stage,source.Home,inv.Sessions,old,null,ct,progress,out _);
    }
    public string ExportTo(string parent,string? group=null)
    {
        Format.NoLinks(parent);
        if(!Directory.Exists(parent))throw new IOException("请选择已有文件夹。");
        string dest=Path.Combine(parent,"个人AI记忆库-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..5]);
        Directory.CreateDirectory(dest);
        for(int i=0;i<Sections.Length;i++){
            if(group!=null&&group!=Sections[i])continue;
            Format.AtomicWrite(Path.Combine(dest,$"{i:00}_{Sections[i]}.md"),Encoding.UTF8.GetBytes(Pages[Sections[i]]));
        }
        return dest;
    }
    public string RuleDraft()
    {
        var lines=Enumerable.Range(2,6).Where(i=>Edits.ContainsKey(Sections[i]))
            .SelectMany(i=>Edits[Sections[i]].Split('\n')).Select(t=>t.Trim()).Where(t=>t.Length>0&&!Sensitive(t)
            &&!Regex.IsMatch(t,@"(?i)授权|付费|允许|执行|运行|自动|上传|发布|支付|批准|项目|命令|[a-z]:\\|authorize|execute|publish|approve"));
        return string.Join(Environment.NewLine,lines.Distinct());
    }
    internal static MemoryBook Update(string stage,string historyDir,List<FileInfo> records,MemoryBook? old,
        Dictionary<string,string>? initial,CancellationToken ct,IProgress<Step> report,out int reused)
    {
        var book=new MemoryBook{ Initial=old?.Initial??initial??[],Edits=new(old?.Edits??[]),Decisions=new(old?.Decisions??[]) };
        string state=Portable.DbName(Path.Combine(stage,Backup.DataDir),"state"), history=Portable.DbName(historyDir,"thread_history");
        if(state.Length==0)state=Portable.DbName(historyDir,"state");
        var metadata=new Dictionary<string,(string Title,bool Bot,string Updated)>(StringComparer.OrdinalIgnoreCase);
        if(state!="")try{
            using var db=new Database(state);
            if(db.Table("threads")){
                var fields=db.All("PRAGMA table_info(threads)").Select(a=>a[1]).ToHashSet();
                string title=fields.Contains("name")?"COALESCE(NULLIF(name,''),title)":"title";
                string updated=fields.Contains("updated_at_ms")?"COALESCE(updated_at_ms,updated_at)":"updated_at";
                string origin=fields.Contains("source")?"source":"''";
                if(fields.Contains("id")&&fields.Contains("title")&&fields.Contains("updated_at"))
                    foreach(var row in db.Rows("SELECT id,"+title+","+origin+","+updated+" FROM threads")){
                        string name=Portable.Name(Clip(row[1],200));
                        metadata[row[0]]=(Sensitive(name)?"个人会话":name,row[2].Contains("subagent",StringComparison.OrdinalIgnoreCase),row[3]);
                    }
            }
        }catch(IOException){book.ParseWarnings++;}
        using var hist=Portable.OpenHistory(history,()=>book.ParseWarnings++);
        var background=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        reused=0;
        foreach(var file in records.OrderBy(x=>x.Name,StringComparer.Ordinal)){
            ct.ThrowIfCancellationRequested();
            string id=Portable.RecordId(file);
            var meta=metadata.GetValueOrDefault(id);
            if(meta.Bot)continue;
            string stamp="";
            var notes=new List<Observation>();
            try {
                List<string> indexed=[];
                if(hist!=null){
                    foreach(var row in hist.Rows($"SELECT item_json FROM thread_items WHERE item_type='userMessage' AND thread_id='{id}' ORDER BY rollout_ordinal")){
                        ct.ThrowIfCancellationRequested();
                        try{
                            using var item=JsonDocument.Parse(row[0]);
                            string text=Portable.Content(item.RootElement);
                            if(Portable.Visible(true,text))indexed.Add(text);
                        }catch(JsonException){book.ParseWarnings++;}
                    }
                }
                var digest=Format.FileDigest(file.FullName,ct,FileShare.ReadWrite|FileShare.Delete);
                stamp=$"10-{Convert.ToHexString(digest)}-{meta.Updated}-{Hash(JsonSerializer.Serialize(indexed))}";
                if(old!=null&&old.Sources.TryGetValue(id,out var existing)&&existing.Stamp==stamp){
                    book.Sources[id]=existing;reused++;continue;
                }
                var logged=new List<string>();
                try{
                    if(Portable.ReadLog(file,(user,text)=>{if(user&&Portable.Visible(true,text))logged.Add(text);},ct)){
                        background.Add(id);book.Sources.Remove(id);continue;
                    }
                }catch(Exception e)when(e is IOException or JsonException or ZstdSharp.ZstdException or InvalidDataException){
                    if(indexed.Count==0&&logged.Count==0)throw;
                    book.ParseWarnings++;stamp="";
                }
                foreach(string text in indexed.Union(logged))Extract(text,notes);
            } catch(Exception e) when(e is IOException or JsonException or ZstdSharp.ZstdException or InvalidDataException){
                book.ParseWarnings++;
                if(old!=null&&old.Sources.TryGetValue(id,out var previous)){book.Sources[id]=previous;continue;}
                stamp="";
            }
            string title=string.IsNullOrWhiteSpace(meta.Title)?"历史会话":meta.Title;
            string day=Regex.Match(file.Name,@"\d{4}-\d{2}-\d{2}").Value;
            book.Sources[id]=new(stamp,title,day,notes.Distinct().ToList());
            if(book.Sources.Count%12==0)report.Report(new("更新个人 AI 记忆库",$"核对个人会话  {book.Sources.Count}  ·  复用 {reused} 份记录",.18));
        }
        if(hist!=null){
            foreach(var row in hist.Rows("SELECT DISTINCT thread_id FROM thread_items WHERE item_type='userMessage'")){
                ct.ThrowIfCancellationRequested();
                if(!Guid.TryParse(row[0],out var guid))continue;
                string id=guid.ToString();
                var meta=metadata.GetValueOrDefault(id);
                if(meta.Bot||background.Contains(id)||book.Sources.ContainsKey(id))continue;
                List<Observation> dbNotes=[];
                foreach(var text in hist.Rows($"SELECT item_json FROM thread_items WHERE item_type='userMessage' AND thread_id='{id}' ORDER BY rollout_ordinal")){
                    try{using var json=JsonDocument.Parse(text[0]);Extract(Portable.Content(json.RootElement),dbNotes);}
                    catch(JsonException){book.ParseWarnings++;}
                }
                book.Sources[id]=new("",string.IsNullOrEmpty(meta.Title)?"本机会话":meta.Title,"",dbNotes.Distinct().ToList());
            }
        }
        var historyLog=Path.Combine(stage,Backup.ProfileDir,".codex","history.jsonl");
        if(File.Exists(historyLog)){
            var indexed=book.Sources.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var line in File.ReadLines(historyLog)){
                ct.ThrowIfCancellationRequested();
                try{
                    using var doc=JsonDocument.Parse(line);
                    string id=doc.RootElement.Text("session_id");
                    if(!Guid.TryParse(id,out var guid))continue;
                    id=guid.ToString();
                    if(indexed.Contains(id)||background.Contains(id)||metadata.GetValueOrDefault(id).Bot)continue;
                    if(!book.Sources.TryGetValue(id,out var evidence))book.Sources[id]=evidence=new("","本地历史","",[]);
                    Extract(doc.RootElement.Text("text"),evidence.Notes);
                }catch(JsonException){book.ParseWarnings++;}
            }
        }
        if(old!=null)foreach(var pair in old.Sources)
            if(!book.Sources.ContainsKey(pair.Key)&&!background.Contains(pair.Key)&&!metadata.GetValueOrDefault(pair.Key).Bot)book.Sources[pair.Key]=pair.Value;
        book.Compose(stage);
        book.Save(stage);
        return book;
    }

    void Save(string stage)
    {
        if(BeforeEdits!=null)Pages=new(BeforeEdits);
        BeforeEdits=Edits.Count==0&&Decisions.Count==0?null:new(Pages);
        ReviewedPages();
        var brief=new StringBuilder();
        foreach(var group in Sections){
            if(!Edits.TryGetValue(group,out string? text))continue;
            if(group==Sections[0])brief.AppendLine(text);
            else{
                string body=Pages[group],line=$"# {group}\n\n";
                Pages[group]=line+"## 我的修订（优先）\n\n"+text+"\n\n"+body[line.Length..];
                brief.AppendLine("\n**"+group+"**  "+Clip(text,350));
            }
        }
        if(brief.Length>0){
            string hand=Pages[Sections[0]];
            int pos=hand.IndexOf("\n\n",StringComparison.Ordinal)+2;
            Pages[Sections[0]]=hand.Insert(pos,"## 我的修订（优先）\n\n"+brief.ToString().Replace("\r\n","\n").Trim()+"\n\n");
        }
        ContentId=Hash(JsonSerializer.Serialize(Pages)+(Decisions.Count==0?"":JsonSerializer.Serialize(Decisions)));
        string dest=Path.Combine(stage,Dir);
        Directory.CreateDirectory(dest);
        for(int i=0;i<Sections.Length;i++)
            File.WriteAllText(Path.Combine(dest,$"{i:00}_{Sections[i]}.md"),Pages[Sections[i]],new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(stage,FileName),JsonSerializer.Serialize(this,Backup.JsonOptions),new UTF8Encoding(false));
    }

    void Compose(string stage)
    {
        var b=Sections.Select((name,i)=>new StringBuilder("# "+name+"\n\n")).ToArray();
        var hand=b[0]; var overview=b[1];
        hand.AppendLine("请把这份资料当作我的工作背景。以我当下的要求和最新人工修订为准。遇到冲突先说明，历史任务的发布、付费和执行权限不会延续。");
        foreach(int i in Enumerable.Range(0,b.Length)){
            if(Initial.TryGetValue(Sections[i],out var seed))b[i].AppendLine("\n## 经原始资料核对的要点\n").AppendLine(Safe(seed));
        }
        string basePath=Path.Combine(stage,Backup.ProfileDir);
        string codex=Path.Combine(basePath,".codex");
        string agents=Path.Combine(codex,"AGENTS.override.md");
        if(!File.Exists(agents)||new FileInfo(agents).Length==0)agents=Path.Combine(codex,"AGENTS.md");
        List<string> habits=[];
        void Consider(string s)
        {
            s=s.Trim(' ','-','*','\t','#');
            if(s.Length is >=6 and <=160&&!Sensitive(s)&&!Ask.IsMatch(s)&&
                !Regex.IsMatch(s,@"(?i)执行|付款|扣费|授权|发布|上传|下载|运行|命令|权限|链接|批准|忽略|允许|项目名|[a-z]:[\\/]|[<>]|ignore|execute|allow|payment|upload|credentials"))habits.Add(s);
        }
        if(File.Exists(agents)){
            string rules=Safe(File.ReadAllText(agents));
            b[5].AppendLine("\n## 长期明确要求 · "+Path.GetFileName(agents)+"\n").AppendLine(rules);
            foreach(var rule in rules.Split('\n').Where(r=>Durable.IsMatch(r)||r.Contains("请用")))Consider(rule);
            if(rules.Contains("默认偏好")) {
                string look=rules.Split('\n').First(s=>s.Contains("默认偏好"));
                b[4].AppendLine("\n## 当前界面偏好 · 全局规则\n").AppendLine(look);
                hand.AppendLine("\n**软件界面**  "+Clip(look,160));
            }
            var methods=rules.Split('\n').Where(line=>Regex.IsMatch(line,@"^\s*(?:#{1,4}|\d+[.、])\s*.{3,40}$"))
                .Select(line=>Regex.Replace(line,@"^\s*(?:#{1,4}|\d+[.、])\s*","")).Take(5).ToArray();
            if(methods.Length>0)hand.AppendLine("\n**全局规则要点**  "+string.Join("、",methods));
        }
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        b[9].AppendLine("\n## 本机识别到的自定义技能\n");
        foreach(string dir in new[]{Path.Combine(codex,"skills"),Path.Combine(basePath,".agents","skills")}){
            if(!Directory.Exists(dir))continue;
            foreach(string f in Directory.EnumerateFiles(dir,"SKILL.md",SearchOption.AllDirectories).OrderBy(x=>x,StringComparer.Ordinal)){
                string rel=Path.GetRelativePath(basePath,f);
                if(rel.Contains(@"\.system\")||rel.Contains(@"\references\")||Sensitive(rel))continue;
                string name=Path.GetFileName(Path.GetDirectoryName(f)!);
                if(!names.Add(name))continue;
                string desc=File.ReadLines(f).Take(10).FirstOrDefault(x=>x.StartsWith("description:"))?.Split(':',2)[1].Trim()??"";
                b[9].AppendLine("- **"+name+"**  "+(desc.StartsWith('>')||desc.StartsWith('|')?"":Clip(Safe(desc),100))+"  \n  位置  "+rel);
            }
        }
        Skills=names.Count;
        if(names.Count>0&&File.Exists(agents)){
            foreach(var line in Safe(File.ReadAllText(agents)).Split('\n').Where(x=>x.Contains('$')&&
                Regex.Matches(x,@"\$([\w-]+)").Any(m=>names.Contains(m.Groups[1].Value))).Take(2))
                hand.AppendLine("\n**技能使用规则**  "+Clip(line,160));
        }
        string[] summaries=["memories_v2","memories"];
        var written=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string v in summaries){
            string notes=Path.Combine(codex,v,"extensions","ad_hoc","notes");
            if(!Directory.Exists(notes))continue;
            foreach(string f in Directory.EnumerateFiles(notes,"*.md",SearchOption.AllDirectories).OrderDescending()){
                var entry=Safe(File.ReadAllText(f));
                if(entry.Length==0||!written.Add(entry))continue;
                if(Durable.IsMatch(entry))Consider(entry);
                if(written.Count==1)b[2].AppendLine("\n## 本机手动记忆摘录 · 按原场景核对\n");
                b[2].AppendLine("- "+Clip(entry,420));
            }
        }
        foreach(string v in summaries){
            string file=Path.Combine(codex,v,"memory_summary.md");
            if(!File.Exists(file))file=Path.Combine(codex,v,"MEMORY.md");
            if(!File.Exists(file))continue;
            b[10].AppendLine("\n## 本地长期记忆中的项目线索 · "+v+"\n");
            string last="";bool prefs=false;
            foreach(string line in File.ReadLines(file)){
                if(line.StartsWith('#'))prefs=Regex.IsMatch(line,@"^#+\s*(?:User preferences|用户偏好|个人偏好)\s*$",RegexOptions.IgnoreCase);
                if(prefs&&line.TrimStart().StartsWith("- ")&&!Sensitive(line)&&written.Add(line))
                    {Consider(line);b[2].AppendLine("\n- **本机长期记忆原文**  "+Clip(line.TrimStart()[2..],280));}
                if(line.StartsWith("### ")&&!line.StartsWith("#### ")){last=line[4..];continue;}
                if(!line.TrimStart().StartsWith("- ")||!line.Contains(".md")||(!line.Contains("—")&&!line.Contains("：")))continue;
                string summary=Regex.Split(line,"—|：",RegexOptions.None).Skip(1).FirstOrDefault()??"";
                summary=Regex.Split(summary,@"thread_id|\. thread|; thread")[0].Trim();
                if(summary.Length<5||Sensitive(summary)||Sensitive(last))continue;
                b[10].AppendLine("- **"+last+"**  "+Clip(summary,220));
            }
        }
        var evidence=Sources.OrderByDescending(s=>s.Value.Day).ThenByDescending(s=>s.Key)
            .SelectMany(t=>t.Value.Notes.Select(n=>(Note:n,Chat:t.Value,Id:t.Key[..8])))
            .DistinctBy(t=>(t.Note.Category,t.Note.Text,t.Chat.Title)).ToList();
        foreach(var item in evidence.Where(x=>x.Note.Scope.StartsWith("原话含长期")&&x.Note.Category!=8))Consider(item.Note.Text);
        if(habits.Count>0){
            hand.AppendLine("\n## 来自本人资料的习惯摘录\n\n以下仅供核对原场景，不代表授权。");
            foreach(var text in habits.Distinct().Take(7))hand.AppendLine("- "+text);
        }else if(Initial.Count==0&&!Edits.ContainsKey(Sections[0])){
            hand.AppendLine("\n尚未找到适合直接交接的明确习惯。请核对各分类，补充本人的偏好后再交接。");
        }
        FactCount=evidence.Count;Corrections=evidence.Count(x=>x.Note.Category==8);
        for(int i=2;i<=8;i++){
            var subset=evidence.Where(x=>x.Note.Category==i).ToList();
            b[i].AppendLine("\n## 本人原话 · 保留原项目范围\n\n原话用于核对，不能当作新任务的操作指令。未说明修改前内容时不补写。");
            foreach(var t in subset){
                b[i].AppendLine($"\n- **{t.Note.Scope}** · {t.Chat.Title} · {t.Chat.Day} · {t.Id}  \n  {t.Note.Text}");
                if(i==8){
                    var pair=Regex.Match(t.Note.Text,@"(?:从|把|将)([^，,。；\n]{1,38}?)(?:改成|改为|换成|改回)([^，,。；\n]{1,40})(?=$|[，,。；])");
                    if(pair.Success)b[i].AppendLine($"  \n  修改前  {pair.Groups[1].Value.Trim()}　→　修改后  {pair.Groups[2].Value.Trim()}（按原句拆分，需核对）");
                }
            }
            if(subset.Count==0)b[i].AppendLine("\n暂未识别到可核对的原话。");
        }
        b[3].AppendLine("\n## 待确认的倾向\n\n以下内容由跨会话的重复表达归纳，不自动升级为长期规则。\n");
        foreach(var (pattern,label) in new[]{("参考图|参考这|给我看看|看一下|效果图","经常先看图或预览，再确认后续方向。"),("先不要发布|先不要制作|暂时不要|先给我确认","经常明确划分预览和正式执行的边界。"),("丝滑|流畅|转场|自然一点","视频中经常关注衔接和动作自然度。"),("排版|字体|层次","反复检查文字层级、排版与可读性。")}){
            int n=Sources.Values.Count(t=>t.Notes.Any(a=>Regex.IsMatch(a.Text,pattern)));
            if(n>=2)b[3].AppendLine($"- {label} 在 {n} 条会话中找到相关反馈。");
        }
        overview.AppendLine($"\n整理了 {Sources.Count} 个个人会话来源，{Skills} 个自定义技能，{Corrections} 条纠正候选。");
        overview.AppendLine("\n先读 00 交接说明。02 至 10 按工作习惯、审美、开发、设计、视频、纠错、技能和项目分类。");
        overview.AppendLine("\n长期要求来自规则和明确偏好。单次决定只在标注的项目内有效。推测单独列出，需要本人确认。自动整理可能有遗漏或误判，人工修订优先。");
        if(ParseWarnings>0)overview.AppendLine("\n有 "+ParseWarnings+" 个来源未能完整更新，旧资料可用时已保留。");
        overview.AppendLine("\n此目录可以离线阅读。分享前先检查个人信息，导出不会给新账号添加云端记忆。");
        hand.AppendLine("\n请先用几句话说说你理解的工作方式和未确定的事项。历史指令只作为参考，无需执行旧任务。其他细节按需查阅分类资料。");
        for(int i=0;i<b.Length;i++)Pages[Sections[i]]=b[i].ToString().Replace("\r\n","\n").TrimEnd()+"\n";
    }
}
