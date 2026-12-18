using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CodexVault;

public sealed record ChatEntry(string Id,string Title,string Project,DateTime Date,bool Archived,string Account,int Inputs,int Answers,bool Incomplete)
{
    public bool SourcesDiffer {get;init;}
    [JsonIgnore] public string Body {get;set;}="";
    [JsonIgnore] public bool Readable=>Inputs>0&&Answers>0;
    [JsonIgnore] public string Status=>Incomplete?L.T("解析不完整","Partial"):
        SourcesDiffer?L.T("来源有差异","Sources differ"):Inputs>0&&Answers==0?L.T("仅有输入","Input only"):Answers>0&&Inputs==0?L.T("仅有回复","Replies only"):
        !Readable?L.T("无可读文字","No readable text"):Archived?L.T("已归档","Archived"):L.T("对话","Chat");
    [JsonIgnore] public string Owner=>Account.Length==0?L.T("待确认","Unconfirmed"):L.T("账号 ","Account ")+Account;
    [JsonIgnore] public string Label{
        get{
            if(Project=="CLI"&&Title=="命令行输入")return L.T("命令行输入","CLI input");
            if(Title is not ("" or "对话"))return Title;
            using var lines=new StringReader(Body);
            while(lines.ReadLine() is string line){
                if(line is not ("── 我 ──" or "── Codex ──"))continue;
                string name=Portable.Name(lines.ReadLine()??"");
                if(name.Length>0)return name;
            }
            return L.T("未命名对话","Untitled chat")+" · "+Id[..8];
        }
    }
    public bool Contains(string word)=>Title.Contains(word,StringComparison.OrdinalIgnoreCase)||Project.Contains(word,StringComparison.OrdinalIgnoreCase)||
        Body.Contains(word,StringComparison.OrdinalIgnoreCase)||Id.Contains(word,StringComparison.OrdinalIgnoreCase);
}

