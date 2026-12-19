using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;

public enum ReleaseState { NotConfigured, NoRelease, Newer, Current, Ahead, Offline, Timeout, Limited, Failed }
public record ReleaseInfo(ReleaseState State,Version? Version=null,DateTimeOffset? Published=null,string Notes="",string Tag="",string[]? Assets=null,DateTimeOffset? RetryAt=null);
public record SignedRelease(string Repository,string Version,string Asset,long Bytes,string Sha256,string ExecutableSha256);

// Keep automatic check results separate from preferences, even across parallel app launches.
sealed record UpdateHistory(string? Notified=null,DateTimeOffset? RetryAt=null)
{
    public static UpdateHistory Read(string prefs){
        string path=Path.ChangeExtension(prefs,"updates.json");
        try{
            if(File.Exists(path)&&new FileInfo(path) is {LinkTarget:null,Length:<=4096}){
                Format.NoLinks(path);
                return JsonSerializer.Deserialize<UpdateHistory>(File.ReadAllBytes(path))??new();
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException){ }
        return new();
    }
    public void Save(string prefs){
        string path=Path.ChangeExtension(prefs,"updates.json");
        try{
            Format.NoLinks(path);
            Format.AtomicWrite(path,JsonSerializer.SerializeToUtf8Bytes(this),true);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){ }
    }
}

public sealed class Updates(string repository,string publicKey,Version current,HttpClient client)
{
    public static readonly Version Installed=new(typeof(Updates).Assembly.GetName().Version!.ToString(3));
    public static readonly string[] Files=["Codex备份助手.exe","先读我.txt","使用说明.txt","English Guide.txt","第三方许可.txt"];
    public const long ZipLimit=256L<<20;
    public bool Configured=>Regex.IsMatch(repository,@"\A[\w-]{1,39}/[\w.-]{1,100}\z",RegexOptions.ECMAScript)
        &&!repository.EndsWith("/.")&&!repository.EndsWith("/..")&&!string.IsNullOrWhiteSpace(publicKey);
    public static HttpClient CreateClient()=>new(new HttpClientHandler{
        AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false
    }){Timeout=TimeSpan.FromSeconds(25)};
    public static Version? Stable(string tag){
        if(!Regex.IsMatch(tag,@"\Av?(?:0|[1-9]\d{0,7})\.(?:0|[1-9]\d{0,7})\.(?:0|[1-9]\d{0,7})\z"))return null;
        return Version.TryParse(tag.TrimStart('v'),out var v)?v:null;
    }
    public static string Asset(Version version)=>"CodexBackup-"+version+"-win-x64.zip";
    public static string ReadableNotes(string body,bool english){
        // The official bilingual release uses a separate English heading. Render as inert text.
        body=body.Replace("\r","");
        var sections=Regex.Split(body,@"(?im)^#{1,4}[ \t]+English[ \t]*$");
        if(sections.Length==2&&Regex.IsMatch(sections[0],@"[\u4e00-\u9fff]")&&!string.IsNullOrWhiteSpace(sections[1]))
            body=sections[english?1:0];
        body=Regex.Replace(body,@"\[([^\]\n]+)\]\(https?://[^\n)]+\)","$1",RegexOptions.NonBacktracking);
        body=Regex.Replace(body,@"(?m)^#{1,6}[ \t]+","").Replace("**","").Replace("`","");
        return Regex.Replace(body,@"(?m)^[ \t]*[-*][ \t]+","•  ").Trim();
    }
    string NamedApi=>"https://api.github.com/repos/"+repository;
    bool Official=>repository==ReleaseSource.Repository;
    string Api=>Official?"https://api.github.com/repositories/"+ReleaseSource.RepositoryId:NamedApi;
    string Assets(string tag)=>"https://github.com/"+repository+"/releases/download/"+tag+"/";
    sealed class RateLimit(DateTimeOffset retryAt):IOException {public DateTimeOffset RetryAt=>retryAt;}
    static DateTimeOffset RetryTime(HttpResponseMessage reply){
        var now=DateTimeOffset.UtcNow;
        var after=reply.Headers.RetryAfter;
        if(after?.Delta is TimeSpan delay&&delay>TimeSpan.Zero&&delay<=DateTimeOffset.MaxValue-now)return now+delay;
        if(after?.Date is DateTimeOffset date&&date>now)return date;
        if(reply.Headers.TryGetValues("X-RateLimit-Reset",out var reset)&&long.TryParse(reset.FirstOrDefault(),out long seconds)
            &&seconds>now.ToUnixTimeSeconds()&&seconds<=DateTimeOffset.MaxValue.ToUnixTimeSeconds())
            return DateTimeOffset.FromUnixTimeSeconds(seconds);
        return now.AddMinutes(1);
    }
    async Task<HttpResponseMessage> Get(Uri uri,bool download,CancellationToken ct){
        for(int redirects=0;redirects<=3;redirects++){
            if(uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!=""||uri.Fragment!=""||
               (redirects==0?uri.Host!=(download?"github.com":"api.github.com"):
                 !download||uri.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com")))
                throw new InvalidDataException("Untrusted host");
            using var request=new HttpRequestMessage(HttpMethod.Get,uri);
            request.Headers.UserAgent.ParseAdd("CodexBackupAssistant/"+current);
            if(!download)request.Headers.Accept.ParseAdd("application/vnd.github+json");
            var reply=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(reply.StatusCode==HttpStatusCode.TooManyRequests||reply.StatusCode==HttpStatusCode.Forbidden&&
                (reply.Headers.RetryAfter!=null||reply.Headers.TryGetValues("X-RateLimit-Remaining",out var remaining)&&remaining.Contains("0"))){
                using(reply)throw new RateLimit(RetryTime(reply));
            }
            if((int)reply.StatusCode is >=300 and <400){
                var next=reply.Headers.Location;reply.Dispose();
                if(next==null||!next.IsAbsoluteUri)throw new InvalidDataException("Invalid redirect");
                uri=next;continue;
            }
            return reply;
        }
        throw new InvalidDataException("Redirect limit");
    }
    static async Task<long> Receive(HttpResponseMessage reply,Stream output,long limit,CancellationToken ct,IProgress<Step>? progress=null){
        reply.EnsureSuccessStatusCode();
        if(reply.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException("Incomplete response");
        var declared=reply.Content.Headers.ContentLength;
        if(declared>limit)throw new InvalidDataException();
        await using var input=await reply.Content.ReadAsStreamAsync(ct);
        byte[] block=new byte[128*1024];long size=0;
        while(await input.ReadAsync(block,ct) is int n&&n>0){
            size+=n;if(size>limit)throw new InvalidDataException("Download exceeds limit");
            await output.WriteAsync(block.AsMemory(0,n),ct);
            progress?.Report(new(L.T("下载签名发行包","Downloading release"),Format.Size(size)+" / "+Format.Size(limit),(double)size/limit));
        }
        ct.ThrowIfCancellationRequested();
        if(size==0||declared.HasValue&&size!=declared)throw new EndOfStreamException();
        return size;
    }
    static async Task<JsonDocument> ReadJson(HttpResponseMessage response,CancellationToken ct){
        using var buffer=new MemoryStream();
        await Receive(response,buffer,2<<20,ct);
        return JsonDocument.Parse(buffer.ToArray());
    }
    async Task<ReleaseInfo> Lookup(string api,CancellationToken ct){
        using var response=await Get(new(api+"/releases/latest"),false,ct);
        if(response.StatusCode==HttpStatusCode.NotFound){
            if(Official&&api==NamedApi)return new(ReleaseState.NoRelease);
            using var repo=await Get(new(NamedApi),false,ct);
            if(!repo.IsSuccessStatusCode)return new(ReleaseState.Failed);
            if(!Official)return new(ReleaseState.NoRelease);
            // Do not follow an owner redirect or rely on a reused repository name.
            using var meta=await ReadJson(repo,ct);
            if(meta.RootElement.Long("id")!=ReleaseSource.RepositoryId||meta.RootElement.Text("full_name")!=repository)
                return new(ReleaseState.Failed);
            return await Lookup(NamedApi,ct);
        }
        using var json=await ReadJson(response,ct);
        var j=json.RootElement;
        if(j.GetProperty("draft").GetBoolean()||j.GetProperty("prerelease").GetBoolean())return new(ReleaseState.NoRelease);
        string tag=j.Text("tag_name");
        if(Stable(tag) is not Version version||!j.GetProperty("published_at").TryGetDateTimeOffset(out var when)||
           Official&&j.Text("html_url")!=ReleaseSource.Website+"/releases/tag/"+tag)return new(ReleaseState.Failed);
        string notes=j.Text("body");
        var assets=j.GetProperty("assets").EnumerateArray().Where(a=>a.Text("browser_download_url")==Assets(tag)+a.Text("name")&&a.Text("state")=="uploaded").Select(a=>a.Text("name")).ToArray();
        var state=version>current?ReleaseState.Newer:version<current?ReleaseState.Ahead:ReleaseState.Current;
        return new(state,version,when,notes[..Math.Min(notes.Length,18000)],tag,assets);
    }
    public async Task<ReleaseInfo> Check(CancellationToken ct){
        if(!Configured)return new(ReleaseState.NotConfigured);
        using var timer=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timer.CancelAfter(TimeSpan.FromSeconds(25));
        try{
            return await Lookup(Api,timer.Token);
        }catch(RateLimit e){return new(ReleaseState.Limited,RetryAt:e.RetryAt);}
        catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
        catch(Exception e)when(e is OperationCanceledException or HttpRequestException {StatusCode:HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout}){return new(ReleaseState.Timeout);}
        catch(HttpRequestException e)when(e.StatusCode==null){return new(ReleaseState.Offline);}
        catch(Exception e)when(e is IOException or InvalidDataException or JsonException or HttpRequestException or InvalidOperationException or KeyNotFoundException or FormatException){return new(ReleaseState.Failed);}
    }
    public bool Complete(ReleaseInfo info)=>Configured&&info.State==ReleaseState.Newer&&info.Version!=null&&info.Version>current&&Stable(info.Tag)==info.Version&&
        new[]{"release-manifest.json","release-manifest.sig",Asset(info.Version)}.All(x=>info.Assets?.Count(y=>x==y)==1);
    public async Task<ReleasePackage> Download(ReleaseInfo info,IProgress<Step> progress,CancellationToken ct){
        if(!Complete(info))throw new InvalidDataException("Missing signed release assets");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromMinutes(15));
        var token=timeout.Token;
        async Task<byte[]> Small(string name){
            using var r=await Get(new(Assets(info.Tag)+name),true,token);
            using var memory=new MemoryStream();await Receive(r,memory,32768,token);return memory.ToArray();
        }
        byte[] data=await Small("release-manifest.json"),sig=await Small("release-manifest.sig");
        using var key=RSA.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey),out _);
        if(key.KeySize<3072||!key.VerifyData(data,sig,HashAlgorithmName.SHA256,RSASignaturePadding.Pss))throw new CryptographicException("Invalid release signature");
        var release=JsonSerializer.Deserialize<SignedRelease>(data)??throw new InvalidDataException();
        if(release.Repository!=repository||release.Version!=info.Version!.ToString()||release.Asset!=Asset(info.Version)||
            release.Bytes is <=0 or >ZipLimit||!Regex.IsMatch(release.Sha256??"",@"\A[A-F0-9]{64}\z")||
            !Regex.IsMatch(release.ExecutableSha256??"",@"\A[A-F0-9]{64}\z"))throw new InvalidDataException("Unmatched manifest");
        var package=new ReleasePackage(release);
        try{
            using var r=await Get(new(Assets(info.Tag)+release.Asset),true,token);
            using(var output=new FileStream(package.Archive,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                if(await Receive(r,output,release.Bytes,token,progress)!=release.Bytes)throw new EndOfStreamException();
                output.Position=0;
                if(Convert.ToHexString(await SHA256.HashDataAsync(output,token))!=release.Sha256)throw new InvalidDataException("Package hash mismatch");
            }
            await package.Unpack(token);return package;
        }catch{package.Dispose();throw;}
    }
}

public sealed class ReleasePackage(SignedRelease manifest):IDisposable
{
    readonly WorkFolder workspace=new();
    internal string Archive=>Path.Combine(workspace.Root,"update.zip");
    public string Version=>manifest.Version;
    public string Hash=>manifest.ExecutableSha256;
    public void Dispose()=>workspace.Dispose();
    readonly Dictionary<string,string> hashes=[];
    public static string Digest(string path){
        using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f));
    }
    internal async Task Unpack(CancellationToken ct){
        using var stream=File.OpenRead(Archive);
        if(Convert.ToHexString(await SHA256.HashDataAsync(stream,ct))!=manifest.Sha256)throw new InvalidDataException();
        stream.Position=0;
        using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
        if(zip.Entries.Count!=Updates.Files.Length)throw new InvalidDataException();
        foreach(var file in zip.Entries){
            string name=file.FullName;
            if(!Updates.Files.Contains(name)||hashes.ContainsKey(name)||(file.ExternalAttributes&0x400)!=0||
                (file.ExternalAttributes&0xf0000000)==0xa0000000||file.Length is <=0||file.Length>(name.EndsWith(".exe")?Updates.ZipLimit:4<<20))
                throw new InvalidDataException("Unexpected archive entry");
            string target=Path.Combine(workspace.Root,name);
            using var input=file.Open();
            await using var output=new FileStream(target,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
            var bytes=new byte[131072];
            while(await input.ReadAsync(bytes,ct) is int read&&read>0){
                if(output.Length+read>file.Length)throw new InvalidDataException();
                await output.WriteAsync(bytes.AsMemory(0,read),ct);
            }
            if(output.Length!=file.Length)throw new EndOfStreamException();
            output.Position=0;hashes[name]=Convert.ToHexString(await SHA256.HashDataAsync(output,ct));
        }
        var exe=Path.Combine(workspace.Root,Updates.Files[0]);
        if(hashes[Updates.Files[0]]!=Hash||FileVersionInfo.GetVersionInfo(exe).ProductVersion!=Version)
            throw new InvalidDataException("Wrong executable");
    }
    public string Install(string parent,Sources src,Vault vault,CancellationToken ct){
        if(hashes.Count!=Updates.Files.Length||!Settings.LocalPath(parent)||!Destinations.Ready(parent)||
           !Directory.Exists(parent)||Format.Within(parent,src.Home)||Format.Within(parent,src.Agents)||Format.Within(parent,vault.Root))throw new IOException();
        Format.NoLinks(parent);
        for(var node=new DirectoryInfo(parent);node!=null;node=node.Parent)
            if(File.Exists(Path.Combine(node.FullName,"Vault","config"))||node.Name is "Codex恢复钥匙" or "设备解锁" or ".codex" or ".agents")throw new IOException();
        var dest=Path.Combine(parent,"CodexBackup-"+Version);
        if(Path.Exists(dest))throw new IOException(L.T("版本文件夹已存在，请另选位置。","Version folder exists. Choose another location."));
        string stage=Path.Combine(parent,".CodexUpdate-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try{
            foreach(var name in Updates.Files){
                ct.ThrowIfCancellationRequested();
                string path=Path.Combine(stage,name);
                File.Copy(Path.Combine(workspace.Root,name),path,false);
                if(Digest(path)!=hashes[name])throw new InvalidDataException();
            }
            ct.ThrowIfCancellationRequested();Directory.Move(stage,dest);
            return Path.Combine(dest,Updates.Files[0]);
        }finally{if(Directory.Exists(stage)&&Format.Within(stage,parent))Directory.Delete(stage,true);}
    }
}

public record PreviousBuild(string Path,string Hash,string Version)
{
    static string FileFor(string prefs,string current)=>System.IO.Path.Combine(System.IO.Path.GetDirectoryName(prefs)!,
        "Rollback",VerificationReport.Hash(Format.Full(current).ToUpperInvariant())+".bin");
    public static PreviousBuild? Read(string prefs,string current){
        try{
            string file=FileFor(prefs,current);
            if(!File.Exists(file)||new FileInfo(file).Length>65000)return null;
            return JsonSerializer.Deserialize<PreviousBuild>(ProtectedData.Unprotect(File.ReadAllBytes(file),
                Encoding.UTF8.GetBytes(Format.Full(current)),DataProtectionScope.CurrentUser));
        }catch(Exception){return null;}
    }
    public void Save(string prefs,string current){
        string file=FileFor(prefs,current);Format.NoLinks(System.IO.Path.GetDirectoryName(file)!);
        Format.AtomicWrite(file,ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this),Encoding.UTF8.GetBytes(Format.Full(current)),DataProtectionScope.CurrentUser),true);
    }
    static string EventName(Guid id)=>@"Local\EVEING.CodexBackup.Ready."+id.ToString("N");
    public static void Ready(string[] args){
        if(args is not ["--upgrade-ready",var name]||!Guid.TryParseExact(name,"N",out var id))return;
        try{using var signal=EventWaitHandle.OpenExisting(EventName(id));signal.Set();}
        catch(Exception e)when(e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException){}
    }
    public async Task<bool> TryStart(){
        Format.NoLinks(System.IO.Path.GetDirectoryName(Path)!);
        if(!File.Exists(Path)||File.GetAttributes(Path).HasFlag(FileAttributes.ReparsePoint))return false;
        using var file=File.OpenRead(Path);
        if(Convert.ToHexString(await SHA256.HashDataAsync(file))!=Hash||FileVersionInfo.GetVersionInfo(Path).ProductVersion!=Version)return false;
        var id=Guid.NewGuid();
        using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,EventName(id));
        using var next=Process.Start(new ProcessStartInfo(Path){UseShellExecute=false,WorkingDirectory=System.IO.Path.GetDirectoryName(Path)!,
            ArgumentList={"--upgrade-ready",id.ToString("N")}});
        if(next==null)return false;
        return await Task.Run(()=>{
            for(int i=0;i<360&&!next.HasExited;i++)if(ready.WaitOne(250))return !next.HasExited;
            // Never kill a slow child. The old copy stays available unless startup is confirmed.
            return false;
        });
    }
}
