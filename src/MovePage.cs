using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace CodexVault;
public partial class MainWindow
{
    int moveMode;
    RestoreCheck? postflight;
    void StartMove(int mode){moveMode=mode;Navigate(12);}
    void MovePage(){
        Header(Link(T("返回恢复与迁移","Restore & migrate"),()=>Navigate(4),"BackToRestore"));
        var tabs=Tabs([T("旧电脑准备","Original PC"),T("新电脑恢复","New PC"),T("换 Codex 账号","Switch account")],moveMode,n=>{moveMode=n;Render();},"Move");
        var p=Stack();Body.Content=Fill(tabs.Margin(b:13),Scroll(p));
        void LineItem(string icon,string title,string details,FrameworkElement button)=>p.Children.Add(DataRow(icon,title,button,details).Margin(t:6,b:5));
        void PickOrUnlock(){if(HasLibrary&&!IsOpen)Unlock();else if(HasLibrary)LocationChoice();else ChooseExisting();}
        if(moveMode==0){
            bool fresh=IsOpen&&Latest!=null;
            var create=Main(T("增量备份并校验","Back up & verify"),()=>RequestBackup(false,move:true),"MoveBackup","Backup");
            create.IsEnabled=inv.HasData&&ready&&(!HasLibrary||IsOpen);
            p.Children.Add(Banner(Pair(Stack(Section(T("先把最新变化带上","Save the latest changes")),
                Hint(T("先核对下方范围。完成后请保留原电脑。","Review the scope below. Keep the original PC.")).Margin(t:5,r:10)),create),null,15));
            LineItem("Folder",T("1　核对本机资料","1   Review local files"),
                T($"{inv.Sessions.Count} 个聊天文件  ·  {inv.MemoryCount} 份记忆  ·  {inv.CustomSkills} 个技能  ·  已选 {SelectedCount} 个工程",
                  $"{inv.Sessions.Count} log files · {inv.MemoryCount} memory files · {inv.CustomSkills} skills · {SelectedCount} projects"),
                Line(Link(T("预览","Preview"),PreviewInventory,"MovePreview"),Link(T("选工程","Projects"),()=>Navigate(3),"MoveProjects")));
            LineItem("Disk",T("2　确认备份位置","2   Backup location"),vault.Root,
                Link(HasLibrary&&!IsOpen?T("解锁","Unlock"):T("更改位置","Change"),()=>{if(HasLibrary&&!IsOpen)Unlock();else LocationChoice();},"MoveLocation"));
            var verify=Link(T("完整校验","Full check"),()=>_=VerifyArchive(false),"MoveCheck");verify.IsEnabled=fresh;
            LineItem("Shield",T("3　完整校验","3   Verify the archive"),fresh?CheckTime(Latest!.Time)+"   ·   "+
                HealthLabel:T("需要一次完整备份。","A full backup is needed."),verify);
            var key=Link(T("另存钥匙","Save key"),SaveKey,"MoveSave");key.IsEnabled=IsOpen;
            var check=Link(T("验证副本","Test copy"),CheckKey,"MoveVerifyKey");check.IsEnabled=HasLibrary;
            LineItem("Key",T("4　单独带走钥匙","4   Keep the key separate"),KeySummary,Line(key,check));
            var show=Btn(T("生成清单","Create checklist"),BuildChecklist,"Btn",null,"MoveList");show.IsEnabled=ReadyToMove;
            LineItem("Book",T("5　生成迁移清单","5   Create a checklist"),T("请复制完整备份目录，另行保管已验证的钥匙。","Copy the full backup folder. Store the verified key separately."),show);
            if(draft.Pending)p.Children.Add(Txt(T("还有本机草稿，请在备份时选择一起保存。","Local draft pending. Include it when backing up."),14,"Amber",false,true));
            if(versions.FirstOrDefault()?.Tags.Contains(Backup.MindTag)==true)p.Children.Add(Hint(T("有更新的仅记忆版本，请再做完整备份以包含修订。","Newer memory-only changes exist. Run a full backup to include them.")));
        }else if(moveMode==1){
            LineItem("Disk",T("1　打开原备份","1   Open original backup"),HasLibrary?vault.Root:T("请选择包含 Vault 的文件夹。","Select a folder containing Vault."),
                Btn(HasLibrary&&!IsOpen?T("用钥匙解锁","Unlock"):T("打开原备份","Open backup"),PickOrUnlock,"Btn",null,"MoveOpen"));
            var entries=versions.Where(x=>!x.Tags.Contains(Backup.MindTag)).ToList();
            if(!IsOpen||entries.Count==0){p.Children.Add(Hint(T("请先打开含完整备份的资料库。","Open an archive containing a full backup.")));return;}
            int index=Math.Max(0,entries.FindIndex(x=>x.Id==chosenVersion));var v=entries[index];SelectVersion(v);
            var choice=Choices(entries,index,"MoveVersions",T("完整备份","Full backup"));
            choice.SelectionChanged+=(_,_)=>{if(choice.SelectedItem is Snapshot selected){SelectVersion(selected);Render();}};
            p.Children.Add(choice.Margin(t:9,b:5));
            LineItem("Shield",T("2　检查移入的副本","2   Verify this copy"),verification?.Health==ArchiveHealth.Healthy?T("当前整库已通过。","Archive verified."):T("建议先在新电脑完整校验一次。","Verify again on this computer."),
                Link(T("完整校验","Full check"),()=>_=VerifyArchive(false),"MoveVerifyNew"));
            LineItem("Restore",T("3　恢复到独立位置","3   Extract a private copy"),
                restoredFolder??T("原文件保留不变。提取的聊天和工程是明文。","Originals stay intact. Restored files are readable."),
                Main(T("独立提取","Extract"),()=>Extract(v,Take.Everything),"MoveExtract"));
            var recheck=Btn(T("复查资料","Review files"),()=>Recheck(v),"Btn",null,"MoveRecheck");recheck.IsEnabled=restoredFolder!=null&&!needsExtraction;
            LineItem("Check",T("4　复查恢复结果","4   Check restored files"),
                postflight is RestoreCheck r?T($"已核对 {r.Chats} 个聊天文件、{r.Documents} 份记忆、{r.Skills} 个技能。找到了 {r.Files} 个工程文件，请核对内容。",
                    $"Checked {r.Chats} logs, {r.Documents} memory files and {r.Skills} skills. Review {r.Files} project files.")+
                    (r.ProjectCountKnown?"":T(" 旧版未记录工程文件数。"," Project counts not recorded in this version.")):
                    T("先提取所选版本。按清单核对数量，工程路径需自行检查。","Extract first. Compare counts and review project paths separately."),recheck);
            bool empty=!Path.Exists(sources.Home)&&!Path.Exists(sources.Agents);
            bool standard=string.Equals(sources.Home,Path.Combine(profile,".codex"),StringComparison.OrdinalIgnoreCase);
            var apply=Btn(T("导入空白电脑","Import to clean PC"),ApplyFresh,"Btn",null,"MoveImport");
            apply.IsEnabled=empty&&standard&&postflight!=null;
            LineItem("Folder",T("5　按需导入","5   Optional import"),!standard?
                T("自定义来源请使用独立副本。自动导入仅支持默认目录。","Use the extracted copy for custom homes. Import supports the default folder only."):empty?T("请先退出 Codex。工程文件保留在独立目录。","Quit Codex first. Project files stay in the export."):
                T("已发现本机资料，保留独立副本，不覆盖当前环境。","Local data found. Keep a separate copy. No overwrite."),apply);
        }else{
            p.Children.Add(Banner(Stack(Section(T("只交接想带走的习惯","Carry over the preferences you choose")),
                Hint(T("换账号时，可向新账号发送核对过的交接说明。不会自动导入整个侧栏、登录状态或云端记忆。","Send the reviewed handoff in a new conversation. Sidebar history, logins and cloud memory are not imported.")).Margin(t:8)),null,16));
            LineItem("Book",T("1　整理与确认","1   Review your preferences"),T("确认长期要求和项目范围，移除不再需要的内容。","Check scope, edit preferences and ignore obsolete items."),
                Link(T("个人 AI 记忆库","AI Memory"),()=>{historyMode=false;Navigate(1);},"MoveMemory"));
            if(versions.Count>0){
                var options=Choices(versions,Math.Max(0,versions.FindIndex(v=>v.Id==(chosenVersion??bookId))),"HandoffVersion",T("交接版本","Handoff version"));
                p.Children.Add(options.Margin(t:9));
                LineItem("Copy",T("2　打开所选版本的交接说明","2   Open the selected handoff"),T("选择精简版或完整版，核对隐私后复制。","Choose brief or full, review privacy and copy."),
                    Btn(T("查看交接说明","View handoff"),()=>HandoffFor(options.SelectedItem as Snapshot),"Btn",null,"MoveHandoff"));
            }else p.Children.Add(Hint(T("2　打开本机预览，检查后复制交接说明。","2   Open Local preview and check the handoff before copying.")).Margin(t:12));
            LineItem("Chat",T("3　发给新 Codex 账号","3   Send to the new Codex account"),T("登录新账号，新建对话，粘贴完整内容，核对后再发送。不要发送钥匙。","Sign in, open a new chat, paste, review and send the handoff. Never send a key."),
                Link(T("查看教程","Guide"),()=>Guide(1),"MoveAccountHelp"));
        }
    }
    async void BuildChecklist(){
        if(!ReadyToMove||Latest is not Snapshot v||keyProof==null||verification==null)return;
        string? body=null;
        if(await Run(async(_,ct)=>{CheckTarget(true);body=await Transfer.Checklist(vault,v,verification,keyProof,ct);}))
            SavePlain(T("迁移清单","Transfer checklist"),"Codex-Move",body!,"md");
    }
    async void Recheck(Snapshot v){
        if(restoredFolder==null)return;postflight=null;
        bool ok=await Run((r,ct)=>{CheckTarget(true);postflight=RestoreCheck.Check(restoredFolder,vault,v,null,ct,r);return Task.CompletedTask;});
        Render();
        if(ok)Notice(T("提取资料复查通过","Extracted data checked"),T("请再打开工程与聊天确认内容，保留旧电脑资料。","Open your chats and projects to confirm. Keep your original files."));
    }
    string DiagnosticsText(){
        string Yes(bool flag)=>flag?T("是","Yes"):T("否","No");
        // Build from an explicit list of counters, never from logs or exception strings.
        return string.Join("\n",new[]{
            "Codex Backup Assistant   v"+Updates.Installed+"   ·   "+T("脱敏诊断","Redacted diagnostics"),
            "Windows   "+Environment.OSVersion.Version+"    ·    .NET "+Environment.Version+"   ·   "+System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture,
            T("语言   ","Language   ")+(English?"English":"简体中文"),
            T("可读取本机资料   ","Local data found   ")+Yes(inv.HasData),
            T("聊天文件   ","Chat files   ")+inv.Sessions.Count+"   ·   "+T("记忆文档   ","Memory files   ")+inv.MemoryCount,
            T("自定义技能   ","Custom skills   ")+inv.CustomSkills+"   ·   "+T("工程   ","Projects   ")+projects.Count,
            T("扫描提示   ","Scan issues   ")+inv.Issues.Count+"   ·   "+T("使用自定义来源   ","Manual source   ")+Yes(prefs.Home!=null),
            T("已连接备份库   ","Archive connected   ")+Yes(HasLibrary)+"   ·   "+T("可访问   ","Accessible   ")+Yes(IsOpen),
            T("版本数   ","Versions   ")+versions.Count+"   ·   "+T("完整校验   ","Full check   ")+(verification?.Last is {} last?OutcomeName(last.Outcome):"—"),
            T("自动备份   ","Automatic backup   ")+Yes(prefs.Automatic!=null)+"   ·   "+T("配置更新源   ","Release source configured   ")+Yes(updater.Configured)
        });
    }
    void Diagnostics()=>SavePlain(T("脱敏诊断报告","Redacted diagnostics"),"Codex-Diagnostics",DiagnosticsText(),"txt");
    void SavePlain(string title,string filename,string body,string extension){
        var text=Reader(body);text.Height=compact?220:320;text.FontSize=14;text.Named("SafePreview");
        Sheet(title,"Shield",Stack(Hint(T("已在本机生成。请先检查预览，只会保存下方文字，不会自动发送。","Generated locally. Only the text below will be saved. Nothing is sent.")).Margin(b:10),text),
            End(Cancel(),Main(T("另存文件","Save file"),()=>{
                var dialog=new SaveFileDialog{FileName=filename+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"."+extension,DefaultExt="."+extension,Filter=$"{extension} (*.{extension})|*.{extension}",OverwritePrompt=true};
                if(dialog.ShowDialog(this)!=true)return;
                try{
                    string path=dialog.FileName;
                    if(!Settings.LocalPath(path)||!path.EndsWith("."+extension,StringComparison.OrdinalIgnoreCase)||Format.Within(path,sources.Home)||
                        Format.Within(path,sources.Agents)||Format.Within(path,vault.Root)||prefs.CurrentKeyFolder is string folder&&Format.Within(path,folder))
                        throw new IOException(T("请选择资料库和钥匙以外的独立位置。","Choose a separate location away from archives and keys."));
                    Format.NoLinks(Path.GetDirectoryName(path)!);Format.AtomicWrite(path,new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(body)).ToArray());
                    CloseSheet();Notice(T("文件已保存","Saved"),path);
                }catch(Exception e){CloseSheet();Notice(T("未能保存，请使用新文件名","Use a new file name"),Friendly(e),true);}
            },"SaveSafeText")),715);
    }
}
