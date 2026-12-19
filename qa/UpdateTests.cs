using CodexVault;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Diagnostics;

static partial class RevisionTests
{
    sealed class Simulated(Func<HttpRequestMessage,HttpResponseMessage> reply):HttpMessageHandler{
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){
            cancellationToken.ThrowIfCancellationRequested();return Task.FromResult(reply(request));
        }
    }
    sealed class Interrupt(CancellationTokenSource interrupt):IProgress<Step>{
        public void Report(Step step)=>interrupt.Cancel();
    }
    static async Task OfficialChecks(){
        var urls=new List<string>();
        const string api="https://api.github.com/repositories/1502391552/releases/latest";
        const string named="https://api.github.com/repos/eveing-stack/EVEING-CodexBackup";
        const string home="https://github.com/eveing-stack/EVEING-CodexBackup";
        string mode="normal";
        using var client=new HttpClient(new Simulated(req=>{
            var url=req.RequestUri!.AbsoluteUri;urls.Add(url);
            if(req.Method!=HttpMethod.Get||req.Content!=null||req.Headers.Authorization!=null||req.Headers.Contains("Cookie"))throw new Exception("unexpected public request");
            if(mode=="timeout")throw new TaskCanceledException();
            if(mode=="no-access")return new(HttpStatusCode.Forbidden);
            if(mode=="408")return new(HttpStatusCode.RequestTimeout);
            if(mode=="redirect"){
                var redirected=new HttpResponseMessage(HttpStatusCode.MovedPermanently);
                redirected.Headers.Location=new("https://api.github.com/repositories/1/releases/latest");return redirected;
            }
            if(mode.StartsWith("limit")){
                var limited=new HttpResponseMessage(mode=="limit429"?HttpStatusCode.TooManyRequests:HttpStatusCode.Forbidden);
                var reset=DateTimeOffset.UtcNow.AddMinutes(3);
                if(mode=="limit-delta")limited.Headers.RetryAfter=new(TimeSpan.FromMinutes(3));
                else if(mode=="limit-date")limited.Headers.RetryAfter=new(reset);
                else{
                    limited.Headers.Add("X-RateLimit-Remaining","0");
                    limited.Headers.Add("X-RateLimit-Reset",mode=="limit-bad"?"invalid":reset.ToUnixTimeSeconds().ToString());
                }
                return limited;
            }
            HttpResponseMessage Json(object value)=>new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(value))};
            if(url==named)return Json(new{id=mode=="reused"?1:1502391552,full_name=ReleaseSource.Repository});
            if((mode is "fallback" or "reused" or "empty")&&url==api||mode=="empty"&&url==named+"/releases/latest")return new(HttpStatusCode.NotFound);
            var tag="v1.3.0";string[] files=["release-manifest.json","release-manifest.sig","CodexBackup-1.3.0-win-x64.zip"];
            if(mode=="duplicate")files=[..files,files[0]];
            return Json(new{html_url=(mode=="other"?"https://github.com/other/repo":home)+"/releases/tag/"+tag,
                tag_name=tag,draft=false,prerelease=false,published_at=DateTimeOffset.UtcNow,
                assets=files.Select(n=>new{name=n,state=mode=="partial"?"open":"uploaded",browser_download_url=home+"/releases/download/"+tag+"/"+n})});
        }));
        var updater=new Updates(ReleaseSource.Repository,ReleaseSource.PublicKey,Updates.Installed,client);
        var info=await updater.Check(default);
        Check(urls.SequenceEqual([api])&&updater.Complete(info),"one check pinned to the original numeric repository and renamed assets");
        foreach(string fault in new[]{"duplicate","partial"}){
            mode=fault;Check(!updater.Complete(await updater.Check(default)),fault+" assets never allow an upgrade");
        }
        foreach(string fault in new[]{"other","redirect","reused","no-access"}){
            urls.Clear();mode=fault;
            Check((await updater.Check(default)).State==ReleaseState.Failed&&urls.All(u=>u==api||u==named),fault+" metadata fails closed");
        }
        urls.Clear();mode="fallback";
        Check(updater.Complete(await updater.Check(default))&&urls.SequenceEqual([api,named,named+"/releases/latest"]),"named fallback only after confirming unchanged repository ID");
        mode="empty";Check((await updater.Check(default)).State==ReleaseState.NoRelease,"confirmed repository without a public release");
        foreach(string reason in new[]{"limit429","limit-delta","limit-date","limit-bad"}){
            urls.Clear();mode=reason;var limited=await updater.Check(default);
            double remaining=(limited.RetryAt-DateTimeOffset.UtcNow)?.TotalSeconds??0;
            Check(limited.State==ReleaseState.Limited&&limited.Version==null&&urls.Count==1&&Math.Abs(remaining-(reason=="limit-bad"?60:180))<5,reason+" respects reset time without retry storms");
        }
        foreach(string fault in new[]{"timeout","408"}){
            mode=fault;Check((await updater.Check(default)).State==ReleaseState.Timeout,fault+" classified as a timeout");
        }
        mode="normal";
        using var cts=new CancellationTokenSource();cts.Cancel();
        await Refuse(()=>updater.Check(cts.Token),"cancel check without a false status");
    }
    static async Task UpdateTests(IProgress<Step> progress){
        await OfficialChecks();
        const string repo="example-local/fixture", tag="v1.2.0";
        var dir=Lab("Update");var src=Sources.Resolve(Path.Combine(dir,"profile"),null);
        var vault=new Vault(Path.Combine(dir,"backup"));
        string app=Environment.ProcessPath!;
        var executable=File.ReadAllBytes(app);
        var digest=Convert.ToHexString(SHA256.HashData(executable));
        string built=FileVersionInfo.GetVersionInfo(app).ProductVersion!;
        Check(built=="1.2.0"&&built==Updates.Installed.ToString(),"fixture executable has expected product version");
        Check(ReleaseSource.RepositoryId==1502391552&&ReleaseSource.Website=="https://github.com/eveing-stack/EVEING-CodexBackup"&&
            ReleaseSource.LatestPage==ReleaseSource.Website+"/releases/latest","renamed project, stable numeric ID and download page");
        string bilingual="## 说明\r\n- **备份** [指南](https://example.org/help)\r\n### English\r\n- **Backup** `guide`";
        Check(Updates.ReadableNotes(bilingual,false)=="说明\n•  备份 指南","clean Chinese release notes without raw Markdown links");
        Check(Updates.ReadableNotes(bilingual,true)=="•  Backup guide","English release notes selected");
        Check(Updates.ReadableNotes("A single language",false)=="A single language","preserve single-language notes");
        using var signer=RSA.Create(3072);string pin=Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo());
        string zipName=Updates.Asset(Updates.Installed);List<string> names=["release-manifest.json","release-manifest.sig",zipName];
        string mode="normal";
        byte[] zip=[],manifest=[],sig=[];
        void Assemble(string special=""){
            using var memory=new MemoryStream();
            using(var package=new ZipArchive(memory,ZipArchiveMode.Create,true)){
                foreach(string filename in Updates.Files){
                    var e=package.CreateEntry(special=="traversal"&&filename==Updates.Files[1]?"../a.txt":special=="duplicate"&&filename==Updates.Files[3]?Updates.Files[1]:filename);
                    using var s=e.Open();s.Write(filename.EndsWith(".exe")?executable:Encoding.UTF8.GetBytes("fixture"));
                }
            }
            zip=memory.ToArray();
            manifest=JsonSerializer.SerializeToUtf8Bytes(new SignedRelease(special=="source"?"else/else":repo,special=="version"?"2.1.0":built,
                zipName,zip.Length,Convert.ToHexString(SHA256.HashData(zip)),special=="hash"?new string('0',64):digest));
            sig=signer.SignData(manifest,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
        }
        Assemble();
        int requests=0;
        var visited=new List<string>();
        using var http=new HttpClient(new Simulated(req=>{
            requests++;
            string url=req.RequestUri!.AbsoluteUri;
            visited.Add(url);
            if(req.Method!=HttpMethod.Get||req.Content!=null||req.Headers.Authorization!=null||req.Headers.Contains("Cookie")||url.Contains("?")||
                req.Headers.ToString().Contains(dir))throw new Exception("unexpected request");
            if(mode=="offline")throw new HttpRequestException();
            if(mode=="limited")return new(HttpStatusCode.TooManyRequests);
            if(mode=="failure")return new(HttpStatusCode.BadGateway);
            if(mode=="badjson")return new(HttpStatusCode.OK){Content=new StringContent("{")};
            if(mode=="norepo"||mode=="empty"&&url.EndsWith("/latest"))return new(HttpStatusCode.NotFound);
            if(url.Contains("api.github.com")){
                var release=new{draft=mode=="draft",prerelease=mode=="beta",body="change log",tag_name=mode=="dirty"?"v1.2.0.3":tag,
                    published_at=DateTimeOffset.UtcNow,assets=names.Select(n=>new{name=n,state="uploaded",browser_download_url=(mode=="fake"?"https://example.invalid/":"https://github.com/")+repo+"/releases/download/"+tag+"/"+n})};
                return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(release))};
            }
            var name=System.IO.Path.GetFileName(url);
            if(mode=="redirect"||mode=="unsafe"){
                var res=new HttpResponseMessage(HttpStatusCode.Redirect);
                res.Headers.Location=new Uri(mode=="redirect"?"https://example.invalid/trap":"http://objects.githubusercontent.com/trap");
                return res;
            }
            if(mode=="cdn"&&req.RequestUri.Host=="github.com"){
                var res=new HttpResponseMessage(HttpStatusCode.Redirect);
                res.Headers.Location=new Uri("https://release-assets.githubusercontent.com/demo/"+name);
                return res;
            }
            byte[] data=name==zipName?zip:name.EndsWith(".json")?manifest:sig;
            if(mode=="cut"&&name==zipName)data=data[..^16];
            return new(HttpStatusCode.OK){Content=new ByteArrayContent(data)};
        }));
        Updates Source(string version="1.1.1")=>new(repo,pin,new(version),http);
        Check((await new Updates("","",new(1,0,0),http).Check(default)).State==ReleaseState.NotConfigured&&requests==0,"unconfigured does not connect and cannot claim current");
        Check(Updates.Stable("v1.10.0")>Updates.Stable("v1.9.80")&&Updates.Stable("v2.0.0")>Updates.Stable("1.10.1"),"numeric version comparison");
        Check(new[]{"1.0","2.0.0.0","v01.1.0","v1.2.0-beta","v1.2.3/../","v1.2.3\n"}.All(x=>Updates.Stable(x)==null),"non-stable or unsafe tags blocked");
        foreach(var (state,expected) in new[]{("offline",ReleaseState.Offline),("empty",ReleaseState.NoRelease),("norepo",ReleaseState.Failed),
            ("limited",ReleaseState.Limited),("failure",ReleaseState.Failed),("badjson",ReleaseState.Failed),("beta",ReleaseState.NoRelease),
            ("draft",ReleaseState.NoRelease),("dirty",ReleaseState.Failed)}){
            mode=state;Check((await Source().Check(default)).State==expected,"simulated "+state+" maps to "+expected);
        }
        mode="normal";
        Check((await Source(built).Check(default)).State==ReleaseState.Current,"current version");
        var ahead=Source("1.10.0");
        var earlier=await ahead.Check(default);
        Check(earlier.State==ReleaseState.Ahead&&earlier.Version==Updates.Installed,"distinguish a newer installed version from current stable");
        Check(!ahead.Complete(earlier),"no downgrade offered for older stable");
        int before=requests;
        await Refuse(()=>ahead.Download(earlier,progress,default),"refuse download for older stable");
        Check(requests==before,"downgrade attempt makes no asset requests");
        var service=Source();
        var item=await service.Check(default);
        Check(service.Complete(item)&&item.Notes=="change log"&&item.Published!=null,"trusted repository, notes and date");
        mode="fake";Check(!service.Complete(await service.Check(default)),"foreign browser URLs rejected");
        Check(!service.Complete(item with{Assets=[zipName]})&&!service.Complete(item with{Tag="v2.0.0"}),"missing signature and inconsistent release tag");
        foreach(string fault in new[]{"unsafe","redirect","cut","offline"}){
            mode=fault;await Refuse(()=>service.Download(item,progress,default),"download rejects "+fault);
        }
        mode="normal";sig[1]^=1;
        await Refuse(()=>service.Download(item,progress,default),"invalid release signature");sig[1]^=1;zip[^1]^=1;
        await Refuse(()=>service.Download(item,progress,default),"tampered ZIP hash mismatch");
        foreach(string fault in new[]{"source","version","traversal","duplicate","hash"}){
            Assemble(fault);await Refuse(()=>service.Download(item,progress,default),"signed package rejects "+fault);
        }
        Assemble();
        using var cancel=new CancellationTokenSource();
        await Refuse(()=>service.Download(item,new Interrupt(cancel),cancel.Token),"download cancellation before installation");
        mode="cdn";
        using var verified=await service.Download(item,progress,default);
        Check(!Directory.GetDirectories(dir).Any(),"verified download does not install without confirmation");
        string old=Path.Combine(dir,"previous.exe");Put(old,"original");
        string final=verified.Install(dir,src,vault,default);
        Check(ReleasePackage.Digest(final)==digest&&File.ReadAllText(old)=="original"&&Directory.GetFiles(Path.GetDirectoryName(final)!).Length==5,"signed install side by side with exact allowlist");
        await Refuse(()=>Task.FromResult(verified.Install(dir,src,vault,default)),"never overwrites an installed directory");
        string prefs=Path.Combine(dir,"private","settings.json");
        var back=new PreviousBuild(app,digest,built);back.Save(prefs,final);
        var previous=PreviousBuild.Read(prefs,final);
        Check(previous==back&&PreviousBuild.Read(prefs,old)==null,"rollback link bound to this application path");
        Check(!await (back with{Hash=new string('A',64)}).TryStart(),"altered rollback target blocked");
        Check(!await (back with{Path=old+".missing"}).TryStart(),"missing upgrade target leaves original running");
        Check(await previous!.TryStart(),"real second process signals successful rollback startup");
        Check(visited.All(u=>u.StartsWith("https://api.github.com/repos/"+repo)||u.StartsWith("https://github.com/"+repo+"/releases/download/")||u.StartsWith("https://release-assets.githubusercontent.com/demo/")),
            "only public release requests, no user identifiers or upload");
    }
}
