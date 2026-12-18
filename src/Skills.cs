using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;

public enum SkillScope { Personal, Project, Managed }
public record Skill(string Name,string Description,string Folder,SkillScope Scope,bool Valid)
{
    public const string Paused="SKILL.md.eveing-disabled";
    public bool Disabled {get;init;}
    public string Id=>Path.GetFileName(Folder);
    public string Title=>L.English?Name:Id switch {
        _ when Id.EndsWith("-mv",StringComparison.OrdinalIgnoreCase)=>"音乐短片",
        _ when Id.Contains("poster",StringComparison.OrdinalIgnoreCase)=>"海报设计",
        "skill-installer"=>"技能安装器","skill-creator"=>"技能创建","openai-docs"=>"OpenAI 文档","imagegen"=>"图片生成",_=>Name};
    public override string ToString()=>Title+"   ·   "+Id;

    static string Field(string[] lines,string field)
    {
        int i=Array.FindIndex(lines,l=>l.StartsWith(field+":",StringComparison.Ordinal));
        if(i<0)return "";
        string value=lines[i][(field.Length+1)..].Trim();
        if(value.StartsWith('>')||value.StartsWith('|'))value=string.Join(" ",lines.Skip(i+1)
            .TakeWhile(s=>s.Length==0||char.IsWhiteSpace(s[0])).Select(x=>x.Trim())).Trim();
        return value.Trim('"','\'');
    }
    public static Skill Inspect(string path,SkillScope kind)
    {
        path=Format.Full(path);Format.NoLinks(path);
        string file=Path.Combine(path,"SKILL.md");
        bool disabled=!File.Exists(file)&&kind!=SkillScope.Managed&&File.Exists(Path.Combine(path,Paused));
        if(disabled)file=Path.Combine(path,Paused);
        if(!File.Exists(file))throw new IOException("未找到 SKILL.md。请选择技能文件夹。");
        var f=new FileInfo(file);
        if(f.Attributes.HasFlag(FileAttributes.ReparsePoint)||f.Length>2*1024*1024)throw new IOException("技能说明文件过大或为链接。");
        string[] lines=File.ReadLines(file).Take(200).ToArray();
        int end=lines.Length>=3&&lines[0].Trim()=="---"?Array.FindIndex(lines,1,l=>l.Trim()=="---"):-1;
        var meta=end>1?lines[1..end]:[];
        string name=Field(meta,"name"),desc=Field(meta,"description");
        bool valid=Regex.IsMatch(name,@"^[a-z0-9]+(?:-[a-z0-9]+)*$")&&name.Length<=64&&desc.Length is >=1 and <=1024;
        return new(name==""?Path.GetFileName(path):name,desc,path,kind,valid){Disabled=disabled};
    }
    public static string[] UserRoots(Sources src)=>[src.Agents,Path.Combine(src.Home,"skills")];
    public static string ProjectRoot(string path)=>Path.Combine(path,".agents","skills");
    public static List<Skill> Scan(Sources src,IEnumerable<string> projects,bool includeManaged=true)
    {
        List<Skill> result=[];
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string folder,SkillScope kind){
            if(!Directory.Exists(folder)||!seen.Add(folder))return;
            try{
                Format.NoLinks(folder);
                foreach(var sub in new DirectoryInfo(folder).EnumerateDirectories()){
                    if(sub.Name.StartsWith('.')||sub.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
                    if(!File.Exists(Path.Combine(sub.FullName,"SKILL.md"))&&(kind==SkillScope.Managed||!File.Exists(Path.Combine(sub.FullName,Paused))))continue;
                    try{result.Add(Inspect(sub.FullName,kind));}
                    catch(Exception e)when(e is IOException or UnauthorizedAccessException){ }
                }
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){ }
        }
        foreach(var root in UserRoots(src))Add(root,SkillScope.Personal);
        if(includeManaged)Add(Path.Combine(src.Home,"skills",".system"),SkillScope.Managed);
        foreach(var project in projects)Add(ProjectRoot(project),SkillScope.Project);
        // Only look in the Codex plugin cache's known publisher/plugin/version/skills layout.
        if(includeManaged){
            IEnumerable<string> Folders(string root){
                try{return Directory.Exists(root)?Directory.GetDirectories(root,"*",new EnumerationOptions{
                    AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=true}):[];}
                catch(IOException){return [];}
            }
            string cache=Path.Combine(src.Home,"plugins","cache");
            if(Directory.Exists(cache))try{
                Format.NoLinks(cache);
                foreach(var version in Folders(cache).SelectMany(Folders).SelectMany(Folders))Add(Path.Combine(version,"skills"),SkillScope.Managed);
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){ }
        }
        return result.OrderBy(s=>s.Scope).ThenBy(s=>s.Title).ToList();
    }
    public static List<string> FilesOf(string folder,bool strict,Func<FileSystemInfo,bool>? exclude=null)
    {
        List<string> output=[];long bytes=0;
        void Walk(string path,int depth){
            if(depth>30)throw new IOException("技能目录层级过深。");
            foreach(var f in new DirectoryInfo(path).EnumerateFileSystemInfos()){
                if(exclude?.Invoke(f)==true||f.Name is ".git" or "__pycache__" or "node_modules")continue;
                if((f.Attributes&(FileAttributes.Offline|FileAttributes.ReparsePoint))!=0){
                    if(strict)throw new IOException("技能包中有链接或离线文件，已停止。");continue;
                }
                if(Inventory.IsSensitive(f.Name)){
                    if(strict)throw new IOException("技能包含疑似凭据文件，已停止。");continue;
                }
                if(f is DirectoryInfo d){Walk(d.FullName,depth+1);continue;}
                bytes+=((FileInfo)f).Length;
                if(bytes>MaxUnpacked||output.Count>=6000)throw new IOException("技能包过大，请单独选择一个技能。");
                output.Add(Path.GetRelativePath(folder,f.FullName));
            }
        }
        Format.NoLinks(folder);
        Walk(folder,0);
        return output.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal const long MaxUnpacked=256L*1024*1024;
    internal const long MaxZip=128L*1024*1024;
    internal static void CheckSegment(string s)
    {
        if(s.Length is 0 or >200||s is "." or ".."||s.EndsWith('.')||s.EndsWith(' ')||s.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
            Regex.IsMatch(s,@"^(CON|AUX|NUL|PRN|LPT[1-9]|COM[1-9])(?:\.|$)",RegexOptions.IgnoreCase))
            throw new InvalidDataException("压缩包包含不安全的路径。");
    }
    public static void ExtractZip(string file,string dest,CancellationToken ct)
    {
        if(new FileInfo(file).Length>MaxZip)throw new IOException("技能压缩包过大。");
        Format.NoLinks(dest);
        using var zip=ZipFile.OpenRead(file);
        long total=0;
        if(zip.Entries.Count>10000)throw new InvalidDataException("压缩包文件过多。");
        foreach(var item in zip.Entries){
            ct.ThrowIfCancellationRequested();
            string path=item.FullName.Replace('\\','/');
            bool isDirectory=path.EndsWith('/');
            if(isDirectory)path=path[..^1];
            if(path.Length==0||path.Length>1024||path.Split('/').Length>32||
                ((item.ExternalAttributes>>16)&0xF000) is not (0 or 0x4000 or 0x8000)||
                (item.ExternalAttributes&(int)FileAttributes.ReparsePoint)!=0||item.Length>MaxUnpacked-total)
                throw new InvalidDataException("压缩包含链接、特殊文件或超出大小限制。");
            foreach(string s in path.Split('/'))CheckSegment(s);
            if(isDirectory)continue;
            total+=item.Length;
            string target=Path.GetFullPath(Path.Combine(dest,path));
            if(!Format.Within(target,dest))throw new InvalidDataException("压缩包包含不安全的路径。");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var input=item.Open();
            using var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            byte[] buffer=new byte[81920];int n;
            while((n=input.Read(buffer))>0){
                ct.ThrowIfCancellationRequested();
                if(output.Length+n>item.Length)throw new InvalidDataException("压缩包长度异常。");
                output.Write(buffer,0,n);
            }
            if(output.Length!=item.Length)throw new InvalidDataException("压缩包长度异常。");
        }
    }
    internal static (Uri Download,string Sub) Github(string address,string reference,string path)
    {
        if(!Uri.TryCreate(address.Trim(),UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.Host!="github.com"||
            !uri.IsDefaultPort||uri.UserInfo!=""||uri.Query!=""||uri.Fragment!="")throw new IOException("请填写公开的 https://github.com/作者/仓库 地址。");
        var parts=uri.AbsolutePath.Trim('/').Split('/');
        if(parts.Length>=4&&parts[2]=="tree"){
            reference=parts[3];path=string.Join('/',parts.Skip(4));
        }else if(parts.Length!=2)throw new IOException("请填写仓库地址或技能文件夹地址。");
        foreach(string component in new[]{parts[0],parts[1],reference})
            if(!Regex.IsMatch(component,@"^[A-Za-z0-9][A-Za-z0-9_.-]{0,120}$"))throw new IOException("仓库地址或版本格式不正确。");
        string relative=Uri.UnescapeDataString(path.Trim('/')).Replace('/','\\');
        if(relative.Length>0)foreach(var seg in relative.Split('\\'))CheckSegment(seg);
        return (new Uri($"https://codeload.github.com/{parts[0]}/{parts[1]}/zip/{reference}"),relative);
    }
    public static async Task<string> Download(string address,string reference,string sub,string work,CancellationToken ct)
    {
        var request=Github(address,reference,sub);
        using var client=new HttpClient(new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false}){Timeout=TimeSpan.FromSeconds(60)};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CodexBackup/1.2");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromMinutes(2));
        using var response=await client.GetAsync(request.Download,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("无法下载公开仓库。请检查地址和版本，或改用 ZIP。");
        string zip=Path.Combine(work,"source.zip");
        using(var input=await response.Content.ReadAsStreamAsync(timeout.Token))
        using(var output=new FileStream(zip,FileMode.CreateNew,FileAccess.Write)){
            var block=new byte[81920];int n;
            while((n=await input.ReadAsync(block,timeout.Token))!=0){
                if(output.Length+n>128L*1024*1024)throw new IOException("技能压缩包过大。");
                await output.WriteAsync(block.AsMemory(0,n),timeout.Token);
            }
        }
        string expanded=Path.Combine(work,"unpacked");
        ExtractZip(zip,expanded,ct);
        string root=Directory.GetDirectories(expanded).Single();
        string folder=Path.Combine(root,request.Sub);
        if(!Format.Within(folder,root)||!Directory.Exists(folder))throw new IOException("仓库中找不到这个技能文件夹。");
        return folder;
    }
    public static List<Skill> InPackage(string folder)
    {
        if(File.Exists(Path.Combine(folder,"SKILL.md")))return [Inspect(folder,SkillScope.Personal)];
        var files=Directory.EnumerateFiles(folder,"SKILL.md",new EnumerationOptions {RecurseSubdirectories=true,MaxRecursionDepth=12,
            IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint});
        return files.Select(f=>Inspect(Path.GetDirectoryName(f)!,SkillScope.Personal)).Where(x=>x.Valid).Take(500).ToList();
    }
    public static async Task<List<Skill>> FromBackup(Vault vault,Snapshot snap,string work,IProgress<Step> report,CancellationToken ct)
    {
        var archive=await vault.Run(work,["dump",snap.Id,"/Bundle/"+Backup.ArchiveFile],ct);
        var info=JsonSerializer.Deserialize<ArchiveInfo>(archive,Backup.JsonOptions);
        if(info?.Version!=1)throw new IOException("备份版本不兼容。");
        var result=new List<Skill>();
        var locations=new HashSet<string>();
        var files=new List<(string Path,long Size)>();
        await vault.Run(work,["ls","--recursive",snap.Id,"/Bundle"],ct,item=>{
            string path=item.Text("path");
            if(item.Text("type")=="file")files.Add((path,item.Long("size")));
            if(path.EndsWith("/SKILL.md",StringComparison.OrdinalIgnoreCase))locations.Add(path);
        });
        foreach(string location in new[]{".agents/skills",".codex/skills"}){
            string prefix="/Bundle/"+Backup.ProfileDir+"/"+location;
            if(!locations.Any(p=>p.StartsWith(prefix+"/",StringComparison.Ordinal)))continue;
            string to=Path.Combine(work,location);
            var subtree=files.Where(f=>f.Path.StartsWith(prefix+"/",StringComparison.Ordinal)).ToList();
            long bytes=subtree.Sum(f=>f.Size);
            if(bytes>snap.Bytes||subtree.Count>snap.Files)throw new IOException("技能文件清单异常。");
            var partial=snap with {Files=subtree.Count,Bytes=bytes};
            await vault.Run(work,["dump","--archive","tar",snap.Id+":"+prefix,"/"],ct,
                streamOutput:input=>Restore.Unpack(input,to,partial,report,ct));
            foreach(string path in Directory.GetDirectories(to))
                if(!Path.GetFileName(path).StartsWith('.')&&File.Exists(Path.Combine(path,"SKILL.md")))result.Add(Inspect(path,SkillScope.Personal));
        }
        return result;
    }
}

public sealed class SkillInstall
{
    public Skill Candidate {get;}
    internal SkillRevision? Rollback {get;set;}
    public IReadOnlyList<string> Files {get;}
    readonly string staged;
    public bool Scripts=>Files.Any(IsScript);
    internal static bool IsScript(string f)=>f.StartsWith("scripts\\",StringComparison.OrdinalIgnoreCase)||
        Regex.IsMatch(f,@"(?i)\.(ps1|exe|dll|bat|vbs|cmd|sh|js|mjs|py|rb|pl|ts|jar|msi|com|lnk)$");
    public SkillInstall(Skill source,string work,CancellationToken token)
    {
        if(!source.Valid||source.Disabled||source.Scope==SkillScope.Managed)throw new IOException("请检查 SKILL.md 中的 name 和 description。");
        staged=Path.Combine(work,"checked-"+Guid.NewGuid().ToString("N"));
        Files=Skill.FilesOf(source.Folder,true);
        foreach(string relative in Files){
            token.ThrowIfCancellationRequested();
            string path=Path.Combine(staged,relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var from=Path.Combine(source.Folder,relative);
            Format.NoLinks(Path.GetDirectoryName(from)!);
            if(File.GetAttributes(from).HasFlag(FileAttributes.ReparsePoint))throw new IOException("技能目录包含链接。");
            File.Copy(from,path);
        }
        Candidate=Skill.Inspect(staged,SkillScope.Personal);
        if(!Candidate.Valid||Candidate.Name!=source.Name)throw new IOException("说明文件已改变，请重新选择。");
        Skill.CheckSegment(Candidate.Name);
    }
    public string Target(Sources sources,string? project)
    {
        string baseDir=project==null?Path.Combine(sources.Home,"skills"):Skill.ProjectRoot(project);
        return Path.Combine(baseDir,Candidate.Name);
    }
    public bool Conflict(Sources sources,string? project)
    {
        var folders=Skill.UserRoots(sources).Append(Path.Combine(sources.Home,"skills",".system"));
        if(project!=null)folders=folders.Append(Skill.ProjectRoot(project));
        return folders.Any(f=>Path.Exists(Path.Combine(f,Candidate.Name)))||
            Skill.Scan(sources,project==null?[]:[project]).Any(s=>s.Name.Equals(Candidate.Name,StringComparison.OrdinalIgnoreCase));
    }
    public string Install(Sources sources,string? project,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(project!=null&&(!Settings.LocalPath(project)||!Directory.Exists(project)))throw new IOException("请先选择目标工程。");
        if(Conflict(sources,project))throw new IOException("已存在同名技能，未覆盖任何文件。");
        return CopyInto(Target(sources,project),token);
    }
    internal string CopyInto(string target,CancellationToken token){
        string parent=Path.GetDirectoryName(target)!;
        if(!Settings.LocalPath(target)||!Destinations.Ready(target))throw new IOException("目标磁盘不可用。");
        Format.NoLinks(target);
        Directory.CreateDirectory(parent);
        string name=".install-"+Guid.NewGuid().ToString("N");
        string tmp=Path.Combine(parent,name);
        Directory.CreateDirectory(tmp);
        try{
            foreach(string relative in Files){
                token.ThrowIfCancellationRequested();
                string path=Path.Combine(tmp,relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var current=Path.Combine(staged,relative);
                File.Copy(current,path);
                using var a=File.OpenRead(current);using var b=File.OpenRead(path);
                if(!System.Security.Cryptography.SHA256.HashData(a).SequenceEqual(System.Security.Cryptography.SHA256.HashData(b)))
                    throw new IOException("文件校验失败。");
            }
            token.ThrowIfCancellationRequested();
            Format.NoLinks(parent);
            Directory.Move(tmp,target);
            return target;
        }finally{
            if(Directory.Exists(tmp)&&Path.GetFileName(tmp)==name&&Format.Within(tmp,parent))Directory.Delete(tmp,true);
        }
    }
}
