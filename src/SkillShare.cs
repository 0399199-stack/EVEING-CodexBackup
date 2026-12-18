using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CodexVault;

// The preview and the saved ZIP use the same private snapshot, even if the skill changes.
public sealed class SkillShare : IDisposable
{
    readonly WorkFolder work=new();
    string Zip=>Path.Combine(work.Root,"share.zip");
    public List<string> Files {get;}=[];
    public List<string> Skipped {get;}=[];
    public List<string> Review {get;}=[];
    public int Scripts {get;private set;}
    public long Length {get;private set;}
    public void Dispose()=>work.Dispose();

    static readonly HashSet<string> PrivateNames=new([".git",".svn",".hg","__pycache__","node_modules",".venv","venv",".cache",
        ".codex",".agents","Vault","sessions","archived_sessions","memories","memories_v2","history.jsonl","session_index.jsonl",
        ".codex-global-state.json","preferences.json","设备解锁","Codex恢复钥匙","desktop.ini","Thumbs.db",".DS_Store"],StringComparer.OrdinalIgnoreCase);
    static bool Exclude(FileSystemInfo f)=>Inventory.IsSensitive(f.Name)||PrivateNames.Contains(f.Name)||
        Regex.IsMatch(f.Name,@"(?i)(?:^\.envrc$|^rollout-.*\.jsonl(?:\.zst)?$|(?:^|[-_.])(?:api[-_]?keys?|private[-_]?keys?)\.(?:txt|json|ya?ml|ini)$|恢复钥匙|recovery[-_ ]?key|\.sqlite(?:-wal|-shm)?$|\.(?:pyc|pyo|log|bak|db|lnk|url)$)")||
        f is DirectoryInfo&&(f.Attributes&(FileAttributes.Offline|FileAttributes.ReparsePoint))==0&&File.Exists(Path.Combine(f.FullName,"SKILL.md"));

    // Documentation also mentions tokens, code identifiers and SHA-256 checksums.
    // Keep ambiguous text for explicit review. Block recognizable keys and secret assignments.
    static readonly Regex KeyMaterial=new(
        @"(?im)-----BEGIN [^-\r\n]*PRIVATE KEY-----|\b(?:AKIA[A-Z0-9]{16}|eyJ[\w-]{8,}\.[\w-]{8,}\.[\w-]{6,})\b"+
        @"|(?-i:\b[A-F0-9]{64}\b)|^[ \t]*[a-f0-9]{64}[ \t\r]*$"+
        @"|(?:\b(?:token|secret|api[._-]?secret|session[._-]?(?:id|token)|cookie|authorization)|私钥|密钥|口令|验证码)"+
        @"\s*[""']?\s*(?:为|是|[:=：])\s*(?:[""'][\w+/=._-]{16,}[""']|[\w+/=_-]{20,}(?![\w.]))",RegexOptions.Compiled);
    static readonly Regex PrivateReference=new(@"(?i)(?<![a-z0-9_])(?:[a-z]:[\\/]|/(?:Users|home)/)|\w@[\w.-]+\.\w+",RegexOptions.Compiled);
    static string? CheckContent(string path,string name,CancellationToken ct)
    {
        using var input=File.OpenRead(path);
        using var reader=new StreamReader(input,Encoding.UTF8,true);
        char[] buffer=new char[32768];
        string tail="";string? review=null;
        while(reader.ReadBlock(buffer,0,buffer.Length) is int n&&n>0){
            ct.ThrowIfCancellationRequested();
            string chunk=tail+new string(buffer,0,n);
            if(KeyMaterial.IsMatch(chunk)||Portable.HasDirectSecret(chunk))
                throw new IOException(T("发现疑似密钥或凭据，已停止导出。请先检查文件。","Possible credentials found. Review the file before export.")+"\n"+name);
            if(chunk.Contains('\0'))return T("二进制文件","Binary file");
            if(Portable.Clean(chunk)!=chunk)review=T("疑似凭据或校验值","Possible credential or checksum");
            else if(review==null&&PrivateReference.IsMatch(chunk))review=T("路径或邮箱","Path or email");
            tail=chunk.Length>320?chunk[^320..]:chunk;
        }
        return review;
    }

