using System.Text.Json;
namespace CodexVault;
public sealed record RestoreCheck(int Chats,int Documents,int Skills,int Projects,int Files,bool ProjectCountKnown)
{
    public static RestoreCheck Check(string folder,Vault vault,Snapshot chosen,Sources? imported,CancellationToken ct,IProgress<Step>? report=null){
        if(!Restore.Matches(folder,vault.Fingerprint,chosen))throw new InvalidDataException(L.T("请重新提取当前版本。","Extract the selected version again."));
        if(imported==null)Restore.CheckFiles(folder,ct,report);
        return Counts(folder,imported,ct);
    }
    internal static RestoreCheck Counts(string folder,Sources? imported,CancellationToken ct){
        var info=JsonSerializer.Deserialize<ArchiveInfo>(File.ReadAllText(Path.Combine(folder,Backup.ArchiveFile)),Backup.JsonOptions)!;
        string profile=Path.Combine(folder,Backup.ProfileDir);
        var local=Inventory.Scan(imported??new Sources(profile,Path.Combine(profile,".codex")));
        var memory=MemoryBook.Sections.Select((s,i)=>Path.Combine(folder,MemoryBook.Dir,$"{i:00}_{s}.md"));
        if(local.Sessions.Count!=info.Records||!local.MemoryMatches(info.MemoryFiles)||local.Issues.Count>0||
           info.CustomSkills.HasValue&&local.CustomSkills!=info.CustomSkills||memory.Any(file=>!File.Exists(file)))
            throw new InvalidDataException(L.T("资料数量不符，请保留原件并重新检查。","Counts differ. Keep originals and check again."));
        int count=0;string extra=Path.Combine(folder,"另选工程");
        if(Directory.Exists(extra)){
            Format.NoLinks(extra);
            foreach(var _ in Inventory.Files(extra,true)){ct.ThrowIfCancellationRequested();count++;}
        }
        if(info.ProjectFiles.HasValue&&count!=info.ProjectFiles)
            throw new InvalidDataException(L.T("工程文件数与清单不符，请从原备份重新提取。","Project file count differs. Extract again from the original archive."));
        return new(local.Sessions.Count,local.MemoryCount,local.CustomSkills,info.Extra.Length,count,info.ProjectFiles.HasValue);
    }
}
public static class Transfer
{
    public static async Task<string> Checklist(Vault v,Snapshot expected,VerificationJournal journal,KeyProof proof,CancellationToken ct){
        using var guard=v.Lock();using var tmp=new WorkFolder();
        var list=await v.ListAt(tmp.Root,ct);
        if(list.FirstOrDefault()?.Id!=expected.Id||expected.Tags.Contains(Backup.MindTag)||
           journal.Health!=ArchiveHealth.Healthy||!journal.Covers(v,list)||!proof.Current(v))
            throw new IOException(L.T("版本、校验或钥匙已变化，请重新检查。","Snapshot, verification or key changed. Check again."));
        string json=await v.Run(tmp.Root,["dump",expected.Id,"/Bundle/"+Backup.ArchiveFile],ct);
        var info=JsonSerializer.Deserialize<ArchiveInfo>(json,Backup.JsonOptions)??throw new InvalidDataException();
        var when=expected.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        string skills=info.CustomSkills?.ToString()??L.T("旧版未统计","Not recorded");
        string projectFiles=info.ProjectFiles?.ToString()??L.T("旧版未统计","Not recorded");
        string full=journal.Last!.Finished!.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        string key=proof.Verified.ToString("yyyy-MM-dd HH:mm:ss");
        var lines=new[]{
            L.T("# Codex 换机清单","# Moving Codex to a new PC"),"",
            L.T($"- 最新完整备份  {when}  ·  {expected.Id[..10]}",$"- Latest full backup  {when}  ·  {expected.Id[..10]}"),
            L.T($"- 原始聊天文件 {info.Records}  ·  记忆文档 {info.MemoryFiles}  ·  自定义技能 {skills}",$"- Logs {info.Records}  ·  Memory documents {info.MemoryFiles}  ·  Custom skills {skills}"),
            L.T($"- 另选工程根目录 {info.Extra.Length}  ·  工程文件 {projectFiles}  ·  仅含勾选的工程",$"- Extra project roots {info.Extra.Length}  ·  Files {projectFiles}  ·  Selected projects only"),
            L.T($"- 读取提示 {info.Notes.Count}  ·  解析错误 {info.ParseErrors}  ·  有异常时请先核对原始资料",$"- Read notices {info.Notes.Count}  ·  Parse errors {info.ParseErrors}  ·  Review issues before moving"),
            L.T($"- 已完整校验 {list.Count} 个版本  {full}",$"- Checked {list.Count} versions in full  {full}"),
            L.T($"- 已用所选钥匙独立解锁  {key}",$"- Independent key check passed  {key}"),"",
            L.T("1. 复制整个备份目录及助手，另行携带已验证的钥匙。请勿只复制部分数据。","1. Copy the whole archive and app. Carry the verified key separately."),
            L.T("2. 新电脑打开原备份，用钥匙解锁。选择上方完整版本，提取到私有目录。","2. Open and unlock the archive on the new PC. Extract the full version indicated above into a private folder."),
            L.T("3. 在换机向导复查。仅向尚未使用 Codex 的空白环境导入。工程文件请在另选工程目录核对。","3. Recheck in the wizard. Import only before first use in an empty profile. Review exported project files separately."),
            L.T("4. 登录后检查原始聊天、记忆与技能。同机换账号时，另行核对和发送交接说明。不会同步云端记忆。","4. Sign in and review chats, memory and skills. For a different account review the handoff separately. Cloud memory is not synchronized."),
            L.T("5. 确认新机正常前保留原电脑和所有副本。清单不包含钥匙。","5. Keep the originals until the new PC is confirmed. This checklist contains no key.")
        };
        return string.Join(Environment.NewLine,lines);
    }
}
