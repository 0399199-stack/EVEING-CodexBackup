using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CodexVault;

public record Decision(string Text,string Project,bool Important,bool Ignore,DateTimeOffset At);
public record MemoryItem(string Id,Observation Original,string[] Threads,Decision? Choice)
{
    public string Text=>Choice?.Text??Original.Text;
    public bool Hidden=>Choice?.Ignore==true;
    public string Scope=>Choice==null?Original.Scope:Choice.Project.Length>0?Choice.Project:L.T("长期偏好","Long term");
}

public sealed partial class MemoryBook
{
    public Dictionary<string,Decision> Decisions {get;set;}=[];
    public static string ItemId(string text)=>Hash(Regex.Replace(text.Trim().Normalize(),@"\s+"," ").ToUpperInvariant());
    public List<MemoryItem> Items(){
        return Sources.SelectMany(pair=>pair.Value.Notes.Select(note=>(Id:ItemId(note.Text),Note:note,Thread:pair.Key)))
            .GroupBy(x=>x.Id).Select(g=>new MemoryItem(g.Key,g.OrderByDescending(x=>x.Note.Category==8).First().Note,
                g.Select(n=>n.Thread).Distinct().ToArray(),Decisions.GetValueOrDefault(g.Key)))
            .OrderByDescending(x=>x.Choice?.Important==true).ThenByDescending(x=>x.Choice?.At).ToList();
    }
    public static bool Conflict(MemoryItem a,MemoryItem b){
        if(a.Id==b.Id||a.Hidden||b.Hidden||a.Original.Category!=b.Original.Category)return false;
        if(a.Choice!=null&&b.Choice!=null&&a.Choice.Project!=b.Choice.Project)return false;
        static bool Negative(string s)=>Regex.IsMatch(s,@"不要|禁止|避免|不再|取消|别用|不喜欢|不使用|\b(never|avoid|not)\b",RegexOptions.IgnoreCase);
        if(Negative(a.Text)==Negative(b.Text))return false;
        return Regex.Split(a.Text,@"[，,。！!？\s]+").Where(s=>s.Length>=3).Any(s=>Enumerable.Range(0,s.Length-2)
            .Any(i=>b.Text.Contains(s.Substring(i,3),StringComparison.OrdinalIgnoreCase)&&!Regex.IsMatch(s.Substring(i,3),"请|每次|所有|一直|以后|默认|项目|记得")));
    }
    public void Review(string stage,Dictionary<string,Decision> choices,Dictionary<string,string> changes){
        foreach(var (id,choice) in choices){
            if(choice.Text.Trim().Length is <1 or >1500||choice.Project.Length>140||Sensitive(choice.Project)||
                !choice.Ignore&&Sensitive(choice.Text)||!Regex.IsMatch(id,@"^[A-F0-9]{64}$"))
                throw new IOException(L.T("请检查文字和范围，避免包含私密信息。","Check text and scope for private information."));
            Decisions[id]=choice;
        }
        Revise(stage,changes);
    }
    void ReviewedPages(){
        if(Decisions.Count==0)return;
        var items=Items().Where(x=>x.Choice!=null).ToList();
        if(items.Count==0)return;
        var known=items.Select(x=>x.Id).ToHashSet();
        // Remove the corresponding generated quotes before appending human decisions.
        foreach(var section in Sections.Take(9)){
            var lines=Pages[section].Split('\n').ToList();
            for(int n=lines.Count-1;n>=0;n--){
                string text=lines[n].Trim();
                if(text.StartsWith("- "))text=text[2..].Trim();
                if(text.Length==0||!known.Contains(ItemId(text)))continue;
                int next=n+1;
                while(next<lines.Count&&string.IsNullOrWhiteSpace(lines[next]))next++;
                if(next<lines.Count&&lines[next].Trim().StartsWith("修改前  "))lines.RemoveRange(n+1,next-n);
                lines.RemoveAt(n);
                if(n>0&&lines[n-1].StartsWith("- **")&&lines[n-1].Contains(" · "))lines.RemoveAt(--n);
            }
            Pages[section]=string.Join('\n',lines);
        }
        string Lines(IEnumerable<MemoryItem> list)=>string.Join("\n",list.Where(x=>!x.Hidden).Select(x=>
            "- "+(x.Choice!.Important?"★ ":"")+(x.Choice.Project==""?"长期偏好":"仅限 "+x.Choice.Project)+"　"+x.Text));
        void Prepend(string section,IEnumerable<MemoryItem> list){
            string value=Lines(list);if(value.Length==0)return;
            var text=Pages[section];int at=text.IndexOf("\n\n",StringComparison.Ordinal);
            Pages[section]=text.Insert(at<0?0:at+2,"## 已逐条确认\n\n"+value+"\n\n");
        }
        Prepend(Sections[0],items);
        foreach(var group in items.Where(x=>x.Original.Category>=2&&x.Original.Category<Sections.Length).GroupBy(x=>x.Original.Category))
            Prepend(Sections[group.Key],group);
        Prepend(Sections[10],items.Where(x=>x.Choice!.Project.Length>0));
    }
    public string Brief(){
        var lines=new List<string>{"请以我当前的要求为准。历史操作和授权不延续。"};
        lines.AddRange(Edits.Select(e=>e.Key+"　"+Clip(e.Value,200)).Take(5));
        lines.AddRange(Items().Where(x=>x.Choice is {Ignore:false,Project:""}).Take(8).Select(x=>"- "+Clip(x.Text,150)));
        if(lines.Count==1)lines.AddRange(Pages[Sections[0]].Split('\n').Where(x=>(x.StartsWith("- ")||x.StartsWith("**"))&&!x.Contains("仅限 ")&&!x.Contains("限原项目")).Take(5).Select(x=>Clip(x,150)));
        if(lines.Count==1)lines.Add("尚无已确认的通用偏好，请先核对工作方式。");
        lines.Add("请先简短复述你的理解，不要执行过去的任务。");
        return string.Join("\n",lines);
    }
    public static string Changes(MemoryBook current,MemoryBook previous){
        var now=current.Items().ToDictionary(x=>x.Id);var then=previous.Items().ToDictionary(x=>x.Id);
        var lines=new List<string>();
        foreach(var (id,item) in now){
            if(!then.TryGetValue(id,out var prev))lines.Add(L.T("新增  ","Added  ")+item.Text);
            else if(item.Choice!=prev.Choice)lines.Add((item.Hidden?L.T("已忽略  ","Ignored  "):L.T("修订  ","Edited  "))+prev.Text+" → "+item.Text+" · "+item.Scope);
        }
        foreach(var pair in then.Where(kv=>!now.ContainsKey(kv.Key)))lines.Add(L.T("已移除  ","Removed  ")+pair.Value.Text);
        foreach(var section in Sections){
            string before=previous.Edits.GetValueOrDefault(section,""),after=current.Edits.GetValueOrDefault(section,"");
            if(before!=after)lines.Add(section+"   "+before+" → "+after);
            else if(current.Pages.GetValueOrDefault(section)!=previous.Pages.GetValueOrDefault(section))lines.Add(section+L.T("   ·   内容有变化","   ·   Content changed"));
        }
        return lines.Count==0?L.T("没有变化。","No changes."):string.Join("\n\n",lines);
    }
    public static int PrivacyCount(string text)=>text.Split('\n').Count(line=>Sensitive(line)||
        Regex.IsMatch(line,@"(?i)(?:[a-z]:[\\/]|/(?:Users|home)/|身份证|护照|地址|@\w+)"));
}

