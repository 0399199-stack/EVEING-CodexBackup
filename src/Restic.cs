using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;

public record Snapshot(string Id, DateTimeOffset Time, long Bytes, long Added, int Files, int Changed, string Host, string[] Tags)
{
    public int Count(string prefix) => int.TryParse(Tags.FirstOrDefault(t=>t.StartsWith(prefix,StringComparison.Ordinal))?[prefix.Length..], out int v) ? v : 0;
    public string Label => $"{Time.LocalDateTime:yyyy-MM-dd  HH:mm:ss}   ·   {(Tags.Contains(Backup.MindTag)?L.T("仅记忆库","Memory only"):L.T("完整备份","Full backup"))}   ·   {Format.Size(Bytes)}";
    public override string ToString()=>Label;
}
public record Step(string Title, string Detail, double Fraction = -1);

public static class Format
{
    public static string Size(long bytes)
    {
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
        int i=0; double n=bytes;
        while(n>=1024 && i<4){ n/=1024; i++; }
        return $"{n:0.##} {units[i]}";
    }
    public static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    public static bool Within(string path, string root) => Full(path).Equals(Full(root), StringComparison.OrdinalIgnoreCase)
        || Full(path).StartsWith(Path.EndsInDirectorySeparator(Full(root))?Full(root):Full(root)+@"\",StringComparison.OrdinalIgnoreCase);
    public static void NoLinks(string path)
    {
        for (DirectoryInfo? d=new(Full(path)); d!=null;d=d.Parent)
            if(d.Exists && d.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("为防止路径指向其他位置，请直接选择真实文件夹。");
    }
    internal static byte[] FileDigest(string path,CancellationToken ct,FileShare share=FileShare.Read,Action<int>? read=null)
    {
        using var input=new FileStream(path,FileMode.Open,FileAccess.Read,share);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(131072);
        try{
            long remaining=input.Length;
            while(remaining>0){
                ct.ThrowIfCancellationRequested();
                int n=input.Read(buffer,0,(int)Math.Min(buffer.Length,remaining));
                if(n==0)throw new EndOfStreamException();
                hash.AppendData(buffer,0,n);remaining-=n;read?.Invoke(n);
            }
            return hash.GetHashAndReset();
        }finally{System.Buffers.ArrayPool<byte>.Shared.Return(buffer,clearArray:true);}
    }
    public static void RequireSpace(string dir,long needed)
    {
        string root=Path.GetPathRoot(Path.GetFullPath(dir))!;
        if(!root.StartsWith(@"\\") && new DriveInfo(root).AvailableFreeSpace < needed)
            throw new IOException(root+" 空间不足。请至少预留 "+Size(needed)+"。");
    }
    public static void AtomicWrite(string to,byte[] data,bool replace=false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        string tmp=to+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(data);f.Flush(true);}
            File.Move(tmp,to,replace);
        } finally { if(File.Exists(tmp))File.Delete(tmp); }
    }
    public static long Long(this JsonElement json,string field) =>
        json.TryGetProperty(field,out var x)&&x.ValueKind==JsonValueKind.Number&&x.TryGetInt64(out long val)?val:0;
    public static string Text(this JsonElement json,string field) =>
        json.ValueKind==JsonValueKind.Object && json.TryGetProperty(field,out var x) && x.ValueKind==JsonValueKind.String ? x.GetString()!:"";
}

public sealed class WorkFolder : IDisposable
{
    public string Root {get;} = Path.Combine(Path.GetTempPath(),"CodexVault-"+Guid.NewGuid().ToString("N"));
    public WorkFolder()
    {
        var acl=new DirectorySecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        new DirectoryInfo(Root).Create(acl);
    }
    public void Dispose()
    {
        if (!Format.Within(Root,Path.GetTempPath()) || !Path.GetFileName(Root).StartsWith("CodexVault-"))return;
        // Windows can keep a just-exited process image open while the loader releases it.
        for(int i=0; Directory.Exists(Root);i++)
        {
            try {Directory.Delete(Root,true);return;}
            catch(Exception e) when(i<12 && e is UnauthorizedAccessException or IOException){Thread.Sleep(120+i*50);}
        }
    }
}

