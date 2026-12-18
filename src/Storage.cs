using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;
public record SpaceUse(long Disk,long Logical,long? Packed,long? Uncompressed){
    public long? Deduplication=>Uncompressed.HasValue&&Uncompressed<=Logical?Logical-Uncompressed:null;
}
public record VersionDelta(long Added,long Changed,long Removed,List<string> Files);
public record CleanupPlan(string Scope,string[] Remove,int Keep,long? Reclaim,long? Repack);

public static class Storage
{
    static string PinnedFile(Vault vault)=>Path.Combine(vault.Root,".eveing-keep-v1.json");
    public static HashSet<string> Pins(Vault vault){
        string path=PinnedFile(vault);Format.NoLinks(vault.Root);
        try{
            var attr=File.GetAttributes(path);
            if((attr&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0||new FileInfo(path).Length>16*1024*1024)throw new InvalidDataException();
        }catch(FileNotFoundException){return [];}
        var result=JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllBytes(path));
        if(result==null||result.Any(id=>id==null||!Regex.IsMatch(id,@"\A[0-9a-f]{64}\z")))throw new InvalidDataException(L.T("版本保护记录异常，已停止清理。","Protection records unreadable. Cleanup blocked."));
        return result;
    }
    internal static void WritePins(Vault v,HashSet<string> ids)=>Format.AtomicWrite(PinnedFile(v),JsonSerializer.SerializeToUtf8Bytes(ids.Order()),true);
    public static async Task Protect(Vault v,string id,bool protect,CancellationToken ct){
        using var guard=v.Lock();
        if(!(await v.List(ct)).Any(x=>x.Id==id))throw new IOException();
        var pinned=Pins(v);
        if(protect)pinned.Add(id);else pinned.Remove(id);
        ct.ThrowIfCancellationRequested();WritePins(v,pinned);
        if(!Pins(v).SetEquals(pinned))throw new IOException();
    }
    public static long Used(Vault v,CancellationToken ct){
        Format.NoLinks(v.Repo);long bytes=0;
        var opts=new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=false,AttributesToSkip=FileAttributes.ReparsePoint};
        foreach(var file in new DirectoryInfo(v.Repo).EnumerateFiles("*",opts)){ct.ThrowIfCancellationRequested();bytes+=file.Length;}
        return bytes;
    }
    public static async Task<SpaceUse> Measure(Vault v,CancellationToken ct){
        using var guard=v.Lock();using var tmp=new WorkFolder();
        var versions=await v.ListAt(tmp.Root,ct);
        long actual=Used(v,ct),logical=versions.Sum(x=>x.Bytes);
        string stats=await v.Run(tmp.Root,["stats","--mode","raw-data","--tag",Vault.VersionTag],ct);
        using var json=JsonDocument.Parse(stats);
        var root=json.RootElement;
        if(root.Long("snapshots_count")!=versions.Count)return new(actual,logical,null,null);
        long? Size(string name)=>root.TryGetProperty(name,out var s)&&s.TryGetInt64(out var value)&&value>=0?value:null;
        return new(actual,logical,Size("total_size"),Size("total_uncompressed_size"));
    }
    public static async Task<VersionDelta> Compare(Vault v,string a,string b,CancellationToken ct){
        using var guard=v.Lock();using var tmp=new WorkFolder();
        var versions=await v.ListAt(tmp.Root,ct);
        if(a==b||versions.Count(x=>x.Id==a||x.Id==b)!=2)throw new InvalidDataException();
        var files=new List<string>();VersionDelta? result=null;
        await v.Run(tmp.Root,["diff",a,b],ct,j=>{
            if(j.Text("message_type")=="change"&&files.Count<1000)
                files.Add(j.Text("modifier")+"   "+Portable.Clean(j.Text("path")));
            if(j.Text("message_type")=="statistics"&&j.Text("source_snapshot")==a&&j.Text("target_snapshot")==b)
                result=new(j.GetProperty("added").Long("files"),j.Long("changed_files"),j.GetProperty("removed").Long("files"),files);
        });
        return result??throw new InvalidDataException();
    }
    public static bool CanRemove(Snapshot v,IReadOnlyList<Snapshot> all,HashSet<string> pins)=>
        !pins.Contains(v.Id)&&v.Id!=all.FirstOrDefault()?.Id&&v.Id!=all.FirstOrDefault(x=>!x.Tags.Contains(Backup.MindTag))?.Id;
    static string Scope(Vault v,List<Snapshot> list,HashSet<string> pinned,string[] selected,CancellationToken ct){
        if(!v.Unlocked||!v.Initialized||selected.Length is <1 or >300||selected.Distinct().Count()!=selected.Length||
            list.Count(x=>selected.Contains(x.Id)&&CanRemove(x,list,pinned))!=selected.Length)
            throw new InvalidDataException(L.T("选择无效、受保护或已变化，未清理。","Selection changed or protected. Nothing removed."));
        string fingerprint=VerificationReport.ScopeOf(v,list,ct);
        if(fingerprint.Length==0)throw new IOException();
        return VerificationReport.Hash(v.Root+fingerprint+string.Join(",",pinned.Order())+"|"+string.Join(",",selected));
    }
    public static async Task<CleanupPlan> Preview(Vault v,IEnumerable<string> selection,CancellationToken ct){
        using var guard=v.Lock();using var temp=new WorkFolder();
        var before=await v.ListAt(temp.Root,ct);var selected=selection.ToArray();
        string id=Scope(v,before,Pins(v),selected,ct);long? bytes=null,repack=null;
        await v.Run(temp.Root,["forget","--dry-run","--prune",..selected],ct,row=>{
            if(row.Text("message_type")!="summary"||!row.TryGetProperty("bytes",out var stats))return;
            if(stats.TryGetProperty("remove_total",out var size)&&size.TryGetInt64(out long value)&&value>=0)bytes=value;
            if(stats.TryGetProperty("repack",out var n)&&n.TryGetInt64(out long needed)&&needed>=0)repack=needed;
        });
        if(id!=Scope(v,await v.ListAt(temp.Root,ct),Pins(v),selected,ct))throw new IOException();
        return new(id,selected,before.Count-selected.Length,bytes,repack);
    }
    public static async Task Clean(Vault v,CleanupPlan plan,IProgress<Step> reporter,CancellationToken ct,Action committing){
        using var guard=v.Lock();using var temp=new WorkFolder();
        var selected=plan.Remove.ToArray();
        var before=await v.ListAt(temp.Root,ct);
        void AssertScope(){
            if(Scope(v,before,Pins(v),selected,ct)!=plan.Scope)throw new IOException(L.T("预览已过期，请重新核对。","Preview expired. Review again."));
        }
        AssertScope();
        if(plan.Repack is long needed&&needed>0)Format.RequireSpace(v.Root,needed+(32L<<20));
        await v.CheckLocked(reporter,ct);
        AssertScope();ct.ThrowIfCancellationRequested();
        committing();ct.ThrowIfCancellationRequested();
        // Once forget starts, don't interrupt the repack of shared data.
        reporter.Report(new(L.T("清理历史版本","Removing versions"),L.T("正在整理数据块，请勿断开磁盘。","Repacking shared data. Keep the drive connected.")));
        await v.Run(temp.Root,["forget","--prune",..selected],CancellationToken.None,retryLock:false);
        var kept=await v.ListAt(temp.Root,CancellationToken.None);
        if(!kept.Select(x=>x.Id).Order().SequenceEqual(before.Where(x=>!selected.Contains(x.Id)).Select(x=>x.Id).Order()))
            throw new InvalidDataException("保留版本清单异常。");
    }
}
