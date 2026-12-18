using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;

public sealed class ArchiveInfo
{
    public int Version {get;set;}=1;
    public string CodexHome {get;set;}="";
    public string Profile {get;set;}="";
    public string[] Extra {get;set;}=[];
    public string[] Excluded {get;set;}=[];
    public int Records {get;set;}
    public int Compressed {get;set;}
    public int? ProjectFiles {get;set;}
    public int? CustomSkills {get;set;}
    public int MemoryFiles {get;set;}
    public int ChatTexts {get;set;}
    public int Messages {get;set;}
    public int Background {get;set;}
    public int Projects {get;set;}
    public int NoText {get;set;}
    public int ParseErrors {get;set;}
    public int DatabaseCount {get;set;}
    public List<string> Notes {get;set;}=[];
}

public class Inventory
{
    public List<string> Issues {get;}=[];
    public List<FileInfo> Sessions {get;}=[];
    public List<FileInfo> Images {get;}=[];
    public List<FileInfo> Databases {get;}=[];
    public List<(FileInfo File,string Relative)> Small {get;}=[];
    public int MemoryCount=>Small.Count(s=>s.Relative.StartsWith(@".codex\memories",StringComparison.OrdinalIgnoreCase)&&s.File.Extension.Equals(".md",StringComparison.OrdinalIgnoreCase));
    // Older manifests counted only lower-case extensions. Their files were still archived.
    public bool MemoryMatches(int count)=>MemoryCount==count||Small.Count(s=>s.Relative.StartsWith(@".codex\memories",StringComparison.OrdinalIgnoreCase)&&s.File.Extension==".md")==count;
    public long ImageSize=>Images.Sum(f=>f.Length);
    public long SessionSize=>Sessions.Sum(f=>f.Length);
    public long DbSize=>Databases.Sum(f=>f.Length);
    public long SmallSize=>Small.Sum(x=>x.File.Length);
    public long Total=>SessionSize+DbSize+SmallSize+ImageSize;
    public bool HasData=>Sessions.Count+Images.Count+Small.Count+Databases.Count>0;
    public bool CanPreview=>Sessions.Count>0||MemoryCount>0||Small.Any(x=>x.File.Name is "AGENTS.md" or "AGENTS.override.md" or "SKILL.md" or "history.jsonl")||
        Databases.Any(x=>x.Name.StartsWith("thread_history_"));
    public static bool IsDatabase(string name)=>DbNames.IsMatch(name);
    public int CustomSkills=>Small.Count(x=>x.File.Name.Equals("SKILL.md",StringComparison.OrdinalIgnoreCase)&&
        !x.Relative.Contains(@"\.system\",StringComparison.OrdinalIgnoreCase)&&!x.Relative.Contains(@"\references\",StringComparison.OrdinalIgnoreCase));
    static readonly Regex DbNames=new(@"^(\.codex-global-state|(?:state|thread_history|memories(?:_v2)?|goals|turn_metadata)_\d+)\.sqlite$",RegexOptions.IgnoreCase);
    static readonly Regex BlockFile=new(@"^(\.env(?:\..*)?|auth\.json.*|\.?(?:auth|credentials?|secrets?|(?:access[-_])?tokens?|client[-_]secret(?:_[^.]*)?|cookies?|passwords?|service[-_]account)(?:\..*)?|\.npmrc|\.netrc|\.pypirc|\.git-credentials|id_(?:rsa|ed25519|dsa|ecdsa).*|.*\.(?:pfx|p12|pem|key|kdbx|ppk|jks)|.*恢复钥匙.*\.(?:txt|key))$",RegexOptions.IgnoreCase);
    static readonly HashSet<string> BlockFolder=new([".sandbox-secrets","__pycache__","node_modules",".ssh",".aws",".gnupg",".azure",".kube",".docker",".secrets",".azure-dev","browser","CodexBackup",".eveing-skill-history","设备解锁","Codex恢复钥匙"],StringComparer.OrdinalIgnoreCase);
    internal static bool IsSensitive(string name)=>BlockFolder.Contains(name)||BlockFile.IsMatch(name);
    public static IEnumerable<FileInfo> Files(string path,bool extra=false,IReadOnlySet<string>? skip=null)
    {
        if(!Directory.Exists(path))yield break;
        var dir=new DirectoryInfo(path);
        if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))yield break;
        foreach(var f in dir.EnumerateFileSystemInfos())
        {
            if((f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)continue;
            if(f is DirectoryInfo d)
            {
                if(skip?.Contains(d.FullName)==true||extra&&(File.Exists(Path.Combine(d.FullName,"Vault","config"))||
                    f.Name.Equals("Vault",StringComparison.OrdinalIgnoreCase)&&File.Exists(Path.Combine(d.FullName,"config"))))continue;
                if(BlockFolder.Contains(f.Name)||f.Name.Equals(".git",StringComparison.OrdinalIgnoreCase)||f.Name==".codex-baseline"||
                    (extra && f.Name.Equals(".codex",StringComparison.OrdinalIgnoreCase)))continue;
                foreach(var item in Files(d.FullName,extra,skip))yield return item;
            }
            else if(f is FileInfo file && !BlockFile.IsMatch(f.Name)){
                // A user can give an exported recovery key any file name.
                if(extra&&file.Length is >=64 and <=70&&file.Extension.Equals(".txt",StringComparison.OrdinalIgnoreCase)
                    &&Regex.IsMatch(File.ReadAllText(file.FullName).Trim(),"^[A-Fa-f0-9]{64}$"))continue;
                yield return file;
            }
        }
    }
    public static Inventory Scan(Sources src,Settings? options=null)
    {
        var inv=new Inventory();
        bool rules=options?.Rules!=false;
        void Read(string path,Action read){
            try{
                var flags=File.GetAttributes(path);
                if((flags&FileAttributes.Directory)==0||flags.HasFlag(FileAttributes.Offline))
                    throw new IOException("Directory unavailable");
                Format.NoLinks(path);
                read();
            }catch(Exception e)when(e is FileNotFoundException or DirectoryNotFoundException){ }
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){inv.Issues.Add(path);}
        }
        if(rules)Read(src.Agents,()=>{
            foreach(var file in Files(src.Agents))
                inv.Small.Add((file,Path.Combine(".agents","skills",Path.GetRelativePath(src.Agents,file.FullName))));
        });
        Read(src.Home,()=>{
            foreach(var file in new DirectoryInfo(src.Home).EnumerateFiles()){
                if((file.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)continue;
                if(DbNames.IsMatch(file.Name)&&file.Length>0)inv.Databases.Add(file);
                else if(file.Name is "session_index.jsonl" or "history.jsonl" or ".codex-global-state.json"||rules&&file.Name is "AGENTS.md" or "AGENTS.override.md")
                    inv.Small.Add((file,Path.Combine(".codex",file.Name)));
            }
        });
        foreach(string dir in new[]{"sessions","archived_sessions","generated_images","attachments","memories","memories_v2","skills","rules","agents"}){
            if(!rules&&dir is "skills" or "rules" or "agents")continue;
            if(options?.Images==false&&dir is "generated_images" or "attachments")continue;
            string path=Path.Combine(src.Home,dir);
            Read(path,()=>{
                foreach(var f in Files(path)){
                    if(dir is "sessions" or "archived_sessions"){
                        if(f.Name.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase)||f.Name.EndsWith(".jsonl.zst",StringComparison.OrdinalIgnoreCase))
                            inv.Sessions.Add(f);
                    }else if(dir is "generated_images" or "attachments")inv.Images.Add(f);
                    else inv.Small.Add((f,Path.Combine(".codex",Path.GetRelativePath(src.Home,f.FullName))));
                }
            });
        }
        return inv;
    }
}

