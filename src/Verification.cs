using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CodexVault;

public enum CheckOutcome { Interrupted, Passed, Issues, Cancelled, Offline, Changed, Incomplete }
public enum ArchiveHealth { Unchecked, Healthy, Issues }

// Only numeric results, dates and an opaque scope digest are kept. No engine messages or paths.
public sealed class VerificationReport
{
    public DateTimeOffset Started {get;set;}=DateTimeOffset.UtcNow;
    public DateTimeOffset? Finished {get;set;}
    public long? ElapsedMs {get;set;}
    public bool Automatic {get;set;}
    public CheckOutcome Outcome {get;set;}
    public string Scope {get;set;}="";
    public int? Versions {get;set;}
    public DateTimeOffset? Oldest {get;set;}
    public DateTimeOffset? Newest {get;set;}
    public int? Packs {get;set;}
    public long? Errors {get;set;}
    public int? BrokenPacks {get;set;}
    public bool IndexIssue {get;set;}

    internal static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    // A different volume, snapshot (including memory-only versions) or modified pack invalidates a pass.
    internal static string ScopeOf(Vault vault,IReadOnlyList<Snapshot> versions,CancellationToken ct=default){
        if(!vault.Initialized||!vault.Unlocked)return "";
        var material=new StringBuilder(Destinations.Volume(vault.Root)).Append('|').Append(vault.Fingerprint);
        foreach(var version in versions.OrderBy(x=>x.Id,StringComparer.Ordinal))material.Append('|').Append(version.Id);
        var options=new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false};
        foreach(var name in new[]{"snapshots","index","data"}){
            var root=Path.Combine(vault.Repo,name);
            Format.NoLinks(root);
            foreach(var f in new DirectoryInfo(root).EnumerateFiles("*",options).OrderBy(f=>f.FullName,StringComparer.OrdinalIgnoreCase)){
                ct.ThrowIfCancellationRequested();
                material.Append('|').Append(Path.GetRelativePath(vault.Repo,f.FullName)).Append('|').Append(f.Length).Append('|').Append(f.LastWriteTimeUtc.Ticks);
            }
        }
        return Hash(material.ToString());
    }
    internal void Capture(Vault vault,List<Snapshot> versions,CancellationToken ct){
        Versions=versions.Count;
        Oldest=versions.LastOrDefault()?.Time;Newest=versions.FirstOrDefault()?.Time;
        Scope=ScopeOf(vault,versions,ct);
    }
    internal void Summary(JsonElement j){
        if(j.TryGetProperty("num_errors",out var n)&&n.TryGetInt64(out long count)&&count>=0)Errors=count;
        if(j.TryGetProperty("broken_packs",out var packs)){
            if(packs.ValueKind==JsonValueKind.Array)BrokenPacks=packs.GetArrayLength();
            else if(packs.ValueKind==JsonValueKind.Null)BrokenPacks=0;
        }
        IndexIssue=j.TryGetProperty("suggest_repair_index",out var repair)&&repair.ValueKind==JsonValueKind.True;
    }
    internal bool HasIssues=>Errors>0||BrokenPacks>0||IndexIssue;
}

// A copied archive can share the original config, but its results belong to its own location.
public sealed class VerificationJournal
{
    readonly string directory;
    readonly string identity;
    public List<VerificationReport> Entries {get;}=[];
    public VerificationReport? Last=>Entries.FirstOrDefault();
    public bool ReadError {get;private set;}
    public bool Saved {get;private set;}=true;
    public bool SameScope {get;private set;}
    public ArchiveHealth Health=>!SameScope||Last==null?ArchiveHealth.Unchecked:
        Last.Outcome==CheckOutcome.Issues&&Last.HasIssues?ArchiveHealth.Issues:
        Last.Outcome==CheckOutcome.Passed&&Last.Finished!=null&&Last.Versions>0&&Last.Errors==0&&!Last.HasIssues?
            ArchiveHealth.Healthy:ArchiveHealth.Unchecked;

    public VerificationJournal(string settingsFile,Vault vault,string id){
        identity=id;
        directory=Path.Combine(Path.GetDirectoryName(settingsFile)!,"Verification",VerificationReport.Hash(id+"\n"+vault.Root.ToUpperInvariant()));
    }
    public bool Covers(Vault vault,IReadOnlyList<Snapshot> versions){
        try{
            return Last?.Scope is {Length:64}&&Last.Versions==versions.Count&&identity==vault.Fingerprint&&
                Last.Scope==VerificationReport.ScopeOf(vault,versions);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){return false;}
    }
    public void Load(Vault vault,IReadOnlyList<Snapshot> versions,bool available){
        Entries.Clear();ReadError=false;SameScope=false;
        try{
            Format.NoLinks(directory);
            if(!Directory.Exists(directory))return;
            foreach(var file in new DirectoryInfo(directory).EnumerateFiles("*.json").OrderByDescending(x=>x.Name,StringComparer.Ordinal)){
                try{
                    if(file.Length>8192||file.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
                    var record=JsonSerializer.Deserialize<VerificationReport>(File.ReadAllBytes(file.FullName));
                    if(record==null||record.Started==default||!Enum.IsDefined(record.Outcome)||record.ElapsedMs<0||record.ElapsedMs>TimeSpan.MaxValue.TotalMilliseconds-1)
                        throw new InvalidDataException();
                    Entries.Add(record);
                }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException){
                    if(Entries.Count==0)ReadError=true;
                }
            }
            SameScope=available&&!ReadError&&Covers(vault,versions);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException){
            ReadError=true;SameScope=false;
        }
    }
    public async Task<VerificationReport> Verify(Vault vault,bool automatic,IProgress<Step> progress,CancellationToken ct)
    {
        var entry=new VerificationReport{Automatic=automatic};
        var timer=Stopwatch.StartNew();
        string file=Path.Combine(directory,$"{entry.Started.UtcTicks:D19}-{Guid.NewGuid():N}.json");
        void Persist(){
            try{
                Format.NoLinks(directory);
                Format.AtomicWrite(file,JsonSerializer.SerializeToUtf8Bytes(entry),true);
                Saved=true;
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Saved=false;}
        }
        SameScope=false;
        Entries.Insert(0,entry);
        Persist(); // an unexpected exit leaves an interrupted attempt, never a passing result
        try{
            if(!vault.Initialized||!Destinations.Ready(vault.Root))entry.Outcome=CheckOutcome.Offline;
            else if(identity!=vault.Fingerprint)entry.Outcome=CheckOutcome.Changed;
            else{
                await vault.Check(progress,ct,entry);
                ct.ThrowIfCancellationRequested();
                entry.Outcome=CheckOutcome.Passed;SameScope=true;
            }
        }catch(OperationCanceledException){entry.Outcome=CheckOutcome.Cancelled;}
        catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or System.ComponentModel.Win32Exception){
            if(!vault.Initialized||!Destinations.Ready(vault.Root))entry.Outcome=CheckOutcome.Offline;
            else if(entry.BrokenPacks>0||entry.IndexIssue){entry.Outcome=CheckOutcome.Issues;SameScope=entry.Scope.Length>0;}
            else if(entry.Outcome!=CheckOutcome.Changed)entry.Outcome=CheckOutcome.Incomplete;
        }finally{
            entry.Finished=DateTimeOffset.UtcNow;
            entry.ElapsedMs=timer.ElapsedMilliseconds;
            Persist();
        }
        return entry;
    }
}
