using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;

public sealed class ProjectItem(string title,string path,string origin,bool available,string issue)
{
    public string Title {get;}=title;
    public string PathName {get;}=path;
    public string Origin {get;}=origin;
    public bool Available {get;}=available;
    public long? Estimated {get;set;}
    public bool ByParent {get;set;}
    public bool Included {get;set;}
    public bool CanSelect=>Available;
    public bool Covered=>Included;
    public string ActionName=>T("重新定位","Locate");
    public string Condition=>!Available?T(issue.Length>0?issue:"路径失效",issue switch{
        "磁盘未连接"=>"Drive offline","无读取权限"=>"Access denied","请选择子目录"=>"Choose subfolder",_=>"Unavailable"
    }):ByParent?(Included?T("上级已包含","Included by parent"):T("已从父目录中排除","Excluded from parent")):
        Included?(Estimated is long size?Format.Size(size):T("包含工程文件","Files included")):T("仅记路径","Path only");
}

public record ProjectPlan(string[] Roots,string[] Excluded)
{
    public static ProjectPlan From(IReadOnlyList<ProjectItem> rows)
    {
        var map=rows.ToDictionary(p=>p.PathName,StringComparer.OrdinalIgnoreCase);
        List<string> roots=[],skip=[];
        foreach(var row in rows){
            bool parent=false;
            for(var dir=Directory.GetParent(row.PathName);dir!=null;dir=dir.Parent)
                if(map.TryGetValue(dir.FullName,out var p)){
                    parent=p.Available&&p.Included; break;
                }
            row.ByParent=parent;
            if((row.Included&&row.Available)==parent)continue;
            if(parent)skip.Add(row.PathName);else roots.Add(row.PathName);
        }
        return new(roots.ToArray(),skip.ToArray());
    }
    public static void Select(IEnumerable<ProjectItem> rows,bool selected){
        foreach(var row in rows)if(row.Available)row.Included=selected;
    }
    public static void Tree(IEnumerable<ProjectItem> rows,string path,bool selected){
        Select(rows.Where(p=>Format.Within(p.PathName,path)),selected);
    }
    public bool Contains(string file) {
        int depth=Roots.Where(p=>Format.Within(file,p)).Select(p=>p.Length).DefaultIfEmpty(-1).Max();
        return depth>=0&&!Excluded.Any(p=>p.Length>depth&&Format.Within(file,p));
    }
    public (long Bytes,int Files) Estimate(Vault vault,Sources src,CancellationToken token,Dictionary<string,long>? sizes=null)
    {
        long size=0; int files=0;
        var skip=Excluded.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(string path in Roots){
            token.ThrowIfCancellationRequested();
            long start=size;
            try{
                Backup.ValidateExtra(path,vault,src);
                foreach(var file in Inventory.Files(path,true,skip)){
                    token.ThrowIfCancellationRequested();
                    size+=file.Length;files++;
                }
                if(!Directory.Exists(path))throw new DirectoryNotFoundException();
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){
                throw new IOException(T("请检查工程目录和读取权限","Check this project's location and read permissions")+"\n"+path,e);
            }
            if(sizes!=null)sizes[path]=size-start;
        }
        return (size,files);
    }
}

