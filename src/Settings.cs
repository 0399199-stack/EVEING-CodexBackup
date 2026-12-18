using System.Security.Cryptography;
using System.Text.Json;
using System.Runtime.InteropServices;

namespace CodexVault;

// Only paths and UI preferences live here. No history, memory text, tokens or key files.
public sealed class Settings
{
    public string? Home {get;set;}
    public string? Destination {get;set;}
    public string? LastSource {get;set;}
    public string? Identity {get;set;}
    public string? KeyFolder {get;set;}
    public string? KeyIdentity {get;set;}
    public AutoPlan? Automatic {get;set;}
    public int ReminderDays {get;set;}
    public bool CheckOnLaunch {get;set;}
    public bool VerifyAfterBackup {get;set;}
    public int Theme {get;set;}
    public bool English {get;set;}
    public bool? Guide {get;set;}
    public bool Images {get;set;}=true;
    public bool Rules {get;set;}=true;
    public List<string> Favorites {get;set;}=[];
    public Dictionary<string,string> SkillNotes {get;set;}=[];
    public string[] Manual {get;set;}=[];
    public string[] Selected {get;set;}=[];
    public string[] Excluded {get;set;}=[];
    public string? SelectedFor {get;set;}
    public static string Location=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EVEING","CodexBackup","preferences.json");
    public static Settings Read(string file)
    {
        try{
            var result=File.Exists(file)&&new FileInfo(file).Length<2_000_000?JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(file)):null;
            if(result!=null){
                string[] Paths(string[]? paths)=>(paths??[]).Where(LocalPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if(result.Theme is <0 or >2)result.Theme=0;
                result.Favorites??=[];result.SkillNotes??=[];
                result.Selected=Paths(result.Selected);result.Excluded=Paths(result.Excluded);result.Manual=Paths(result.Manual);
                if(!LocalPath(result.Home))result.Home=null;
                if(!LocalPath(result.Destination))result.Destination=null;
                if(!LocalPath(result.KeyFolder))result.KeyFolder=null;
                return result;
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException){ }
        return new();
    }
    public void Save(string location)
    {
        Format.NoLinks(Path.GetDirectoryName(location)!);
        Format.AtomicWrite(location,JsonSerializer.SerializeToUtf8Bytes(this),true);
    }
    public static bool LocalPath(string? p)=>!string.IsNullOrWhiteSpace(p)&&p.Length>3&&p[1]==':'&&char.IsAsciiLetter(p[0])
        &&(p[2]=='\\'||p[2]=='/')&&p.AsSpan(2).IndexOfAny(Path.GetInvalidPathChars())<0&&!p.AsSpan(2).Contains(':');
    public void Remember(Vault vault)
    {
        var next=vault.Fingerprint;
        if(Identity!=next)LastSource=null;
        Destination=vault.Root;Identity=next;
    }
    public void RememberKeyFolder(string file){
        KeyFolder=Path.GetDirectoryName(file);KeyIdentity=Identity;
    }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? CurrentKeyFolder=>Identity!=null&&KeyIdentity==Identity?KeyFolder:null;
    public bool Matches(Vault vault)=>!string.Equals(Destination,vault.Root,StringComparison.OrdinalIgnoreCase)
        ||string.IsNullOrEmpty(Identity)||Identity==vault.Fingerprint;
}

public record Sources(string Profile,string Home)
{
    public string Agents=>Path.Combine(Profile,".agents","skills");
    public static string User=>Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string? HomeVariable{
        get{
            string? current=Environment.GetEnvironmentVariable("CODEX_HOME");
            if(!string.IsNullOrWhiteSpace(current))return current;
            try{return Environment.GetEnvironmentVariable("CODEX_HOME",EnvironmentVariableTarget.User);}
            catch(System.Security.SecurityException){return null;}
        }
    }
    public static Sources Current(string? manual=null)=>Resolve(User,HomeVariable,manual);
    static string Canonical(string value){
        string path=Format.Full(value);
        // Only a local, recognizable Codex root may be explicitly redirected.
        try{
            var info=new DirectoryInfo(path);
            if(info.Exists&&info.Attributes.HasFlag(FileAttributes.ReparsePoint)&&info.ResolveLinkTarget(true) is DirectoryInfo target
                &&Settings.LocalPath(target.FullName)&&Destinations.Ready(target.FullName)&&LooksLikeHome(target.FullName)){
                Format.NoLinks(target.FullName);return Format.Full(target.FullName);
            }
        }catch(Exception e)when(e is UnauthorizedAccessException or IOException or NotSupportedException){}
        return path;
    }
    public static Sources Resolve(string profile,string? environment,string? manual=null)
    {
        if(!string.IsNullOrWhiteSpace(manual))return new(profile,Canonical(manual));
        string normal=Canonical(Path.Combine(profile,".codex"));
        string custom=Environment.ExpandEnvironmentVariables((environment??"").Trim().Trim('"'));
        if(custom.StartsWith("~/")||custom.StartsWith(@"~\"))custom=Path.Combine(profile,custom[2..]);
        if(!Settings.LocalPath(custom)||!Destinations.Ready(custom))return new(profile,normal);
        try{
            string path=Canonical(custom);
            return new(profile,LooksLikeHome(path)||!LooksLikeHome(normal)?path:normal);
        }catch(Exception ex)when(ex is IOException or ArgumentException or NotSupportedException){return new(profile,normal);}
    }
    public static bool LooksLikeHome(string path)
    {
        if(!Settings.LocalPath(path)||!Directory.Exists(path))return false;
        try {
            return new[]{"sessions","archived_sessions","memories","memories_v2","generated_images","attachments","skills","rules","agents"}
                .Any(n=>Directory.Exists(Path.Combine(path,n)))||
                new[]{"AGENTS.md","AGENTS.override.md","history.jsonl","session_index.jsonl",".codex-global-state.json",".codex-global-state.sqlite"}
                    .Any(n=>File.Exists(Path.Combine(path,n)))||
                Directory.EnumerateFiles(path,"*.sqlite").Any(f=>Inventory.IsDatabase(Path.GetFileName(f)));
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
    }
    public static string Pick(string path)
    {
        if(!Settings.LocalPath(path))throw new IOException("请选择本地 Codex 数据文件夹。");
        path=Format.Full(path);
        string nested=Path.Combine(path,".codex");
        if(LooksLikeHome(nested))path=nested;
        if(!LooksLikeHome(path)&&Path.GetFileName(path) is "sessions" or "memories" or "memories_v2" or "archived_sessions" or "skills")
            path=Path.GetDirectoryName(path)!;
        if(!LooksLikeHome(path))throw new IOException("这里未找到 Codex 数据。请选择包含 sessions、memories 或技能的 .codex 文件夹。");
        path=Canonical(path);
        Format.NoLinks(path);
        return path;
    }
}

public static class Destinations
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern bool GetVolumeInformation(string root,IntPtr label,uint len,out uint serial,out uint component,out uint flags,IntPtr fs,uint fsLen);
    public static string Volume(string path)
    {
        string root=Path.GetPathRoot(path)!;
        if(!Ready(root))return "";
        return GetVolumeInformation(root,IntPtr.Zero,0,out uint serial,out _,out _,IntPtr.Zero,0)?$"{serial:X8}":root;
    }
    public static bool Ready(string path)
    {
        try{
            var drive=new DriveInfo(Path.GetPathRoot(path)!);
            return drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.IsReady;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
    }
    public static IEnumerable<string> Disks()=>DriveInfo.GetDrives().Where(d=>Ready(d.Name)).Select(d=>d.Name);
    public static string Suggest(Sources src,IEnumerable<string>? disks=null)
    {
        var system=Path.GetPathRoot(src.Profile);
        var candidates=new List<(string path,long space)>();
        foreach(string disk in disks??Disks()){
            try{
                if(string.Equals(system,disk,StringComparison.OrdinalIgnoreCase)||!Ready(disk))continue;
                string p=Path.Combine(disk,"Codex备份");
                if(!Path.Exists(p)&&!Overlaps(p,src))candidates.Add((p,new DriveInfo(Path.GetPathRoot(p)!).AvailableFreeSpace));
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){ }
        }
        if(candidates.Count>0)return candidates.MaxBy(x=>x.space).path;
        var folder=Path.Combine(src.Profile,"Codex备份");
        for(int i=2;Path.Exists(folder);i++)folder=Path.Combine(src.Profile,"Codex备份-"+i);
        return folder;
    }
    public static string[] Existing(string appDir,IEnumerable<string>? disks=null)=>
        new[]{appDir}.Concat((disks??Disks()).Select(d=>Path.Combine(d,"Codex备份")))
        .Where(d=>Settings.LocalPath(d)&&File.Exists(Path.Combine(d,"Vault","config")))
        .Select(Format.Full).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public static IEnumerable<string> KeyFolders(IEnumerable<string>? disks=null)
    {
        foreach(string disk in disks??Disks()){
            var folder=Path.Combine(disk,"Codex恢复钥匙");
            if(!Directory.Exists(folder))continue;
            try{Format.NoLinks(folder);}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){continue;}
            yield return folder;
        }
    }
    public static bool Overlaps(string p,Sources source)=>
        new[]{source.Home,source.Agents}.Any(root=>Format.Within(p,root)||Format.Within(root,p))||Format.Within(source.Profile,p);
    public static void ValidateNew(string p,Sources src,bool probe)
    {
        p=Format.Full(p);
        if(!Settings.LocalPath(p)||!Ready(p))throw new IOException("请连接备份磁盘，或选择本地可写目录。");
        Format.NoLinks(p);
        for(var parent=Directory.GetParent(p);parent!=null;parent=parent.Parent)
            if(File.Exists(Path.Combine(parent.FullName,"Vault","config")))
                throw new IOException("请把备份库与原始数据分开放置。");
        if(Overlaps(p,src)||p.Split('\\').Intersect(new[]{"Vault","设备解锁","Codex恢复钥匙"},StringComparer.OrdinalIgnoreCase).Any())
            throw new IOException("请把备份库与原始数据分开放置。");
        if(File.Exists(p)||Directory.Exists(p)&&Directory.EnumerateFileSystemEntries(p).Any())
            throw new IOException("请选择空文件夹新建备份。已有备份请点「恢复已有备份」。");
        if(probe){
            var folder=Directory.Exists(p)?p:Path.GetDirectoryName(p)!;
            if(!Directory.Exists(folder))throw new IOException("请选择已有文件夹。");
            using var test=new FileStream(Path.Combine(folder,".write-check-"+Guid.NewGuid().ToString("N")),FileMode.CreateNew,
                FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);
            test.WriteByte(1);test.Flush(true);
        }
    }
}