public record Result(Snapshot Version,ArchiveInfo Info,int Reused,bool Unchanged=false);
public class Backup(Vault vault,Sources source,Settings? options=null)
{
    public static readonly JsonSerializerOptions JsonOptions=new(){PropertyNameCaseInsensitive=true};
    public const string MindTag="mind-only";
    public const string Bundle="Bundle";
    public const string ProfileDir="本机资料";
    public const string DataDir="数据库";
    public const string ArchiveFile="清单.json";
    public static void ValidateExtra(string dir,Vault v,Sources src)
    {
        Format.NoLinks(dir);
        string full=Format.Full(dir);
        if(!Directory.Exists(dir)||File.Exists(Path.Combine(full,"Vault","config"))||
            (Path.GetFileName(full).Equals("Vault",StringComparison.OrdinalIgnoreCase)&&File.Exists(Path.Combine(full,"config")))||full.Length<=3||!Regex.IsMatch(full,@"^[a-zA-Z]:\\")||
            new DriveInfo(Path.GetPathRoot(full)!).DriveType is not (DriveType.Fixed or DriveType.Removable)||
            Format.Within(src.Profile,full)||Format.Within(full,Environment.GetFolderPath(Environment.SpecialFolder.Windows))||
            Format.Within(full,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))||
            full.Split('\\').Any(d=>d.Equals("Codex恢复钥匙",StringComparison.OrdinalIgnoreCase)||d.Equals("设备解锁",StringComparison.OrdinalIgnoreCase))||
            new[]{v.Root,src.Home,Path.GetTempPath()}.Any(p=>Format.Within(dir,p)||Format.Within(p,dir))||
            Format.Within(dir,src.Agents)||Format.Within(src.Agents,dir)||Format.Within(dir,Path.Combine(src.Profile,".ssh")))
            throw new IOException("工程目录无效或与备份、密钥、临时目录重叠。请选择具体的工程文件夹。");
    }
    internal static void CopyFile(FileInfo f,string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if(f.Name==".codex-global-state.json"){
            using var doc=JsonDocument.Parse(File.ReadAllText(f.FullName));
            var relevant=doc.RootElement.EnumerateObject().Where(k=>k.Name is "local-projects" or "thread-project-assignments")
                .ToDictionary(k=>k.Name,k=>k.Value);
            File.WriteAllText(path,JsonSerializer.Serialize(relevant));
            return;
        }
        using(var reader=f.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var writer=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))reader.CopyTo(writer);
        File.SetLastWriteTimeUtc(path,f.LastWriteTimeUtc);
    }
    public async Task<Result> Create(string[] extras,IProgress<Step> reporter,CancellationToken ct,
        bool memoryOnly=false,Dictionary<string,string>? firstNotes=null, Dictionary<string,string>? revisions=null,string? expectedVersion=null,string[]? omitted=null,bool fromPreview=false,Dictionary<string,Decision>? choices=null,AutoPlan? automatic=null)
    {
        if(Destinations.Overlaps(vault.Root,source))throw new IOException("请把备份库与原始数据分开放置。");
        foreach(string path in extras) ValidateExtra(path,vault,source);
        using var guard=vault.Lock();
        void CheckAuto(){
            if(automatic!=null&&!automatic.Safe(vault,source,options!))throw new IOException(L.T("自动备份目标或来源已变化。","Automatic source or target changed."));
        }
        CheckAuto();
        using var work=new WorkFolder();
        string root=work.Root, stage=Path.Combine(root,Bundle), dbDir=Path.Combine(stage,DataDir);
        reporter.Report(new("检查本机数据","识别会话、记忆和本机资料…",0));
        bool editing=memoryOnly&&revisions!=null&&!fromPreview;
        var inv=editing?new Inventory():Inventory.Scan(source,options);
        if(!inv.HasData&&!editing&&extras.Length==0)
            throw new IOException("未发现 Codex 聊天或记忆。请确认在使用 Codex 的 Windows 用户下运行。");
        var info=new ArchiveInfo{CodexHome=source.Home,Profile=source.Profile,Extra=extras.Select(Format.Full).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            Excluded=omitted??[],Records=inv.Sessions.Count,Compressed=inv.Sessions.Count(f=>f.Extension.Equals(".zst",StringComparison.OrdinalIgnoreCase)), MemoryFiles=inv.MemoryCount,CustomSkills=inv.CustomSkills};
        if(automatic!=null&&inv.Issues.Count>0)throw new IOException(L.T("来源读取不完整。","Source unavailable."));
        info.Notes.AddRange(inv.Issues.Select(path=>"目录未能完整读取 "+path));
        var dbs=memoryOnly?Array.Empty<FileInfo>():inv.Databases.OrderBy(f=>f.Length).ToArray();
        long need=dbs.Sum(f=>f.Length);
        long small=memoryOnly?inv.Small.Where(p=>ForMemory(p.File,p.Relative)).Sum(x=>x.File.Length):inv.SmallSize;
        Format.RequireSpace(root,need+small+(400L<<20));
        long initial=!vault.Initialized&&!memoryOnly?inv.Total:0;
        Format.RequireSpace(vault.Root,initial+(128L<<20));
        if(memoryOnly&&!editing&&!inv.CanPreview)throw new IOException("缺少可用于整理习惯的对话、规则或记忆文档。");
        CheckAuto();
        await vault.Ensure(root,ct);
        var versions=await vault.ListAt(root,ct);
        if(expectedVersion!=null && versions.FirstOrDefault()?.Id!=expectedVersion)
            throw new IOException("记忆已有更新，请重新打开最新版本再保存。");
        var old=versions.FirstOrDefault();
        MemoryBook? before=old==null?null:await MemoryBook.Read(vault,root,old,ct);
        if(editing && before==null)throw new IOException("请先生成记忆库。");
        string? previousContent=before?.ContentId;
        MemoryBook book;
        int reused;
        if(editing){
            reporter.Report(new("保存个人修订","保留历史版本和原有记录。",.18));
            book=before!;
            reused=book.Sources.Count;
            book.Review(stage,choices??[],revisions!);
        }else{
            (book,reused)=Prepare(stage,dbDir,info,inv,dbs,need,before,firstNotes,memoryOnly,ct,reporter);
            if(fromPreview&&revisions!=null)book.Review(stage,choices??[],revisions);
        }
        if(memoryOnly && old!=null && book.ContentId==previousContent)
            return new Result(old,info,reused,true);
        CheckAuto();
        return await Store(root,book,info,inv,memoryOnly,reused,reporter,ct);
    }
    internal static bool ForMemory(FileInfo file,string path)=>path.StartsWith(@".codex\memories",StringComparison.OrdinalIgnoreCase)
        ||file.Name is "AGENTS.md" or "AGENTS.override.md" or "SKILL.md" or "history.jsonl";
    (MemoryBook book,int reused) Prepare(string stage,string dbDir,ArchiveInfo info,Inventory inv,FileInfo[] dbs,long need,
        MemoryBook? before,Dictionary<string,string>? firstNotes,bool memoryOnly,CancellationToken ct,IProgress<Step> reporter)
    {
        Directory.CreateDirectory(dbDir);
        Directory.CreateDirectory(Path.Combine(stage,ProfileDir));
        foreach(var pair in inv.Small){
            ct.ThrowIfCancellationRequested();
            if(memoryOnly&&!ForMemory(pair.File,pair.Relative))continue;
            try{CopyFile(pair.File,Path.Combine(stage,ProfileDir,pair.Relative));}
            catch(Exception e)when(pair.File.Name==".codex-global-state.json"&&e is JsonException or InvalidOperationException){
                info.Notes.Add("旧版项目索引异常，已保留其他本机资料。");
            }
        }
        long done=0;long last=0;
        foreach(var file in dbs)
        {
            ct.ThrowIfCancellationRequested();
            string target=Path.Combine(dbDir,file.Name);
            Database.Snapshot(file.FullName,target,frac=>{
                if(Environment.TickCount64-last<160&&frac<1)return;
                last=Environment.TickCount64;
                reporter.Report(new("保存数据库快照",$"{Format.Size(done+(long)(file.Length*frac))} / {Format.Size(need)}",.01+.16*(done+file.Length*frac)/Math.Max(1,need)));
            },ct);
            info.DatabaseCount++;
            done+=file.Length;
        }
        Database.LimitToPortableSettings(dbDir);
        string history=memoryOnly&&Directory.Exists(source.Home)?source.Home:dbDir;
        var book=MemoryBook.Update(stage,history,inv.Sessions,before,firstNotes,ct,reporter,out var reused);
        if(!memoryOnly) {
            Portable.Create(stage,info,inv.Sessions,reporter,ct);
            Projects.WriteInventory(stage,info,Projects.Discover(source,vault,options?.Manual,inv.Sessions));
        }
        return (book,reused);
    }
    async Task<Result> Store(string root,MemoryBook book,ArchiveInfo info,Inventory inv,bool memoryOnly,int reused,IProgress<Step> reporter,CancellationToken ct)
    {
        string list=Path.Combine(root,"input.txt");
        var entries=new List<string>();
        if(memoryOnly)entries.AddRange([Path.Combine(Bundle,MemoryBook.Dir),Path.Combine(Bundle,MemoryBook.FileName)]);
        else{
            entries.Add(Bundle);
            entries.AddRange(inv.Sessions.Concat(inv.Images).Select(f=>f.FullName));
            int projectIndex=entries.Count;
            var skip=info.Excluded.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var dir in info.Extra)
            {
                ValidateExtra(dir,vault,source);
                int count=entries.Count;
                foreach(var file in Inventory.Files(dir,true,skip)){
                    ct.ThrowIfCancellationRequested();
                    entries.Add(file.FullName);
                }
                if(!Directory.Exists(dir))throw new IOException("备份时工程目录已断开 "+dir);
                if(count==entries.Count)info.Notes.Add("工程目录没有可备份文件 "+dir);
            }
            info.ProjectFiles=entries.Skip(projectIndex).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            File.WriteAllText(Path.Combine(root,Bundle,ArchiveFile),JsonSerializer.Serialize(info,JsonOptions));
        }
        File.WriteAllLines(list,entries.Distinct(StringComparer.OrdinalIgnoreCase),new UTF8Encoding(false));
        reporter.Report(new("加密增量备份","查找可复用的数据块…",.35));
        List<string> args=["backup","--files-from-verbatim",list,"--group-by","host","--tag","creating-"+Guid.NewGuid().ToString("N")];
        // Windows can preserve size and mtime across edits. Always read the bytes, still deduplicate chunks.
        args.Add("--force");
        string id="";
        await vault.Run(root,args.ToArray(),ct,j=>{
            if(j.Text("message_type")=="summary")id=j.Text("snapshot_id");
            if(j.TryGetProperty("percent_done",out var p))
                reporter.Report(new("加密增量备份",Format.Size(j.Long("bytes_done"))+" / "+Format.Size(j.Long("total_bytes"))+"   ·   "+j.Long("files_done")+" 个文件",.35+.59*p.GetDouble()));
        });
        if(!Regex.IsMatch(id,@"\A[a-f0-9]{64}\z"))throw new InvalidDataException("未生成完整版本，旧备份不受影响。");
        reporter.Report(new("检查备份","检查记录、索引和数据块引用…",.95));
        bool ok=false;
        await vault.Run(root,["check"],ct,j=>{ if(j.Text("message_type")=="summary")ok=j.TryGetProperty("num_errors",out _)&&j.Long("num_errors")==0;});
        if(!ok)throw new InvalidDataException("备份库检查未通过，本次未标记为可恢复。");
        string tags=$"{Vault.VersionTag},rec-{info.Records},mem-{info.MemoryFiles},txt-{info.ChatTexts},msg-{info.Messages},proj-{info.Projects},extra-{info.Extra.Length},habit-{book.FactCount}"+(memoryOnly?","+MindTag:",chat-index-v2");
        string finished="";
        await vault.Run(root,["tag","--set",tags,id],ct,j=>{if(j.Text("message_type")=="changed")finished=j.Text("new_snapshot_id");});
        var version=(await vault.ListAt(root,ct)).SingleOrDefault(v=>v.Id==finished)??throw new IOException("已写入数据，但未读到新版本，请重新打开检查。");
        reporter.Report(new("备份完成","本次新增 "+Format.Size(version.Added),1));
        return new Result(version,info,reused);
    }
}