public sealed class MemoryDraft
{
    public Dictionary<string,string> Edits {get;set;}=[];
    public Dictionary<string,Decision> Choices {get;set;}=[];
    public DateTimeOffset When {get;set;}=DateTimeOffset.Now;
    public bool Pending=>Edits.Count>0||Choices.Count>0;
    public MemoryDraft With(Dictionary<string,string> edits,Dictionary<string,Decision> choices){
        var next=new MemoryDraft{Edits=new(Edits),Choices=new(Choices)};
        foreach(var (k,v) in edits)next.Edits[k]=v;
        foreach(var (k,v) in choices)next.Choices[k]=v;
        return next;
    }
}

// Per-Windows-user DPAPI. Only human revisions are recorded, never a copy of a conversation.
public sealed class DraftFile
{
    readonly string folder;
    readonly byte[] entropy;
    public DraftFile(string prefs,Sources src,string root,string? identity){
        entropy=SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n',src.Profile,src.Home,root,identity??"new").ToUpperInvariant()));
        folder=Path.Combine(Path.GetDirectoryName(prefs)!,"Drafts",Convert.ToHexString(entropy));
    }
    public List<string> History(){
        Format.NoLinks(folder);
        return Directory.Exists(folder)?Directory.GetFiles(folder,"*.bin").OrderDescending(StringComparer.Ordinal).ToList():[];
    }
    public MemoryDraft Read(string? path=null){
        path??=History().FirstOrDefault();if(path==null)return new();
        Format.NoLinks(folder);
        if(!Format.Within(path,folder)||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        byte[] bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),entropy,DataProtectionScope.CurrentUser);
        try{return JsonSerializer.Deserialize<MemoryDraft>(bytes)??throw new InvalidDataException();}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    public void Write(MemoryDraft draft){
        Format.NoLinks(folder);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(draft);
        try{Format.AtomicWrite(Path.Combine(folder,DateTime.UtcNow.Ticks.ToString("D19")+"-"+Guid.NewGuid().ToString("N")+".bin"),
            ProtectedData.Protect(bytes,entropy,DataProtectionScope.CurrentUser));}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
}