public static class Projects
{
    // Old Codex versions can store the only reference to a project in the session header.
    static string? HeaderFolder(FileInfo file)
    {
        using var source=file.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        using var decoded=file.Extension.Equals(".zst",StringComparison.OrdinalIgnoreCase)?new ZstdSharp.DecompressionStream(source):null;
        using var reader=new StreamReader(decoded??(Stream)source,Encoding.UTF8,true);
        char[] page=new char[32768];
        int length=0;
        while(length<page.Length&&reader.Read() is int c&&c>=0&&c!='\n')page[length++]=(char)c;
        if(length==0)return null;
        var json=new Utf8JsonReader(Encoding.UTF8.GetBytes(page,0,length),isFinalBlock:false,state:default);
        bool meta=false;
        while(json.Read()){
            if(json.TokenType!=JsonTokenType.PropertyName)continue;
            if(json.CurrentDepth==1&&json.ValueTextEquals("type"))meta=json.Read()&&json.TokenType==JsonTokenType.String&&json.ValueTextEquals("session_meta");
            else if(meta&&json.CurrentDepth==2&&json.ValueTextEquals("cwd")&&json.Read())return json.GetString();
        }
        return null;
    }
    public static List<ProjectItem> Discover(Sources src,Vault vault,IEnumerable<string>? manual=null,IEnumerable<FileInfo>? sessions=null)
    {
        var items=new Dictionary<string,ProjectItem>(StringComparer.OrdinalIgnoreCase);
        var projectRoots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var drives=DriveInfo.GetDrives().Where(d=>d.DriveType is DriveType.Fixed or DriveType.Removable).Select(d=>d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        void Add(string raw,string label,string why,bool inspect=false,bool require=false)
        {
            try{
                if(raw.StartsWith(@"\\?\"))raw=raw[4..];
                if(!Regex.IsMatch(raw,@"^[A-Za-z]:[\\/]")||raw.Length<5||raw.Contains(@"\.chatgpt-projects\",StringComparison.OrdinalIgnoreCase))return;
                string path=Format.Full(raw);
                if(!Settings.LocalPath(path))return;
                if(!drives.Contains(Path.GetPathRoot(path)!)&&why is not ("侧栏项目" or "手动添加"))return;
                if(new DriveInfo(Path.GetPathRoot(path)!).DriveType==DriveType.Network)return;
                if(Format.Within(path,src.Home)||Format.Within(path,src.Agents)||Format.Within(path,vault.Root)||
                    path.Equals(src.Profile,StringComparison.OrdinalIgnoreCase)||Format.Within(path,Environment.GetFolderPath(Environment.SpecialFolder.Windows)))return;
                var di=new DirectoryInfo(path);
                if(di.Exists&&di.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    var resolved=di.ResolveLinkTarget(true);
                    if(resolved==null||resolved.FullName.StartsWith(@"\\"))return;
                    path=Format.Full(resolved.FullName);
                }
                if(items.ContainsKey(path))return;
                if(require&&!Directory.Exists(path))return;
                string issue="";
                try{
                    File.GetAttributes(path);
                    Backup.ValidateExtra(path,vault,src);
                    using var listing=Directory.EnumerateFileSystemEntries(path).GetEnumerator();
                    listing.MoveNext();
                }
                catch(UnauthorizedAccessException){issue="无读取权限";}
                catch(IOException){issue=!Destinations.Ready(path)?"磁盘未连接":Directory.Exists(path)?"请选择子目录":"路径失效";}
                if(string.IsNullOrWhiteSpace(label))label=Path.GetFileName(path);
                items.Add(path,new(label,path,why,issue=="",issue));
                if(inspect&&issue=="")projectRoots.Add(path);
            }catch(Exception e) when(e is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException){ }
        }
        void Read(string json)
        {
            using var doc=JsonDocument.Parse(json);
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)return;
            foreach(var key in new[]{"electron-saved-workspace-roots","active-workspace-roots"})
                if(root.TryGetProperty(key,out var saved)&&saved.ValueKind==JsonValueKind.Array)
                    foreach(var folder in saved.EnumerateArray())
                        if(folder.ValueKind==JsonValueKind.String)Add(folder.GetString()!,"","侧栏项目",true);
            if(root.TryGetProperty("local-projects",out var local))root=local;
            if(root.ValueKind!=JsonValueKind.Object)return;
            foreach(var pair in root.EnumerateObject())
            {
                if(pair.Value.ValueKind!=JsonValueKind.Object||!pair.Value.TryGetProperty("rootPaths",out var paths)||paths.ValueKind!=JsonValueKind.Array)continue;
                foreach(var item in paths.EnumerateArray())
                {
                    if(item.ValueKind!=JsonValueKind.String)continue;
                    string path=item.GetString()??"";
                    string label=pair.Value.Text("name");
                    if(items.TryGetValue(path,out var previous)&&!previous.Title.Contains(label,StringComparison.OrdinalIgnoreCase))
                        items[path]=new(previous.Title+" / "+label,path,previous.Origin,previous.Available,previous.Condition);
                    else Add(path,label,"侧栏项目",true);
                }
            }
        }
        static void Attempt(Action job)
        {
            try{ job(); }
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ZstdSharp.ZstdException or InvalidDataException){ }
        }
        string global=Path.Combine(src.Home,".codex-global-state.sqlite");
        if(File.Exists(global))Attempt(()=>{
            using var db=new Database(global);
            foreach(var row in db.Rows("SELECT value FROM settings WHERE key='local-projects'"))Read(row[0]);
        });
        string old=Path.Combine(src.Home,".codex-global-state.json");
        if(File.Exists(old))Attempt(()=>Read(File.ReadAllText(old)));
        bool indexed=false;
        if(Directory.Exists(src.Home))Attempt(()=>{
            string state=Portable.DbName(src.Home,"state");
            if(state=="")return;
            using var db=new Database(state);
            if(db.Table("projects")&&db.Table("project_roots"))
                foreach(var row in db.Rows("SELECT name,path FROM projects JOIN project_roots ON projects.id=project_roots.project_id ORDER BY projects.position,project_roots.position"))
                    Add(row[1],row[0],"侧栏项目",true);
            if(db.Table("threads")){
                var cols=db.All("PRAGMA table_info(threads)").Select(r=>r[1]).ToHashSet();
                if(!cols.Contains("cwd"))return;
                string date=cols.Contains("updated_at")?"MAX(updated_at)":"COUNT(*)";
                string filter=cols.Contains("source")?" WHERE COALESCE(source,'') NOT LIKE '%subagent%'":"";
                foreach(var row in db.Rows("SELECT cwd,"+date+" FROM threads"+filter+" GROUP BY cwd ORDER BY 2 DESC LIMIT 500"))
                    if(!string.IsNullOrWhiteSpace(row[0])){Add(row[0],"","会话工程");indexed=true;}
            }
        });
        if(!indexed&&sessions!=null){
            foreach(var file in sessions.OrderByDescending(f=>f.LastWriteTimeUtc).Take(500))
                Attempt(()=>{if(HeaderFolder(file) is string cwd)Add(cwd,"","会话工程");});
        }
        Add(Path.Combine(src.Profile,"Documents","Codex"),"历史项目","本地目录",true,true);
        Add(Path.Combine(src.Profile,"Documents","ChatGPT"),"ChatGPT 项目","本地目录",true,true);
        if(src.Profile.Equals(Sources.User,StringComparison.OrdinalIgnoreCase)){
            string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if(Settings.LocalPath(docs))Add(Path.Combine(docs,"Codex"),"历史项目","本地目录",true,true);
        }
        foreach(string path in manual??[])Add(path,Path.GetFileName(path),"手动添加");
        foreach(var parent in projectRoots.ToArray())
        {
            // Look only one level deep in known containers. Never traverse whole disks on launch.
            if(!new[]{"Codex","ChatGPT","Codex_History"}.Contains(Path.GetFileName(parent),StringComparer.OrdinalIgnoreCase))continue;
            Attempt(()=>{
                foreach(var child in new DirectoryInfo(parent).EnumerateDirectories())
                {
                    if(child.Name.StartsWith('.')||child.Name is "tmp" or "node_modules" or "work" or "outputs"||child.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
                    Add(child.FullName,child.Name,"工程子目录",false,true);
                }
            });
        }
        return items.Values.ToList();
    }
    public static string[] Collapse(IEnumerable<string> paths)
    {
        List<string> result=[];
        foreach(string s in paths.Select(Format.Full).OrderBy(p=>p.Length))
            if(!result.Any(parent=>Format.Within(s,parent)))result.Add(s);
        return result.ToArray();
    }
    public static void WriteInventory(string stage,ArchiveInfo info,List<ProjectItem> items)
    {
        string folder=Path.Combine(stage,Portable.Dir);
        var list=new StringBuilder("自动识别的本机工程目录\r\n\r\n「已选文件」包含符合备份规则的工程文件。「仅记路径」需要从原磁盘另外带走。项目可以关联多个文件夹。\r\n\r\n");
        var plan=new ProjectPlan(info.Extra,info.Excluded);
        foreach(var item in items){
            var selected=plan.Contains(item.PathName);
            string mode=selected?"已选文件":info.Excluded.Contains(item.PathName,StringComparer.OrdinalIgnoreCase)?"已排除":item.Available?"仅记路径":"待检查";
            list.AppendLine($"【{mode}】 {item.Title}  ·  {item.Origin}").AppendLine(item.PathName).AppendLine();
        }
        File.WriteAllText(Path.Combine(folder,"自动识别的工程目录.txt"),list.ToString(),new UTF8Encoding(true));
    }
}
