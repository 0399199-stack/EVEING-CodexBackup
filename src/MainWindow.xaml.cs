using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;
using Microsoft.Win32;

namespace CodexVault;

public partial class MainWindow : Window
{
    readonly string prefsPath;
    readonly Settings prefs;
    readonly string profile;
    readonly string[]? disks;
    readonly string? environment;
    Sources sources;
    Vault vault;
    Inventory inv=new();
    readonly Dictionary<string,Inventory> alternatives=new(StringComparer.OrdinalIgnoreCase);
    bool MultipleHomes=>alternatives.Count>1;
    List<ProjectItem> projects=[];
    List<Snapshot> versions=[];
    List<Skill> skills=[];
    string[] existing=[];
    string? scanIssue,driveIssue;
    string? restoredFolder;
    long free;
    int page,guideTopic;
    bool ready,compact,showRestore,wasStarted;
    CancellationTokenSource? job,folderScan;
    int operations;
    bool Busy=>job!=null||operations!=0;
    void EnableWhenIdle()=>Navigation.IsEnabled=Pages.IsEnabled=!Busy;
    // A single user operation may write a version, refresh the list, then verify it.
    sealed class Operation:IDisposable
    {
        readonly MainWindow owner;
        public Operation(MainWindow window){
            owner=window;owner.operations++;owner.EnableWhenIdle();
        }
        public void Dispose(){
            owner.operations--;owner.EnableWhenIdle();
            if(!owner.Busy&&owner.page==10&&!owner.spaceAttempt)owner.Render();
        }
    }
    Action? footNext,sheetClosed;
    Task initial=Task.CompletedTask;
    public Task InitialLoad=>initial;
    bool IsOpen=>ready&&vault.Initialized&&vault.Unlocked;
    bool HasLibrary=>ready&&vault.Initialized;
    bool First=>!HasLibrary&&(prefs.Destination==null||ready);
    Snapshot? Latest=>versions.FirstOrDefault(v=>!v.Tags.Contains(Backup.MindTag));
    string[] titles=>[T("备份概览","Overview"),T("个人 AI 记忆库","AI Memory"),T("技能管理","Skills"),T("项目工程","Projects"),
        T("恢复与迁移","Restore & Migrate"),T("备份钥匙","Recovery Key"),T("设置","Settings"),T("关于与版权","About"),
        T("聊天记录","Chats"),T("备份历史","History"),T("空间管理","Storage"),T("帮助与教程","Help & guides"),T("换机向导","Move to a new PC")];
    readonly string[] icons=["Overview","Book","Skill","Folder","Restore","Key","Settings","Hint","Chat","Home","Storage","Guide"];
    readonly string[] navIds=["HomeTab","MemoryTab","SkillsTab","ProjectsTab","RestoreTab","KeysTab","SettingsTab","AboutTab","ChatsTab","HistoryTab","StorageTab","HelpTab"];

