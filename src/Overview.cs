using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace CodexVault;

public partial class MainWindow
{
    static Border Banner(UIElement left,Image? image,double padding=21)
    {
        var text=Box(left).Margin(padding,padding-2,0,padding-2);
        text.VerticalAlignment=VerticalAlignment.Center;
        return Box(image==null?text.Margin(padding,padding-2,padding,padding-2):Pair(text,image),"Banner",0,13);
    }
    UIElement DestinationRow(){
        var path=Txt(vault.Root,15,"Ink").Named("DiskName",vault.Root);path.ToolTip=vault.Root;
        return Box(Pair(Before(Glyph("Folder").Margin(12,0,13),path.Margin(r:8)),Btn(T("选择文件夹","Choose folder"),ChooseNew,"Btn",null,"ChooseNew")),"Panel",5,10,"Edge");
    }
    long? projectBytes;
    bool sizeUnavailable;
    string Capacity(long? bytes){
        string other=Format.Size(inv.Total),space=ready?Format.Size(free):"—";
        string extra=bytes.HasValue?Format.Size(bytes.Value):sizeUnavailable?T("待核对","Unknown"):"…";
        string total=bytes.HasValue?Format.Size(checked(inv.Total+bytes.Value)):"—";
        return T($"原始合计约 {total}   ·   工程 {extra}   ·   其他 {other}   ·   可用 {space}",
                 $"Source ~{total}   ·   Projects {extra}   ·   Other {other}   ·   Free {space}");
    }
    async void EstimateHome(){
        if(SelectedCount==0||projectBytes!=null||sizeUnavailable||folderScan!=null)return;
        var plan=ProjectPlan.From(projects);var current=vault;var source=sources;
        using var scan=new CancellationTokenSource();folderScan=scan;
        try{
            long bytes=(await Task.Run(()=>plan.Estimate(current,source,scan.Token),scan.Token)).Bytes;
            if(!scan.IsCancellationRequested)projectBytes=bytes;
        }catch(OperationCanceledException){}
        catch(Exception){if(!scan.IsCancellationRequested)sizeUnavailable=true;}
        finally{if(folderScan==scan)folderScan=null;}
        if(!scan.IsCancellationRequested&&IsLoaded&&page==0&&job==null)Render();
    }
    static string Since(DateTimeOffset t){
        var elapsed=DateTimeOffset.Now-t;
        if(elapsed.TotalMinutes<0)return T("请核对时钟","Check clock");
        if(elapsed.TotalMinutes<1)return T("刚刚","Just now");
        if(elapsed.TotalHours<1)return T($"{(int)elapsed.TotalMinutes} 分钟前",$"{(int)elapsed.TotalMinutes} min ago");
        if(elapsed.TotalDays<1)return T($"{(int)elapsed.TotalHours} 小时前",$"{(int)elapsed.TotalHours} h ago");
        return T($"{elapsed.Days} 天前",$"{CountEn(elapsed.Days,"day")} ago");
    }
    void Home(){
        EstimateHome();
        var body=Stack();
        Body.Content=Scroll(body);
        var key=Link(!HasLibrary||compact?T("备份钥匙","Recovery key"):T("备份钥匙 · ","Key · ")+KeySummary,()=>Navigate(5),"KeyShortcut","Key").Margin(r:10);
        if(First){
            Header(Line(key,Link(English?"English":"简体中文",()=>SetLanguage(!English),"HomeLanguage","Globe")),existing.Length>0?titles[0]:T("首次使用","Get started"));
            body.Children.Add(Tabs([T("备份这台电脑","Back up this PC"),T("恢复已有备份","Restore a backup")],showRestore?1:0,n=>{showRestore=n==1;Render();},"WelcomeTab").Margin(b:17));
            if(showRestore){
                body.Children.Add(OpenExistingPanel());
                return;
            }
            string detected=inv.HasData?T("已找到本机 Codex","Found data on this PC"):T("未找到本机 Codex 资料","No local data found");
            string summary=inv.HasData?T($"{inv.Sessions.Count:N0} 个聊天文件  ·  {inv.MemoryCount} 份记忆文档  ·  {inv.CustomSkills} 个自定义技能",
                $"{CountEn(inv.Sessions.Count,"chat file")}  ·  {CountEn(inv.MemoryCount,"memory doc")}  ·  {CountEn(inv.CustomSkills,"skill")}"):
                T("可以手动选择资料，或打开已有备份。","Choose a data folder or open an existing backup.");
            var check=Badge(inv.HasData?"Check":"Hint","Panel",inv.HasData?"Green":"Amber",44);
            check.CornerRadius=new(22);
            var status=Txt(detected,compact?18:20,"Ink",true,true).Named("MainState",detected);
            var notes=Stack(status,Hint(summary).Named("DataSummary",summary).Margin(t:3),
                Line(Link(T("更改数据来源","Change source"),ChangeSource,"ChangeSource").Margin(-7,5,11),
                    Link(T("重新扫描","Rescan"),async()=>await Reload(),"Refresh","Refresh").Margin(t:5)));
            body.Children.Add(Banner(Before(check.Margin(r:15),notes),null,compact?15:21));
            if(MultipleHomes){
                body.Children.Add(Pair(Hint(T("检测到多个 Codex 目录，当前只使用一个。","Multiple local folders found. Only one is used.")),
                    Link(T("核对来源","Check source"),ChangeSource,"ReviewSources")).Margin(t:5));
            }
            if(existing.Length>0){
                bool one=existing.Length==1;
                var open=Btn(one?T("打开原备份","Open backup"):T("查看已有备份","Show backups"),()=>{
                    if(one)OpenExisting(existing[0]);else{showRestore=true;Render();}
                },"Btn","Folder","FoundBackup");
                string found=one?T("发现原备份   ","Backup found   ")+existing[0]:T($"发现 {existing.Length} 个已有备份位置","Existing backups found");
                var label=Txt(found,14);label.ToolTip=found;
                body.Children.Add(Pair(Before(Glyph("Disk",17,"Mute").Margin(r:11),label),open).Margin(t:10));
            }
            body.Children.Add(Section(existing.Length>0?T("新备份保存到哪里？","Where should a new backup go?"):T("备份保存到哪里？","Where should backups go?")).Margin(t:compact?13:22,b:12));
            body.Children.Add(DestinationRow());
            body.Children.Add(Hint(Capacity(SelectedCount==0?0:projectBytes)).Named("FirstCapacity").Margin(t:8,b:7));
            if(!ready||string.Equals(Path.GetPathRoot(sources.Home),Path.GetPathRoot(vault.Root),StringComparison.OrdinalIgnoreCase))body.Children.Add(DiskLine().Margin(b:6));
            body.Children.Add(Rule());
            body.Children.Add(ProjectSummary());
            var primary=Main(T("创建我的备份","Create my backup"),()=>RequestBackup(false),"BackupNow","Backup");
            primary.IsEnabled=inv.HasData||SelectedCount>0;
            body.Children.Add(Line(primary,Link(T("预览本机资料","Preview local data"),PreviewInventory,"PreviewData").Margin(15)).Margin(t:compact?14:21));
            body.Children.Add(LockLine().Margin(t:15));
            body.Children.Add(Link(T("换机向导","Move to a new PC"),()=>StartMove(0),"HomeMove","Restore").Left().Margin(t:6));
            if(prefs.VerifyAfterBackup)body.Children.Add(Hint(T("已开启备份后自动完整校验。","Automatic full verification is on.")).Margin(26,6));
            return;
        }
        Header(Line(key,Link(T("重新扫描","Rescan"),async()=>await Reload(),"Refresh","Refresh")));
        bool complete=IsOpen&&Latest!=null;
        bool healthy=IsOpen&&!verifying&&verification?.Health==ArchiveHealth.Healthy;
        bool issues=IsOpen&&!verifying&&verification?.Health==ArchiveHealth.Issues;
        string headline=!ready?T("备份位置不可用","Location unavailable"):!IsOpen?T("备份库已加密","Backup locked"):
            issues?T("备份库需要检查","Archive needs attention"):
            complete?T("上次备份已保存","Last backup saved"):T("可以开始备份","Ready to back up");
        string detail=driveIssue??(!IsOpen?T("请用原来的备份钥匙解锁。","Unlock with your original key."):
            complete?Since(Latest!.Time)+"   ·   "+Latest.Time.LocalDateTime.ToString("yyyy-MM-dd HH:mm")+T("   ·   上次新增 ","   ·   Last added ")+Format.Size(Latest.Added):
            T("还没有完整备份","No full backup yet"));
        var icon=Badge(!ready?"Disk":!IsOpen?"Lock":issues?"Hint":healthy?"Check":"Disk","Panel",issues?"Red":healthy?"Green":IsOpen?"Blue":"Amber",compact?42:48);
        icon.CornerRadius=new(24);
        var statusText=Stack(Txt(headline,compact?18:20,"Ink",true,true).Named("MainState",headline),Hint(detail).Margin(t:4));
        Button go=!ready?Main(T("重新选择备份库","Locate backup"),ChooseExisting,"ChooseRepo","Folder"):
            !IsOpen?Main(T("用钥匙文件解锁","Unlock with key"),Unlock,"Unlock","Key"):
            issues?Main(T("查看校验报告","View report"),ViewReport,"IssueReport","Hint"):
            inv.HasData||SelectedCount>0?Main(T("立即备份","Back up now"),()=>RequestBackup(false),"BackupNow","Backup"):
            Main(T("恢复已有备份","Restore backup"),()=>Navigate(4),"BackupNow","Restore");
        go.MinWidth=compact?122:145;go.MinHeight=compact?40:43;
        var band=Pair(Before(icon.Margin(r:15),statusText.Margin(r:12)),go);
        band.MinHeight=compact?48:62;
        body.Children.Add(Banner(band,null,compact?13:18));
        var target=Txt(vault.Root,14,"Mute").Named("DiskName",vault.Root);target.ToolTip=vault.Root;
        var secondary=IsOpen?Link(T("查看历史","View history"),()=>Navigate(9),"ViewHistory"):
            Link(T("新建备份","New backup"),ChooseNew,"ChooseNew");
        body.Children.Add(Pair(Before(Glyph("Disk",16,"Mute").Margin(r:10),target),
            Line(Link(T("更改位置","Change location"),LocationChoice,"ChangeLocation").Margin(r:9),secondary)).Margin(t:7));
        ScheduleNote(body);
        body.Children.Add(HealthRow().Margin(t:6));
        if(compact&&HasLibrary)body.Children.Add(Hint(T("备份钥匙　","Recovery key   ")+KeySummary).Margin(t:5));
        string sum=Capacity(SelectedCount==0?0:projectBytes);
        var stats=Hint(sum).Named("DataSummary",sum);
        stats.ToolTip=T("原始大小包含已勾选的工程。去重、压缩后的实际新增量以备份结果为准。","Source size includes selected projects. Added bytes are measured after deduplication and compression.");
        body.Children.Add((compact?(FrameworkElement)Stack(Section(T("本次备份范围","Backup contents")),stats.Margin(t:4)):Pair(Section(T("本次备份范围","Backup contents")),stats)).Margin(t:compact?11:15,b:10));
        body.Children.Add(InventoryRows(true));
        var foot=IsOpen&&!vault.HasExport?
            Pair(Before(Glyph("Key",16,"Amber").Margin(r:10),Hint(T("换电脑前，请把钥匙另存到安全位置。","Save your key before changing computers."))),
                Line(Link(T("查看来源","View source"),ChangeSource,"ChangeSource"),Link(T("另存备份钥匙","Save key"),()=>Navigate(5),"SaveHint"))):
            Pair(LockLine(),Link(T("查看来源","View source"),ChangeSource,"ChangeSource"));
        body.Children.Add(foot.Margin(t:compact?5:8));
        body.Children.Add(Link(T("换机向导","Move to a new PC"),()=>StartMove(0),"HomeMove","Restore").Left().Margin(t:4));
    }
    FrameworkElement LockLine()=>Before(Glyph("Lock",16,"Mute").Margin(r:10),Hint(IsOpen&&vault.HasExport?T("备份已加密，下次只保存有变化的数据。","Backups are encrypted. Only changes are stored next time."):T("备份仅保存在本机，恢复钥匙请分开保管。","Backups stay local. Keep the recovery key separate.")));
    FrameworkElement DiskLine(){
        bool same=string.Equals(Path.GetPathRoot(vault.Root),Path.GetPathRoot(sources.Home),StringComparison.OrdinalIgnoreCase);
        var info=driveIssue??(T($"可用 {Format.Size(free)}",Format.Size(free)+" free")+
            (same?T("  ·  与原资料在同一盘，建议另存一份到独立硬盘。","  ·  Same drive as your data. Keep a second copy elsewhere."):""));
        return Before(Glyph(!ready||same?"Hint":"Disk",16,!ready?"Red":same?"Amber":"Green").Margin(r:8),Hint(info).Named("FreeSpace",info));
    }
    int SelectedCount=>projects.Count(p=>p.Available&&p.Included);
    FrameworkElement ProjectSummary()=>DataRow("Folder",T("项目工程","Projects"),
        Line(Txt(SelectedCount==0?T("仅保存路径","Paths only"):T($"已选 {SelectedCount} 项",$"{SelectedCount} selected"),14,"Mute").Margin(r:6),
            Link(T("选择工程","Select projects"),()=>Navigate(3),"SelectProjects")),null,"HintBlue","Blue");
    FrameworkElement InventoryRows(bool showBar=false){
        int compressed=inv.Sessions.Count(x=>x.Name.EndsWith(".zst",StringComparison.OrdinalIgnoreCase));
        var memoryDbs=inv.Databases.Where(f=>f.Name.StartsWith("memories",StringComparison.OrdinalIgnoreCase)).ToList();
        long memory=memoryDbs.Sum(f=>f.Length),rules=0;
        foreach(var (file,path) in inv.Small){
            if(path.StartsWith(@".codex\memories",StringComparison.OrdinalIgnoreCase))memory+=file.Length;
            else if(file.Name is not ("history.jsonl" or "session_index.jsonl" or ".codex-global-state.json")||path.Count(c=>c=='\\')>1)rules+=file.Length;
        }
        long images=inv.ImageSize,chats=inv.Total-images-memory-rules;
        string chat=compressed>0?T($"含归档和 {compressed} 个压缩文件",$"{CountEn(compressed,"compressed log")} included"):
            T("包含本地会话、归档与索引","Local conversations, archives and indexes");
        var rows=Stack();
        if(showBar){
            var bar=new Grid{Height=8};
            var slices=new[]{(chats,"#467BE4"),(memory,"#43A1CA"),(images,"#24A586"),(rules,"#E4A647"),(SelectedCount==0?0L:projectBytes??0L,"#899FBD")}.Where(x=>x.Item1>0).ToList();
            for(int i=0;i<slices.Count;i++){
                var (size,color)=slices[i];
                bar.ColumnDefinitions.Add(new(){Width=new GridLength(size,GridUnitType.Star)});
                var slice=new Border{Background=B(color),CornerRadius=new(i==0?4:0,i+1==slices.Count?4:0,i+1==slices.Count?4:0,i==0?4:0)};
                Grid.SetColumn(slice,i);bar.Children.Add(slice);
            }
            rows.Children.Add(Box(bar,"Rule",0,4).Margin(b:compact?6:11));
        }
        Grid Values(string info,long bytes,string id="",bool include=true){
            var count=Txt(info,13,"Mute").Named(id,info);count.ToolTip=info;
            count.TextAlignment=TextAlignment.Right;
            var size=Txt(include?Format.Size(bytes):"—",14,"Ink").Size(91);size.TextAlignment=TextAlignment.Right;
            return Pair(count,size);
        }
        rows.Children.Add(DataRow("Chat",T("聊天记录","Chats"),Values(T($"{inv.Sessions.Count:N0} 个记录文件",CountEn(inv.Sessions.Count,"log file")),chats,"ChatCount"),chat));
        rows.Children.Add(DataRow("Book",T("长期记忆","Long-term memory"),
            Values(T($"{inv.MemoryCount:N0} 份文档",CountEn(inv.MemoryCount,"document")),memory,"MemoryCount"),
            memoryDbs.Count!=0?T($"包含 {memoryDbs.Count} 个本机记忆数据库",CountEn(memoryDbs.Count,"local memory database")):
            inv.MemoryCount==0?T("尚未找到本机记忆文档","No local memory documents found"):T("记忆文档和项目摘要","Memory documents and project summaries"),"Sky","SkyInk"));
        rows.Children.Add(DataRow("Image",T("图片与附件","Images & attachments"),Values(!prefs.Images?T("未选择","Excluded"):
            T($"{inv.Images.Count:N0} 个文件",CountEn(inv.Images.Count,"file")),images,include:prefs.Images),
            T("Codex 生成的图片和已保存附件","Generated images and saved attachments"),"HintGreen","Green"));
        rows.Children.Add(DataRow("Rules",T("规则与技能","Rules & skills"),Values(!prefs.Rules?T("未选择","Excluded"):
            T($"{inv.CustomSkills} 个自定义技能",CountEn(inv.CustomSkills,"custom skill")),rules,include:prefs.Rules),
            T("全局规则、工作习惯和自定义技能","Global rules, preferences and custom skills"),"HintAmber","Amber"));
        rows.Children.Add(ProjectSummary());
        return rows;
    }
    void PreviewInventory(){
        Sheet(T("本机资料","Local data"),"Folder",Stack(Hint(sources.Home),InventoryRows(),Hint(T("本机记录可能来自多个账号，请确认需要的资料。","Local records may span accounts. Review before sharing.")).Margin(t:12)),
            End(Link(T("更改来源","Change source"),ChangeSource).Margin(r:10),Main(T("预览个人记忆","Preview memory"),()=>{CloseSheet();Navigate(1);PreviewMemory();},"GoPreview")),700);
    }
    FrameworkElement OpenExistingPanel(){
        var p=Stack(Banner(Stack(Section(T("打开自己的备份","Open your backup")),Hint(T("选择包含 Vault 的备份文件夹。换电脑时用原来的钥匙文件解锁。",
            "Select the folder containing Vault. On a new computer, unlock it with your recovery key.")).Margin(t:9,b:14),
            Main(T("选择备份文件夹","Choose backup folder"),ChooseExisting,"ChooseRepo","Folder").Left()),compact?null:Art(1,177,167).Margin(r:15)));
        if(existing.Length>0)p.Children.Add(Section(T("发现的备份位置","Found on connected drives")).Margin(t:22,b:8));
        foreach(var path in existing){
            p.Children.Add(DataRow("Disk",Path.GetFileName(path),Link(T("打开","Open"),()=>OpenExisting(path)),path));
        }
        p.Children.Add(Link(T("查看换电脑教程","Moving to another PC"),()=>Guide(2),"RecoverHelp","Book").Left().Margin(t:15));
        return p;
    }
}
