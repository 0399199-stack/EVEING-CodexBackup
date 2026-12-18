using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CodexVault;

public partial class MainWindow
{
    DispatcherTimer? scheduleTimer;
    HwndSource? hwnd;
    bool autoBusy;
    string AutoLabel=>T("自动增量备份","Automatic backups");
    string[] Periods=>[T("每天","Daily"),T("每周","Weekly"),T("开机后首次启动","First launch after boot"),T("指定备份盘接入","When the backup drive connects")];
    string[] Days=>English?["Sunday","Monday","Tuesday","Wednesday","Thursday","Friday","Saturday"]:["周日","周一","周二","周三","周四","周五","周六"];
    bool Bound(AutoPlan plan)=>plan.Source==sources.Home&&plan.Root==prefs.Destination&&plan.Identity==prefs.Identity&&Enum.IsDefined(plan.When)&&Enum.IsDefined(plan.Day)&&plan.Minute is >=0 and <1440;
    string AutoDescription(){
        if(prefs.Automatic is not AutoPlan plan)return T("已关闭。可按时间或移动硬盘接入备份。","Off. Choose a time or connect a specific drive.");
        if(!Bound(plan))return T("已暂停，来源或备份库已变更。","Paused. Source or archive changed.");
        var s=Periods[(int)plan.When];
        if(plan.When==Trigger.Weekly)s+=" "+Days[(int)plan.Day];
        if(plan.When is Trigger.Daily or Trigger.Weekly)s+="  "+TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(plan.Minute)).ToString("HH:mm",CultureInfo.InvariantCulture);
        return s+"   ·   "+(plan.Login?T("登录后启动","Start at sign-in"):T("仅助手运行时","While app is open"));
    }
    static string AutoMessage(AutoRecord status)=>status.Result switch{
        AutoOutcome.Completed=>T("自动备份完成，新增 ","Backup complete. Added ")+Format.Size(status.Added),
        AutoOutcome.Unavailable=>T("自动备份暂停，请核对原盘、来源、勾选范围和解锁状态。","Backup paused. Check the original drive, source, selection and unlock state."),
        AutoOutcome.Cancelled=>T("自动备份已取消，请按需手动补备。","Canceled. Run a manual backup if needed."),
        AutoOutcome.CheckIncomplete=>T("备份已写入，完整校验未通过，请查看报告。","Saved. Full verification not confirmed. Check the report."),
        AutoOutcome.Notes=>T("自动备份完成，部分资料需核对。","Saved. Some files need review."),
        AutoOutcome.Running=>T("上次任务未报告完成，请核对历史。","Previous run not confirmed. Review history."),
        AutoOutcome.Failed=>T("自动备份未完成。请检查空间、权限和磁盘，再手动备份。","Backup failed. Check storage, access and drive, then back up manually."),
        _=>T("等待下次触发。","Waiting for the next trigger.")
    };
    void AutoPanel(){
        var original=prefs.Automatic;
        var data=original!=null&&Bound(original)?original:null;
        var enable=Check(AutoLabel,data!=null,_=>{},"EnableSchedule",true);
        var login=Check(T("登录 Windows 时启动助手","Start at Windows sign-in"),original?.Login==true,_=>{},"AutoLogin");
        var frequency=Choices(Periods,(int)(data?.When??Trigger.Daily),"Trigger",T("触发条件","Trigger"));
        var day=Choices(Days,(int)(data?.Day??DayOfWeek.Sunday),"Weekday",T("星期","Day"));
        var time=new TextBox{Text=TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(data?.Minute??1200)).ToString("HH:mm",CultureInfo.InvariantCulture),Height=39}.Named("ScheduleTime");
        var remind=Choices(new[]{T("不提醒","No reminder"),T("3 天","3 days"),T("7 天","7 days"),T("14 天","14 days"),T("30 天","30 days")},
            Math.Max(0,Array.IndexOf(new[]{0,3,7,14,30},prefs.ReminderDays)),"ReminderDays",T("久未备份提醒","Reminder"));
        var text=Txt("",13,"Amber",false,true);
        void Adjust(){
            bool active=enable.IsChecked==true;
            day.IsEnabled=active&&frequency.SelectedIndex==1;
            time.IsEnabled=active&&frequency.SelectedIndex<2;
            frequency.IsEnabled=login.IsEnabled=active;
            if(!active)login.IsChecked=false;
        }
        frequency.SelectionChanged+=(_,_)=>Adjust();enable.Click+=(_,_)=>Adjust();Adjust();
        var fields=Fields(Stack(Hint(T("条件","Trigger")),frequency),Stack(Hint(T("星期","Weekday")),day),Stack(Hint(T("本地时间 HH:mm","Local time HH:mm")),time));
        var panel=Stack(Pair(Section(AutoLabel),enable),Hint(AutoDescription()).Margin(t:7,b:14),fields,
            login.Margin(t:13,b:7),Hint(T("仅在助手运行时检测，关闭窗口会停止。登录启动会在当前 Windows 用户下登记本程序。开机模式每次重启后仅运行一次。接入模式监听当前备份盘，盘符改变时请重新选择并保存。",
                "Runs while the app is open. Sign-in launch registers this app for your Windows user. Startup runs once per boot. Reconnect mode watches this archive drive. Rebind after a drive letter change.")),
            Rule().Margin(t:13,b:10),Pair(Hint(T("距上次完整备份多久提醒","Remind me after")),remind.Size(170)),Hint(T("固定来源与备份库。自动备份不合并本机草稿，不清理版本。","Bound to this source and archive. Excludes local drafts and never removes versions.")).Margin(t:9,b:6),
            Txt(sources.Home+"\n→ "+vault.Root,13,"Mute",false,true));
        if(data!=null){
            try{
                var status=new Automatic(prefsPath,data).Read();
                if(status.Time is DateTimeOffset at)panel.Children.Add(Hint(CheckTime(at)+"   ·   "+AutoMessage(status)).Margin(t:9));
            }catch{panel.Children.Add(Hint(T("上次自动备份记录无法读取。","Cannot read automatic backup history.")));}
        }
        panel.Children.Add(text.Margin(t:8));
        void Apply(){
            AutoPlan? proposed=null;
            try{
                if(enable.IsChecked==true){
                    if(!IsOpen||Latest==null||scanIssue!=null||!vault.HasExport||verification?.Health==ArchiveHealth.Issues)
                        throw new IOException(T("请先手动完成一次完整备份、另存钥匙并排除读取异常。","Back up manually, save a separate key and resolve read issues first."));
                    int minute=1200;
                    if(frequency.SelectedIndex<2){
                        if(!TimeOnly.TryParseExact(time.Text.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var parsed))
                            throw new IOException(T("请使用 24 小时时间，例如 20:00。","Enter 24-hour time, e.g. 20:00."));
                        minute=parsed.Hour*60+parsed.Minute;
                    }
                    proposed=AutoPlan.Bind((Trigger)frequency.SelectedIndex,minute,(DayOfWeek)day.SelectedIndex,login.IsChecked==true,vault,sources,prefs);
                }
            }catch(Exception e){text.Text=Friendly(e);return;}
            void Commit(){
                int priorReminder=prefs.ReminderDays;
                bool changeLogin=original?.Login==true||proposed?.Login==true;
                try{
                    using var undo=changeLogin?new LoginSetting(proposed?.Login==true,disks!=null):null;
                    prefs.ReminderDays=new[]{0,3,7,14,30}[remind.SelectedIndex];prefs.Automatic=proposed;
                    prefs.Save(prefsPath);
                    undo?.Commit();
                    CloseSheet();ConfigureTimer();Render();
                    Notice(T("自动备份设置已保存","Preferences saved"),AutoDescription());
                }catch(Exception e){
                    prefs.Automatic=original;prefs.ReminderDays=priorReminder;CloseSheet();Notice(T("未能保存设置","Could not save settings"),Friendly(e),true);
                }
            }
            if(proposed!=null)Confirm(T("启用自动增量备份？","Enable automatic backup?"),
                T("到达设定条件后将自动写入下方备份库。如果已经过了今天的指定时间，助手会在本次运行时补备。","Matching events write to this archive. A scheduled backup due today may run now.")+
                (proposed.Login?T("\n将登记当前用户登录启动此程序。","\nWindows sign-in will launch this app."):"")+"\n\n"+vault.Root,T("确认启用","Enable"),Commit);
            else Commit();
        }
        Sheet(AutoLabel,"Home",panel,End(Cancel(),Main(T("保存设置","Save settings"),Apply,"SaveSchedule")),732);
    }

    // A real login entry is written only by the interactive, confirmed opt-in path.
    sealed class LoginSetting:IDisposable
    {
        const string Value="EVEING.CodexBackupAssistant";
        RegistryKey? key;
        string? old;
        bool committed;
        public LoginSetting(bool enable,bool fixture){
            if(fixture)throw new IOException("No sign-in registration in tests.");
            string cmd="\""+Environment.ProcessPath+"\" --start-after-login";
            if(enable&&cmd.Length>260)throw new IOException(T("路径过长，请将程序放到更短的目录。","Place the app in a shorter path."));
            key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true);
            try{
                old=key.GetValue(Value) as string;
                if(enable)key.SetValue(Value,cmd,RegistryValueKind.String);
                else key.DeleteValue(Value,false);
            }catch{key.Dispose();key=null;throw;}
        }
        public void Commit()=>committed=true;
        public void Dispose(){
            if(key==null)return;
            using(key)if(!committed){if(old==null)key.DeleteValue(Value,false);else key.SetValue(Value,old,RegistryValueKind.String);}
        }
    }
    void ConfigureTimer(){
        scheduleTimer?.Stop();
        if(hwnd!=null){hwnd.RemoveHook(DeviceMessage);hwnd=null;}
        if(prefs.Automatic==null&&prefs.ReminderDays<=0)return;
        if(prefs.Automatic?.When==Trigger.Connect){
            hwnd=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);hwnd?.AddHook(DeviceMessage);
        }
        scheduleTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(25)};
        scheduleTimer.Tick+=(_,_)=>_=CheckSchedule();
        scheduleTimer.Start();
    }
    IntPtr DeviceMessage(IntPtr window,int message,IntPtr action,IntPtr data,ref bool handled){
        if(message==0x219&&(action==0x8000||action==0x8004))Dispatcher.BeginInvoke(new Action(async()=>await CheckSchedule()));
        return IntPtr.Zero;
    }
    [DllImport("user32.dll")]static extern bool FlashWindow(IntPtr window,bool invert);
    (string? Library,DateOnly Date) lastReminder;
    void CheckReminder(){
        var key=(prefs.Identity,DateOnly.FromDateTime(DateTime.Today));
        if(!IsOpen||key==lastReminder||Foot.Visibility==Visibility.Visible||
            !Automatic.Remind(prefs.ReminderDays,Latest?.Time,DateTimeOffset.Now))return;
        lastReminder=key;
        Notice(T("备份提醒","Backup reminder"),T("距上次完整备份已超过设定天数。","Your next full backup is overdue."),false,()=>Navigate(0),T("查看概览","Overview"));
        if(!IsActive)FlashWindow(new WindowInteropHelper(this).Handle,true);
    }
    async Task CheckSchedule(){
        if(autoBusy||Busy||Veil.IsVisible||launching||!IsLoaded||!loadedOnce||folderScan!=null||page==3)return;
        CheckReminder();
        if(prefs.Automatic is not AutoPlan plan||!Bound(plan))return;
        autoBusy=true;
        try{
            var agent=new Automatic(prefsPath,plan);var state=agent.Read();
            bool connected=plan.Online();var now=DateTime.Now;long uptime=Environment.TickCount64;
            var slot=plan.Slot(now,uptime,connected,state);
            if(plan.When==Trigger.Connect&&!connected){
                if(state.Present)await agent.Tick(sources,now,uptime,false,new Progress<Step>(),default);
                return;
            }
            if(slot==null||slot==state.Slot)return;
            using var operation=new Operation(this);
            AutoRecord? status=null;
            if(!await Run(async(r,ct)=>status=await agent.Tick(sources,now,uptime,connected,r,ct))||status==null)return;
            await Reload();
            bool failed=status.Result!=AutoOutcome.Completed;
            Notice(AutoLabel,AutoMessage(status),failed,AutoPanel,T("查看设置","Settings"));
            if(failed&&!IsActive)FlashWindow(new WindowInteropHelper(this).Handle,true);
        }catch(Exception e){Notice(AutoLabel,Friendly(e),true);}
        finally{autoBusy=false;}
    }
    void ScheduleNote(StackPanel body){
        if(!IsOpen)return;
        bool stale=Automatic.Remind(prefs.ReminderDays,Latest?.Time,DateTimeOffset.Now);
        string note=stale?T("距上次完整备份已超过提醒期限，请及时备份。","Your next backup is overdue."):"";
        if(prefs.Automatic is AutoPlan plan&&Bound(plan)){
            try{
                var last=new Automatic(prefsPath,plan).Read();
                if(last.Time!=null&&last.Time>=Latest?.Time&&last.Result!=AutoOutcome.Completed)note=AutoMessage(last);
            }catch{note=T("自动备份记录无法读取。","Cannot read automatic backup status.");}
        }
        if(note!="")body.Children.Add(Pair(Txt(note,13,"Amber",false,true),Link(T("查看设置","Settings"),AutoPanel)).Margin(t:4));
    }
}
