using System.Diagnostics;
using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;

public enum Take { Everything, Conversation, Habits, MemoryFiles }
public sealed class Restore(Vault vault)
{
    // Recreate the file tree with the destination user's permissions, not the old Windows account ACLs.
    internal static void Unpack(Stream input,string root,Snapshot version,IProgress<Step> report,CancellationToken ct,Take take=Take.Everything)
    {
        byte[] buffer=new byte[1024*1024];
        long sum=0,last=0;
        int count=0;
        using var reader=new TarReader(input,leaveOpen:true);
        while(reader.GetNextEntry(copyData:false) is TarEntry entry){
            ct.ThrowIfCancellationRequested();
            string rel=entry.Name.Replace('/',Path.DirectorySeparatorChar).TrimEnd('\\');
            if(rel==""||rel==".")continue;
            if(rel.StartsWith(@".\"))rel=rel[2..];
            if(Path.IsPathRooted(rel)||rel.Contains(':')||rel.Split('\\').Any(s=>s is ".." or "." or "" || s.EndsWith('.') || s.EndsWith(' ')))
                throw new InvalidDataException("备份中存在不安全的相对路径。");
            string file=Path.GetFullPath(Path.Combine(root,rel));
            if(!Format.Within(file,root))throw new InvalidDataException("文件不在目标目录内。");
            if(entry.EntryType==TarEntryType.Directory)continue;
            if(entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                throw new InvalidDataException("备份中包含非普通文件，已停止。");
            if(take==Take.MemoryFiles && rel!="AGENTS.md" && rel!="AGENTS.override.md" && !rel.StartsWith(@"memories\") && !rel.StartsWith(@"memories_v2\"))continue;
            if(++count>version.Files||entry.Length>version.Bytes-sum)throw new InvalidDataException("文件长度超过清单记录。");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,1<<17)){
                int n;
                while(entry.DataStream!=null && (n=entry.DataStream.Read(buffer))>0){
                    ct.ThrowIfCancellationRequested();
                    hash.AppendData(buffer,0,n);output.Write(buffer,0,n);sum+=n;
                    if(Environment.TickCount64-last>250){
                        report.Report(take==Take.Everything?
                            new("提取并逐个校验",$"{Format.Size(sum)} / {Format.Size(version.Bytes)}  ·  {count} 个文件",.97*sum/Math.Max(1,version.Bytes)):
                            new("提取并逐个校验",$"已读取 {Format.Size(sum)}  ·  {count} 个文件"));
                        last=Environment.TickCount64;
                    }
                }
                if(output.Length!=entry.Length)throw new InvalidDataException("文件内容不完整。");
            }
            if(!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(),Format.FileDigest(file,ct)))
                throw new InvalidDataException("恢复文件回读校验未通过。");
            File.SetLastWriteTimeUtc(file,entry.ModificationTime.UtcDateTime);
        }
        if(take==Take.Everything && (count!=version.Files||sum!=version.Bytes))throw new InvalidDataException($"备份清单与实际恢复数量不同。读取 {count} / {version.Files} 个文件。");
        if(count==0)throw new IOException("没有找到符合条件的记录，请选择其他备份版本。");
    }
    static void Merge(string from,string to)
    {
        if(!Directory.Exists(from))return;
        if(!Directory.Exists(to)){Directory.CreateDirectory(Path.GetDirectoryName(to)!);Directory.Move(from,to);return;}
        foreach(string file in Directory.EnumerateFiles(from))File.Move(file,Path.Combine(to,Path.GetFileName(file)));
        foreach(string dir in Directory.EnumerateDirectories(from))Merge(dir,Path.Combine(to,Path.GetFileName(dir)));
        Directory.Delete(from);
    }
    static string RestoredPath(string root,string old)
    {
        if(!Regex.IsMatch(old,@"^[A-Za-z]:\\")||old[3..].Split('\\').Any(s=>s is "" or "." or ".."||s.Contains('/')||s.Contains(':')||s.EndsWith('.')||s.EndsWith(' ')))throw new InvalidDataException("备份目录格式异常。");
        string path=Path.Combine(root,old[..1],old[3..]);
        if(!Format.Within(path,root))throw new InvalidDataException("还原路径超出目标。");
        return path;
    }
    public async Task<string> Export(Snapshot snapshot,Take take,string parent,IProgress<Step> report,CancellationToken ct)
    {
        if(snapshot.Tags.Contains(Backup.MindTag)&&take!=Take.Habits)throw new IOException("此版本仅包含个人 AI 记忆库。");
        parent=Format.Full(parent);Format.NoLinks(parent);
        var local=Sources.Current();
        if(Format.Within(parent,vault.Root)||Format.Within(parent,local.Home)||Format.Within(parent,local.Agents))
            throw new IOException("请在备份库、Codex 和技能目录以外选择导出位置。");
        if(!Directory.Exists(parent))throw new DirectoryNotFoundException("请先选择已有文件夹。");
        Format.RequireSpace(parent,take==Take.Everything?snapshot.Bytes+(50L<<20):10L<<20);
        using var guard=vault.Lock();
        using var tmp=new WorkFolder();
        string suffix=take switch{
            Take.Habits=>MemoryBook.Dir,Take.Conversation=>Portable.Dir, Take.MemoryFiles=>@"本机资料/.codex",_=>""};
        string label=take switch {Take.Habits=>"个人AI记忆库",Take.Conversation=>"换账号资料",Take.MemoryFiles=>"本机记忆与规则",_=>"Codex完整恢复"};
        string id=Guid.NewGuid().ToString("N");
        string staging=Path.Combine(parent,".Codex-提取中-"+id);
        string target=Path.Combine(parent,label+"_"+snapshot.Time.LocalDateTime.ToString("yyyyMMdd_HHmmss")+"_"+id[..6]);
        report.Report(new("读取备份",label+" · 校验后写入新文件夹"));
        Directory.CreateDirectory(staging);
        try{
            Task Extract(string path,string to,Take mode)=>vault.Run(tmp.Root,["dump","--archive","tar",path=="/"?snapshot.Id:snapshot.Id+":"+path,"/"],ct,
                streamOutput:stream=>Unpack(stream,to,snapshot,report,ct,mode));
            await Extract(suffix.Length==0?"/":"/Bundle/"+suffix,staging,take);
            if(take==Take.Conversation)
                await Extract("/Bundle/"+MemoryBook.Dir,Path.Combine(staging,MemoryBook.Dir),Take.Habits);
            ct.ThrowIfCancellationRequested();
            if(take==Take.Everything){
                report.Report(new("整理恢复目录","原始文件、聊天文本和个人记忆会分别存放。",.98));
                string bundle=Path.Combine(staging,Backup.Bundle);
                var info=JsonSerializer.Deserialize<ArchiveInfo>(File.ReadAllText(Path.Combine(bundle,Backup.ArchiveFile)),Backup.JsonOptions);
                if(info?.Version!=1)throw new InvalidDataException("备份版本不兼容。");
                Database.LimitToPortableSettings(Path.Combine(bundle,Backup.DataDir));
                string original=RestoredPath(staging,info.CodexHome);
                string clean=Path.Combine(bundle,Backup.ProfileDir,".codex");
                foreach(string sub in new[]{"sessions","archived_sessions","generated_images","attachments"})
                    Merge(Path.Combine(original,sub),Path.Combine(clean,sub));
                var inventory=Inventory.Scan(new Sources(Path.Combine(bundle,Backup.ProfileDir),clean));
                if(inventory.Sessions.Count!=info.Records||!inventory.MemoryMatches(info.MemoryFiles))
                    throw new InvalidDataException("恢复数量与备份清单不符。未写入本机 Codex。");
                foreach(string file in Directory.EnumerateFiles(bundle))File.Move(file,Path.Combine(staging,Path.GetFileName(file)));
                foreach(string dir in Directory.EnumerateDirectories(bundle))Directory.Move(dir,Path.Combine(staging,Path.GetFileName(dir)));
                Directory.Delete(bundle);
                foreach(string dir in Directory.GetDirectories(staging).Where(x=>Path.GetFileName(x).Length==1))
                {
                    if(!Directory.EnumerateFiles(dir,"*",SearchOption.AllDirectories).Any()) { Directory.Delete(dir,true);continue; }
                    string extra=Path.Combine(staging,"另选工程");
                    Directory.CreateDirectory(extra);
                    Directory.Move(dir,Path.Combine(extra,Path.GetFileName(dir)));
                }
                File.WriteAllText(Path.Combine(staging,"恢复说明.txt"),
                    "这是独立还原的明文文件，请妥善保管。\r\n本机资料目录包含 .codex 和自定义技能，数据库副本已排除设备配对和账号续接设置。换账号资料和个人AI记忆库可直接阅读。仅选择过的工程文件存入另选工程。\r\n"+
                    "如需导入同一账号的新电脑，请使用本工具的「导入新电脑」。它只接受空白的 Codex 环境，并保留本目录。请在首次启动 Codex 之前操作。若新电脑已有数据，请仅使用本目录，确认冲突后再手工合并。\r\n"+
                    "导入前请保留整个提取目录及其中的校验文件。改动内容后请重新完整提取。\r\n恢复不会迁移登录信息、自动任务或云端项目。换机后重新登录、核对项目路径和记忆设置，重新安装所需插件。",new UTF8Encoding(true));
            }
            if(take!=Take.MemoryFiles){
                string personal=take==Take.Habits?staging:Path.Combine(staging,MemoryBook.Dir);
                if(!MemoryBook.Sections.Select((title,i)=>Path.Combine(personal,$"{i:00}_{title}.md")).All(File.Exists))
                    throw new InvalidDataException("个人记忆库文档不完整。");
            }
            if(take==Take.Conversation && !File.Exists(Path.Combine(staging,"聊天索引.txt")))throw new InvalidDataException("聊天索引缺失。");
            if(take==Take.Everything){
                string content=TreeDigest(staging,ct,report);
                string receipt=Stamp(staging,vault.Fingerprint,snapshot,content)+"\n"+content;
                Format.AtomicWrite(Path.Combine(staging,Receipt),Encoding.ASCII.GetBytes(receipt));
            }
            ct.ThrowIfCancellationRequested();
            Directory.Move(staging,target);
            report.Report(new("已提取到独立文件夹",target,1));
            return target;
        }finally{
            if(Directory.Exists(staging) && Path.GetFileName(staging)==".Codex-提取中-"+id && Format.Within(staging,parent))
                Directory.Delete(staging,true);
        }
    }

    const string Receipt=".codex-restore-version";
    // A short receipt binds this extraction to a version and its final, normalized files.
    static string TreeDigest(string folder,CancellationToken ct,IProgress<Step>? report){
        long bytes=0,last=-1000;
        void Read(int n){
            bytes+=n;
            if(Environment.TickCount64-last<250)return;
            report?.Report(new("核对提取内容",Format.Size(bytes)));last=Environment.TickCount64;
        }
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Visit(DirectoryInfo dir){
            foreach(var entry in dir.EnumerateFileSystemInfos().OrderBy(f=>f.Name,StringComparer.Ordinal)){
                ct.ThrowIfCancellationRequested();
                if((entry.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)throw new InvalidDataException("提取目录含链接或脱机文件。");
                if(entry is DirectoryInfo child){Visit(child);continue;}
                string rel=Path.GetRelativePath(folder,entry.FullName);
                if(rel==Receipt)continue;
                digest.AppendData(Encoding.UTF8.GetBytes(rel+"\0"));
                digest.AppendData(Format.FileDigest(entry.FullName,ct,read:Read));
            }
        }
        Visit(new DirectoryInfo(folder));
        return Convert.ToHexString(digest.GetHashAndReset());
    }
    static string ReadReceipt(string folder){
        Format.NoLinks(folder);
        var receipt=new FileInfo(Path.Combine(folder,Receipt));
        if(!receipt.Exists||receipt.Length!=129||receipt.Attributes.HasFlag(FileAttributes.ReparsePoint))return "";
        string value=File.ReadAllText(receipt.FullName);
        return value.Length==129&&value[64]=='\n'?value:"";
    }
    internal static void CheckFiles(string folder,CancellationToken ct,IProgress<Step>? report=null){
        var receipt=ReadReceipt(folder);
        if(receipt==""||TreeDigest(folder,ct,report)!=receipt[65..])
            throw new InvalidDataException(L.T("提取的文件已变更或缺失，请重新完整恢复后再导入。","Extracted files changed or went missing. Run a full restore again before importing."));
    }
    static string Stamp(string folder,string identity,Snapshot snapshot,string content){
        string path=Path.Combine(folder,Backup.ArchiveFile);
        if(!File.Exists(path)||new FileInfo(path).Length>16_777_216||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("恢复清单不可用。");
        return VerificationReport.Hash(identity+"|"+snapshot.Id+"|"+content+"|"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))));
    }
    public static bool Matches(string folder,string identity,Snapshot snapshot){
        try{
            string receipt=ReadReceipt(folder);
            return receipt!=""&&receipt[..64]==Stamp(folder,identity,snapshot,receipt[65..]);
        }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException){return false;}
    }
    static string Quote(string value)=>"'"+value.Replace("'","''")+"'";
    static void AdjustPaths(string file, ArchiveInfo info, Sources current)
    {
        using var db=new Database(file,true);
        db.All("BEGIN IMMEDIATE");
        if(db.Table("remote_control_enrollments"))db.All("DELETE FROM remote_control_enrollments");
        foreach(var (table,col) in new[]{("threads","rollout_path"),("threads","cwd"),("project_roots","path")})
        {
            if(!db.Table(table)||!db.All("PRAGMA table_info("+table+")").Any(row=>row[1]==col))continue;
            // Match the original path once. The destination can itself be inside the old profile.
            var cases=new List<string>();
            foreach(var (from,to) in new[]{(info.CodexHome,current.Home),(info.Profile,current.Profile)}){
                if(string.IsNullOrEmpty(from))continue;
                foreach(string prefix in new[]{"",@"\\?\"}) {
                    string source=Quote(prefix+from), dest=Quote(prefix+to);
                    cases.Add($"WHEN {col}={source} COLLATE NOCASE OR substr({col},1,length({source})+1)=({source}||char(92)) COLLATE NOCASE THEN {dest}||substr({col},length({source})+1)");
                }
            }
            if(cases.Count>0)db.All($"UPDATE {table} SET {col}=CASE {string.Join(" ",cases)} ELSE {col} END");
            if(col=="rollout_path"){
                string tempHome=Path.GetDirectoryName(file)!;
                foreach(var row in db.All("SELECT DISTINCT rollout_path FROM threads WHERE rollout_path LIKE '%.jsonl'")){
                    string value=row[0];
                    string local=value.StartsWith(@"\\?\")?value[4..]:value;
                    if(!local.StartsWith(current.Home+@"\",StringComparison.OrdinalIgnoreCase))continue;
                    string staged=Path.Combine(tempHome,local[(current.Home.Length+1)..]);
                    if(Format.Within(staged,tempHome)&&!File.Exists(staged)&&File.Exists(staged+".zst"))
                        db.All($"UPDATE threads SET rollout_path=rollout_path||'.zst' WHERE rollout_path={Quote(value)}");
                }
            }
        }
        db.All("COMMIT");
        if(db.All("PRAGMA quick_check")[0][0]!="ok")throw new InvalidDataException("索引检查未通过，未导入。");
    }

    public static void ApplyNew(string restored,Sources dest,IProgress<Step> report,CancellationToken ct)
    {
        if(dest==Sources.Current()&&new[]{"Codex","ChatGPT","codex-cli"}.Any(n=>Process.GetProcessesByName(n).Length!=0))
            throw new IOException("请先完全退出 Codex、相关终端和编辑器插件。");
        Format.NoLinks(restored);Format.NoLinks(dest.Home);Format.NoLinks(dest.Agents);
        if(Directory.Exists(dest.Home)||File.Exists(dest.Home)||Directory.Exists(dest.Agents)||File.Exists(dest.Agents))
            throw new IOException("检测到已有 Codex 或技能目录。已停止导入，现有数据未更改。可用「完整恢复」提取到独立目录。");
        if(!Format.Within(dest.Home,dest.Profile)||Format.Full(dest.Home)!=Format.Full(Path.Combine(dest.Profile,".codex")))
            throw new IOException("自动导入仅适用于新电脑的默认 Codex 目录。");
        CheckFiles(restored,ct,report);
        var info=JsonSerializer.Deserialize<ArchiveInfo>(File.ReadAllText(Path.Combine(restored,Backup.ArchiveFile)),Backup.JsonOptions);
        if(info?.Version!=1)throw new InvalidDataException("请选择由本工具完整恢复的文件夹。");
        string raw=Path.Combine(restored,Backup.ProfileDir), dbdir=Path.Combine(restored,Backup.DataDir);
        Format.NoLinks(raw);Format.NoLinks(dbdir);
        Format.RequireSpace(dest.Profile,Inventory.Files(raw).Sum(f=>f.Length)+Inventory.Files(dbdir).Sum(f=>f.Length)+(40L<<20));
        string tmp=Path.Combine(dest.Profile,".codex-import-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try{
            string home=Path.Combine(tmp,".codex"), skills=Path.Combine(tmp,".agents","skills");
            Directory.CreateDirectory(home);
            void Copy(string source,string to){
                ct.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(source,to,false);
            }
            var files=Inventory.Files(raw).Where(f=>!f.FullName.Contains(@"\skills\.system\",StringComparison.OrdinalIgnoreCase)&&f.Name!=".codex-global-state.json").ToArray();
            int i=0;
            foreach(var f in files){
                if(++i%30==0)report.Report(new("导入本机资料",$"{i} / {files.Length}",.7*i/files.Length));
                string rel=Path.GetRelativePath(raw,f.FullName);
                if(!rel.StartsWith(@".codex\")&&!rel.StartsWith(@".agents\skills\"))continue;
                Copy(f.FullName,Path.Combine(tmp,rel));
            }
            report.Report(new("核对新电脑的路径","仅调整恢复副本的目录。原始备份不变。",.73));
            foreach(var f in Inventory.Files(dbdir)){
                if(!Regex.IsMatch(f.Name,@"^(state|thread_history|turn_metadata|memories(?:_v2)?|goals)_\d+\.sqlite$")) continue;
                string to=Path.Combine(home,f.Name);Copy(f.FullName,to);
                if(f.Name.StartsWith("state_"))AdjustPaths(to,info,dest);
            }
            var scanned=Inventory.Scan(new(tmp,home));
            if(scanned.Sessions.Count!=info.Records||!scanned.MemoryMatches(info.MemoryFiles)||
                info.CustomSkills.HasValue&&scanned.CustomSkills!=info.CustomSkills)
                throw new InvalidDataException("导入前核对文件数量失败。");
            ct.ThrowIfCancellationRequested();
            if(Directory.Exists(skills))Directory.CreateDirectory(Path.GetDirectoryName(dest.Agents)!);
            Directory.Move(home,dest.Home);
            try{ if(Directory.Exists(skills))Directory.Move(skills,dest.Agents); }
            catch{Directory.Move(dest.Home,home);throw;}
        }finally{
            if(Directory.Exists(tmp)&&Format.Within(tmp,dest.Profile)&&Path.GetFileName(tmp).StartsWith(".codex-import-"))
                Directory.Delete(tmp,true);
        }
        report.Report(new("本机资料已导入","重新登录并检查项目与记忆。",1));
    }
}