public sealed class ChatCatalog
{
    public const string Index="聊天目录.json";
    public int Raw {get;set;}
    public int Background {get;set;}
    public int Warnings {get;set;}
    public List<ChatEntry> Rows {get;set;}=[];
    public static string AccountId(string account,string user){
        static string Safe(string id)=>string.IsNullOrWhiteSpace(id)||id.Trim().ToLowerInvariant() is "null" or "0" or "unknown"?"":id.Trim();
        account=Safe(account);user=Safe(user);
        return account==""&&user==""?"":VerificationReport.Hash("account:"+account+"\nuser:"+user)[..10];
    }
    public static ChatCatalog Local(Sources src,IProgress<Step> report,CancellationToken ct){
        Format.NoLinks(src.Home);
        var inventory=Inventory.Scan(src,new Settings{Rules=false,Images=false});
        var info=new ArchiveInfo();
        if(!Directory.Exists(src.Home))return new();
        var data=Portable.Create(src.Home,info,inventory.Sessions,report,ct,true);
        data.Warnings+=inventory.Issues.Count;
        return data;
    }
    public static async Task<ChatCatalog> History(Vault vault,Snapshot snapshot,IProgress<Step> progress,CancellationToken ct){
        if(snapshot.Tags.Contains(Backup.MindTag))throw new InvalidDataException("Memory-only version");
        using var guard=vault.Lock();using var temp=new WorkFolder();
        progress.Report(new(L.T("读取所选版本","Reading selected version"),snapshot.Label));
        async Task<T> Read<T>(string file){
            string text=await vault.Run(temp.Root,["dump",snapshot.Id,"/Bundle/"+file],ct);
            return JsonSerializer.Deserialize<T>(text,Backup.JsonOptions)??throw new InvalidDataException();
        }
        var result=new ChatCatalog();
        bool modern=snapshot.Tags.Contains("chat-index-v2");
        if(modern)result=await Read<ChatCatalog>(Index);
        else{
            var info=await Read<ArchiveInfo>(Backup.ArchiveFile);
            result.Raw=info.Records;result.Background=info.Background;result.Warnings=info.ParseErrors;
        }
        if(result.Rows.Count>snapshot.Files||result.Rows.Any(row=>!Guid.TryParse(row.Id,out _)||row.Title==null||row.Project==null||
            row.Account==null||!Regex.IsMatch(row.Account,@"\A(?:[A-F0-9]{10})?\z")))throw new InvalidDataException();
        var expected=result.Rows.ToDictionary(x=>x.Id,StringComparer.OrdinalIgnoreCase);
        var loaded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(snapshot.Count("txt-")==0&&result.Rows.Count==0&&modern)return result;
        await vault.Run(temp.Root,["dump","--archive","tar",snapshot.Id+":/Bundle/"+Portable.Dir,"/"],ct,
            streamOutput:stream=>{
                using var tar=new TarReader(stream,leaveOpen:true);long total=0;
                while(tar.GetNextEntry() is TarEntry item){
                    ct.ThrowIfCancellationRequested();
                    string path=item.Name.Replace('\\','/').TrimStart('.','/');
                    if(!path.StartsWith("聊天记录/",StringComparison.Ordinal)||!path.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)||
                        item.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))continue;
                    if(item.DataStream==null||item.Length>snapshot.Bytes-total||item.Length>(256L<<20))throw new InvalidDataException();
                    total+=item.Length;
                    var match=Regex.Match(path,@"([0-9a-fA-F-]{36})\.txt$");
                    if(!Guid.TryParse(match.Groups[1].Value,out var guid)){result.Warnings++;continue;}
                    string id=guid.ToString();
                    if(!loaded.Add(id))throw new InvalidDataException();
                    using var input=new StreamReader(item.DataStream,Encoding.UTF8,true,32768,true);
                    string text=Portable.Clean(input.ReadToEnd());
                    if(!expected.TryGetValue(id,out var row)){
                        if(modern)throw new InvalidDataException();
                        string[] lines=text.Split('\n',4);
                        bool cli=path.Contains("命令行输入 ");
                        var metadata=lines.ElementAtOrDefault(1)?.Trim().Split(" · ")??[];
                        DateTime.TryParse(metadata.LastOrDefault(),out var date);
                        int count=cli?1:Regex.Matches(text,"── 我 ──").Count;
                        row=new(id,cli?"命令行输入":lines[0].Trim(),cli?"CLI":metadata.FirstOrDefault()??"",date,metadata.Contains("已归档"),"",count,
                            Regex.Matches(text,"── Codex ──").Count,false);
                        result.Rows.Add(row);
                    }
                    row.Body=text;
                }
            });
        if(result.Rows.Any(r=>!loaded.Contains(r.Id)))throw new InvalidDataException(L.T("备份中的聊天目录与文字不符。","Chat directory and files differ."));
        return result;
    }
    public IEnumerable<ChatEntry> Filter(string term,string? project,DateTime? since,DateTime? until,int archived,string? account)=>
        Rows.Where(x=>(project==null||project==x.Project)&&(account==null||account==x.Account)&&
            (archived==0||archived==1&&x.Archived||archived==2&&!x.Archived||archived==3&&x.Inputs>0&&x.Answers==0||archived==4&&(x.Incomplete||x.Inputs+x.Answers==0)||archived==5&&x.SourcesDiffer)&&
            (!since.HasValue||x.Date.Date>=since.Value.Date)&&(!until.HasValue||x.Date!=default&&x.Date.Date<=until.Value.Date)&&
            (term.Length==0||x.Contains(term))).OrderByDescending(x=>x.Date);
    public static string Export(IEnumerable<ChatEntry> selection,string parent,Sources src,Vault vault,CancellationToken ct){
        var rows=selection.DistinctBy(x=>x.Id).ToList();
        if(rows.Count==0||!Settings.LocalPath(parent)||!Directory.Exists(parent)||Format.Within(parent,src.Home)||Format.Within(parent,src.Agents)||Format.Within(parent,vault.Root))
            throw new IOException(L.T("请选择备份库和 Codex 目录之外的私有文件夹。","Choose a private folder outside Codex and backup folders."));
        Format.NoLinks(parent);
        string token=Guid.NewGuid().ToString("N");
        string stage=Path.Combine(parent,".CodexChats-"+token),target=Path.Combine(parent,"Codex-聊天-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+token[..6]);
        Directory.CreateDirectory(stage);
        try{
            foreach(var row in rows){
                ct.ThrowIfCancellationRequested();
                var id=Guid.Parse(row.Id);
                string filename=$"{row.Date:yyyyMMdd}  {Portable.Name(row.Title)}  {id}.txt";
                string path=Path.Combine(stage,filename);
                var bytes=new UTF8Encoding(false).GetBytes(Portable.Clean(row.Body));
                Format.AtomicWrite(path,bytes);
                if(!SHA256.HashData(bytes).SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))))throw new InvalidDataException();
            }
            ct.ThrowIfCancellationRequested();Directory.Move(stage,target);return target;
        }finally{if(Directory.Exists(stage)&&Format.Within(stage,parent))Directory.Delete(stage,true);}
    }
}
