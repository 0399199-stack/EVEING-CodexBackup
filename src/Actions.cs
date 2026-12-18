using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace CodexVault;

public partial class MainWindow
{
    void ChangeSource(){
        if(Veil.IsVisible)CloseSheet();
        var normal=Sources.Resolve(profile,null);
        var automatic=Sources.Resolve(profile,environment);
        var contents=Stack(Hint(T("只读取你有权使用的本机资料。不同目录独立扫描，切换来源会重置工程勾选。","Only choose your own local data. Changing sources resets project selections.")).Margin(b:16),Rule());
        var candidates=new[]{sources.Home,automatic.Home,normal.Home}.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach(var candidate in candidates){
            string note=candidate==sources.Home?T("当前来源","Current source"):candidate==normal.Home?T("Windows 用户目录","Windows profile"):T("环境变量","CODEX_HOME");
            var button=Link(T("使用","Use"),()=>SetSource(candidate));
            button.IsEnabled=Sources.LooksLikeHome(candidate);
            string detail=candidate;
            if(alternatives.TryGetValue(candidate,out var found))
                detail+="\n"+T($"{found.Sessions.Count} 个聊天文件  ·  {found.MemoryCount} 份记忆文档  ·  {found.Databases.Count} 个数据库",
                    $"{CountEn(found.Sessions.Count,"chat file")}  ·  {CountEn(found.MemoryCount,"memory file")}  ·  {CountEn(found.Databases.Count,"database")}");
            contents.Children.Add(DataRow("Folder",note,button,detail).Margin(t:5));
        }
        contents.Children.Add(Hint(T("仅检测当前 Windows 用户的本机资料。若用过多个账号，请先核对记录。","Local files may span multiple Codex accounts on this Windows profile.")).Margin(t:15));
        Sheet(T("本机数据来源","Local data sources"),"Folder",contents,Pair(Link(T("恢复自动识别","Auto-detect"),()=>SetSource(null),"AutoDetect"),
            Main(T("选择其他目录","Choose another folder"),()=>{string? p=Folder(T("选择本人的 .codex 或自定义 Codex 文件夹","Select your .codex or custom Codex folder"));if(p!=null)SetSource(p);},"ChooseSource","Folder")));
    }
    async void SetSource(string? path){
        CloseSheet();
        try{
            string? chosen=path==null?null:Sources.Pick(path);
            var next=Sources.Resolve(profile,environment,chosen);
            if(Format.Within(next.Home,vault.Root)||Format.Within(vault.Root,next.Home))throw new IOException("请把备份库与原始数据分开放置。");
            if(!next.Home.Equals(sources.Home,StringComparison.OrdinalIgnoreCase)){
                if(notifyLeave&&draft.Pending){LeaveDraft(()=>SetSource(path));return;}
                prefs.Manual=[];prefs.Selected=[];prefs.Excluded=[];prefs.SelectedFor=null;projectQuery="";onlySelected=false;
                historyMode=false;preview=null;book=null;selectedSkill=null;
            }
            sources=next;prefs.Home=chosen;Save();LoadDraft();
            await Reload();
        }catch(Exception ex){Notice(T("未能更改来源","Could not change source"),Friendly(ex),true,ChangeSource,T("重新选择","Try again"));}
    }
    void LocationChoice(){
        Sheet(T("备份位置","Backup location"),"Disk",Stack(Hint(vault.Root),Rule().Margin(t:16,b:8),
            DataRow("Folder",T("新建备份","New backup"),Link(T("选择空目录","Select empty folder"),ChooseNew,"ChooseNew"),
                T("保留原有备份，另建新库和新钥匙。","New archive and key. Your old backup stays intact.")),
            DataRow("Restore",T("打开已有备份","Open a backup"),Link(T("选择备份库","Choose backup"),ChooseExisting,"ChooseRepo"),
                T("选择包含 Vault 的文件夹，继续原有历史。","Select the folder containing Vault.")),
            DataRow("Copy",T("复制已有备份","Copy existing backup"),Link(T("复制并校验","Copy & verify"),CopyArchive,"CopyLibrary"),
                T("复制加密库中的全部版本并回读校验。","Verify a copy of all encrypted versions."))),End(Cancel()));
    }
    void ChooseNew(){
        CloseSheet();
        var dir=Folder(T("请选择一个空文件夹。也可在窗口中新建文件夹。","Select or create an empty folder for your new backup"));
        if(dir==null)return;
        if(File.Exists(Path.Combine(dir,"Vault","config"))||Path.GetFileName(dir)=="Vault"&&File.Exists(Path.Combine(dir,"config"))){
            Confirm(T("发现已有备份","Existing backup found"),T("这个位置已有备份。打开后可查看原来的历史。","This folder contains a backup. Open its existing history?"),T("打开","Open"),()=>OpenExisting(dir));return;
        }
        try{
            if(Directory.EnumerateFileSystemEntries(dir).Any()){
                string sub=Path.Combine(dir,"Codex备份");
                if(!Directory.Exists(sub)){
                    Confirm(T("使用一个独立文件夹","Create a dedicated folder"),T("这里已有文件。将使用下面的新文件夹，保留原有内容。","This folder is in use. Use this new subfolder and keep its contents unchanged?")+"\n\n"+sub,T("使用该位置","Use this location"),()=>AdoptNew(sub));
                    return;
                }
                if(File.Exists(Path.Combine(sub,"Vault","config"))){Confirm(T("发现已有备份","Existing backup found"),sub,T("打开","Open"),()=>OpenExisting(sub));return;}
                dir=sub;
            }
            AdoptNew(dir);
        }catch(Exception e){Notice(T("无法选择这个位置","Cannot use this location"),Friendly(e),true,ChooseNew,T("重新选择","Try again"));}
    }
    void AdoptNew(string path){
        try{
            Destinations.ValidateNew(path,sources,true);
            var next=new Vault(path);SwitchVault(next,false);
        }catch(Exception e){Notice(T("无法选择这个位置","Cannot use this location"),Friendly(e),true,ChooseNew,T("重新选择","Try again"));}
    }
    void ChooseExisting(){
        CloseSheet();
        var dir=Folder(T("选择包含 Vault 的备份文件夹","Choose the backup folder containing Vault"));
        if(dir!=null)OpenExisting(dir);
    }
    void OpenExisting(string dir){
        try{
            if(Path.GetFileName(dir).Equals("Vault",StringComparison.OrdinalIgnoreCase)&&File.Exists(Path.Combine(dir,"config")))dir=Directory.GetParent(dir)!.FullName;
            var next=new Vault(dir);
            if(!next.Initialized)throw new IOException("请选择包含 Vault 的备份文件夹。");
            if(Destinations.Overlaps(next.Root,sources))throw new IOException("请把备份库与原始数据分开放置。");
            SwitchVault(next,true);
        }catch(Exception ex){Notice(T("无法打开备份库","Could not open backup"),Friendly(ex),true,ChooseExisting,T("重新选择","Try again"));}
    }
    async void SwitchVault(Vault next,bool existingRepo){
        CloseSheet();
        if(notifyLeave&&draft.Pending){LeaveDraft(()=>SwitchVault(next,existingRepo));return;}
        keyProof=null;keyProblem=null;testedFile=null;postflight=null;
        prefs.Remember(next);Save();vault=next;showRestore=false;LoadDraft();
        book=null;bookId=null;preview=null;historyMode=existingRepo;restoredFolder=null;chosenVersion=null;needsExtraction=false;
        page=existingRepo&&(!next.Unlocked||page==5)?5:0;BuildSidebar();await Reload();
        if(existingRepo&&IsOpen)Notice(T("已打开备份库","Backup opened"),T("核对位置后，可以继续备份或恢复。","Review the location before backing up or restoring."),false,()=>Navigate(9),T("查看历史","View history"));
    }
    async void CopyArchive(){
        CloseSheet();
        if(!IsOpen||!vault.HasExport){
            Notice(T("请先解锁并另存钥匙","Unlock and save your key first"),T("复制后仍需要原来的恢复钥匙。","The copy will use your original recovery key."),true,()=>Navigate(5),T("备份钥匙","Recovery key"));return;
        }
        var dir=Folder(T("将全部历史复制到独立空文件夹","Copy all backup versions to an empty folder"));
        if(dir==null)return;
        Vault? result=null;
        if(await Run(async (report,ct)=>{CheckTarget(true);result=await vault.CopyTo(dir,sources,report,ct);}))
            Confirm(T("副本已通过完整校验","Copy verified"),T("旧库保留在原处。要将以下位置设为当前备份库吗？","The old backup is unchanged. Use this verified copy as the current backup?")+"\n\n"+dir,T("切换到副本","Use copy"),()=>SwitchVault(result!,true));
    }
    void CheckTarget(bool required){
        if(!Destinations.Ready(vault.Root)||!prefs.Matches(vault))throw new IOException(T("备份盘已断开或发生变更，请重新选择。","Backup drive disconnected or replaced. Select your backup again."));
        if(required&&(!vault.Initialized||!vault.Unlocked))throw new IOException("请先创建或解锁备份。");
        if(!vault.Initialized)Destinations.ValidateNew(vault.Root,sources,true);
        else if(!vault.Unlocked||prefs.Destination==null)throw new IOException("请先用原电脑保存的恢复钥匙解锁。");
    }
    void RequestBackup(bool memoryOnly,Dictionary<string,string>? changes=null,bool fromPreview=false,Dictionary<string,Decision>? choices=null,bool reviewedDraft=false,bool move=false){
        if(changes==null&&draft.Pending&&!reviewedDraft){
            Sheet(T("一起保存本机草稿？","Include your local draft?"),"Book",
                Hint(T("草稿只属于当前来源和备份库。一起保存会将修订写入新的备份版本。选择暂不合并时，草稿仍保留在本机。","Include local edits in this backup, or leave them on this PC for later.")),
                End(Cancel(),Btn(T("暂不合并","Keep local"),()=>{CloseSheet();RequestBackup(memoryOnly,null,false,null,true,move);},"Btn",null,"SkipDraft").Margin(r:10),
                    Main(T("一起保存","Include draft"),()=>{CloseSheet();RequestBackup(memoryOnly,draft.Edits,true,draft.Choices,true,move);},"IncludeDraft")));
            return;
        }
        if(fromPreview&&draft.Pending){changes=draft.Edits;choices=draft.Choices;}
        if(!ready||HasLibrary&&!IsOpen){
            Notice(T("请先选择可用的备份位置","Choose an available backup location"),driveIssue??T("请先解锁当前备份库，或选择其他位置。","Unlock this backup or select a new location."),true,LocationChoice,T("选择位置","Choose location"));return;
        }
        bool needsAck=false;
        string notes="";
        bool readingLocal=!memoryOnly||changes==null||fromPreview;
        if(readingLocal){
            if(inv.Issues.Count>0){
                needsAck=true;
                notes+=T("以下目录无法完整读取，请先核对。","Some folders could not be read completely.")+"\n"+string.Join("\n",inv.Issues)+"\n";
            }
            if(MultipleHomes||HasLibrary&&versions.Count>0&&!string.Equals(prefs.LastSource,sources.Home,StringComparison.OrdinalIgnoreCase)){
                needsAck=true;
                notes+=T("本次来源","Source")+"  "+sources.Home+"\n";
                if(HasLibrary&&versions.Count>0)
                    notes+=T("继续会保留库内已有的手动修订。请确认这份备份和本机资料都属于你，其他人请新建备份。",
                        "Existing edits will be retained. Continue only if this backup and local data are yours. Otherwise create a new backup.")+"\n";
            }
        }
        if(!memoryOnly&&prefs.SelectedFor==sources.Home&&prefs.Selected.Any(p=>!projects.Any(x=>x.PathName.Equals(p,StringComparison.OrdinalIgnoreCase)&&x.Included&&x.Available))){
            notes+=T("上次勾选的部分工程目前不可用。本次只备份可用项。请先核对工程清单。","Some previous projects are unavailable and will be skipped. Review project selection.")+"\n";needsAck=true;
        }
        if(!HasLibrary&&memoryOnly){needsAck=true;notes+=T("只保存个人记忆文档，原始聊天、图片和工程未包含。","This only saves the memory library. Chats, images and projects are excluded.")+"\n";}
        if(!HasLibrary&&existing.Length>0){needsAck=true;notes+=T("将创建一份独立备份和新钥匙。若要继续原来的版本，请先打开已有备份。","This creates a separate archive and key. To continue existing history, open that backup first.")+"\n";}
        if(!HasLibrary&&string.Equals(Path.GetPathRoot(sources.Home),Path.GetPathRoot(vault.Root),StringComparison.OrdinalIgnoreCase)){
            needsAck=true;notes+=T("原件和备份位于同一盘，建议另存一份到独立硬盘。","The backup is on the same drive. Keep a separate copy on another disk.")+"\n";
        }
        void StartAction()=>StartBackup(memoryOnly,changes,fromPreview,choices,move);
        if(needsAck)Confirm(T("确认本次保存范围","Review this backup"),notes+"\n"+vault.Root,T("确认保存","Save"),StartAction);
        else StartAction();
    }
    async void StartBackup(bool memoryOnly,Dictionary<string,string>? changes,bool fromPreview,Dictionary<string,Decision>? choices=null,bool move=false){
        if(Busy)return;
        using var operation=new Operation(this);
        var previousDraft=Drafts;
        var plan=memoryOnly?new ProjectPlan([],[]):ProjectPlan.From(projects);
        Result? result=null;
        bool fresh=!vault.Initialized;
        string? expect=changes==null?null:fromPreview?versions.FirstOrDefault()?.Id:bookId;
        bool ok=await Run(async (progress,ct)=>{
            CheckTarget(!fresh);
            if(plan.Roots.Length>0){
                progress.Report(new("统计工程大小","",0));
                var estimate=plan.Estimate(vault,sources,ct);
                if(estimate.Files==0)throw new IOException(T("所选工程没有可备份的文件。","The selected projects contain no eligible files."));
                if(fresh)Format.RequireSpace(vault.Root,inv.Total+estimate.Bytes+(128L<<20));
            }
            result=await new Backup(vault,sources,prefs).Create(plan.Roots,progress,ct,memoryOnly,revisions:changes,expectedVersion:expect,omitted:plan.Excluded,fromPreview:fromPreview,choices:choices);
        });
        if(fresh&&vault.Initialized&&vault.Unlocked){
            prefs.Remember(vault);Save();
            if(draft.Pending){
                try{Drafts.Write(draft);previousDraft.Write(new());}
                catch(Exception e){Notice(T("草稿仍保留在原位置","Draft kept at its original location"),Friendly(e),true);}
            }
        }
        if(!ok)return;
        var done=result!;
        prefs.Remember(vault);
        if(!memoryOnly||changes==null||fromPreview)prefs.LastSource=sources.Home;
        Save();
        if(fromPreview&&draft.Pending){
            try{Drafts.Write(new());draft=new();notifyLeave=false;}
            catch(Exception){Notice(T("原草稿已保留","Original draft retained"),T("请核对备份版本。","Review the saved version."),true);}
        }
        book=null;bookId=null;if(!draft.Pending)preview=null;historyMode=true;
        await Reload();
        bool checkedAll=(prefs.VerifyAfterBackup||move)&&!done.Unchanged;
        if(checkedAll&&!await VerifyArchive(true))return;
        var info=done.Info;
        if(move){SelectVersion(done.Version);Render();}
        string title=done.Unchanged?T("内容没有变化","No changes"):memoryOnly?T("个人记忆库已保存","Memory library saved"):T("已完成备份和索引检查","Backup and index check complete");
        string msg=done.Unchanged?T("已复用上次版本。","Kept the previous version."):memoryOnly?
            T($"复用 {done.Reused} 份记录。可在历史版本中查看。",$"{CountEn(done.Reused,"record")} reused. See version history."):
            T($"本次新增 {Format.Size(done.Version.Added)}，聊天文本 {info.ChatTexts} 份，记忆文档 {info.MemoryFiles} 份。",
              $"Added {Format.Size(done.Version.Added)}. {CountEn(info.ChatTexts,"transcript")}, {CountEn(info.MemoryFiles,"memory document")}.");
        if(info.Notes.Count>0||info.ParseErrors>0){
            title=T("已备份，请核对提示","Backup completed with notes");msg+=" "+T($"有 {info.Notes.Count} 条提示，{info.ParseErrors} 项内容未能解析。",$"{CountEn(info.Notes.Count,"note")}, {CountEn(info.ParseErrors,"parsing issue")}.");
        }
        if(checkedAll)title+=T(" · 完整校验通过"," · Full verification passed");
        if(!vault.HasExport)msg+=" "+T("请将钥匙单独保管。","Save your key separately.");
        if(move){Notice(title,msg,false,!vault.HasExport?SaveKey:CheckKey,!vault.HasExport?T("另存备份钥匙","Save key"):T("验证我的钥匙","Verify my key"));return;}
        Notice(title,msg,false,!vault.HasExport?SaveKey:()=>Navigate(memoryOnly?1:9),!vault.HasExport?T("另存恢复钥匙","Save key"):T("查看历史","History"));
    }
}
