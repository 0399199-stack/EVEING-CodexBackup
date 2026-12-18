using System.Windows;
using System.Windows.Controls;

namespace CodexVault;

public partial class MainWindow
{
    VerificationJournal? verification;
    bool verifying;
    async Task RefreshVerificationScope(){
        if(page is not (0 or 4 or 5 or 9 or 12)||!loadedOnce||Busy||Veil.IsVisible||verification is not {SameScope:true} current)return;
        var source=vault;var listed=versions;
        bool stillCurrent=await Task.Run(()=>current.Covers(source,listed));
        if(!stillCurrent&&current==verification&&!Busy&&IsLoaded&&!Veil.IsVisible&&page is 0 or 4 or 5 or 9 or 12)await Reload();
    }
    static string CheckTime(DateTimeOffset time)=>time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    static string OutcomeName(CheckOutcome status)=>status switch{
        CheckOutcome.Passed=>T("通过","Passed"),
        CheckOutcome.Issues=>T("发现异常","Issues found"),
        CheckOutcome.Cancelled=>T("已取消","Cancelled"),
        CheckOutcome.Offline=>T("备份位置不可用","Archive unavailable"),
        CheckOutcome.Interrupted=>T("上次校验中断","Interrupted"),
        CheckOutcome.Changed=>T("校验期间资料有变化","Archive changed"),
        _=>T("未完成","Incomplete")};
    static string Recommendation(CheckOutcome result)=>result switch{
        CheckOutcome.Passed=>T("本次完整回读通过。换电脑前，请另存钥匙并保留旧电脑的资料。","All data passed this read. Keep the key separately and retain your original files."),
        CheckOutcome.Issues=>T("保留原资料和其他副本，先暂停使用此库。检查磁盘和连接后再次完整校验。助手未修改或修复备份。","Keep the originals and other copies. Pause use of this archive. Check the drive and cable, then verify again. No repair was attempted."),
        CheckOutcome.Offline=>T("校验未完成，无法判断是否损坏。请接回原备份盘，确认路径后重试。","Verification did not finish. Reconnect the original drive, confirm the folder and verify again."),
        CheckOutcome.Cancelled or CheckOutcome.Interrupted=>T("校验没有完成，无法判断是否损坏。原备份仍保留，请稍后再做一次完整校验。","Verification did not finish. Integrity is unknown. Your backup was kept. Run verification again."),
        CheckOutcome.Changed=>T("校验期间版本或文件有变化。等其他操作结束后，对当前库重新完整校验。","The archive changed while being read. Wait for other tasks to finish and verify again."),
        _=>T("尚不能判断是否损坏。请检查磁盘、读取权限及其他备份任务，然后重新校验。","Integrity is unknown. Check storage, permissions and other backup jobs, then retry.")};

    string HealthLabel=>verifying?T("正在完整校验","Verifying"):
            !IsOpen?T("暂时无法判断","Unavailable"):
            verification?.Health==ArchiveHealth.Healthy?T("正常","Healthy"):
            verification?.Health==ArchiveHealth.Issues?T("异常","Issues found"):
            T("尚未完整校验","Not fully verified");
    FrameworkElement HealthRow(bool recovery=false){
        var last=verification?.Last;
        var health=IsOpen?verification?.Health:ArchiveHealth.Unchecked;
        string status=HealthLabel;
        string color=verifying?"Blue":health==ArchiveHealth.Healthy?"Green":health==ArchiveHealth.Issues?"Red":"Amber";
        var name=Txt(status,14,color).Named("HealthState",status);
        var heading=Line(Txt(T("备份健康","Archive health"),14).Margin(r:10),name);
        string detail=verifying?T("正在回读整库，请保持磁盘连接。","Reading the entire archive. Keep your drive connected."):
            verification?.ReadError==true?T("无法读取校验记录，请重新校验。","Verification history unavailable. Verify again."):
            last==null?IsOpen?T("基础检查不包含整库回读。","Basic checks do not read all data."):
                T("请连接备份盘并解锁。","Connect and unlock your backup."):
            T("上次 ","Last ")+CheckTime(last.Finished??last.Started)+"   ·   "+OutcomeName(last.Outcome);
        if(!verifying&&IsOpen&&verification?.SameScope==false&&last?.Outcome==CheckOutcome.Passed)
            detail+=T("   ·   当前内容有变化","   ·   Archive changed");
        var note=Txt(detail,13,"Mute",false,true).Named("LastVerification",detail);
        var controls=Line();
        if(last!=null&&(recovery||health!=ArchiveHealth.Issues))controls.Children.Add(Link(T("校验报告","Report"),ViewReport,"ViewReport").Margin(r:9));
        var go=Btn(T("完整校验","Verify archive"),()=>_=VerifyArchive(false),"Btn",null,recovery?"CheckRepo":"VerifyHome");
        go.IsEnabled=IsOpen&&versions.Count>0&&!verifying;
        if(IsOpen)controls.Children.Add(go);
        var shield=Glyph(health==ArchiveHealth.Issues?"Hint":"Shield",17,color).Margin(r:10);
        return Pair(Before(shield,Stack(heading,note.Margin(t:2)).Margin(r:8)),controls);
    }