    public MainWindow():this(Settings.Location,Sources.User,Sources.HomeVariable){}
    internal MainWindow(string settingsPath,string user,string? custom,string[]? localDrives=null)
    {
        disks=localDrives;
        prefsPath=settingsPath;profile=user;environment=custom;
        prefs=Settings.Read(prefsPath);
        English=prefs.English;
        sources=Sources.Resolve(profile,environment,prefs.Home);
        vault=StartVault();
        ApplyTheme();
        InitializeComponent();
        SourceInitialized+=(_,_)=>TitleTheme();
        var area=SystemParameters.WorkArea;
        MinWidth=Math.Min(MinWidth,area.Width);MinHeight=Math.Min(MinHeight,area.Height);
        Width=Math.Min(Width,area.Width-10);Height=Math.Min(Height,area.Height-8);
        Loaded+=(_,_)=>{
            if(wasStarted)return;wasStarted=true;SizeLayout();
            initial=Start();
        };
        SizeChanged+=(_,_)=>{if(wasStarted)SizeLayout();};
        Activated+=async(_,_)=>{
            if(loadedOnce&&!Busy&&!Veil.IsVisible&&page!=3&&prefs.Theme==0&&dark!=UseDark(0)){ApplyTheme();BuildSidebar();Render();}
            if(testedFile!=null&&loadedOnce&&!Busy&&!Veil.IsVisible&&page is 0 or 5 or 12)Render();
            await RefreshVerificationScope();
        };
    }
    Vault StartVault(){
        if(prefs.Destination!=null){
            try{return new Vault(prefs.Destination);}
            catch(Exception ex)when(ex is IOException or ArgumentException or UnauthorizedAccessException){
                driveIssue=Friendly(ex);prefs.Destination=null;prefs.Identity=null;
            }
        }
        return new Vault(Destinations.Suggest(sources,disks));
    }
    void SizeLayout(){
        bool small=Root.ActualWidth<1010||Root.ActualHeight<670;
        RailWidth.Width=new(small?190:Math.Clamp(Root.ActualWidth*.198,212,256));
        Pages.Margin=small?new(21,17,21,16):new(38,29,38,24);
        Heading.Margin=new(0,0,0,small?12:18);
        Dialog.MaxHeight=Math.Max(240,Root.ActualHeight-36);
        Dialog.MaxWidth=Math.Max(360,Root.ActualWidth-48);
        if(small!=compact){compact=small;if(loadedOnce){BuildSidebar();if(job==null&&page!=3)Render();}}
    }
    bool loadedOnce;
    async Task Start(){
        BuildSidebar();
        await Reload();LoadDraft();
        loadedOnce=true;
        ConfigureTimer();
        PreviousBuild.Ready(Environment.GetCommandLineArgs().Skip(1).ToArray());
        if(prefs.Guide!=false)Guide(0);
        if(prefs.CheckOnLaunch&&updater.Configured)_=CheckUpdates(false);
        if(prefs.Automatic!=null)_=CheckSchedule();
    }
    void Save(){
        try{prefs.Save(prefsPath);}
        catch(Exception e){Notice(T("未能保存设置","Preferences could not be saved"),Friendly(e),true);}
    }
    void BuildSidebar(){
        Title=T("Codex 备份助手","Codex Backup Assistant");
        Sidebar.Children.Clear();Utilities.Children.Clear();
        Sidebar.Children.Add(Line(new Image{Source=(ImageSource)FindResource("Brand"),Width=compact?34:38,Height=compact?34:38}.Margin(r:10),
            Stack(Txt("Codex",compact?17:18,"Ink",true),Txt(T("备份助手","Backup Assistant"),13,"Mute")))
            .Margin(compact?9:13,compact?11:22,0,compact?12:22));
        foreach(int i in new[]{0,8,1,2,3,9,4,5,10,6,11,7}){
            if(i==9)Sidebar.Children.Add(Rule().Margin(8,compact?6:13,8,compact?6:13));
            if(i==6)Utilities.Children.Add(Rule().Margin(8,compact?5:10,8,compact?5:10));
            var tab=new RadioButton{GroupName="tabs",Style=StyleOf("Nav"),Content=English&&compact&&i==4?"Restore":titles[i],Tag=FindResource(icons[i]+"Icon"),
                IsChecked=i==(page==12?4:page),Height=compact?31:41,FontSize=compact?(English?13.8:14.5):15,FontWeight=FontWeights.Normal,Margin=new(0,1,0,2)}.Named(navIds[i],titles[i]);
            int n=i;tab.Click+=(_,_)=>Navigate(n);
            (i is 6 or 11 or 7?Utilities:Sidebar).Children.Add(tab);
        }
        Utilities.Children.Add(Txt("© 2026 EVEING",13,"Mute").Margin(14,compact?5:10,0,compact?9:18));
    }
    void SetLanguage(bool english){
        if(English==english)return;
        prefs.English=English=english;Save();
        Foot.Visibility=Visibility.Collapsed;
        BuildSidebar();Render();
    }
    void Navigate(int n,bool hide=true){
        if(Busy)return;
        if(Veil.IsVisible){CloseSheet();if(Veil.IsVisible)return;}
        if(page==1&&n!=1&&notifyLeave&&draft.Pending){LeaveDraft(()=>Navigate(n,hide));return;}
        if(hide)Foot.Visibility=Visibility.Collapsed;
        if(page==3&&n!=3){
            folderScan?.Cancel();
            if(pending!=null){foreach(var row in projects)row.Included=row.Available&&pending.GetValueOrDefault(row.PathName);pending=null;ProjectPlan.From(projects);}
        }
        if(page==8&&n!=8)ResetChats();
        if(prefs.Theme==0&&dark!=UseDark(0))ApplyTheme();
        page=n;BuildSidebar();Render();_=RefreshVerificationScope();
    }
    void Render(){
        var name=page==0&&First?T("首次使用","Get started"):titles[page];
        Heading.Content=Txt(name,compact?24:27,"Ink",true);
        Body.Content=null;
        switch(page){
            case 0:Home();break;
            case 1:MemoryPage();break;
            case 2:SkillsPage();break;
            case 3:ProjectsPage();break;
            case 4:Recovery();break;
            case 5:Keys();break;
            case 6:SettingsPage();break;
            case 7:About();break;
            case 8:ChatsPage();break;
            case 9:ArchivePage(false);break;
            case 10:ArchivePage(true);break;
            case 11:HelpPage();break;
            case 12:MovePage();break;
        }
    }
    void Header(UIElement right,string? caption=null){
        Heading.Content=Pair(Txt(caption??titles[page],compact?24:27,"Ink",true),right);
    }
    void ReadDisk(){
        ready=false;driveIssue=null;free=0;
        if(!Destinations.Ready(vault.Root)){driveIssue=T("原备份盘未连接","Backup drive disconnected");return;}
        if(!prefs.Matches(vault)){
            driveIssue=T("这个位置的备份库或磁盘已变更，请重新选择。","This drive or archive has changed. Select it again.");return;
        }
        if(vault.Initialized&&prefs.Destination==null){
            driveIssue=T("检测到已有备份，请确认后打开。","Existing backup found. Open it explicitly.");return;
        }
        free=new DriveInfo(Path.GetPathRoot(vault.Root)!).AvailableFreeSpace;
        ready=true;
    }
    async Task Reload(){
        if(job!=null)return;
        folderScan?.Cancel();folderScan=null;projectBytes=null;sizeUnavailable=false;ResetChats();spaceUse=null;spaceAttempt=false;
        using var cts=new CancellationTokenSource();job=cts;Navigation.IsEnabled=Pages.IsEnabled=false;
        Foot.Visibility=Visibility.Collapsed;
        if(!loadedOnce){
            Heading.Content=Txt(T("正在查找本机资料","Finding local data"),24,"Ink",true);
            Body.Content=Stack(Hint(T("读取当前 Windows 用户的 Codex 目录…","Reading this Windows user's Codex folders…")),new ProgressBar{Height=4,IsIndeterminate=true}.Margin(t:14));
        }
        try{
            var snapshot=sources;
            await Task.Run(async ()=>{
                scanIssue=null;verification=null;alternatives.Clear();versions=[];inv=new();projects=[];skills=[];existing=[];
                try{
                    if(prefs.Destination!=null&&Destinations.Ready(prefs.Destination))vault=new Vault(prefs.Destination);
                    ReadDisk();
                    existing=Destinations.Existing(AppContext.BaseDirectory,(disks??Destinations.Disks()).Append(profile));
                }catch(Exception e){ready=false;driveIssue=Friendly(e);}
                try{
                    inv=Inventory.Scan(snapshot,prefs);
                    string normal=Sources.Resolve(profile,null).Home;
                    foreach(string path in new[]{snapshot.Home,Sources.Resolve(profile,environment).Home,normal}.Distinct(StringComparer.OrdinalIgnoreCase)){
                        if(path==snapshot.Home)alternatives[path]=inv;
                        else if(Sources.LooksLikeHome(path))alternatives[path]=Inventory.Scan(new(profile,path),new Settings{Images=false,Rules=false});
                    }
                    if(inv.Issues.Count>0)scanIssue=T("请检查目录链接或读取权限。","Check folder links and read permissions.")+"  "+string.Join("  ·  ",inv.Issues);
                }
                catch(Exception e){scanIssue=Friendly(e);}
                try{
                    projects=Projects.Discover(snapshot,vault,prefs.Manual,inv.Sessions);
                    if(string.Equals(prefs.SelectedFor,snapshot.Home,StringComparison.OrdinalIgnoreCase)){
                        var selection=new ProjectPlan(prefs.Selected,prefs.Excluded);
                        foreach(var p in projects)p.Included=p.Available&&selection.Contains(p.PathName);
                    }
                    ProjectPlan.From(projects);
                    skills=Skill.Scan(snapshot,projects.Where(p=>p.Available).Select(p=>p.PathName));
                }catch(Exception e){scanIssue??=Friendly(e);}
                if(IsOpen){
                    try{versions=await vault.List(cts.Token);}
                    catch(Exception e){ready=false;driveIssue=Friendly(e);}
                }
                if(prefs.Identity is string id&&id.StartsWith("vault:",StringComparison.Ordinal)){
                    verification=new VerificationJournal(prefsPath,vault,id);
                    verification.Load(vault,versions,IsOpen);
                }
            });
            if(chosenVersion!=null&&!versions.Any(v=>v.Id==chosenVersion)){chosenVersion=null;needsExtraction=restoredFolder!=null||needsExtraction;restoredFolder=null;postflight=null;}
            if(bookId!=null&&versions.All(x=>x.Id!=bookId)){book=null;bookId=null;}
            if(page==1&&historyMode&&book==null&&versions.Count>0){
                try{await OpenMemory(versions.First(),cts.Token);}
                catch(Exception e){Notice(T("读取失败","Could not load memory"),Friendly(e),true);}
            }
        }finally{
            job=null;EnableWhenIdle();Render();
        }
        if(scanIssue!=null)Notice(T("部分来源无法读取","Some sources are unavailable"),scanIssue,true,ChangeSource,T("更改来源","Change source"));
    }
    async Task<bool> Run(Func<IProgress<Step>,CancellationToken,Task> action){
        if(job!=null)return false;
        using var cts=new CancellationTokenSource();job=cts;
        Navigation.IsEnabled=Pages.IsEnabled=false;
        Foot.Visibility=Bar.Visibility=Visibility.Visible;Dismiss.Visibility=Visibility.Collapsed;
        FootAction.Content=T("取消","Cancel");FootAction.IsEnabled=true;
        FootTitle.Foreground=B("Ink");FootTitle.Text=T("正在准备","Preparing");FootDetail.Text=T("请保持磁盘连接。","Keep your drive connected.");
        Bar.IsIndeterminate=true;
        var report=new Progress<Step>(s=>{
            if(job!=cts)return;
            FootTitle.Text=ProgressName(s.Title)+(s.Fraction<0?"":"   "+s.Fraction.ToString("0%"));
            FootDetail.Text=ProgressDetail(s.Detail);
            Bar.IsIndeterminate=s.Fraction<0;if(s.Fraction>=0)Bar.Value=s.Fraction;
        });
        try{
            await Task.Run(()=>action(report,cts.Token),verifying?CancellationToken.None:cts.Token);
            Foot.Visibility=Visibility.Collapsed;return true;
        }catch(OperationCanceledException){
            Notice(T("操作已取消","Cancelled"),T("原有版本已保留。","Existing versions are safe."));
            FootTitle.Foreground=B("Amber");
        }
        catch(Exception ex){Notice(T("未能完成操作","Could not complete this action"),Friendly(ex),true);}
        finally{job=null;EnableWhenIdle();Dismiss.Visibility=Visibility.Visible;FootAction.IsEnabled=true;}
        return false;
    }
    void Notice(string title,string message,bool error=false,Action? action=null,string? label=null){
        Bar.Visibility=Visibility.Collapsed;
        Foot.Visibility=Dismiss.Visibility=Visibility.Visible;
        FootTitle.Text=title;FootTitle.Foreground=B(error?"Red":"Green");FootDetail.Text=message;FootDetail.ToolTip=message;
        footNext=action;FootAction.Content=label??T("知道了","Dismiss");Dismiss.Visibility=action==null?Visibility.Collapsed:Visibility.Visible;
        AutomationProperties.SetName(Dismiss,T("关闭提示","Close notification"));
    }
    void DismissClick(object sender,RoutedEventArgs e)=>Foot.Visibility=Visibility.Collapsed;
    void FootClick(object sender,RoutedEventArgs e){
        if(job!=null){job.Cancel();FootAction.IsEnabled=false;return;}
        if(Busy)return;
        Foot.Visibility=Visibility.Collapsed;footNext?.Invoke();
    }
    void Window_Closing(object? sender,CancelEventArgs e){
        if(launching){e.Cancel=true;return;}
        if(Busy){e.Cancel=true;FootTitle.Text=T("请等操作结束，或先点取消。","Wait for the task to finish or cancel it first.");return;}
        if(cancelEdit!=null&&cancelEdit()){e.Cancel=true;return;}
        if(Veil.IsVisible&&DialogButtons.Content!=null&&!allowExit&&unsavedPrompt){e.Cancel=true;return;}
        if(!allowExit&&draft.Pending){
            e.Cancel=true;LeaveDraft(()=>{allowExit=true;Dispatcher.BeginInvoke(new Action(Close));});return;
        }
        scheduleTimer?.Stop();if(hwnd!=null)hwnd.RemoveHook(DeviceMessage);
        updateRequest?.Cancel();retryTimer?.Stop();
        folderScan?.Cancel();DisposePackage();DisposeShare();DropDownload();
    }
    void OnKey(object sender,KeyEventArgs e){
        if(e.Key==Key.Escape&&Veil.IsVisible){CloseSheet();e.Handled=true;}
        else if(e.Key==Key.F1&&!Busy&&!Veil.IsVisible){Guide(page==1?1:page==4?2:0);e.Handled=true;}
    }
    IInputElement? lastFocus;
    void Sheet(string title,string icon,UIElement content,UIElement buttons,double width=682,Action? closed=null){
        if(!Veil.IsVisible)lastFocus=Keyboard.FocusedElement;
        var close=Link("",CloseSheet,"CloseSheet","Close");
        close.Content=Glyph("Close",17,"Mute");close.Padding=new(8,5,8,5);AutomationProperties.SetName(close,T("关闭","Close"));
        DialogHeading.Content=Pair(Line(Glyph(icon,21).Margin(r:11),Txt(title,20,"Ink",true)),close);
        DialogBody.Content=content;DialogButtons.Content=buttons;Dialog.Width=width;
        sheetClosed=closed;Frame.IsEnabled=false;Veil.Visibility=Visibility.Visible;
        DialogScroll.ScrollToTop();close.Focus();
    }
    void CloseSheet(){
        if(!Veil.IsVisible)return;
        if(cancelEdit!=null&&cancelEdit())return;
        cancelEdit=null;unsavedPrompt=false;
        Veil.Visibility=Visibility.Collapsed;Frame.IsEnabled=true;
        DialogHeading.Content=DialogBody.Content=DialogButtons.Content=null;
        var cb=sheetClosed;sheetClosed=null;cb?.Invoke();
        if(lastFocus!=null)Keyboard.Focus(lastFocus);lastFocus=null;
    }
    static StackPanel End(params UIElement[] items){var p=Line(items);p.HorizontalAlignment=HorizontalAlignment.Right;return p;}
    Button Cancel()=>Btn(T("取消","Cancel"),CloseSheet,"Btn",null,"CancelDialog").Margin(r:12);
    void Confirm(string title,string message,string action,Action yes){
        Sheet(title,"Hint",Hint(message).Margin(b:5),End(Cancel(),Main(action,()=>{CloseSheet();yes();},"Confirm")),540);
    }
    string? Folder(string title,string? initial=null){
        var picker=new OpenFolderDialog{Title=title,Multiselect=false};
        if(initial!=null&&Directory.Exists(initial))picker.InitialDirectory=initial;
        return picker.ShowDialog(this)==true?picker.FolderName:null;
    }
    void OpenFolder(string folder){
        try{if(!Directory.Exists(folder))throw new DirectoryNotFoundException();Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={folder}});}
        catch(Exception ex){Notice(T("无法打开文件夹","Cannot open folder"),Friendly(ex),true);}
    }
    void Copy(string text,string note){
        try{Clipboard.SetText(text);Notice(T("已复制","Copied"),note);}
        catch{Notice(T("复制失败","Copy failed"),T("剪贴板正忙，请重试。","The clipboard is busy. Try again."),true);}
    }
}