    public void Prepare(IReadOnlyList<Skill> chosen,IProgress<Step> report,CancellationToken ct)
    {
        if(chosen.Count is 0 or >500)throw new IOException(T("请选择 1 至 500 个技能。","Choose 1 to 500 skills."));
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        using(var zip=ZipFile.Open(Zip,ZipArchiveMode.Create,Encoding.UTF8)){
            foreach(var selected in chosen){
                ct.ThrowIfCancellationRequested();
                if(selected.Scope==SkillScope.Managed||selected.Disabled||!selected.Valid)
                    throw new IOException(T("仅可导出有完整说明的个人或项目技能。","Only valid personal and project skills can be exported."));
                var skill=Skill.Inspect(selected.Folder,selected.Scope);
                if(!skill.Valid||skill.Name!=selected.Name)throw new IOException(T("技能信息已变化，请重新扫描。","Skill details changed. Rescan and try again."));
                Skill.CheckSegment(skill.Name);
                if(!names.Add(skill.Name))throw new IOException(T("选中了同名技能，请分别导出。","Export skills with identical names separately."));
                var files=Skill.FilesOf(skill.Folder,true,f=>{
                    ct.ThrowIfCancellationRequested();
                    if(!Exclude(f))return false;
                    Skipped.Add(skill.Name+"/"+Path.GetRelativePath(skill.Folder,f.FullName).Replace('\\','/'));
                    return true;
                });
                if(!files.Contains("SKILL.md",StringComparer.OrdinalIgnoreCase))throw new IOException("SKILL.md");
                report.Report(new(T("准备技能分享包","Preparing skill ZIP"),skill.Name));
                foreach(string relative in files.OrderByDescending(f=>f.Equals("SKILL.md",StringComparison.OrdinalIgnoreCase))){
                    ct.ThrowIfCancellationRequested();
                    string entry=skill.Name+"/"+relative.Replace('\\','/');
                    string source=Path.Combine(skill.Folder,relative);
                    Format.NoLinks(Path.GetDirectoryName(source)!);
                    var file=new FileInfo(source);
                    if((file.Attributes&(FileAttributes.Offline|FileAttributes.ReparsePoint))!=0)throw new IOException("技能包含链接或离线文件。");
                    if(Files.Count>=10000||file.Length>Skill.MaxUnpacked-total)throw new IOException(T("技能包过大，请分批导出。","Export fewer skills per ZIP."));
                    using var stream=file.Open(FileMode.Open,FileAccess.Read,FileShare.Read);
                    total+=stream.Length;
                    if(total>Skill.MaxUnpacked)throw new IOException(T("技能包过大，请分批导出。","Export fewer skills per ZIP."));
                    if(CheckContent(source,entry,ct) is string reason)Review.Add($"[{reason}]  {entry}");
                    if(SkillInstall.IsScript(relative))Scripts++;
                    Files.Add(entry);
                    using var output=zip.CreateEntry(entry,CompressionLevel.Fastest).Open();
                    stream.CopyTo(output);
                }
            }
        }
        long length=new FileInfo(Zip).Length;
        if(length>Skill.MaxZip)throw new IOException(T("ZIP 超过 128 MiB，请减少文件。","ZIP exceeds 128 MiB. Select fewer files."));
        string verify=Path.Combine(work.Root,"verify");
        Skill.ExtractZip(Zip,verify,ct);
        var ready=Skill.InPackage(verify);
        if(ready.Count!=names.Count||!names.SetEquals(ready.Select(s=>s.Name)))throw new InvalidDataException(T("技能包回读校验失败。","ZIP verification failed."));
        Length=length;
    }

    public void Save(string target,Sources src,Vault vault,CancellationToken ct)
    {
        if(Length==0||!Settings.LocalPath(target)||!target.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))
            throw new IOException(T("请选择本地 ZIP 文件。","Choose a local ZIP file."));
        target=Format.Full(target);
        string parent=Path.GetDirectoryName(target)!;
        Format.NoLinks(parent);
        if(!Destinations.Ready(parent)||!Directory.Exists(parent)||Format.Within(target,src.Home)||Format.Within(target,src.Agents)||Format.Within(target,vault.Root)||
            parent.Split('\\').Intersect(new[]{".agents",".codex","Vault","设备解锁","Codex恢复钥匙"},StringComparer.OrdinalIgnoreCase).Any())
            throw new IOException(T("请在技能、备份和钥匙目录以外保存。","Save outside your skills, backup and key folders."));
        for(var folder=new DirectoryInfo(parent);folder!=null;folder=folder.Parent)
            if(File.Exists(Path.Combine(folder.FullName,"Vault","config"))||File.Exists(Path.Combine(folder.FullName,"SKILL.md")))
                throw new IOException(T("请选择技能和备份目录以外的位置。","Save outside any skill or backup folder."));
        if(Path.Exists(target))throw new IOException(T("已有同名文件，请换一个文件名。","File already exists. Choose a new name."));
        ct.ThrowIfCancellationRequested();
        string temp=Path.Combine(parent,".skill-share-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            using var source=File.OpenRead(Zip);
            using(var copy=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                source.CopyTo(copy);copy.Flush(true);
                source.Position=copy.Position=0;
                if(!SHA256.HashData(source).SequenceEqual(SHA256.HashData(copy)))throw new InvalidDataException("ZIP 校验失败。");
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temp,target);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
