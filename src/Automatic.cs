using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;

public enum Trigger { Daily,Weekly,Startup,Connect }
public enum AutoOutcome { Waiting,Running,Completed,Unavailable,Cancelled,Failed,CheckIncomplete,Notes }
public record AutoPlan(Trigger When,int Minute,DayOfWeek Day,bool Login,string Root,string Identity,string Volume,string Source,string Scope)
{
    static string SourceStamp(Sources source,Settings prefs)=>
        VerificationReport.Hash(string.Join('|',new[]{source.Profile,source.Home,Destinations.Volume(source.Home),prefs.Images.ToString(),prefs.Rules.ToString(),
            prefs.SelectedFor??""}.Concat(prefs.Selected.Select(x=>x+"|"+Destinations.Volume(x))).Concat(prefs.Excluded)));
    public static AutoPlan Bind(Trigger when,int minute,DayOfWeek day,bool login,Vault v,Sources s,Settings prefs){
        var value=new AutoPlan(when,minute,day,login,v.Root,v.Fingerprint,Destinations.Volume(v.Root),s.Home,SourceStamp(s,prefs));
        if(minute is <0 or >=1440||!value.Safe(v,s,prefs))throw new IOException(L.T("先完成一次本机完整备份，并检查来源、工程和解锁状态。","Make a full backup from this PC first and review the source, projects and unlock state."));
        return value;
    }
    public bool Online()=>Destinations.Ready(Root)&&Volume==Destinations.Volume(Root)&&File.Exists(Path.Combine(Root,"Vault","config"));
    public bool Safe(Vault v,Sources s,Settings prefs){
        if(!Enum.IsDefined(When)||Minute is <0 or >=1440||!Enum.IsDefined(Day)||!Settings.LocalPath(Root)||v.Root!=Root||
           prefs.Destination!=Root||prefs.Identity!=Identity||s.Home!=Source||prefs.LastSource!=Source||!v.Initialized||!v.Unlocked||
           !Regex.IsMatch(Volume??"",@"\A[0-9A-F]{8}\z")||!Online()||v.Fingerprint!=Identity||
           !Directory.Exists(s.Home)||Scope!=SourceStamp(s,prefs)||prefs.Selected.Length>0&&(prefs.SelectedFor!=s.Home||prefs.Selected.Any(x=>!Directory.Exists(x))))return false;
        Format.NoLinks(v.Repo);Format.NoLinks(s.Home);return true;
    }
    public string? Slot(DateTime now,long uptimeMs,bool connected,AutoRecord record){
        string day=now.ToString("yyyyMMdd",CultureInfo.InvariantCulture);
        return When switch {
            Trigger.Daily when now.TimeOfDay.TotalMinutes>=Minute=>"d"+day,
            Trigger.Weekly when now.DayOfWeek==Day&&now.TimeOfDay.TotalMinutes>=Minute=>"w"+day,
            Trigger.Startup=>"s"+((new DateTimeOffset(now).ToUnixTimeMilliseconds()-uptimeMs+150000)/300000),
            Trigger.Connect when connected&&!record.Present=>"c"+day+"-"+record.Cycle,
            _=>null
        };
    }
}
public sealed class AutoRecord
{
    public string Slot {get;set;}="";
    public DateTimeOffset? Time {get;set;}
    public AutoOutcome Result {get;set;}
    public bool Present {get;set;}=true;
    public long Cycle {get;set;}
    public long Added {get;set;}
}
public sealed class Automatic(string prefsPath,AutoPlan plan)
{
    string PathName=>Path.Combine(Path.GetDirectoryName(prefsPath)!,"Automatic",VerificationReport.Hash(plan.Root+plan.Identity+plan.Source)+".json");
    public AutoRecord Read(){
        Format.NoLinks(Path.GetDirectoryName(PathName)!);
        if(!File.Exists(PathName))return new();
        if(new FileInfo(PathName).Length>8192||File.GetAttributes(PathName).HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
        return JsonSerializer.Deserialize<AutoRecord>(File.ReadAllBytes(PathName))??throw new InvalidDataException();
    }
    void Write(AutoRecord status)=>Format.AtomicWrite(PathName,JsonSerializer.SerializeToUtf8Bytes(status),true);
    public static bool Remind(int days,DateTimeOffset? last,DateTimeOffset now)=>days>0&&last!=null&&now-last.Value>=TimeSpan.FromDays(days);
    // Claim once per user, source and library, including across multiple application instances.
    public async Task<AutoRecord?> Tick(Sources source,DateTime now,long uptime,bool connected,IProgress<Step> progress,CancellationToken ct){
        string dir=Path.GetDirectoryName(PathName)!;
        Format.NoLinks(dir);Directory.CreateDirectory(dir);
        FileStream lease;
        try{lease=new FileStream(PathName+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);}
        catch(IOException){return null;}
        using(lease){
            var prefs=Settings.Read(prefsPath);
            if(prefs.Automatic!=plan||prefs.Identity!=plan.Identity||prefs.Destination!=plan.Root)return null;
            var record=Read();
            if(plan.When==Trigger.Connect&&!connected){
                if(record.Present){record.Present=false;record.Cycle++;Write(record);}
                return null;
            }
            var slot=plan.Slot(now,uptime,connected,record);
            if(slot==null||slot==record.Slot)return null;
            record.Slot=slot;record.Time=new DateTimeOffset(now);record.Present=connected;record.Added=0;
            record.Result=AutoOutcome.Running;Write(record);
            try{
                var v=new Vault(plan.Root);
                if(!connected||!plan.Safe(v,source,prefs)||!(await v.List(ct)).Any(x=>!x.Tags.Contains(Backup.MindTag))){
                    record.Result=AutoOutcome.Unavailable;
                }else{
                    ct.ThrowIfCancellationRequested();
                    var result=await new Backup(v,source,prefs).Create(prefs.Selected,progress,ct,omitted:prefs.Excluded,automatic:plan);
                    record.Added=result.Version.Added;
                    record.Result=result.Info.Notes.Count>0||result.Info.ParseErrors>0?AutoOutcome.Notes:AutoOutcome.Completed;
                    if(prefs.VerifyAfterBackup&&!result.Unchanged){
                        var journal=new VerificationJournal(prefsPath,v,plan.Identity);
                        var verify=await journal.Verify(v,true,progress,ct);
                        if(!journal.Saved||verify.Outcome!=CheckOutcome.Passed)record.Result=AutoOutcome.CheckIncomplete;
                    }
                }
            }catch(OperationCanceledException){record.Result=AutoOutcome.Cancelled;}
            catch(Exception){record.Result=AutoOutcome.Failed;}
            record.Time=DateTimeOffset.Now;Write(record);return record;
        }
    }
}
