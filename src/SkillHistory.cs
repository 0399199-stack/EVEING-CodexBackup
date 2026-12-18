using System.Text;
using System.Text.RegularExpressions;

namespace CodexVault;

public record SkillRevision(string Folder,string Hash,DateTimeOffset Time);
public record SkillChanges(string? Before,string After,string[] Added,string[] Changed,string[] Removed)
{
    public string Summary=>L.T($"新增 {Added.Length}   ·   修改 {Changed.Length}   ·   移出 {Removed.Length}",
        $"Added {Added.Length}   ·   Changed {Changed.Length}   ·   Removed {Removed.Length}");
    public string Listing=>string.Join("\n",Added.Select(f=>"+  "+f).Concat(Changed.Select(f=>"~  "+f)).Concat(Removed.Select(f=>"−  "+f)));
}
public static class SkillHistory
{
    public static string Key(Skill s)=>VerificationReport.Hash(s.Folder.ToUpperInvariant());
    public static string Purpose(Skill s,Settings prefs){
        if(prefs.SkillNotes.TryGetValue(Key(s),out var note)&&!string.IsNullOrWhiteSpace(note))return note;
        if(Regex.IsMatch(s.Description,"[\u4e00-\u9fa5]"))return s.Description;
        var terms=new (string Words,string Purpose)[]{
            ("poster|flyer|banner","制作海报或宣传素材"),("video|movie|motion","视频制作与镜头处理"),
            ("spreadsheet|excel|workbook","处理表格与数据"),("presentation|slide","制作与编辑演示文稿"),
            ("image|photo|picture","图片生成或处理"),("ui\\b|frontend|website|interface","设计与检查软件界面"),
            ("document|pdf","处理文档与排版"),("install","安装和管理工具"),("test|check|verify","检查或测试项目内容")};
        foreach(var term in terms)if(Regex.IsMatch(s.Name+" "+s.Description,term.Words,RegexOptions.IgnoreCase))
            return term.Purpose+"（关键词推测，请核对）";
        return "未提供中文说明，可自行填写用途。";
    }
    static string Shelf(Skill s)=>Path.Combine(Directory.GetParent(Path.GetDirectoryName(s.Folder)!)!.FullName,".eveing-skill-history",VerificationReport.Hash(s.Id.ToLowerInvariant()));
    static void AssertEditable(Skill s,Sources source,string? project){
        var folders=project==null?Skill.UserRoots(source):[Skill.ProjectRoot(project)];
        if(!s.Valid||s.Scope==SkillScope.Managed||s.Scope==SkillScope.Project!=(project!=null)||
            !folders.Contains(Path.GetDirectoryName(s.Folder),StringComparer.OrdinalIgnoreCase)||s.Id.StartsWith('.'))
            throw new IOException(L.T("此技能只读。","Read-only skill."));
        var now=Skill.Inspect(s.Folder,s.Scope);
        if(!now.Valid||now.Name!=s.Name||now.Disabled!=s.Disabled)throw new IOException(L.T("技能已变化，请重新扫描。","Skill changed. Rescan first."));
    }
    public static void Toggle(Skill s,Sources src,string? project){
        AssertEditable(s,src,project);
        string before=Path.Combine(s.Folder,s.Disabled?Skill.Paused:"SKILL.md");
        string after=Path.Combine(s.Folder,s.Disabled?"SKILL.md":Skill.Paused);
        File.Move(before,after,false);
    }
    static Dictionary<string,string> Map(Skill skill,CancellationToken ct){
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var file in Skill.FilesOf(skill.Folder,true)){
            ct.ThrowIfCancellationRequested();
            var path=Path.Combine(skill.Folder,file);
            result.Add(file,ReleasePackage.Digest(path));
        }
        return result;
    }
    static string Stamp(Dictionary<string,string> map)=>VerificationReport.Hash(string.Join("\n",map.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Key+"|"+p.Value)));
    public static SkillChanges Difference(Skill? old,Skill next,CancellationToken ct){
        var a=old==null?new Dictionary<string,string>():Map(old,ct);
        var b=Map(next,ct);
        return new(old==null?null:Stamp(a),Stamp(b),b.Keys.Where(k=>!a.ContainsKey(k)).ToArray(),
            b.Keys.Where(k=>a.TryGetValue(k,out var previous)&&b[k]!=previous).ToArray(),a.Keys.Where(k=>!b.ContainsKey(k)).ToArray());
    }
    public static List<SkillRevision> Versions(Skill s){
        if(s.Scope==SkillScope.Managed)return [];
        string root=Shelf(s);Format.NoLinks(root);
        if(!Directory.Exists(root))return [];
        var result=new List<SkillRevision>();
        foreach(var dir in new DirectoryInfo(root).EnumerateDirectories().OrderByDescending(d=>d.Name,StringComparer.Ordinal)){
            if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint)||!Regex.IsMatch(dir.Name,@"^[0-9]{19}-[A-F0-9]{64}$")||!File.Exists(Path.Combine(dir.FullName,"SKILL.md")))continue;
            if(long.TryParse(dir.Name[..19],out long t)&&t<=DateTime.MaxValue.Ticks)
                result.Add(new(dir.FullName,dir.Name[20..],new DateTimeOffset(t,TimeSpan.Zero)));
        }
        return result;
    }
    public static void Replace(Skill existing,SkillInstall install,SkillChanges expected,Sources src,string? project,CancellationToken ct){
        AssertEditable(existing,src,project);
        if(existing.Disabled||existing.Name!=install.Candidate.Name||expected.Before==null||expected.Before==expected.After)
            throw new IOException(L.T("同名或停用状态需要核对。","Check the name, enabled state or version."));
        // The entire old folder stays on its own volume, outside Codex's discovery folders.
        string parent=Shelf(existing);Format.NoLinks(parent);
        Directory.CreateDirectory(parent);
        using var guard=new FileStream(Path.Combine(parent,".updating"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);
        var changes=Difference(existing,install.Candidate,ct);
        if(changes.Before!=expected.Before||changes.After!=expected.After)throw new IOException(L.T("文件已改变，请再次核对差异。","Files changed. Review again."));
        if(Skill.Scan(src,project==null?[]:[project]).Any(x=>x.Name==existing.Name&&x.Folder!=existing.Folder))throw new IOException(L.T("有多处同名技能，请先解决重复。","Resolve duplicate names first."));
        string old=Path.Combine(parent,DateTime.UtcNow.Ticks.ToString("D19")+"-"+changes.Before);
        ct.ThrowIfCancellationRequested();Format.NoLinks(existing.Folder);
        Directory.Move(existing.Folder,old);
        try{
            if(Stamp(Map(Skill.Inspect(old,existing.Scope),ct))!=expected.Before)throw new IOException();
            if(install.Rollback is { } prior){
                if(!Versions(existing).Contains(prior)||Stamp(Map(Skill.Inspect(prior.Folder,existing.Scope),ct))!=expected.After)
                    throw new InvalidDataException();
                Directory.Move(prior.Folder,existing.Folder);
            }else install.CopyInto(existing.Folder,ct);
        }catch{
            if(!Path.Exists(existing.Folder))Directory.Move(old,existing.Folder);
            throw;
        }
    }
    public static SkillInstall Previous(Skill s,SkillRevision prior,string work,CancellationToken ct){
        if(!Versions(s).Contains(prior))throw new IOException();
        var rollback=new SkillInstall(Skill.Inspect(prior.Folder,s.Scope),work,ct);
        if(rollback.Candidate.Name!=s.Name||Stamp(Map(rollback.Candidate,ct))!=prior.Hash)throw new InvalidDataException(L.T("旧版内容已变化，无法回滚。","Previous version changed. Rollback refused."));
        rollback.Rollback=prior;
        return rollback;
    }
    public static string Requirements(Skill s,IEnumerable<string> files){
        var needs=new HashSet<string>();
        foreach(string path in files){
            string exe=Path.GetExtension(path).ToLowerInvariant() switch{
                ".py"=>"python.exe",".mjs" or ".js"=>"node.exe",".ps1"=>"powershell.exe",".sh"=>"bash.exe",".rb"=>"ruby.exe",_=>""
            };
            if(exe.Length==0)continue;
            bool found=(Environment.GetEnvironmentVariable("PATH")??"").Split(';').Any(dir=>
                Settings.LocalPath(dir)&&!dir.Contains("WindowsApps",StringComparison.OrdinalIgnoreCase)&&File.Exists(Path.Combine(dir,exe)));
            needs.Add(exe+(found?L.T(" 已找到"," found"):L.T(" 未在 PATH 找到"," not on PATH")));
        }
        foreach(var file in new[]{s.Disabled?Skill.Paused:"SKILL.md","agents/openai.yaml","requirements.txt","package.json"}){
            string path=Path.Combine(s.Folder,file);
            if(!files.Contains(file.Replace('/','\\'),StringComparer.OrdinalIgnoreCase)||!File.Exists(path)||new FileInfo(path).Length>2*1024*1024)continue;
            if(file is "requirements.txt" or "package.json")needs.Add(file+L.T(" 需检查依赖"," · check dependencies"));
            else foreach(var line in File.ReadLines(path).Take(180).Where(l=>Regex.IsMatch(l,@"^\s*(?:dependencies|requires|tools|value|mcp_servers)\s*:")))
                needs.Add(Portable.Clean(line.Trim()[..Math.Min(110,line.Trim().Length)]));
        }
        return needs.Count==0?L.T("未识别到明确依赖，仍请核对说明。","No recognized dependencies. Check the guide."):
            string.Join("  ·  ",needs.Take(8));
    }
}
