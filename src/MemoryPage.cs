using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;
using System.Text;
using System.Text.RegularExpressions;

namespace CodexVault;

public partial class MainWindow
{
    MemoryBook? book,preview;
    string? bookId;
    bool historyMode;
    int category;
    string SectionName=>MemoryBook.Sections[category];
    MemoryBook? Reading=>historyMode?book:preview;
    static string[] EnglishSections=>["Account handoff","Overview","Preferences","Work habits","Visual style",
        "Development","Graphic design","Video production","Corrections","Custom skills","Project notes"];
    static string TitleOf(int n)=>English?EnglishSections[n]:MemoryBook.Sections[n];

    void MemoryPage(){
        var current=Reading;
        var export=Btn(T("导出文档","Export"),ExportOptions,"Btn","Restore","ExportMind");
        export.IsEnabled=current!=null;
        var gen=Main(current==null&&!historyMode?T("生成本机预览","Preview locally"):
            historyMode?T("更新记忆库","Update library"):T("保存到备份库","Save to backup"),
            ()=>{if(!historyMode&&preview==null)PreviewMemory();else if(!historyMode&&preview!=null)RequestBackup(true,preview.Edits,true);else RequestBackup(true);},"UpdateMind");
        gen.IsEnabled=inv.CanPreview;
        Header(Line(export.Margin(r:10),gen));
        var top=Stack(Tabs([T("本机预览","Local preview"),T("历史版本","Version history")],historyMode?1:0,
            i=>{historyMode=i==1;Render();},"MemoryMode"));
        if(historyMode){
            if(versions.Count>0){
                var version=Choices(versions,Math.Max(0,versions.FindIndex(x=>x.Id==bookId)),"MindVersions",T("记忆库版本","Memory version"));
                version.SelectionChanged+=async(_,_)=>{if(version.SelectedItem is Snapshot s)await LoadMemory(s);};
                top.Children.Add(version.Margin(t:13,b:12));
                if(book==null&&job==null){
                    var preferred=versions[0];
                    Dispatcher.BeginInvoke(new Action(async()=>{if(page==1&&historyMode&&book==null&&job==null&&versions.Contains(preferred))await LoadMemory(preferred);}));
                }
            }
        }else{
            string info=preview==null?T("无需连接备份盘。先在本机整理并检查使用习惯。","Preview habits from local files without a backup drive."):
                T($"{preview.Sources.Count} 个会话来源  ·  {preview.Skills} 个技能  ·  {preview.Corrections} 条纠错候选",
                    $"{CountEn(preview.Sources.Count,"source")}  ·  {CountEn(preview.Skills,"skill")}  ·  {CountEn(preview.Corrections,"possible correction")}");
            if(inv.MemoryCount==0&&inv.CanPreview)info=preview==null?
                T("未找到长期记忆文档，可从本机对话或规则整理习惯。","No memory documents. You can still preview local chats or rules."):
                T("未找到长期记忆文档，已根据其他本机资料整理预览。","No memory documents. Preview created from other local sources.");
            top.Children.Add(Box(Pair(Before(Glyph("Hint",17).Margin(r:10),Hint(info)),Link(T("查看来源","Sources"),ChangeSource,"MindSource")),"#EFF6FF",8,9).Margin(t:14,b:13));
        }
        if(current==null){
            string header=historyMode?versions.Count>0?T("正在读取历史版本","Loading version"):T("还没有可读的历史版本","No saved versions"):
                inv.CanPreview?T("先看看本机资料里有哪些习惯","Preview your working habits"):T("还没找到可整理的资料","No sources for memory yet");
            string description=historyMode?T("可以打开自己的备份库，或从本机资料生成记忆库。","Open your backup or preview data from this PC."):
                T("会检查可读的对话、长期记忆、规则和技能。先预览，再决定是否保存或导出。","Review your chats, memory, rules and skills before saving or exporting.");
            var options=Line();
            if(historyMode){
                if(versions.Count==0)options.Children.Add(Main(HasLibrary?T("去解锁","Unlock"):T("恢复已有备份","Open a backup"),()=>{if(HasLibrary)Navigate(5);else ChooseExisting();},"MindOpen"));
            }else if(inv.CanPreview)options.Children.Add(Main(T("生成记忆库预览","Create preview"),PreviewMemory,"MakePreview"));
            else options.Children.Add(Btn(T("更改数据来源","Change source"),ChangeSource));
            options.Children.Add(Link(T("换账号怎么用？","How to switch accounts"),()=>Guide(1),"MemoryHelp").Margin(14));
            Body.Content=Fill(top,Scroll(Stack(Art(2,145,135).Center().Margin(t:20),Txt(header,18,"Ink",true,true).Center().Margin(t:7),
                Hint(description).Center().Margin(t:10,b:20),options.Center())));return;
        }
        var cats=Stack();
        for(int i=0;i<MemoryBook.Sections.Length;i++){
            int n=i;
            var btn=Link(TitleOf(n),()=>{category=n;Render();},"Category"+n);
            btn.Content=Txt(TitleOf(n),compact?13:14.5,n==category?"Blue":"Ink",n==category);
            btn.MinHeight=compact?37:41;btn.Padding=new Thickness(10,5,8,5);btn.ToolTip=TitleOf(n);
            btn.Background=B(category==n?"#E6F1FF":"#00000000");
            btn.HorizontalContentAlignment=HorizontalAlignment.Left;
            cats.Children.Add(btn.Margin(b:2));
        }
        var side=Box(Scroll(cats).Margin(r:12));side.BorderBrush=B("Rule");side.BorderThickness=new Thickness(0,0,1,0);
        var note=current.Pages.GetValueOrDefault(SectionName,"");
        var read=PageReader(note);
        read.Named("MemoryNote",TitleOf(category));
        var edit=Link(T("修订","Edit"),EditMemory,"EditNote");
        edit.IsEnabled=!historyMode||bookId==versions.FirstOrDefault()?.Id;
        if(!edit.IsEnabled)edit.Content=T("历史版本只读","Read-only version");
        if(!edit.IsEnabled)edit.ToolTip=T("历史版本只读，请改用最新版本。","Older versions are read-only. Select the latest version.");
        var sub=Pair(Txt(TitleOf(category),compact?16:18,"Ink",true),edit).Margin(b:7);
        var help=Link(T("换账号怎么用？","Account help"),()=>Guide(1),"MemoryHelp","Hint");
        var copy=Main(T("复制完整交接说明","Copy handoff"),CopyHandoff,"CopyNote","Copy");
        var bottom=Stack(Rule().Margin(t:9,b:9),Pair(help,copy));
        var detail=Fill(sub,read,bottom).Margin(l:compact?12:22);
        Body.Content=Fill(top,Pair(side,detail,compact?166:English?212:198));
    }
    static RichTextBox PageReader(string text){
        var doc=new FlowDocument{PagePadding=new Thickness(1,4,12,3),FontSize=15.5,Foreground=B("Ink")};
        bool gap=false;
        foreach(string line in text.Replace("\r","").Split('\n')){
            string row=line.Trim();
            if(row==""){gap=true;continue;}
            if(row.StartsWith("# ")&&doc.Blocks.Count==0)continue;
            bool heading=row.StartsWith("##");
            if(heading)row=row.TrimStart('#',' ');
            if(row.StartsWith("- "))row="• "+row[2..];
            var p=new Paragraph{LineHeight=heading?27:24,Margin=new(0,doc.Blocks.Count==0?0:heading?14:gap?6:1,0,0)};
            if(heading){p.FontSize=17;p.FontWeight=FontWeights.SemiBold;if(row.Contains("我的修订"))p.Foreground=B("Blue");}
            var runs=row.Split("**");
            for(int j=0;j<runs.Length;j++){
                var span=new Run(runs[j]);
                if(j%2!=0&&j+1<runs.Length)span.FontWeight=FontWeights.SemiBold;
                p.Inlines.Add(span);
            }
            doc.Blocks.Add(p);gap=false;
        }
        return new RichTextBox(doc){IsReadOnly=true,IsUndoEnabled=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            BorderThickness=new(0),Padding=new(0),Background=B("#FFFFFF")};
    }
    static TextBox Reader(string body){
        var t=new TextBox{Text=body,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalContentAlignment=VerticalAlignment.Top,Background=System.Windows.Media.Brushes.White,BorderThickness=new(0),Padding=new(2,5,12,4),FontSize=15.5};
        TextBlock.SetLineHeight(t,26);return t;
    }
    async void PreviewMemory(){
        if(!inv.CanPreview){ChangeSource();return;}
        var old=preview;
        MemoryBook? result=null;
        if(await Run((progress,ct)=>{result=MemoryBook.Preview(sources,prefs,old,ct,progress);return Task.CompletedTask;})){
            preview=result;historyMode=false;Render();
            if(result!.ParseWarnings>0)Notice(T("部分记录未能解析","Some records could not be read"),T($"已跳过 {result.ParseWarnings} 个来源，其他内容仍可核对。",$"{CountEn(result.ParseWarnings,"source")} skipped. Review the rest before export."),true);
        }
    }
    async Task OpenMemory(Snapshot snapshot,CancellationToken ct){
        using var tmp=new WorkFolder();
        var current=await MemoryBook.Read(vault,tmp.Root,snapshot,ct);
        if(MemoryBook.Sections.Any(k=>!current.Pages.ContainsKey(k)))throw new InvalidDataException("个人记忆库文档不完整。");
        book=current;bookId=snapshot.Id;
    }
    async Task LoadMemory(Snapshot snapshot){
        if(await Run((_,ct)=>OpenMemory(snapshot,ct))){Render();}
        else{historyMode=false;bookId=null;book=null;Render();}
    }
    void CopyHandoff(){
        if(Reading==null)return;
        var text=Reader(Reading.Pages[MemoryBook.Sections[0]]);
        text.IsReadOnly=false;text.Height=compact?235:320;text.BorderBrush=B("Rule");text.BorderThickness=new(1);text.Padding=new(12);
        text.Named("HandoffDraft",T("完整交接说明","Handoff text"));
        var panel=Stack(Hint(T("请先删去不想分享的信息。这里的修改只影响本次复制，不会覆盖原文。","Remove private details. Changes here apply to this copy only.")).Margin(b:10),text,
            Hint(T("复制后，登录新 Codex 账号，新建对话，粘贴全文并发送。不会自动写入云端记忆。","Sign in to the new Codex account and paste the full text into a new chat. This does not migrate cloud memory.")).Margin(t:12));
        Sheet(T("复制完整交接说明","Copy the full handoff"),"Copy",panel,End(Cancel(),Main(T("确认复制","Copy text"),()=>{
            if(string.IsNullOrWhiteSpace(text.Text))return;
            CloseSheet();Copy(text.Text,T("在新 Codex 账号新建对话，粘贴后核对并发送。","Paste, review and send in a new chat on your new Codex account."));
        },"ConfirmCopy")),730);
    }
    void EditMemory(){
        var current=Reading;if(current==null)return;
        var input=new TextBox{Text=current.Edits.GetValueOrDefault(SectionName,""),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=210,MaxLength=6000,VerticalContentAlignment=VerticalAlignment.Top}.Named("Note");
        var error=Txt("",13,"Red",false,true);
        var text=Stack(Hint(T("填写更正和适用范围。修订优先显示，留空可撤销。保存到备份库会保留旧版。","Add corrections and their scope. Clear the text to undo. Saving to the archive keeps older versions.")).Margin(b:12),input,error.Margin(t:7));
        void Apply(){
            var edits=new Dictionary<string,string>{{SectionName,input.Text}};
            try{
                using var temp=new WorkFolder();
                var copy=System.Text.Json.JsonSerializer.Deserialize<MemoryBook>(System.Text.Json.JsonSerializer.Serialize(current))!;
                copy.Revise(temp.Root,edits);
                CloseSheet();
                if(historyMode)RequestBackup(true,edits);
                else{preview=copy;Render();Notice(T("预览已修订","Preview updated"),T("尚未保存到磁盘。可导出文档或保存到备份库。","Export or save to your backup to keep these changes."));}
            }catch(Exception e){error.Text=Friendly(e);}
        }
        Sheet(T("修订 · ","Edit · ")+TitleOf(category),"Book",text,End(Cancel(),Main(historyMode?T("保存修订","Save revision"):T("更新预览","Update preview"),Apply,"SaveNote")));
        input.Focus();
    }
    void ExportOptions(){
        var current=Reading;if(current==null)return;
        void Export(string? section){
            CloseSheet();
            var p=Folder(T("导出为明文。请在备份库以外选择安全位置","Select a private folder outside your backup for readable files"));
            if(p==null)return;
            try{
                if(Format.Within(p,vault.Root)||Format.Within(p,sources.Home)||Format.Within(p,sources.Agents))throw new IOException("请在备份库、Codex 和技能目录以外选择导出位置。");
                var folder=current.ExportTo(p,section);
                Notice(T("已导出可读文档","Documents exported"),folder,false,()=>OpenFolder(folder),T("打开文件夹","Open folder"));
            }catch(Exception e){Notice(T("无法导出","Export failed"),Friendly(e),true);}
        }
        Sheet(T("独立导出","Export documents"),"Restore",Stack(Hint(T("文档无需钥匙即可阅读。请选择私有目录，分享前检查个人信息。","These documents will be readable without a key. Keep them private.")).Margin(b:15),Rule(),
            DataRow("Book",TitleOf(category),Link(T("仅导出本篇","Export this page"),()=>Export(SectionName),"ExportOne")),
            DataRow("Folder",T("全部 11 篇 Markdown 文档","All 11 Markdown files"),Link(T("导出全部","Export all"),()=>Export(null),"ExportAll")),
            DataRow("Rules",T("长期规则草稿","Long-term rules draft"),Link(T("检查草稿","Review draft"),RuleDraft,"DraftRules"),T("仅建议已确认的通用修订。","Review your confirmed general preferences."))),
            End(Cancel()));
    }
    void RuleDraft(){
        if(Reading==null)return;
        var draft=new TextBox{Text=Reading.RuleDraft(),Height=190,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Top,MaxLength=6000};
        var message=Hint(T("只保留你确认长期适用的要求，空白时可手动填写。不要加入旧任务、项目决定或授权。草稿不会自动写入 Codex。","Include only confirmed global preferences. Leave out tasks, project decisions and permissions. No Codex settings will be changed."));
        var warning=Txt("",14,"Red",false,true);
        Sheet(T("导出规则草稿","Export rules draft"),"Rules",Stack(message,draft.Margin(t:13,b:7),warning),End(Cancel(),Main(T("导出草稿","Export draft"),()=>{
            string value=draft.Text.Trim();
            if(value.Length==0||Portable.Clean(value)!=value||Regex.IsMatch(value,@"(?i)授权|付费|运行|自动上传|密码|钥匙|令牌|批准|API.?key|token|execute|publish|approve|password|secret")){
                warning.Text=T("请填写不含凭据和授权的通用工作偏好。","Enter preferences without credentials or authorization.");return;
            }
            string? folder=Folder(T("选择草稿位置","Choose a folder for the draft"));if(folder==null)return;
            try{
                if(Format.Within(folder,sources.Home)||Format.Within(folder,vault.Root)||Format.Within(folder,sources.Agents))throw new IOException("请在备份库、Codex 和技能目录以外选择导出位置。");
                Format.NoLinks(folder);
                var path=Path.Combine(folder,"AGENTS.draft-"+Guid.NewGuid().ToString("N")[..6]+".md");
                Format.AtomicWrite(path,Encoding.UTF8.GetBytes("# 已确认的通用工作偏好\n\n"+value+"\n"));
                CloseSheet();Notice(T("草稿已导出，未改动现有规则","Draft exported. Existing rules are unchanged."),path,false,()=>OpenFolder(folder),T("打开文件夹","Open folder"));
            }catch(Exception e){warning.Text=Friendly(e);}
        },"SaveDraft")));
    }
}
