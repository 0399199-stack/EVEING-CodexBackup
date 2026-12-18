using System.Windows;
using System.Windows.Controls;
namespace CodexVault;
public partial class MainWindow
{
    bool spaceAttempt;
    SpaceUse? spaceUse;
    async Task MeasureSpace(){
        spaceAttempt=true;spaceUse=null;
        await Run(async(r,ct)=>{
            CheckTarget(true);
            r.Report(new(T("统计备份空间","Measuring storage"),T("正在核对各版本的共享数据…","Checking shared data across versions…")));
            spaceUse=await Storage.Measure(vault,ct);
        });
        if(page==10)Render();
    }
    void ArchivePage(bool manage){
        Header(Line(manage?Link(T("重新统计","Measure"),()=>_=MeasureSpace(),"MeasureSpace","Refresh"):
            Link(T("空间管理","Storage"),()=>Navigate(10),"HistorySpace","Storage"),
            Link(T("切换备份库","Switch archive"),ChooseExisting,"HistoryLocation","Folder").Margin(l:9)));
        if(!IsOpen||versions.Count==0){
            Body.Content=Scroll(Stack(Hint(T("打开并解锁已有备份，即可查看历史和空间。","Open and unlock an existing backup to view history and storage.")).Margin(b:14),
                Main(T("打开备份","Open archive"),()=>{if(HasLibrary)Navigate(5);else ChooseExisting();},"HistoryOpen").Left()));return;
        }
        HashSet<string> pinned;
        try{pinned=Storage.Pins(vault);}
        catch(Exception){
            Body.Content=Hint(T("无法核对保护清单，清理已停止。请保留备份并检查文件权限。","Cannot verify protected versions. Cleanup blocked. Check storage permissions."));return;
        }
        string Size(long? n)=>n==null?T("未知","Unknown"):Format.Size(n.Value);
        var top=Stack();
        var location=Txt(vault.Root,13,"Mute");location.ToolTip=vault.Root;
        top.Children.Add(location.Margin(b:11));
        var selected=new HashSet<string>();
        var action=Main(T("预览清理","Preview cleanup"),()=>PreviewCleanup(selected),"PreviewCleanup");
        action.IsEnabled=false;
        var count=Hint("");
        void Refresh(){
            action.IsEnabled=selected.Count is >0 and <=300;
            count.Text=T($"选中 {selected.Count} 个版本   ·   不会自动删除",$"{selected.Count} selected   ·   No automatic deletions");
        }
        if(manage){
            if(spaceUse==null&&!spaceAttempt&&!Busy){
                spaceAttempt=true;Dispatcher.BeginInvoke(new Action(async()=>{if(page==10&&!Busy)await MeasureSpace();else spaceAttempt=false;}));
            }
            var usage=Stack(Pair(Section(T("备份库占用   ","Archive size   ")+(spaceUse==null?"—":Format.Size(spaceUse.Disk))),
                Txt(T("磁盘可用   ","Free   ")+Format.Size(free),14,"Mute")),
                Hint(T("各版本原始合计   ","Source total   ")+Size(spaceUse?.Logical)+T("    ·    去重节省约   ","    ·    Dedup estimate   ")+Size(spaceUse?.Deduplication)).Margin(t:6));
            top.Children.Add(Banner(usage,null,16));
            top.Children.Add(Pair(Hint(T("最新版本、最新完整备份和已保护版本不可清理。","Latest, latest full and protected versions cannot be removed.")),
                Link(T("如何计算","Estimates"),()=>Sheet(T("空间统计","Storage calculation"),"Storage",
                    Hint(T("占用按 Vault 目录文件大小汇总，含索引等开销。去重节省用各版本原始字节减去引擎统计的唯一未压缩数据块大小估算，包含目录树的误差。原始合计与占用的差额也包含压缩。共享数据会保留，实际回收空间以清理后的统计为准。",
                        "Archive size includes index overhead. Estimated deduplication subtracts unique uncompressed blocks from source totals. Tree metadata can affect this estimate. Compression saves additional space. Shared data is retained. Check final usage after cleanup.")),End(Cancel())))).Margin(t:8,b:5));
        }else{
            top.Children.Add(Pair(Section(T($"{versions.Count} 个历史版本",$"{CountEn(versions.Count,"version")}")),
                Btn(T("比较版本","Compare versions"),CompareVersions,"Btn",null,"CompareVersions")).Margin(b:9));
            top.Children.Add(Hint(T("新增为当次打包后的新增数据量。点击保护后，手动解除前会一直保留。","Added is newly stored data at backup time. Protected versions stay until you unpin them.")).Margin(b:11));
        }
        top.Children.Add(Rule());
        var rows=Stack();
        foreach(var version in versions){
            bool locked=pinned.Contains(version.Id),mind=version.Tags.Contains(Backup.MindTag);
            string title=CheckTime(version.Time)+"   ·   "+(mind?T("仅记忆库","Memory only"):T("完整备份","Full backup"));
            string detail=T($"原始 {Format.Size(version.Bytes)}    ·    新增 {Format.Size(version.Added)}    ·    {version.Files:N0} 个文件",
                $"Source {Format.Size(version.Bytes)}  ·  Added {Format.Size(version.Added)}  ·  {version.Files:N0} files");
            var mark=Link(locked?T("已保护","Protected"):T("保护","Protect"),()=>Pin(version,locked),"Pin"+version.Id);
            if(locked)mark.Foreground=B("Green");
            var content=Stack(Txt(title,15,"Ink",false,true),Txt(detail,13,"Mute",false,true).Margin(t:4));
            content.ToolTip=version.Id;
            if(manage){
                var pick=Check("",false,x=>{if(x)selected.Add(version.Id);else selected.Remove(version.Id);Refresh();},"Remove"+version.Id);
                pick.IsEnabled=Storage.CanRemove(version,versions,pinned);
                System.Windows.Automation.AutomationProperties.SetName(pick,title);
                rows.Children.Add(Pair(Before(pick.Margin(r:11),content.Margin(r:8)),mark).Margin(t:12,b:12));
            }else{
                var open=Btn(mind?T("查看记忆","Memory"):T("恢复","Restore"),()=>{
                    if(mind)HandoffFor(version);else{SelectVersion(version);Navigate(4);}
                },"Btn",null,"Use"+version.Id);
                var actions=Line(mark.Margin(r:5));
                if(!mind)actions.Children.Add(Link(T("聊天","Chats"),()=>OpenChats(version.Id),"Browse"+version.Id).Margin(r:8));
                actions.Children.Add(open);
                rows.Children.Add(Pair(content.Margin(r:6),actions).Margin(t:13,b:13));
            }
            rows.Children.Add(Rule());
        }
        Refresh();
        Body.Content=Fill(top,Scroll(rows),manage?Pair(count,action).Margin(t:12):null);
    }
    void Pin(Snapshot version,bool locked){
        async void Change(){
            if(await Run(async(_,ct)=>{CheckTarget(true);await Storage.Protect(vault,version.Id,!locked,ct);}))Render();
        }
        if(locked)Confirm(T("解除版本保护？","Unprotect version?"),version.Label+"\n"+T("解除后可以手动选择清理。","You can then select it for manual cleanup."),T("解除保护","Unprotect"),Change);
        else Change();
    }
    void CompareVersions(){
        if(versions.Count<2){Notice(T("还没有可比较的版本","Nothing to compare yet"),T("至少需要两个版本。","At least two versions are needed."),true);return;}
        var a=Choices(versions,1,"Earlier",T("原版本","From"));var b=Choices(versions,0,"Later",T("目标版本","To"));
        Sheet(T("比较版本","Compare versions"),"Home",Stack(Hint(T("从","From")),a.Margin(t:4,b:10),Hint(T("到","To")),b.Margin(t:4),
            Hint(T("仅记忆库不含聊天和工程。跨类型比较会显示范围差异。","Memory-only versions omit chats and projects. Cross-type differences include scope changes.")).Margin(t:11)),
            End(Cancel(),Main(T("查看差异","Show changes"),async()=>{
                if(a.SelectedItem is not Snapshot start||b.SelectedItem is not Snapshot end||start.Id==end.Id)return;
                CloseSheet();VersionDelta? result=null;
                if(await Run(async(_,ct)=>{CheckTarget(true);result=await Storage.Compare(vault,start.Id,end.Id,ct);})){
                    var d=result!;
                    var stats=T($"新增 {d.Added}    ·    更改 {d.Changed}    ·    移出 {d.Removed} 个文件",$"Added {d.Added}    ·    Changed {d.Changed}    ·    Removed {d.Removed} files");
                    Sheet(T("版本差异","Version differences"),"Folder",Stack(Section(stats),Hint(T("最多列出 1,000 项。列表包含本地路径。","Up to 1,000 entries. Includes private paths.")).Margin(t:8,b:10),
                        Reader(string.Join("\n",d.Files)).Size(double.NaN,compact?190:310)),End(Btn(T("完成","Done"),CloseSheet,"Btn",null,"EndCompare")),720);
                }
            },"ShowChanges")));
    }
    async void PreviewCleanup(HashSet<string> selection){
        CleanupPlan? plan=null;
        if(!await Run(async(_,ct)=>{CheckTarget(true);plan=await Storage.Preview(vault,selection,ct);}))return;
        var staged=plan!;
        string estimate=staged.Reclaim is long n?Format.Size(n):T("未知","Unknown");
        string note=T($"永久移除 {staged.Remove.Length} 个历史版本，保留 {staged.Keep} 个。预计可释放 {estimate}。",$"Permanently remove {staged.Remove.Length} versions, keep {staged.Keep}. Estimated reclaim {estimate}.");
        var details=Reader(string.Join("\n",versions.Where(v=>selection.Contains(v.Id)).Select(v=>v.Label+"   ·   "+v.Id[..8]))).Size(double.NaN,100);
        Sheet(T("清理预览 · 尚未删除","Preview · nothing deleted"),"Storage",Stack(Hint(note),details.Margin(t:10,b:10),
            Hint(T("先完整校验。开始删除后无法撤销，整理期间请保持磁盘连接，完成后会再次校验。","Full verification runs first. Removal is irreversible. Keep the drive connected until the final verification finishes."))),
            End(Cancel(),Btn(T("继续核对","Continue"),()=>Confirm(T("确认永久删除？","Confirm permanent removal?"),note+"\n\n"+vault.Root+"\n\n"+
                T("请确认其他副本可用。只有所选版本会被删除。","Check your other copies. Only the reviewed versions will be removed."),T("永久删除所选版本","Delete selected versions"),()=>RemoveVersions(staged)),"Btn",null,"ReviewRemoval")));
    }
    async void RemoveVersions(CleanupPlan plan){
        using var operation=new Operation(this);
        bool committed=false;
        bool ok=await Run(async(r,ct)=>{
            CheckTarget(true);
            await Storage.Clean(vault,plan,r,ct,()=>Dispatcher.Invoke(()=>{
                ct.ThrowIfCancellationRequested();committed=true;FootAction.IsEnabled=false;
            }));
        });
        if(!committed&&!ok)return;
        await Reload();
        if(!ok){
            Notice(T("清理可能未完成","Cleanup may be incomplete"),T("请保留原盘，重新核对版本清单并完整校验。","Keep the drive. Review versions and run full verification."),true);return;
        }
        if(!await VerifyArchive(false))return;
        Notice(T("清理完成，保留版本已校验","Cleanup complete. Remaining versions verified."),
            T($"已移除 {plan.Remove.Length} 个历史版本。",$"{CountEn(plan.Remove.Length,"version")} removed."),false,ViewReport,T("校验报告","Report"));
    }
}
