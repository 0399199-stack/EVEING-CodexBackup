using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Security.Cryptography;

namespace CodexVault;
public partial class MainWindow
{
    static readonly System.Net.Http.HttpClient updateHttp=Updates.CreateClient();
#if VERIFY_UI
    readonly Updates updater=new("","",Updates.Installed,updateHttp);
    ProcessStartInfo? requestedBrowser;
#else
    readonly Updates updater=new(ReleaseSource.Repository,ReleaseSource.PublicKey,Updates.Installed,updateHttp);
#endif
    ReleaseInfo? release;
    bool checkingUpdates,launching;
    string UpdateTitle=>T("检查更新","Check for updates");
    string UpdateState=>checkingUpdates?T("正在检查稳定版…","Checking stable releases…"):(!updater.Configured?ReleaseState.NotConfigured:release?.State) switch {
        ReleaseState.NotConfigured=>T("尚未配置更新源","No update source configured"),
        ReleaseState.NoRelease=>T("还没有公开的稳定版","No stable release published"),
        ReleaseState.Newer=>T("有新版本可用","Update available"),
        ReleaseState.Current=>T("当前已是最新稳定版","You’re up to date"),
        ReleaseState.Ahead=>T("当前版本高于已发布的稳定版","This version is newer than the published stable release"),
        ReleaseState.Offline=>T("网络不可用或请求超时，请稍后重试","Offline or timed out. Try again later."),
        ReleaseState.Limited=>T("GitHub 请求达到限额，请稍后重试","GitHub rate limit reached. Try again later."),
        ReleaseState.Failed=>T("检查失败，请核对更新源或稍后重试","Check failed. Verify the source or retry later."),
        _=>T("稳定版 · 尚未检查","Stable channel · Not checked")
    };
    FrameworkElement UpdateRow()=>DataRow("Refresh",UpdateTitle,Btn(T("查看更新","Updates"),UpdatePanel,"Btn",null,"ShowUpdates"),
        "v"+Updates.Installed+"   ·   "+UpdateState);
    Button RepositoryLink(string id){
        const string label="github.com/"+ReleaseSource.Repository;
        const string address="https://"+label;
        var link=Link(label,()=>{
            var browser=new ProcessStartInfo(address){UseShellExecute=true};
#if VERIFY_UI
            requestedBrowser=browser;
#else
            try{Process.Start(browser)?.Dispose();}
            catch(Exception e)when(e is System.ComponentModel.Win32Exception or InvalidOperationException){
                MessageBox.Show(this,T("未能打开浏览器。请手动访问以下地址。","Could not open your browser. Visit this address manually.")+"\n\n"+address,
                    T("GitHub 仓库","GitHub repository"),MessageBoxButton.OK,MessageBoxImage.Information);
            }
#endif
        },id);
        link.Content=Line(Txt(label,14,"Blue"),Glyph("External",14).Margin(l:7));
        link.ToolTip=address;link.Padding=new(0,2,0,2);link.MinHeight=28;
        return link;
    }
    void UpdatePanel(){
        var status=Stack(Txt(UpdateState,18,"Ink",true,true).Named("UpdateState",UpdateState),RepositoryLink("UpdateRepo").Left().Margin(t:3));
        if(!updater.Configured)status.Children.Add(Hint(T("此构建缺少更新来源或发行公钥，已停用联网检查。","Update checks are disabled for builds without a repository and public key.")));
        var panel=Stack(Banner(status,null,16),
            Pair(Txt(T("当前版本","Installed"),14),Txt("v"+Updates.Installed)).Margin(t:17,b:10),Rule(),
            Pair(Txt(T("最新稳定版","Latest stable"),14),Txt(release?.Version is Version v?"v"+v:"—")).Margin(t:10,b:10),Rule(),
            Pair(Txt(T("发布时间","Published"),14),Txt(release?.Published is DateTimeOffset t?CheckTime(t):"—")).Margin(t:10,b:12));
        if(release?.Version!=null){
            var heading=Section(T($"稳定版 {release.Version} 更新内容",$"Stable {release.Version} release notes"));
            string full=Updates.ReadableNotes(release.Notes,English);
            string highlights=string.Join("\n",full.Split('\n').Where(x=>x.StartsWith("•  ")));
            bool brief=release.State==ReleaseState.Ahead&&highlights.Length>0&&highlights!=full;
            var notes=Reader(brief?highlights:full.Length>0?full:T("未提供更新说明。","No release notes.")).Named("ReleaseNotes");
            if(brief){
                var toggle=new Button{Style=StyleOf("Link"),FontSize=14,Content=T("查看全文","Full notes")}.Named("ToggleNotes");
                toggle.Click+=(_,_)=>{
                    brief=!brief;notes.Text=brief?highlights:full;notes.ScrollToHome();
                    toggle.Content=brief?T("查看全文","Full notes"):T("只看要点","Highlights");
                };
                panel.Children.Add(Pair(heading,toggle).Margin(t:6,b:6));
            }else panel.Children.Add(heading.Margin(t:6,b:6));
            notes.Height=compact?82:130;panel.Children.Add(notes);
            if(release.State==ReleaseState.Newer&&!updater.Complete(release))panel.Children.Add(Txt(T("缺少 Windows x64 发行包或签名文件，已禁用升级。","Missing x64 package or signature. Upgrade is unavailable."),14,"Amber",false,true));
        }
        var auto=Check(T("启动时检查更新","Check on launch"),prefs.CheckOnLaunch,on=>{prefs.CheckOnLaunch=on;Save();},"AutoUpdates",true);
        panel.Children.Add(DataRow("Globe",T("启动时检查更新","Check on launch"),auto,
            updater.Configured?T("仅检查公开稳定版。下载和启动新版都需要你确认。","Public stable releases only. Download and launch both require confirmation."):
            T("仅保存偏好，安装已配置更新源的版本后生效。","Preference saved for a future build with a configured update source.")));
        var actions=End();
        if(PreviousBuild.Read(prefsPath,Environment.ProcessPath!) is PreviousBuild previous){
            panel.Children.Add(DataRow("Restore",T("保留的旧版","Previous build"),Link(T("返回旧版","Roll back"),()=>{
                Confirm(T("返回旧版","Roll back"),previous.Path+"\n\n"+T("先核对旧程序，再启动。保留当前版本和备份。","Verify and open the previous program. Keep this version and all backups."),T("启动旧版","Open old version"),()=>LaunchBuild(previous,false));
            },"Rollback"),previous.Version));
        }
        if(release is { } next&&updater.Complete(next))
            actions.Children.Add(Main(T("下载并校验","Download & verify"),()=>Confirm(T("下载便携版","Download portable app"),
                T("下载到私有临时目录。签名和文件校验通过后，再选择安装位置。","Download privately. Choose a new folder only after verification."),T("确认下载","Download"),()=>FetchRelease(next)),"GetRelease").Margin(l:8));
        var check=Btn(UpdateTitle,()=>_=CheckUpdates(true),"Btn","Refresh","CheckUpdates");
        check.IsEnabled=updater.Configured&&!checkingUpdates;actions.Children.Insert(0,check);
        Sheet(UpdateTitle,"Refresh",panel,Pair(Link(T("关闭","Close"),CloseSheet,"DoneUpdates").Left(),actions),695,()=>{DialogHeading.Tag=null;if(page is 6 or 7)Render();});DialogHeading.Tag="update";
    }
    async Task CheckUpdates(bool user){
        if(checkingUpdates||Busy||launching)return;
        checkingUpdates=true;if(user)UpdatePanel();
        try{release=await updater.Check(default);}
        finally{checkingUpdates=false;}
        if(!IsLoaded)return;
        if(user&&Veil.IsVisible&&DialogHeading.Tag is "update")UpdatePanel();
        else if(!Veil.IsVisible&&page is 6 or 7)Render();
        if(!user&&release.State==ReleaseState.Newer&&job==null&&!Veil.IsVisible)
            Notice(UpdateState,"v"+release.Version,false,UpdatePanel,T("查看更新","Updates"));
    }
    ReleasePackage? downloaded;
    void DropDownload(){downloaded?.Dispose();downloaded=null;}
    async void FetchRelease(ReleaseInfo next){
        if(Busy||launching)return;
        DropDownload();
        if(!await Run(async(r,ct)=>{downloaded=await updater.Download(next,r,ct);})){
            DropDownload();Notice(T("更新未安装","Update not installed"),T("下载取消、中断或未通过签名与完整性检查。原程序和资料未改动。","Download canceled, interrupted or unverified. Original app and data unchanged."),true,UpdatePanel,UpdateTitle);return;
        }
        string version=downloaded!.Version;
        Sheet(T("签名与文件校验通过","Signature and files verified"),"Shield",
            Hint(T($"将 v{version} 解压到单独的新文件夹，旧版会保留。请选择程序位置，避开备份和钥匙目录。",$"Install v{version} in a separate folder. Keep the original app. Choose a location outside backups and keys.")),
            End(Cancel(),Main(T("选择位置并安装","Choose folder & install"),async()=>{
                var parent=Folder(T("选择新版程序的存放位置","Choose where to keep the new app"),AppContext.BaseDirectory);
                if(parent==null)return;
                var package=downloaded!;
                sheetClosed=null;CloseSheet();
                try{
                    string? path=null;
                    if(!await Run((_,ct)=>{
                        if(prefs.CurrentKeyFolder is string keys&&Format.Within(parent,keys))throw new IOException();
                        path=package.Install(parent,sources,vault,ct);return Task.CompletedTask;
                    }))return;
                    var saved=new PreviousBuild(path!,package.Hash,version);
                    Confirm(T("新版已就绪","Update ready"),path+"\n\n"+T("确认后先启动新版。启动失败时继续留在当前程序。","Start the new version first. This app stays open if it fails."),T("启动新版","Launch update"),()=>LaunchBuild(saved,true));
                }finally{DropDownload();}
            },"InstallRelease")),640,DropDownload);
    }
    async void LaunchBuild(PreviousBuild target,bool remember){
        if(Busy||launching||Veil.IsVisible)return;
        launching=true;Frame.IsEnabled=false;
        try{
            if(remember){
                string current=Environment.ProcessPath!;
                new PreviousBuild(current,ReleasePackage.Digest(current),Updates.Installed.ToString()).Save(prefsPath,target.Path);
            }
            Notice(T("等待程序启动","Waiting for startup"),T("完成后会关闭此窗口。","This window closes after successful startup."));
            if(!await target.TryStart())throw new IOException();
            allowExit=true;launching=false;Close();
        }catch(Exception){
            Notice(T("仍在使用原程序","Original version still active"),T("文件校验失败或未收到启动确认。请检查位置。","File verification or startup was not confirmed. Check the folder."),true);
        }finally{launching=false;Frame.IsEnabled=true;}
    }
}
