using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace CodexVault;

public partial class MainWindow
{
    DraftFile Drafts=>new(prefsPath,sources,prefs.Destination??"",prefs.Identity);
    MemoryDraft draft=new();
    bool notifyLeave,allowExit,unsavedPrompt;
    Func<bool>? cancelEdit;
    void LoadDraft(){
        notifyLeave=false;draft=new();
        try{draft=Drafts.Read();}
        catch(Exception){Notice(T("未能读取本地草稿","Could not load local draft"),T("旧文件已保留，请检查 Windows 用户与文件权限。","Your previous draft is preserved. Check user and file permissions."),true);}
    }
    void LeaveDraft(Action proceed){
        Sheet(T("修订已保存在这台电脑","Edits saved on this computer"),"Book",
            Hint(T("本机草稿已加密保存，还没有写入备份库。稍后使用同一资料来源和备份库，打开本机预览即可继续。","Your draft is encrypted on this PC, pending backup. Reopen Local preview with the same source and archive to resume.")),
            End(Btn(T("返回修订","Go back"),CloseSheet).Margin(r:10),Main(T("保留草稿并继续","Keep draft and continue"),()=>{
                notifyLeave=false;CloseSheet();proceed();
            },"KeepDraft")),580,BuildSidebar);
    }
    void GuardEditor(Func<bool> dirty,Action? cancel=null){
        cancelEdit=()=>{
            if(!dirty())return false;
            cancelEdit=null;unsavedPrompt=true;
            void Discard(){CloseSheet();cancel?.Invoke();}
            var buttons=End(Btn(T("放弃本次输入","Discard input"),()=>{sheetClosed=null;Discard();},"Btn",null,"DiscardInput").Margin(r:10),Main(T("返回编辑","Keep editing"),CloseSheet,"ResumeInput"));
            var oldHeading=DialogHeading.Content;var oldBody=DialogBody.Content;var oldButtons=DialogButtons.Content;
            var oldClosed=sheetClosed;var width=Dialog.Width;var again=cancelEditRestore;
            void cancelEditRestore(){
                if(!IsLoaded)return;
                DialogHeading.Content=oldHeading;DialogBody.Content=oldBody;DialogButtons.Content=oldButtons;
                Dialog.Width=width;sheetClosed=oldClosed;Frame.IsEnabled=false;Veil.Visibility=Visibility.Visible;
                GuardEditor(dirty,cancel);
            }
            Sheet(T("有尚未保存的输入","Unsaved changes"),"Book",
                Hint(T("可以返回编辑，或只放弃本次输入。之前的修订会保留。","Keep editing or discard this input. Older revisions will be kept.")),buttons,600,again);
            return true;
        };
    }
    void CommitLocal(MemoryBook updated,MemoryDraft change){
        Drafts.Write(change);
        preview=updated;draft=change;notifyLeave=true;historyMode=false;
        cancelEdit=null;CloseSheet();Render();
        Notice(T("本地草稿已加密保存","Local draft saved"),T("点「保存到备份库」即可带到新电脑。","Save to the archive to take it to another PC."));
    }
    static MemoryBook Reviewed(MemoryBook original,Dictionary<string,string> edits,Dictionary<string,Decision> decisions){
        using var temp=new WorkFolder();
        var copy=JsonSerializer.Deserialize<MemoryBook>(JsonSerializer.Serialize(original))!;
        copy.Review(temp.Root,decisions,edits);return copy;
    }
    void DraftHistory(){
        try{
            var store=Drafts;var list=store.History();
            var panel=Stack(Hint(T("仅列出本用户、当前资料来源和备份库的本地草稿。还原会另存一个修订，已有备份保留。","Only drafts for this user, source and archive. Restoring creates a new revision. Backups are unchanged.")).Margin(b:10));
            foreach(string path in list){
                MemoryDraft saved;
                try{saved=store.Read(path);}catch{panel.Children.Add(Hint(T("有一份旧草稿无法读取。","An older draft is unreadable.")));continue;}
                if(!saved.Pending)continue;
                var data=string.Join("\n",saved.Edits.Select(x=>x.Key+"　"+x.Value).Concat(saved.Choices.Values.Select(x=>(x.Ignore?T("忽略","Ignore"):x.Project.Length==0?T("长期","Long term"):x.Project)+"　"+x.Text)));
                panel.Children.Add(DataRow("Book",CheckTime(saved.When),Link(T("查看","View"),()=>{
                    Sheet(T("草稿记录","Draft history"),"Book",Reader(data).Size(double.NaN,220),End(Cancel(),Main(T("还原为本机草稿","Restore draft"),()=>{
                        try{saved.When=DateTimeOffset.Now;store.Write(saved);draft=saved;notifyLeave=true;preview=null;CloseSheet();PreviewMemory();}
                        catch(Exception e){CloseSheet();Notice(T("无法还原草稿","Could not restore draft"),Friendly(e),true);}
                    },"RestoreDraft")));
                }),T($"{saved.Edits.Count} 篇修订  ·  {saved.Choices.Count} 项个人选择",$"{saved.Edits.Count} edits  ·  {saved.Choices.Count} decisions")));
            }
            if(panel.Children.Count==1)panel.Children.Add(Hint(T("尚无草稿。","No drafts yet.")));
            Sheet(T("草稿记录","Draft history"),"Book",panel,End(Cancel()));
        }catch(Exception e){Notice(T("无法查看草稿","Cannot open drafts"),Friendly(e),true);}
    }
}
