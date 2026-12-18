using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace CodexVault;

public partial class MainWindow
{
    string? chosenVersion;
    void SelectVersion(Snapshot s){
        if(chosenVersion!=s.Id&&restoredFolder!=null){
            restoredFolder=null;needsExtraction=true;postflight=null;
        }
        chosenVersion=s.Id;
    }
    bool needsExtraction;
    async void HandoffFor(Snapshot? selected){
        if(selected==null||!IsOpen||!versions.Any(v=>v.Id==selected.Id))return;
        if(!await Run(async(_,ct)=>{CheckTarget(true);await OpenMemory(selected,ct);}))return;
        historyMode=true;category=0;Navigate(1);
    }
    KeyProof? keyProof;
    string? testedFile,keyProblem;
    bool KeyWorks=>HasLibrary&&keyProof?.Current(vault)==true;
    bool ReadyToMove=>IsOpen&&!draft.Pending&&Latest!=null&&versions[0].Id==Latest.Id&&KeyWorks&&verification?.Health==ArchiveHealth.Healthy;
    string KeySummary=>KeyWorks?T("副本已验证","Copy verified"):keyProblem??(keyProof!=null?T("文件或库已变化","File or archive changed"):
        vault.HasExport?T("曾另存，待验证","Saved before · unverified"):T("未验证","Not verified"));
    void CheckKey(){
        var d=new OpenFileDialog{Title=T("选择要带到新电脑的钥匙副本","Choose the key copy you will take"),CheckFileExists=true,
            Filter=T("恢复钥匙 (*.txt)|*.txt|所有文件|*.*","Recovery key (*.txt)|*.txt|All files|*.*")};
        if(prefs.CurrentKeyFolder is string root&&Directory.Exists(root))d.InitialDirectory=root;
        if(d.ShowDialog(this)==true)_=CheckKeyAt(d.FileName);
    }
    async Task CheckKeyAt(string path){
        if(job!=null)return;
        testedFile=path;keyProblem=null;keyProof=null;
        KeyProof? proof=null;
        bool done=await Run(async(report,ct)=>{
            if(!HasLibrary||!prefs.Matches(vault))throw new IOException(T("请重新打开原备份。","Reopen your original backup."));
            report.Report(new(T("正在验证钥匙","Verifying key"),T("只使用这份文件尝试解锁。","Testing only the selected file.")));
            try{proof=await vault.VerifyKey(path,ct);}
            catch(FileNotFoundException){keyProblem=T("文件不存在","File missing");}
            catch(InvalidDataException){keyProblem=T("文件格式不符","Invalid key format");}
            catch(IOException e)when(e.Message.Contains("不匹配")){keyProblem=T("与当前库不匹配","Wrong key for this archive");}
        });
        if(done){
            keyProof=proof;
            bool valid=KeyWorks;
            Notice(valid?T("钥匙可以单独解锁当前库","This key unlocks the archive"):T("钥匙未通过验证","Key check failed"),
                valid?T("未更改本机解锁设置。请把这份钥匙与备份分开保管。","Device unlock settings unchanged. Store the key separately."):KeySummary,!valid);
        }else keyProblem=T("验证未完成","Check incomplete");
        Render();
    }
    FrameworkElement KeyDetails(){
        string name=testedFile==null?T("请选择要带走的实际文件","Choose the file you plan to take"):Path.GetFileName(testedFile);
        if(testedFile!=null&&!File.Exists(testedFile))name+=T(" · 未找到"," · missing");
        string match=KeySummary;
        string unlock=KeyWorks?T("已独立解锁","Independently unlocked"):T("尚未验证解锁","Unlock unverified");
        string check=HealthLabel;
        if(IsOpen&&verification?.Last is {} report&&report.Outcome is not (CheckOutcome.Passed or CheckOutcome.Issues))
            check+=T("（上次"," (last ")+OutcomeName(report.Outcome)+T("）",")");
        var fileLabel=Txt(name,14,"Mute").Named("TestedKeyFile");fileLabel.ToolTip=testedFile;
        return Stack(Pair(Before(Glyph("Key",17,"Mute").Margin(r:10),fileLabel),Btn(T("验证我的钥匙","Verify my key"),CheckKey,"Btn",null,"VerifyKey")).Margin(t:12,b:7),
            Hint(T($"钥匙匹配   {match}     ·     实际解锁   {unlock}     ·     完整校验   {check}",$"Key   {match}   ·   {unlock}   ·   Full check   {check}")).Named("KeyProof"),
            Txt(ReadyToMove?T("钥匙与备份均通过验证，请再核对最新资料。","Key and archive verified. Review the latest files."):
                KeyWorks&&verification?.Health==ArchiveHealth.Healthy?T("请先将最新记忆和草稿一起备份，再检查换机准备状态。","Back up recent memory changes and drafts before moving."):
                T("换机前请验证钥匙文件并完整校验备份。重启后需重新选择文件验证。","Verify the key and archive before moving. Select the file again after restart."),13,ReadyToMove?"Green":"Mute",false,true).Margin(t:6,b:10),Rule());
    }
    void Keys(){
        var p=Stack();
        bool saved=IsOpen&&vault.HasExport;
        bool missing=prefs.Destination!=null&&!ready;
        string title=missing?T("请重新连接原备份盘","Reconnect the original backup drive"):!HasLibrary?existing.Length>0?T("打开原备份，管理钥匙","Open your backup to manage its key"):T("首次备份后会生成钥匙","Your first backup creates a key"):
            !IsOpen?T("需要原来的备份钥匙","Original key required"):saved?T("已另存过备份钥匙","Recovery key saved before"):T("请另存备份钥匙","Save your recovery key");
        string detail=missing?T("原备份暂时无法打开。请连接原磁盘，或选择已有备份文件夹。","Reconnect the drive or choose the folder containing your existing backup."):IsOpen?saved?T("如果找不到原文件，可以再保存一份。原钥匙仍然有效。","You can save another copy. Your original key still works."):
            T("这把钥匙可以解锁全部备份版本。请把它单独保存在安全位置。","This key unlocks every version in this archive. Store it separately in a safe place."):
            HasLibrary?T("请选择旧电脑上单独保存的钥匙文件。新建钥匙无法解锁原备份。","Select the key file saved on the original computer. A new key cannot unlock this backup."):
            existing.Length>0?T("找到了已有备份。请在下方选择你自己的备份库。","Choose your own archive from the list below."):
            T("每个备份库都有独立钥匙。如果以前备份过，请先打开原备份。","Each archive has its own key. If you have a backup, open it first.");
        var action=IsOpen?Main(saved?T("再存一份钥匙","Save another copy"):T("另存备份钥匙","Save recovery key"),SaveKey,"SaveKey","Key"):
            HasLibrary?Main(T("用钥匙文件解锁","Unlock with key"),Unlock,"Unlock","Key"):
            existing.Length>0||missing?null:Main(T("备份这台电脑","Back up this PC"),()=>{showRestore=false;Navigate(0);},"NewBackup");
        var intro=Stack(Txt(title,compact?18:20,"Ink",true,true).Named("KeyState",title),Hint(detail).Margin(t:6));
        if(action!=null)intro.Children.Add(action.Left().Margin(t:14));
        p.Children.Add(Banner(intro,compact?null:Art(1,145,138)));
        if(HasLibrary){
            p.Children.Add(KeyDetails());
            p.Children.Add(DataRow("Disk",T("当前备份库","Current archive"),Link(T("切换备份库","Switch archive"),ChooseExisting,"ChooseRepo"),vault.Root).Margin(t:13));
        }else{
            foreach(var path in existing)
                p.Children.Add(DataRow("Disk",T("已发现备份","Backup found"),Btn(T("打开原备份","Open backup"),()=>OpenExisting(path),"Btn",null,"OpenKeyArchive"),path).Margin(t:12));
            p.Children.Add(Link(T("选择已有备份文件夹","Choose backup folder"),ChooseExisting,"ChooseRepo","Folder").Left().Margin(t:10));
        }
        void Location(string folder,bool known){
            var open=Link(T("打开文件夹","Open folder"),()=>OpenFolder(folder),"OpenKeyFolder");
            open.IsEnabled=Directory.Exists(folder);
            var label=known?T("上次使用的钥匙目录","Last key folder"):T("可能的钥匙目录 · 未核对文件","Possible key folder · unverified");
            p.Children.Add(DataRow("Folder",label,open,folder,"HintAmber","Amber").Named("KeyLocation",folder).Margin(t:5));
        }
        if(prefs.CurrentKeyFolder is string knownPath)Location(knownPath,true);
        else if(saved||HasLibrary&&!IsOpen||existing.Length>0||prefs.Destination!=null&&!ready)foreach(var folder in Destinations.KeyFolders(disks))Location(folder,false);
        p.Children.Add(Section(T("换电脑前请检查","Before you switch computers")).Margin(t:22,b:8));
        p.Children.Add(Hint(T("钥匙也叫恢复钥匙。请把它与备份分开保管，切勿发给他人。换电脑或重装 Windows 后，原来的自动解锁可能失效。",
            "Keep the recovery key separate from your backup. Never share it. Automatic unlock may stop working after moving or reinstalling Windows.")));
        p.Children.Add(Hint(T("请确认能找到钥匙文件。钥匙和可解锁的设备同时丢失后，助手无法重置钥匙。","Check that you still have the file. If both the key and the unlocked device are lost, the key cannot be reset.")).Margin(t:9));
        p.Children.Add(Link(T("查看换电脑教程","Moving to a new PC"),()=>Guide(2),"KeyGuide","Book").Left().Margin(t:14));
        Body.Content=Scroll(p);
    }
    void SaveKey(){
        if(!IsOpen){Navigate(5);return;}
        var dialog=new SaveFileDialog{Title=T("请单独保管，选择备份目录以外的安全位置","Save your key outside the backup folder"),
            FileName=T("Codex恢复钥匙_","CodexRecoveryKey_")+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".txt",
            DefaultExt=".txt",Filter=T("恢复钥匙 (*.txt)|*.txt","Recovery key (*.txt)|*.txt"),OverwritePrompt=true};
        if(prefs.CurrentKeyFolder is string folder&&Directory.Exists(folder))dialog.InitialDirectory=folder;
        if(dialog.ShowDialog(this)==true)SaveKeyTo(dialog.FileName);
    }
    void SaveKeyTo(string path){
        try{
            CheckTarget(true);
            if(!Settings.LocalPath(path)||!Destinations.Ready(path))throw new IOException(T("请选择本地或移动硬盘上的安全目录。","Choose a safe local or removable drive."));
            if(File.Exists(path))throw new IOException(T("请使用新的文件名，避免覆盖。","Use a new name to avoid overwriting a file."));
            if(Format.Within(path,sources.Home)||Format.Within(path,sources.Agents)||projects.Any(p=>p.Covered&&Format.Within(path,p.PathName)))
                throw new IOException(T("请把钥匙保存在 Codex 和已选工程目录以外。","Save the key outside Codex and selected project folders."));
            vault.ExportKey(path);
            prefs.RememberKeyFolder(path);Save();
            testedFile=path;keyProof=null;keyProblem=null;
            Render();Notice(T("钥匙已保存并回读核对","Recovery key saved and checked"),T("请将它与备份分开保管，不要发给他人。","Store it separately. Do not share it."),false,()=>OpenFolder(Path.GetDirectoryName(path)!),T("打开文件夹","Open folder"));
        }catch(Exception e){Notice(T("钥匙保存失败","Could not save key"),Friendly(e),true);}
    }
    async void Unlock(){
        var d=new OpenFileDialog{Title=T("选择旧电脑另存的恢复钥匙","Choose your original recovery key"),
            Filter=T("恢复钥匙 (*.txt)|*.txt|所有文件|*.*","Recovery key (*.txt)|*.txt|All files|*.*")};
        if(d.ShowDialog(this)!=true)return;
        if(await Run(async(_,ct)=>{
            if(!prefs.Matches(vault))throw new IOException("备份库配置异常。");
            await vault.Unlock(d.FileName,ct);
        })){
            prefs.RememberKeyFolder(d.FileName);Save();
            page=4;historyMode=true;BuildSidebar();await Reload();
            Notice(T("备份库已解锁","Backup unlocked"),T("选择版本，然后提取到独立文件夹。","Choose a version and extract to a separate folder."));
        }
    }
    void Recovery(){
        Header(Line(Link(T("打开其他备份库","Open another backup"),ChooseExisting,"ChooseRepo","Folder").Margin(r:10),
            Main(T("换机向导","Move to a PC"),()=>StartMove(HasLibrary&&inv.HasData?0:1),"MoveWizard","Restore")));
        if(!HasLibrary){Body.Content=Scroll(OpenExistingPanel());return;}
        if(!IsOpen){
            Body.Content=Scroll(Banner(Stack(Section(T("先解锁备份","Unlock your backup")),Hint(vault.Root).Margin(t:10,b:16),
                Main(T("用钥匙文件解锁","Unlock with key"),Unlock,"Unlock","Key").Left()),compact?null:Art(1,162,160)));return;
        }
        var backups=versions.Where(v=>!v.Tags.Contains(Backup.MindTag)).ToList();
        var p=Stack(Hint(vault.Root).Margin(b:7),HealthRow(true),Rule().Margin(t:11,b:14));
        if(backups.Count>0){
            var version=Choices(backups,Math.Max(0,backups.FindIndex(v=>v.Id==chosenVersion)),"Versions",T("备份版本","Backup version"));
            var summary=Hint("");
            void Select(){
                if(version.SelectedItem is not Snapshot s)return;
                SelectVersion(s);
                summary.Text=T($"{s.Count("txt-")} 份聊天文本   ·   {s.Count("mem-")} 份记忆文档   ·   {s.Count("extra-")} 个另选工程目录   ·   新增 {Format.Size(s.Added)}",
                    $"{CountEn(s.Count("txt-"),"transcript")} · {CountEn(s.Count("mem-"),"memory file")} · {CountEn(s.Count("extra-"),"project folder")} · {Format.Size(s.Added)} added");
            }
            version.SelectionChanged+=(_,_)=>Select();Select();
            p.Children.Add(Stack(Section(T("选择备份版本","Choose a backup")),version.Margin(t:11,b:8),summary,Rule().Margin(t:16)));
            void TakeOut(Take take){if(version.SelectedItem is Snapshot s)Extract(s,take);}
            p.Children.Add(DataRow("Chat",T("聊天与交接资料","Chats & handoff"),Btn(T("提取聊天资料","Extract chats"),()=>TakeOut(Take.Conversation),"Btn",null,"ExportChats"),
                T("包含可读聊天、当时的个人记忆库及项目清单。","Readable chats, saved memory library and project list.")));
            p.Children.Add(DataRow("Book",T("原始记忆文档","Memory documents"),Btn(T("提取记忆文档","Extract memory"),()=>TakeOut(Take.MemoryFiles),"Btn",null,"ExportMemory"),
                T("提取当时的记忆文件和已备份的全局规则。","Saved memory files and included global rules.")));
            p.Children.Add(DataRow("Disk",T("换电脑","Move to a new PC"),Main(T("完整恢复","Full restore"),()=>TakeOut(Take.Everything),"FullRestore","Restore"),
                T("先提取到独立文件夹并校验，保留已有资料。","Extract and verify a separate copy. Your current files stay intact.")));
            p.Children.Add(DataRow("Folder",T("导入空白电脑","Import on a clean PC"),Btn(T("导入新电脑","Import"),ApplyFresh,"Btn",null,"ApplyFresh"),
                T("仅在首次运行 Codex 前使用。已存在资料时停止。","Before first use only. Stops if existing data is found.")));
        }else p.Children.Add(Hint(T("尚无完整备份。仅记忆库版本可在个人 AI 记忆库中查看。","No full backup. Memory-only versions are available in AI Memory.")));
        p.Children.Add(DataRow("Book",Topics[1],Link(T("查看交接说明","View handoff"),()=>HandoffFor(backups.Count==0?versions.FirstOrDefault():backups.Find(s=>s.Id==chosenVersion)),"AccountHandoff"),
            T("复制完整交接说明，检查后发到新账号的新对话。","Review your handoff, then send it in a new chat.")));
        p.Children.Add(Hint(T("提取的文件是明文，请选择私有目录。不会自动导入账号、登录状态或云端记忆。","Extracted files are readable. Choose a private folder. Account settings, sign-in and cloud memory are not imported.")).Margin(t:13));
        p.Children.Add(Line(Link(T("换 Codex 账号教程","Account guide"),()=>Guide(1),"AccountGuide","Book"),Link(T("换电脑教程","New PC guide"),()=>Guide(2),"TransferGuide","Book").Margin(l:12)).Margin(t:9));
        Body.Content=Scroll(p);
    }
    async void Extract(Snapshot snapshot,Take mode){
        string? parent=Folder(T("将提取到独立文件夹，明文资料请妥善保管","Choose a private location for a new folder of readable files"));
        if(parent==null)return;
        if(Format.Within(parent,sources.Home)||Format.Within(parent,sources.Agents)){Notice(T("请选择其他目录","Choose another folder"),T("请在原始数据目录之外提取。","Extract outside the original data folders."),true);return;}
        string? folder=null;
        if(await Run(async(report,ct)=>{CheckTarget(true);folder=await new Restore(vault).Export(snapshot,mode,parent,report,ct);})){
            if(mode==Take.Everything){restoredFolder=folder;chosenVersion=snapshot.Id;needsExtraction=false;postflight=null;Render();}
            Notice(T("已导出并校验，原文件未改动","Extracted and verified. Originals untouched."),folder!,false,()=>OpenFolder(folder!),T("打开文件夹","Open folder"));
        }
    }
    void ApplyFresh(){
        if(Directory.Exists(sources.Home)||Directory.Exists(sources.Agents)){
            Notice(T("已有本机资料，未导入","Data already exists. Import stopped."),T("请用完整恢复提取到独立目录，已有配置不会被覆盖。","Use Full restore to extract a separate copy. Nothing was overwritten."),true);return;
        }
        var selected=versions.FirstOrDefault(v=>v.Id==chosenVersion&&!v.Tags.Contains(Backup.MindTag));
        string mismatch=T("请先完整恢复所选版本，再导入。旧提取目录会保留。","Run Full restore for this version first. The old extraction will be kept.");
        if(selected==null||needsExtraction){Notice(T("请重新提取","Extract again"),mismatch,true);return;}
        var path=restoredFolder??Folder(T("选择由完整恢复生成的文件夹","Select the folder created by Full restore"));
        if(path==null)return;
        if(!Restore.Matches(path,prefs.Identity??"",selected)){Notice(T("提取版本不匹配","Extraction does not match"),mismatch,true);return;}
        Confirm(T("导入新电脑","Import on a clean PC"),
            T("仅导入本人可信的备份。请先退出 Codex、相关终端和编辑器插件。将导入聊天、记忆和已选规则与技能，登录信息不会迁移。","Only import your own trusted backup. Quit Codex and related terminals or extensions. Chats, memory and saved rules and skills will be imported, without sign-in credentials.")
            +"\n\n"+selected.Label+"\n"+path+"\n→ "+sources.Home,T("确认导入","Confirm import"),async()=>{
                bool written=false;
                if(await Run(async(r,ct)=>{
                    CheckTarget(true);
                    using var guard=vault.Lock();
                    if(chosenVersion!=selected.Id||!Restore.Matches(path,vault.Fingerprint,selected)||!(await vault.List(ct)).Any(v=>v.Id==selected.Id))throw new IOException(mismatch);
                    RestoreCheck.Counts(path,null,ct);
                    Restore.ApplyNew(path,sources,r,ct);written=true;
                    postflight=RestoreCheck.Check(path,vault,selected,sources,CancellationToken.None);
                })){
                    await Reload();Notice(T("已导入并复查本机资料","Imported and rechecked"),T("重新登录后，请检查聊天、记忆、工程目录和技能。","Sign in again, then check your chats, memory, projects and skills."));
                }else if(written){
                    await Reload();postflight=null;
                    Notice(T("导入已写入，复查未通过","Import written, recheck failed"),T("请保留所有原件，并核对已导入的目录。","Keep all originals and review imported folders."),true);
                }
            });
    }
}