public sealed class Vault
{
    public const string VersionTag="codex-archive-v1";
    public string Root {get;}
    public string Repo => Path.Combine(Root,"Vault");
    public bool Initialized => File.Exists(Path.Combine(Repo,"config"));
    readonly string keyPath;
    public bool HasExport => File.Exists(keyPath+".saved");
    string? secret;
    public bool Unlocked => secret!=null;
    public Vault(string root)
    {
        Root=Format.Full(root);
        if(!Path.IsPathFullyQualified(root) || Root.StartsWith(@"\\") || Root.Length<4||new DriveInfo(Path.GetPathRoot(Root)!).DriveType==DriveType.Network)
            throw new IOException("请选择本地磁盘上的专用备份文件夹。");
        Format.NoLinks(Repo);
        string uid=Environment.MachineName+"|"+WindowsIdentity.GetCurrent().User?.Value;
        string device=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uid)))[..16];
        keyPath=Path.Combine(Root,"设备解锁",device+".bin");
        Format.NoLinks(Path.GetDirectoryName(keyPath)!);
        if(File.Exists(keyPath))
        {
            try {
                var data=ProtectedData.Unprotect(File.ReadAllBytes(keyPath),null,DataProtectionScope.CurrentUser);
                string key=Encoding.ASCII.GetString(data);
                if(ValidKey(key)) secret=key;
                CryptographicOperations.ZeroMemory(data);
            } catch(CryptographicException){ }
        }
    }
    public string Fingerprint {
        get {
            if(!Initialized)return "disk:"+Destinations.Volume(Root);
            string config=Path.Combine(Repo,"config");
            if(new FileInfo(config).Length>1048576)throw new InvalidDataException("备份库配置异常。");
            return "vault:"+Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(config)));
        }
    }
    static bool ValidKey(string key) => Regex.IsMatch(key,@"\A[A-F0-9]{64}\z");
    public FileStream Lock()
    {
        Format.NoLinks(Root);
        Directory.CreateDirectory(Root);
        try {return new FileStream(Path.Combine(Root,".task.lock"), FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);}
        catch(IOException){ throw new IOException("这个备份库正在使用中。请稍后再试。"); }
    }
    void Remember(string key)
    {
        Format.NoLinks(Path.GetDirectoryName(keyPath)!);
        byte[] data=Encoding.ASCII.GetBytes(key);
        try {
            Format.AtomicWrite(keyPath,ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser),true);
            secret=key;
        } finally {CryptographicOperations.ZeroMemory(data);}
    }
    public void ExportKey(string path)
    {
        if (!Initialized||secret==null) throw new IOException("请先创建或解锁备份。");
        if(Format.Within(path,Root)) throw new IOException("钥匙需要和备份文件夹分开保管。请选择其他位置。");
        Format.NoLinks(Path.GetDirectoryName(Path.GetFullPath(path))!);
        Format.AtomicWrite(path, Encoding.ASCII.GetBytes(secret+"\r\n"));
        if(File.ReadAllText(path).Trim()!=secret) throw new IOException("保存后回读未通过，请换一个位置重试。");
        Format.AtomicWrite(keyPath+".saved",Encoding.UTF8.GetBytes(DateTimeOffset.Now.ToString("O")),true);
    }
    public Task Unlock(string keyFile,CancellationToken ct)=>ReadKey(keyFile,true,ct);
    public Task<KeyProof> VerifyKey(string keyFile,CancellationToken ct)=>ReadKey(keyFile,false,ct);
    async Task<KeyProof> ReadKey(string keyFile,bool remember,CancellationToken ct)
    {
        if(!Initialized)throw new IOException("请选择包含 Vault 的备份文件夹。");
        var id=Fingerprint;
        using var guard=Lock();
        using var file=KeyProof.Open(keyFile);
        string key=new StreamReader(file,Encoding.UTF8,true,1024,true).ReadToEnd().Trim().ToUpperInvariant();
        if(!ValidKey(key))throw new InvalidDataException(L.T("钥匙文件格式不正确。","Invalid recovery key format."));
        using var tmp=new WorkFolder();
        // This operation must never use or replace the cached device secret during verification.
        await Run(tmp.Root,["cat","config"],ct,alternateKey:key,retryLock:false);
        ct.ThrowIfCancellationRequested();
        if(id!=Fingerprint)throw new IOException(L.T("备份库已更换，请重试。","Archive changed. Try again."));
        var proof=new KeyProof(this,id,file);
        if(remember)Remember(key);
        return proof;
    }
    public async Task Ensure(string work,CancellationToken ct)
    {
        Format.NoLinks(Repo);
        if(Initialized)
        {
            if(secret==null)throw new IOException("请先用原电脑保存的恢复钥匙解锁。");
            await Run(work,["cat","config"],ct);
            return;
        }
        if(Directory.Exists(Repo)&&Directory.EnumerateFileSystemEntries(Repo).Any())
            throw new IOException("备份库缺少配置。请检查盘符和原始文件，未覆盖任何数据。");
        if(Directory.Exists(Path.GetDirectoryName(keyPath)) && Directory.EnumerateFiles(Path.GetDirectoryName(keyPath)!,"*.bin").Any() && secret==null)
            throw new IOException("找到了其他设备的钥匙，但备份库不完整。请确认复制了整个备份文件夹。");
        if(secret==null) Remember(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        await Run(work,["init","--repository-version","2"],ct);
    }
    // Only the pinned engine embedded in the application can receive the repository password.
    static string Materialize(string work)
    {
        string exe=Path.Combine(work,"restic.exe");
        if(!File.Exists(exe))
        {
            using var resource=typeof(Vault).Assembly.GetManifestResourceStream("restic.zip")!;
            using var archive=new ZipArchive(resource,ZipArchiveMode.Read);
            archive.GetEntry("restic_0.20.0_windows_amd64.exe")!.ExtractToFile(exe);
        }
        return exe;
    }
    public async Task<string> Run(string work,string[] args,CancellationToken ct,Action<JsonElement>? onLine=null,string? alternateKey=null,Action<Stream>? streamOutput=null,bool retryLock=true)
    {
        ct.ThrowIfCancellationRequested();
        string key=alternateKey??secret??throw new IOException("请先解锁备份。");
        string exe=Materialize(work);
        using var pinned=File.Open(exe,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(Convert.ToHexString(SHA256.HashData(pinned))!="2683EB2B061F11568B9132AC0242F183BA4B3A0ED7630F1186A57E889C82A0E2")
            throw new InvalidDataException("备份引擎校验未通过。请使用原始程序。");
        var start=new ProcessStartInfo(exe) {
            WorkingDirectory=work, UseShellExecute=false, CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,
            StandardOutputEncoding=Encoding.UTF8, StandardErrorEncoding=Encoding.UTF8 };
        foreach(var name in start.Environment.Keys.Where(n=>n.StartsWith("RESTIC_",StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(name);
        start.Environment["RESTIC_PASSWORD"]=key;
        start.Environment["RESTIC_PROGRESS_FPS"]="2";
        start.Environment["GOMAXPROCS"]="4";
        start.Environment["GOMEMLIMIT"]="700MiB";
        foreach(string arg in new[]{"--repo",Repo,"--no-cache","--json"}.Concat(args))start.ArgumentList.Add(arg);
        using var process=Process.Start(start)??throw new IOException("无法启动备份引擎。");
        process.StandardInput.Close();
        start.Environment.Remove("RESTIC_PASSWORD");
        using var reg=ct.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}});
        var errors=process.StandardError.ReadToEndAsync();
        StringBuilder output=new();
        try{
            if(streamOutput!=null){
                Stream stdout=process.StandardOutput.BaseStream;
                streamOutput(stdout);
                await stdout.CopyToAsync(Stream.Null,ct);
            }
            else while(await process.StandardOutput.ReadLineAsync() is string line)
            {
                if(onLine==null){output.AppendLine(line);continue;}
                if(!line.StartsWith('{'))continue;
                using var json=JsonDocument.Parse(line);
                onLine(json.RootElement);
            }
        }catch{
            try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}
            ct.ThrowIfCancellationRequested();
            throw;
        }finally{
            if(!process.HasExited && ct.IsCancellationRequested) {try{process.Kill(true);}catch(InvalidOperationException){}}
            await process.WaitForExitAsync();
        }
        string error=await errors;
        ct.ThrowIfCancellationRequested();
        if(process.ExitCode!=0) {
            if(process.ExitCode==12||error.Contains("wrong password",StringComparison.OrdinalIgnoreCase))
                throw new IOException("恢复钥匙与备份不匹配。请检查磁盘和钥匙。");
            if(process.ExitCode==11){
                if(retryLock&&args[0]!="unlock"&&streamOutput==null){
                    // After a crash or cancellation restic can identify abandoned locks. Never force unlock.
                    await Run(work,["unlock"],ct,alternateKey:alternateKey,retryLock:false);
                    return await Run(work,args,ct,onLine,alternateKey,retryLock:false);
                }
                throw new IOException("备份库暂被锁定，请确认没有其他任务正在使用它。");
            }
            string detail=error.Replace(key,"[已隐藏]").Trim();
            throw new IOException($"操作未完成（{process.ExitCode}）。"+(process.ExitCode==3?"存在无法读取的文件，本次未计入可恢复版本。":"")+detail[..Math.Min(520,detail.Length)]);
        }
        return output.ToString();
    }
    public async Task<List<Snapshot>> List(CancellationToken ct)
    {
        if(!Initialized || !Unlocked)return [];
        using var tmp=new WorkFolder();
        return await ListAt(tmp.Root,ct);
    }
    public async Task<List<Snapshot>> ListAt(string work,CancellationToken ct)
    {
        string json=await Run(work,["snapshots","--tag",VersionTag],ct);
        using var doc=JsonDocument.Parse(json);
        List<Snapshot> snaps=[];
        foreach(var j in doc.RootElement.EnumerateArray())
        {
            var s=j.GetProperty("summary");
            string id=j.Text("id");
            if(!ValidKey(id.ToUpperInvariant())) throw new InvalidDataException("备份编号无效。");
            snaps.Add(new(id,j.GetProperty("time").GetDateTimeOffset(),s.Long("total_bytes_processed"),
                s.Long("data_added_packed"),(int)s.Long("total_files_processed"),(int)(s.Long("files_new")+s.Long("files_changed")),
                j.Text("hostname"),j.GetProperty("tags").EnumerateArray().Select(t=>t.GetString()!).ToArray()));
        }
        return snaps.OrderByDescending(s=>s.Time).ToList();
    }
    public async Task<Vault> CopyTo(string target,Sources source,IProgress<Step> report,CancellationToken ct)
    {
        if(!Initialized||secret==null)throw new IOException("请先创建或解锁备份。");
        if(!HasExport)throw new IOException("请先在恢复钥匙页面另存钥匙。");
        target=Format.Full(target);
        if(Format.Within(target,Root)||Format.Within(Root,target))throw new IOException("请选择原备份以外的独立空文件夹。");
        Destinations.ValidateNew(target,source,true);
        using var guard=Lock();
        var id=Guid.NewGuid().ToString("N");
        var stage=Path.Combine(target,".copy-"+id);
        string temp=Path.Combine(stage,"Vault");
        string final=Path.Combine(target,"Vault");
        // Repository data only. No user key export, settings, app or arbitrary files next to Vault.
        var files=new List<FileInfo>();
        var todo=new Stack<DirectoryInfo>();
        todo.Push(new DirectoryInfo(Repo));
        while(todo.TryPop(out var folder)){
            ct.ThrowIfCancellationRequested();
            foreach(var entry in folder.EnumerateFileSystemInfos()){
                if(entry.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("备份目录包含链接。");
                if(entry is DirectoryInfo sub){
                    if(sub.Parent!.FullName==Repo&&sub.Name=="locks")continue;
                    todo.Push(sub);
                }else if(entry is FileInfo file)files.Add(file);
            }
        }
        long total=files.Sum(x=>x.Length),done=0;
        Format.RequireSpace(target,total+(16L<<20));
        Directory.CreateDirectory(Path.Combine(temp,"locks"));
        try {
            using(var work=new WorkFolder()){
                string[] before=(await ListAt(work.Root,ct)).Select(x=>x.Id).Order().ToArray();
                if(before.Length==0)throw new IOException("未找到可复制的备份版本。");
                long last=0;
                foreach(var file in files){
                    ct.ThrowIfCancellationRequested();
                    string to=Path.Combine(temp,Path.GetRelativePath(Repo,file.FullName));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    using(var input=file.OpenRead())
                    using(var output=new FileStream(to,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true))
                        await input.CopyToAsync(output,ct);
                    done+=file.Length;
                    if(Environment.TickCount64-last>200||done==total){
                        report.Report(new("复制已有备份",Format.Size(done)+" / "+Format.Size(total),.5*done/Math.Max(1,total)));
                        last=Environment.TickCount64;
                    }
                }
                var copy=new Vault(stage){secret=secret};
                string[] after=(await copy.ListAt(work.Root,ct)).Select(x=>x.Id).Order().ToArray();
                if(!before.SequenceEqual(after))throw new InvalidDataException("备份版本不一致，未切换目录。");
                await copy.Check(report,ct);
            }
            ct.ThrowIfCancellationRequested();
            Format.NoLinks(target);
            if(Directory.EnumerateFileSystemEntries(target).Any(f=>f!=stage))throw new IOException("目标目录有其他文件，未切换目录。");
            Directory.Move(temp,final);
            var destination=new Vault(target);
            var protectedVersions=Storage.Pins(this);
            if(protectedVersions.Count!=0)Storage.WritePins(destination,protectedVersions);
            destination.Remember(secret);
            Format.AtomicWrite(destination.keyPath+".saved",Encoding.UTF8.GetBytes(DateTimeOffset.Now.ToString("O")));
            return destination;
        }finally{
            if(Directory.Exists(stage)&&Format.Within(stage,target)&&Path.GetFileName(stage)==".copy-"+id)Directory.Delete(stage,true);
        }
    }
    public async Task Check(IProgress<Step> report,CancellationToken ct,VerificationReport? details=null)
    {
        using var guard=Lock();
        await CheckLocked(report,ct,details);
    }
    internal async Task CheckLocked(IProgress<Step> report,CancellationToken ct,VerificationReport? details=null)
    {
        using var tmp=new WorkFolder();
        var result=details??new VerificationReport();
        report.Report(new("完整校验","正在核对备份版本和数据包…"));
        if(details!=null){
            details.Capture(this,await ListAt(tmp.Root,ct),ct);
            string listing=await Run(tmp.Root,["list","packs"],ct);
            string[] packs=listing.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            if(packs.All(p=>ValidKey(p.ToUpperInvariant())))details.Packs=packs.Length;
        }
        report.Report(new("完整校验","正在读取备份库中的每个数据块…"));
        await Run(tmp.Root,["check","--read-data"],ct,j=>{
            if(j.Text("message_type")=="summary")result.Summary(j);
            else if(j.TryGetProperty("percent_done",out var frac))report.Report(new("完整校验","校验所有版本的数据块",frac.GetDouble()));
        });
        if(result.Errors!=0||result.HasIssues)throw new InvalidDataException("未收到通过校验的完整结果。");
        if(details!=null&&(details.Scope.Length==0||details.Scope!=VerificationReport.ScopeOf(this,await ListAt(tmp.Root,ct),ct))){
            details.Outcome=CheckOutcome.Changed;
            throw new IOException("校验期间备份内容已变化。");
        }
    }
}

public sealed class KeyProof
{
    readonly string root,identity;
    readonly byte[] digest;
    public string FilePath {get;}
    public DateTimeOffset Verified {get;}=DateTimeOffset.Now;
    internal static FileStream Open(string file){
        if(!Settings.LocalPath(file))throw new IOException(L.T("请选择本机钥匙文件。","Select a local key file."));
        Format.NoLinks(Path.GetDirectoryName(file)!);
        if(!File.Exists(file))throw new FileNotFoundException(L.T("找不到钥匙文件。","Key file not found."));
        if((File.GetAttributes(file)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)throw new IOException(L.T("请选择原始文件。","Select the original file."));
        var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length<=512)return stream;
        stream.Dispose();throw new InvalidDataException(L.T("请选择恢复钥匙文件。","Choose a recovery key file."));
    }
    internal KeyProof(Vault vault,string id,FileStream f){
        FilePath=f.Name;root=vault.Root;identity=id;f.Position=0;digest=SHA256.HashData(f);
    }
    public bool Current(Vault vault){
        try{
            if(vault.Root!=root||vault.Fingerprint!=identity)return false;
            using var f=Open(FilePath);
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(f),digest);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){return false;}
    }
}