    async Task<bool> VerifyArchive(bool automatic){
        if(verifying||job!=null||prefs.Identity==null)return false;
        using var operation=new Operation(this);
        var journal=verification??new VerificationJournal(prefsPath,vault,prefs.Identity);
        VerificationReport? result=null;
        verifying=true;
        if(page is 0 or 4)Render();
        try{
            await Run(async (progress,ct)=>result=await journal.Verify(vault,automatic,progress,ct));
        }finally{verifying=false;}
        if(result==null){if(page is 0 or 4)Render();return false;}
        await Reload();
        if(!journal.Saved){
            verification=journal;Render();
            Notice(T("完整校验报告未能保存","Verification report not saved"),OutcomeName(result.Outcome)+T("。请检查本机设置目录的写入权限。",". Check write access to your settings folder."),true,ViewReport,T("查看报告","View report"));
            return false;
        }
        bool passed=result.Outcome==CheckOutcome.Passed;
        if(passed&&verification?.Health!=ArchiveHealth.Healthy){
            Notice(T("校验后备份状态已变化","Archive status changed"),T("上次回读通过，当前状态需要重新确认。","The last read passed. Verify again to confirm the current state."),true);
            return false;
        }
        if(passed&&automatic)return true;
        string title=passed?T("完整校验通过","Full verification passed"):
            (automatic?T("备份已保存 · ","Backup saved · "):"")+T("完整校验 · ","Verification · ")+OutcomeName(result.Outcome);
        Notice(title,Recommendation(result.Outcome),!passed,ViewReport,T("查看报告","View report"));
        if(!passed&&result.Outcome!=CheckOutcome.Issues)FootTitle.Foreground=B("Amber");
        return passed;
    }

    void ViewReport(){
        if(verification?.Last==null||job!=null)return;
        var history=verification.Entries;
        var options=Choices(history.Select(r=>CheckTime(r.Finished??r.Started)+"   ·   "+
            (r.Automatic?T("备份后自动","Automatic"):T("手动","Manual"))+"   ·   "+OutcomeName(r.Outcome)),0,"ReportHistory",T("历次完整校验","Verification history"));
        var panel=Stack();
        void Detail(){
            if(options.SelectedIndex<0)return;
            var r=history[options.SelectedIndex];
            bool passed=r.Outcome==CheckOutcome.Passed,issues=r.Outcome==CheckOutcome.Issues;
            string accent=passed?"Green":issues?"Red":"Amber";
            string unknown=T("未返回","Not reported");
            string N(long? count)=>count?.ToString("N0")??unknown;
            string duration=r.ElapsedMs is not long ms?unknown:ms<1000?$"{ms} ms":
                ms<60000?$"{ms/1000d:0.0} "+T("秒","s"):TimeSpan.FromMilliseconds(ms).ToString("g");
            panel.Children.Clear();
            void Row(string label,string value,string id="",string ink="Ink"){
                var val=Txt(value,14,ink,false,true).Named(id,value);
                val.TextAlignment=TextAlignment.Right;
                var grid=Pair(Txt(label,14,"Mute"),val,English?166:117);grid.MinHeight=compact?28:34;
                panel.Children.Add(grid.Margin(t:2,b:2));panel.Children.Add(Rule());
            }
            var state=Txt(OutcomeName(r.Outcome),18,accent,true).Named("CheckResult");
            bool current=options.SelectedIndex==0&&verification.SameScope;
            var info=Txt(current?T("当前备份库","Current archive"):T("按当时的版本记录","Recorded at the time of the check"),13,"Mute");
            panel.Children.Add(Pair(Before(Glyph(issues?"Hint":"Shield",19,accent).Margin(r:10),state),info).Margin(t:14,b:9));
            Row(T("开始时间","Started"),CheckTime(r.Started));
            Row(T("实际用时","Elapsed"),duration,"CheckElapsed");
            string range=r.Versions.HasValue?T($"{r.Versions:N0} 个版本",CountEn(r.Versions.Value,"version")):unknown;
            if(r.Oldest!=null&&r.Newest!=null){
                string start=CheckTime(r.Oldest.Value),end=CheckTime(r.Newest.Value);
                range+="   ·   "+(start==end?start:start+" – "+end);
            }
            Row(T("校验范围","Versions at start"),range,"CheckRange");
            Row(T("引擎列出的数据包","Packs listed by engine"),N(r.Packs),"CheckPacks");
            Row(T("完整回读","Full read"),passed?T($"已回读整库，覆盖 {r.Versions:N0} 个版本",$"All data verified across {r.Versions:N0} {(r.Versions==1?"version":"versions")}"):issues?
                T("发现异常，未通过","Issues found"):T("未完成，已检数量未返回","Incomplete. Partial count not reported."),"CheckCoverage",accent);
            Row(T("引擎错误数","Engine errors"),N(r.Errors),"CheckErrors");
            string damage=passed?T("未发现损坏","No damage detected"):
                issues?(r.BrokenPacks>0?T($"{r.BrokenPacks:N0} 个异常数据包",CountEn(r.BrokenPacks.Value,"affected data pack")):"")+
                    (r.IndexIssue?T("  索引异常","  Index issue"):""):T("无法判断","Unknown");
            Row(T("损坏情况","Damage"),damage,"CheckDamage",accent);
            panel.Children.Add(Txt(Recommendation(r.Outcome),14,"Ink",false,true).Margin(t:12));
            panel.Children.Add(Txt(T("数据包是备份的存储单位，错误数与受影响的聊天条数没有对应关系。","A data pack is a storage unit. Error counts do not indicate how many chats are affected."),13,"Mute",false,true).Margin(t:7));
            DialogScroll.ScrollToTop();
        }
        options.SelectionChanged+=(_,_)=>Detail();Detail();
        var primary=Main(T("关闭","Close"),CloseSheet,"CloseReport");
        var buttons=End(primary);
        if(IsOpen&&versions.Count>0)buttons.Children.Insert(0,Btn(T("重新完整校验","Verify again"),()=>{CloseSheet();_=VerifyArchive(false);},"Btn",null,"RepeatCheck").Margin(r:11));
        Sheet(T("完整校验报告","Verification report"),"Shield",Stack(options,panel),buttons,696);
    }
}
