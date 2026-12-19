using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Text.Json;

namespace CodexVault;
public partial class MainWindow
{
    sealed class UpdateReplies:HttpMessageHandler{
        public int Calls;
        public TaskCompletionSource<HttpResponseMessage> Pending=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            if(request.RequestUri?.AbsoluteUri!="https://api.github.com/repositories/1502391552/releases/latest")throw new IOException("wrong update endpoint");
            var wait=Pending.Task;
            Interlocked.Increment(ref Calls);
            return wait.WaitAsync(token);
        }
        public void Reply(string version,bool complete=true){
            string tag="v"+version;
            string[] files=["release-manifest.json","release-manifest.sig","CodexBackup-"+version+"-win-x64.zip"];
            var data=new{draft=false,prerelease=false,published_at=DateTimeOffset.UtcNow,tag_name=tag,html_url=ReleaseSource.Website+"/releases/tag/"+tag,
                body="## 简体中文\n- 检查更新\n## English\n- Check for updates",assets=files.Select(name=>new{name,state=complete?"uploaded":"open",browser_download_url=ReleaseSource.Website+"/releases/download/"+tag+"/"+name})};
            Pending.SetResult(new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(data))});
        }
        public void Reset()=>Pending=new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    internal static async Task Exercise(string folder,Action<string> log,string test)
    {
        void Assert(bool ok,string text){log((ok?"PASS ":"FAIL ")+text);if(!ok)throw new Exception(text);}
        string mock=Path.Combine(folder,"test"),profile=Path.Combine(mock,"朋友 甲"),alt=Path.Combine(mock,"custom-home");
        void Put(string file,string text){Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,text);}
        string Row(string text)=>JsonSerializer.Serialize(new {type="response_item",payload=new {type="message",role="user",content=new[]{new{type="input_text",text}}}})+"\n";
        string session=Path.Combine(alt,"sessions","rollout-"+Guid.NewGuid()+".jsonl");
        Put(session,Row("每次做软件都要先给我看效果图，再进行开发")+Row("将主题改成海边，保留原来的文案"));
        Put(Path.Combine(alt,"AGENTS.md"),"请用中文沟通，先说结论");
        foreach(string label in new[]{"demo-mv","demo-photo","demo-ui-design","demo-review","demo-poster","demo-layout","demo-local","demo-film","demo-figures"}){
            Put(Path.Combine(alt,"skills",label,"SKILL.md"),$"---\nname: {label}\ndescription: Read this local skill before use.\n---\n# Skill\nPreview only.");
        }
        Put(Path.Combine(alt,"skills/demo-poster/SKILL.md"),"---\nname: demo-poster\ndescription: Check sizes and layout before delivery.\n---\nReview design token names and file sizes.");
        Put(Path.Combine(alt,"skills/.system/system-qa/SKILL.md"),"---\nname: system-qa\ndescription: Read only.\n---");
        Put(Path.Combine(alt,"skills/demo-mv/scripts/demo.ps1"),"throw 'must not run'");
        Put(Path.Combine(alt,"skills/demo-mv/references/demo.md"),"### 示例");
        var paths=new[]{"品牌视觉","活动视频","官网开发","海报设计","工作记录与长文件名 - Weekly program 21","视觉作品","更新稿"}.Select(p=>Path.Combine(mock,"Work",p)).ToArray();
        foreach(var p in paths)Put(Path.Combine(p,"demo.txt"),"example");
        string prefs=Path.Combine(profile,"prefs.json");
        var cfg=new Settings{Manual=[..paths,Path.Combine(mock,"失效目录")]};cfg.Save(prefs);
        async Task<MainWindow> New(string file,string profile,string? codeHome,int width=1100,int height=760,string[]? drives=null,Updates? updates=null){
            var w=new MainWindow(file,profile,codeHome,drives??[]){WindowStartupLocation=WindowStartupLocation.Manual,
              Left=-4200,Top=-4200,ShowActivated=false,ShowInTaskbar=false,Width=width,Height=height};
            if(updates!=null)w.updater=updates;
            w.Show();await w.InitialLoad;await Wait(w);return w;
        }
        async Task Wait(MainWindow w){
            await Task.Delay(140);await w.Dispatcher.InvokeAsync(()=>w.UpdateLayout(),DispatcherPriority.ApplicationIdle);
            for(int i=0;i<1200&&(w.Busy||w.folderScan!=null);i++)await Task.Delay(90);
            w.UpdateLayout();if(w.Busy||w.folderScan!=null)throw new Exception("timeout");
        }
        IEnumerable<FrameworkElement> Kids(DependencyObject g){
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(g);i++){
                var obj=VisualTreeHelper.GetChild(g,i);
                if(obj is FrameworkElement el)yield return el;
                foreach(var child in Kids(obj))yield return child;
            }
        }
        async Task Snap(MainWindow w,string name,double scale=1){
            await Wait(w);
            var root=w.Root;
            int x=(int)Math.Ceiling(root.ActualWidth),y=(int)Math.Ceiling(root.ActualHeight);
            var bmp=new RenderTargetBitmap((int)(x*scale),(int)(y*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            bmp.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var stream=File.Create(Path.Combine(folder,name+".png"));encoder.Save(stream);
            log($"SCREEN {name} {x}x{y}");
            foreach(var e in Kids(root).OfType<TextBlock>().Where(t=>t.IsVisible&&t.Text.Length>0&&t.ActualWidth<2))log("CLIP? "+name+" "+e.Text);
        }
        TControl Control<TControl>(MainWindow w,string id)where TControl:FrameworkElement{
            w.UpdateLayout();return Kids(w.Root).OfType<TControl>().FirstOrDefault(t=>t.IsVisible&&AutomationProperties.GetAutomationId(t)==id)
                ??throw new Exception("No control "+id+" on "+w.page);
        }
        async Task Click(MainWindow w,string id){
            var b=Control<ButtonBase>(w,id);if(!b.IsEnabled)throw new Exception("Disabled "+id);
            if(b is CheckBox check)check.IsChecked=check.IsChecked!=true;
            if(b is RadioButton radio)radio.IsChecked=true;
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));await Wait(w);
        }
        cfg.Guide=false;cfg.SelectedFor=alt;cfg.Selected=paths;cfg.Save(prefs);
        var win=await New(prefs,profile,alt);
        if(test=="update-ui"){
            var replies=new UpdateReplies();
            using var client=new HttpClient(replies);
            var live=new Updates(ReleaseSource.Repository,ReleaseSource.PublicKey,Updates.Installed,client);
            async Task Finished(){
                for(int i=0;i<150&&win.checkingUpdates;i++)await Task.Delay(25);
                if(win.checkingUpdates)throw new IOException("Update check timeout");
                win.UpdateLayout();
            }
            bool Has(string id)=>Kids(win.Root).Any(k=>k.IsVisible&&AutomationProperties.GetAutomationId(k)==id);
            async Task Restart(){
                win.Close();replies.Reset();
                win=await New(prefs,profile,alt,856,604,updates:live);
            }
            await Restart();
            Assert(replies.Calls==0&&win.release==null,"default startup makes no request");
            await Click(win,"AboutTab");await Click(win,"ShowUpdates");await Click(win,"OpenReleases");
            Assert(win.requestedBrowser is {UseShellExecute:true,FileName:"https://github.com/eveing-stack/EVEING-CodexBackup/releases/latest",Arguments:""},"public release link uses the new name only");
            await Click(win,"AutoUpdates");await Click(win,"DoneUpdates");await Restart();
            Assert(replies.Calls==1&&win.checkingUpdates&&win.prefs.CheckOnLaunch,"opt-in persists and loads without waiting for network");
            await Click(win,"SettingsTab");await Click(win,"ShowUpdates");
            await win.CheckUpdates(true);
            Assert(replies.Calls==1&&!Control<Button>(win,"CheckUpdates").IsEnabled,"one outstanding request shared with the panel");
            replies.Reply("1.2.0");await Finished();
            Assert(Control<TextBlock>(win,"UpdateState").Text=="当前已是最新稳定版"&&Control<Button>(win,"CheckUpdates").IsEnabled&&!Has("GetRelease"),"startup result refreshes the already open panel and re-enables check");
            Assert(win.DialogScroll.ScrollableHeight<1,"compact current panel shows both the toggle and actions without outer scrolling");
            await Snap(win,"current-compact");
            replies.Reset();await Click(win,"CheckUpdates");
            Assert(!Has("ReleaseNotes")&&!Has("GetRelease"),"new request clears stale release actions");
            replies.Pending.SetException(new HttpRequestException());await Finished();
            Assert(Control<TextBlock>(win,"UpdateState").Text.Contains("无法连接")&&!Has("GetRelease")&&win.release?.Version==null,"offline never claims current");
            await Snap(win,"offline");
            replies.Reset();await Click(win,"CheckUpdates");await Click(win,"DoneUpdates");
            replies.Reply("1.3.0",false);await Finished();
            Assert(!win.Veil.IsVisible&&!win.Foot.IsVisible,"late result does not reopen a dismissed sheet");
            await Click(win,"ShowUpdates");
            Assert(!Has("GetRelease")&&win.UpdateState.Contains("尚未齐全"),"incomplete release cannot trigger download");
            await Click(win,"DoneUpdates");await Restart();
            replies.Reply("1.3.0");await Finished();
            Assert(win.Foot.IsVisible&&!win.Veil.IsVisible&&win.FootTitle.Text.Contains("1.3.0"),"complete update gives a non-modal notice");
            await Restart();replies.Reply("1.3.0");await Finished();
            Assert(!win.Foot.IsVisible&&win.History.Notified=="1.3.0","same version is not announced twice across restarts");
            await Click(win,"SettingsTab");await Click(win,"ShowUpdates");
            Assert(Has("GetRelease")&&Control<Button>(win,"GetRelease").IsEnabled,"newer complete release available on demand");
            Assert(win.DialogScroll.ScrollableHeight<1,"compact upgrade panel shows both actions and startup preference");
            await Snap(win,"optional-upgrade");await Click(win,"DoneUpdates");
            await Restart();
            var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var resume=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var backup=new Vault(Path.Combine(mock,"backup-with-check"));
            var jobTask=win.Run(async(p,ct)=>{
                entered.SetResult();await resume.Task.WaitAsync(ct);
                await new Backup(backup,win.sources).Create([],p,ct);
            });
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));var title=win.FootTitle.Text;
            replies.Reply("1.4.0");await Finished();
            Assert(win.Busy&&!win.Veil.IsVisible&&win.FootTitle.Text==title&&win.FootAction.Content?.ToString()=="取消","background result leaves running backup progress and cancel action intact");
            resume.SetResult();Assert(await jobTask&&(await backup.List(default)).Count==1,"isolated backup finishes with update check in flight");
            await Restart();win.Notice("保留本机提示","本机结果");replies.Reply("1.4.0");await Finished();
            Assert(win.FootTitle.Text=="保留本机提示","existing backup result takes priority over release notice");
            await Restart();await Click(win,"AboutTab");await Click(win,"ShowUpdates");
            await Click(win,"AutoUpdates");await Finished();
            Assert(!Settings.Read(prefs).CheckOnLaunch&&win.release==null&&Control<Button>(win,"CheckUpdates").IsEnabled,"turning off launch checks cancels an active automatic check");
            int calls=replies.Calls;await Restart();
            Assert(replies.Calls==calls&&!win.checkingUpdates,"disabled preference honored on restart");
            await Click(win,"AboutTab");await Click(win,"ShowUpdates");await Click(win,"AutoUpdates");
            await Click(win,"CheckUpdates");
            var response=new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter=new(TimeSpan.FromSeconds(60));replies.Pending.SetResult(response);await Finished();
            Assert(win.UpdateState.Contains("后可重试")&&!Control<Button>(win,"CheckUpdates").IsEnabled,"rate limit presents local retry time and blocks early retry");
            await Snap(win,"limited");
            var before=File.ReadAllBytes(prefs);calls=replies.Calls;await Click(win,"DoneUpdates");await Restart();
            await Click(win,"SettingsTab");await Click(win,"ShowUpdates");await win.CheckUpdates(true);
            Assert(win.release?.State==ReleaseState.Limited&&replies.Calls==calls&&File.ReadAllBytes(prefs).SequenceEqual(before),"rate limit survives restart without requests or rewriting preferences");
            await Click(win,"DoneUpdates");new UpdateHistory(null,DateTimeOffset.UtcNow.AddSeconds(3)).Save(prefs);await Restart();
            await Click(win,"SettingsTab");await Click(win,"ShowUpdates");
            for(int wait=0;wait<55&&!Control<Button>(win,"CheckUpdates").IsEnabled;wait++)await Task.Delay(100);
            Assert(Control<Button>(win,"CheckUpdates").IsEnabled&&replies.Calls==calls,"retry button returns at reset without a background retry loop");
            await Click(win,"DoneUpdates");await Restart();
            Assert(replies.Calls==calls+1,"checks resume after cooldown");
            var request=win.updateRequest!.Token;win.Close();
            Assert(request.IsCancellationRequested,"closing application cancels pending update request");return;
        }
        if(test=="themes"){
            Assert(win.prefs.Theme==0&&win.dark==UseDark(0),"theme follows Windows by default");
            await Click(win,"SettingsTab");await Click(win,"Theme1");
            Assert(!win.dark&&((SolidColorBrush)win.Root.Background).Color.R==255,"immediate light canvas");
            await Snap(win,"light-settings");await Click(win,"HomeTab");await Click(win,"BackupNow");
            if(win.Veil.IsVisible)await Click(win,"Confirm");
            await Wait(win);if(win.Veil.IsVisible)win.CloseSheet();
            await Click(win,"HomeTab");await Snap(win,"light-home");
            await Snap(win,"light-150",1.5);
            await Click(win,"SettingsTab");await Click(win,"Theme2");
            Assert(win.dark&&((SolidColorBrush)win.Root.Background).Color.R<50,"immediate dark canvas");
            await Snap(win,"dark-settings");win.Close();await Wait(win);
            win=await New(prefs,profile,alt);
            Assert(win.dark&&win.prefs.Theme==2,"dark mode persists after restart");
            foreach(var tab in win.navIds){
                await Click(win,tab);
                if(tab=="MemoryTab")await Click(win,"MakePreview");
                await Snap(win,"dark-"+tab);
            }
            await Click(win,"AboutTab");await Click(win,"ShowUpdates");await Snap(win,"dark-update");await Click(win,"DoneUpdates");
            await Click(win,"SettingsTab");await Click(win,"Lang1");
            win.Width=842;win.Height=568;await Wait(win);
            foreach(var tab in win.navIds){await Click(win,tab);await Snap(win,"en-"+tab);}
            await Click(win,"SettingsTab");await Click(win,"Theme1");
            Assert(win.prefs.English&&!win.dark,"language persists across theme switch");
            await Click(win,"Theme0");Assert(win.prefs.Theme==0&&win.dark==UseDark(0),"return to system theme");
            await Click(win,"Lang0");await Click(win,"Theme1");await Click(win,"HomeTab");await Snap(win,"small-home");
            await Click(win,"KeysTab");await Snap(win,"small-key");
            Assert(Control<TextBlock>(win,"KeyProof").Text.Contains("尚未完整校验")&&Control<TextBlock>(win,"KeyProof").Text.Contains("尚未验证解锁"),"untested key and unverified library are not failures");
        }
        if(test=="move"){
            await Click(win,"SettingsTab");await Click(win,"Diagnostics");
            string diag=Control<TextBox>(win,"SafePreview").Text;
            Assert(!diag.Contains(profile)&&!diag.Contains("效果图")&&!diag.Contains("朋友")&&!diag.Contains(@":\")&&!diag.Contains(Environment.UserName),"diagnostics display only redacted counters");
            await Snap(win,"diagnostics");await Click(win,"CancelDialog");await Click(win,"AutoSettings");
            Assert(Control<CheckBox>(win,"AutoLogin").IsChecked==false&&Control<CheckBox>(win,"EnableSchedule").IsChecked==false,"auto scheduling defaults off");
            await Click(win,"EnableSchedule");Control<ComboBox>(win,"Trigger").SelectedIndex=1;await Snap(win,"schedule");
            await Click(win,"CancelDialog");Assert(Settings.Read(prefs).Automatic==null,"preview cancel does not enable login or automation");
            await Click(win,"HelpTab");await Snap(win,"help");await Click(win,"HelpMove");await Snap(win,"before-move");
            await Click(win,"MoveBackup");if(win.Veil.IsVisible)await Click(win,"Confirm");
            Assert(win.Latest!=null&&win.verification?.Health==ArchiveHealth.Healthy,"one-click full backup and check from move wizard");
            var v1=win.Latest!;
            string key=Path.Combine(mock,"copy.txt");win.SaveKeyTo(key);await win.CheckKeyAt(key);await Wait(win);
            Assert(Control<Button>(win,"MoveList").IsEnabled,"checklist only available after independent verification");await Snap(win,"source");
            await Click(win,"MoveList");string manifest=Control<TextBox>(win,"SafePreview").Text;
            Assert(manifest.Contains(v1.Id[..10])&&!manifest.Contains(profile)&&!manifest.Contains(File.ReadAllText(key).Trim()),"migration checklist includes version without paths or key");
            await Snap(win,"checklist");await Click(win,"CancelDialog");
            await Click(win,"Move1");await Snap(win,"destination");
            string extracted=await new Restore(win.vault).Export(v1,Take.Everything,mock,new Progress<Step>(),default);
            win.restoredFolder=extracted;win.Render();await Click(win,"MoveRecheck");
            Assert(win.postflight is {Chats:1,Skills:9,Files:7}&&!Control<Button>(win,"MoveImport").IsEnabled,"verify logs skills and all project files, block existing profile");
            string clean=Path.Combine(mock,"clean-user");Directory.CreateDirectory(clean);var target=Sources.Resolve(clean,null);
            Restore.ApplyNew(extracted,target,new Progress<Step>(),default);
            Assert(RestoreCheck.Check(extracted,win.vault,v1,target,default).Skills==9,"clean simulated destination imports and rechecks");
            var extraFile=Directory.GetFiles(Path.Combine(extracted,"另选工程"),"*",SearchOption.AllDirectories).First();
            File.Move(extraFile,Path.Combine(mock,"removed-project.txt"));
            await Click(win,"MoveRecheck");Assert(win.postflight==null&&win.FootTitle.Text.Contains("未能完成"),"missing project file detected by extraction recheck");
            File.Move(Path.Combine(mock,"removed-project.txt"),extraFile);await Click(win,"MoveRecheck");
            Assert(win.postflight?.ProjectCountKnown==true,"checked actual project count after repair");
            await Snap(win,"check-data");await Click(win,"Move2");await Snap(win,"move-account");
            await Click(win,"MoveHandoff");Assert(win.bookId==v1.Id,"wizard handoff bound to selected version");
            await Click(win,"HomeTab");File.AppendAllText(session,Row("我喜欢最新版本。"));
            await Click(win,"BackupNow");if(win.Veil.IsVisible)await Click(win,"Confirm");
            Assert(win.versions.Count==2&&!win.ReadyToMove,"new backup invalidates migration readiness");
            await Click(win,"HistoryTab");await Snap(win,"history");
            await Click(win,"CompareVersions");await Click(win,"ShowChanges");await Snap(win,"version-diff");await Click(win,"EndCompare");
            await Click(win,"Pin"+v1.Id);await Click(win,"StorageTab");
            Assert(!Control<CheckBox>(win,"Remove"+v1.Id).IsEnabled,"pin blocks selection in UI");
            await Click(win,"Pin"+v1.Id);await Click(win,"Confirm");await Click(win,"Remove"+v1.Id);await Snap(win,"storage");
            await Click(win,"PreviewCleanup");await Snap(win,"preview");await Click(win,"ReviewRemoval");await Snap(win,"confirm-delete");
            await Click(win,"CancelDialog");Assert((await win.vault.List(default)).Count==2,"cancel second confirmation preserves history");
            await Click(win,"PreviewCleanup");await Click(win,"ReviewRemoval");await Click(win,"Confirm");await Wait(win);
            Assert(win.versions.Count==1&&win.verification?.Health==ArchiveHealth.Healthy,"explicit cleanup and post-verification");
            await Click(win,"SettingsTab");await Click(win,"AutoSettings");await Click(win,"EnableSchedule");Control<ComboBox>(win,"Trigger").SelectedIndex=3;
            await Click(win,"SaveSchedule");await Click(win,"Confirm");await Wait(win);
            Assert(Settings.Read(prefs).Automatic is {When:Trigger.Connect,Login:false},"test-only connection schedule setting saved with login disabled");
            await Click(win,"AutoSettings");await Click(win,"EnableSchedule");await Click(win,"SaveSchedule");Assert(Settings.Read(prefs).Automatic==null,"turn schedule off");
        }
        if(test=="skills"){
            await Click(win,"SkillsTab");await Click(win,"FavoriteSkill");await Click(win,"OnlyFavorites");
            Assert(win.prefs.Favorites.Count==1,"favorite persists by folder");
            await Click(win,"EditPurpose");Control<TextBox>(win,"PurposeText").Text="我的设计检查";await Click(win,"SavePurpose");
            Assert(Settings.Read(prefs).SkillNotes.Values.Contains("我的设计检查"),"Chinese usage note saved without modifying skill");
            await Snap(win,"favorites");
            await Click(win,"ToggleSkill");await Click(win,"Confirm");Assert(win.skills.Single(win.Starred).Disabled,"disable only entry point");
            await Click(win,"ToggleSkill");await Click(win,"Confirm");Assert(!win.skills.Single(win.Starred).Disabled,"reenable without replacing content");
            await Click(win,"OnlyFavorites");
            var first=win.skills.Single(s=>s.Name=="demo-mv");string previous=File.ReadAllText(Path.Combine(first.Folder,"SKILL.md"));
            string pack=Path.Combine(mock,"shared");
            foreach(string skill in new[]{"new-one","demo-mv","new-two","system-qa"}){
                Put(Path.Combine(pack,skill,"SKILL.md"),"---\nname: "+skill+"\ndescription: Check files for the user\nrequires: image-tools\n---\nRevision 2");
                Put(Path.Combine(pack,skill,"scripts","test.ps1"),"throw 'Do not run me'");
            }
            var zip=Path.Combine(mock,"demo.zip");System.IO.Compression.ZipFile.CreateFromDirectory(pack,zip);
            win.LoadSkillSource(zip,true);await Wait(win);await Click(win,"SelectBatch");await Click(win,"AllInstall");await Snap(win,"picked");
            await Click(win,"PrepareBatch");
            Assert(win.batch.Count==4&&win.batch.Count(x=>x.Include)==2,"batch skips conflicts and managed names by default");
            int update=win.batch.FindIndex(x=>x.Item.Candidate.Name=="demo-mv");
            Assert(win.batch.Single(x=>x.Item.Candidate.Name=="system-qa").Blocked,"managed update blocked");
            await Click(win,"BatchDiff"+update);await Snap(win,"changes");await Click(win,"BackToPackage");
            await Click(win,"BatchUse"+update);await Snap(win,"batch");await Click(win,"ConfirmBatch");
            Assert(win.skills.Count(x=>x.Name.StartsWith("new-"))==2&&File.ReadAllText(Path.Combine(first.Folder,"SKILL.md")).Contains("Revision 2"),"two new skills and selected update installed");
            Assert(!File.Exists(Path.Combine(alt,"skills","system-qa","SKILL.md"))&&SkillHistory.Versions(first).Count==1,"managed files intact and old version preserved");
            win.selectedSkill=first.Folder;win.Render();await Click(win,"SkillVersions");await Snap(win,"versions");
            await Click(win,"ReviewRollback");await Snap(win,"rollback");await Click(win,"ConfirmReplace");
            Assert(File.ReadAllText(Path.Combine(first.Folder,"SKILL.md"))==previous&&File.Exists(Path.Combine(first.Folder,"references","demo.md")),"rollback restores original skill assets");
            Assert(SkillHistory.Versions(first).Count==1,"updated copy kept when rolling back");
            win.LoadSkillSource(Path.Combine(pack,"demo-mv"),false);await Wait(win);
            Assert(!Control<Button>(win,"ConfirmInstall").IsEnabled,"single collision remains opt-in");
            await Click(win,"ReviewReplacement");await Click(win,"ConfirmReplace");
            Assert(File.ReadAllText(Path.Combine(first.Folder,"SKILL.md")).Contains("Revision 2"),"individual update explicitly confirmed");
        }
        if(test=="reading"){
            File.AppendAllText(session,Row("你喜欢明亮简洁的设计。").Replace("\"user\"","\"assistant\""));
            await Click(win,"SettingsTab");await Click(win,"ShowUpdates");
            async Task CheckRepo(string id){
                const string url="https://github.com/eveing-stack/EVEING-CodexBackup";
                var link=Control<Button>(win,id);
                Assert(link.ToolTip?.ToString()==url&&link.IsEnabled&&link.IsVisible,id+" visible official URL");
                win.requestedBrowser=null;await Click(win,id);
                Assert(win.requestedBrowser is {UseShellExecute:true,FileName:url,Arguments:""},id+" opens only the pinned HTTPS repository");
            }
            await CheckRepo("UpdateRepo");
            Assert(Control<Button>(win,"CheckUpdates").IsEnabled==win.updater.Configured,"check button reflects actual source availability");
            if(win.updater.Configured)throw new Exception("Run UI tests without contacting an actual release server. Use an unconfigured fixture.");
            Assert(Control<TextBlock>(win,"UpdateState").Text.Contains("尚未配置"),"unconfigured update source never reports latest");
            await Click(win,"AutoUpdates");Assert(Settings.Read(prefs).CheckOnLaunch,"save optional automatic update preference");await Snap(win,"updates");
            await Click(win,"DoneUpdates");await Click(win,"AboutTab");await CheckRepo("AboutRepo");
            win.release=new(ReleaseState.Ahead,new(1,1,1),DateTimeOffset.Now,"## 历史版本\n- **保留备份**\n### English\n- Keep backups");
            await Click(win,"ShowUpdates");
            Assert(Control<TextBox>(win,"ReleaseNotes").Text=="•  保留备份","older release opens with local-language highlights");
            await Click(win,"ToggleNotes");Assert(Control<TextBox>(win,"ReleaseNotes").Text.Contains("历史版本"),"show full notes on request");
            await Click(win,"ToggleNotes");Assert(!Control<TextBox>(win,"ReleaseNotes").Text.Contains("历史版本"),"return to highlights");
            await Click(win,"DoneUpdates");win.release=null;
            await Click(win,"ChatsTab");await Snap(win,"chats");
            Assert(win.chats?.Rows.Single().Readable==true,"open actual local readable conversation");
            Control<TextBox>(win,"FindChat").Text="明亮";await Task.Delay(310);await Wait(win);
            Assert(Control<TextBlock>(win,"FoundChats").Text.Contains("1 条"),"body search results");
            await Click(win,"MarkChats");await Click(win,"SaveChats");await Click(win,"CancelDialog");
            await Click(win,"ChatDates");Control<TextBox>(win,"FromDay").Text="abc";await Click(win,"ApplyDates");Assert(win.Veil.IsVisible,"bad date stays open");
            await Click(win,"ResetDates");
            await Click(win,"MemoryTab");Assert(win.chats==null,"chat cache released on leaving");
            await Click(win,"MakePreview");await Click(win,"ReviewMemory");await Snap(win,"review");
            var item=win.preview!.Items().First(x=>x.Original.Category==8);
            await Click(win,"Review"+item.Id);await Snap(win,"item");
            await Click(win,"Trace"+item.Threads.First());
            Assert(win.page==8&&win.chatId==item.Threads.First(),"source points to exact chat");
            await Click(win,"MemoryTab");await Click(win,"ReviewMemory");await Click(win,"Review"+item.Id);
            Control<ComboBox>(win,"ItemScope").SelectedIndex=2;
            await Click(win,"ConfirmItem");Assert(win.Veil.IsVisible,"specific memory requires project name");
            Control<TextBox>(win,"ItemProject").Text="品牌项目";await Click(win,"Important");await Click(win,"ConfirmItem");
            Assert(win.draft.Choices[item.Id].Important&&win.draft.Choices[item.Id].Project=="品牌项目","editor stores restricted project and priority");
            await Click(win,"FindMemory");Control<TextBox>(win,"SearchMemory").Text="品牌项目";await Snap(win,"search");
            await Click(win,"EndReview");await Click(win,"CopyNote");await Click(win,"HandoffChoice1");
            Assert(!Control<TextBox>(win,"HandoffDraft").Text.Contains("品牌项目"),"brief does not globalize a project decision");
            Control<TextBox>(win,"HandoffDraft").Text="password=sample12345";await Click(win,"ConfirmCopy");
            Assert(win.Veil.IsVisible&&Control<TextBlock>(win,"PrivacyReview").Text.Contains("拦截"),"credentials blocked before clipboard write");
            await Click(win,"HandoffChoice0");await Snap(win,"handoff");await Click(win,"CancelDialog");
            await Click(win,"ExportMind");await Click(win,"ExportAll");Assert(Control<Button>(win,"ReviewedExport").IsVisible,"document export requires review");await Click(win,"CancelDialog");
            await Click(win,"HomeTab");await Click(win,"KeepDraft");await Click(win,"BackupNow");await Click(win,"IncludeDraft");if(win.Veil.IsVisible)await Click(win,"Confirm");
            var prior=win.versions.Single();
            await Click(win,"ChatsTab");Control<ComboBox>(win,"ChatSource").SelectedIndex=1;await Wait(win);
            Assert(win.chatVersion==prior.Id&&win.chats?.Rows.Single().Readable==true,"choose archived snapshot in chat center");await Snap(win,"chat-history");
            await Click(win,"SaveOneChat");await Click(win,"CancelDialog");
            await Click(win,"MemoryTab");await Click(win,"MemoryMode1");await Wait(win);
            await Click(win,"ReviewMemory");await Click(win,"Review"+item.Id);await Click(win,"IgnoreItem");
            Assert(win.versions.Count==2&&win.book?.Decisions[item.Id].Ignore==true,"ignore saved as additional encrypted version");
            await Click(win,"FindMemory");await Click(win,"ReviewTab2");await Click(win,"CompareNotes");await Snap(win,"diff");
            Assert(Kids(win.Veil).OfType<TextBox>().Any(x=>x.Text.Contains("已忽略")),"compare shows ignored change");
            await Click(win,"CloseSheet");
            await Click(win,"MemoryMode0");await Click(win,"MakePreview");
            Assert(win.preview!.Items().Single(x=>x.Id==item.Id).Hidden,"saved ignore survives a new local preview without copying archived sources");
            await Click(win,"SettingsTab");await Click(win,"Lang1");win.Width=860;win.Height=594;await Wait(win);
            await Click(win,"ChatsTab");
            Assert(Kids(win.Body).OfType<TextBlock>().Any(t=>t.Text.Contains("Other chats")),"translate generated fallback project labels only");
            await Snap(win,"small-chats");await Click(win,"MemoryTab");await Snap(win,"small-memory");
            await Click(win,"AboutTab");await Click(win,"ShowUpdates");await Snap(win,"small-updates");await Click(win,"DoneUpdates");
        }
        if(test=="regression"){
            var done=await win.Run((_,_)=>throw new OperationCanceledException());
            Assert(!done&&win.FootTitle.Text=="操作已取消"&&win.FootTitle.Foreground.ToString()==B("Amber").ToString(),"cancelled task uses caution tone instead of success");
            await Click(win,"MemoryTab");await Click(win,"MakePreview");await Click(win,"EditNote");
            Control<TextBox>(win,"Note").Text="TEST-DRAFT";
            await Click(win,"CancelDialog");await Click(win,"ResumeInput");
            Assert(Control<TextBox>(win,"Note").Text=="TEST-DRAFT","cancel warning can return to entered text");
            await Click(win,"SaveNote");Assert(win.draft.Pending&&win.preview!.Edits.Values.Contains("TEST-DRAFT"),"manual draft written");
            string file=win.Drafts.History().Single();
            Assert(!File.ReadAllText(file).Contains("TEST-DRAFT")&&!File.ReadAllText(prefs).Contains("TEST-DRAFT"),"local draft not stored as plaintext");
            await Click(win,"SettingsTab");await Click(win,"KeepDraft");await Click(win,"ToggleImages");
            Assert(win.preview?.Edits.Values.Contains("TEST-DRAFT")==true,"draft survives scope setting");
            win.Close();await Wait(win);await Click(win,"KeepDraft");await Wait(win);
            Assert(!win.IsVisible,"exit with saved draft");
            win=await New(prefs,profile,alt);
            Assert(win.draft.Pending,"restart restores pending draft");
            await Click(win,"MemoryTab");await Click(win,"MakePreview");
            Assert(win.preview?.Edits.Values.Contains("TEST-DRAFT")==true,"draft applied on reopen");
            string alternative=Path.Combine(mock,"another-home");Put(Path.Combine(alternative,"AGENTS.md"),"请先说结论。");
            win.SetSource(alternative);await Wait(win);
            Assert(!win.draft.Pending&&win.preview==null,"another source never inherits this draft");
            win.SetSource(alt);await Wait(win);Assert(win.draft.Pending,"return to source restores draft");
            win.prefs.Manual=paths;win.prefs.Selected=paths;win.prefs.SelectedFor=alt;win.Save();await win.Reload();
            await Click(win,"HomeTab");await Click(win,"BackupNow");await Click(win,"SkipDraft");if(win.Veil.IsVisible)await Click(win,"Confirm");
            Assert(win.draft.Pending&&win.Drafts.Read().Pending,"ordinary first backup keeps separate draft");
            Assert(win.SelectedCount==7&&Control<TextBlock>(win,"DataSummary").Text.Contains("工程 49 B")&&!Control<TextBlock>(win,"DataSummary").Text.Contains("不含工程"),"all seven projects counted in capacity");
            await Snap(win,"capacity");
            var a=win.versions.Single();
            File.AppendAllText(session,Row("第二次不同的要求。"));
            await Click(win,"BackupNow");await Click(win,"IncludeDraft");if(win.Veil.IsVisible)await Click(win,"Confirm");
            Assert(win.versions.Count==2&&!win.draft.Pending,"explicitly merge draft into ordinary backup");
            var b=win.versions.First();
            var restored=await new Restore(win.vault).Export(a,Take.Everything,mock,new Progress<Step>(),default);
            await win.LoadMemory(a);
            await Click(win,"RestoreTab");var chooser=Control<ComboBox>(win,"Versions");
            chooser.SelectedIndex=1;Assert(win.chosenVersion==a.Id,"selected actual previous row A");win.restoredFolder=restored;chooser.SelectedIndex=0;
            Assert(win.chosenVersion==b.Id&&win.restoredFolder==null&&win.needsExtraction,"changing version clears old extraction for import");
            await Click(win,"AccountHandoff");
            Assert(win.bookId==b.Id&&win.book!.Edits.Values.Contains("TEST-DRAFT"),"selected handoff B independent of previous A");
            await Click(win,"RestoreTab");Control<ComboBox>(win,"Versions").SelectedIndex=1;
            await Click(win,"AccountHandoff");
            Assert(win.bookId==a.Id&&!win.book!.Edits.Values.Contains("TEST-DRAFT"),"selected handoff A independent of newer B");
            await Click(win,"KeysTab");string key=Path.Combine(mock,"original.txt");win.SaveKeyTo(key);await win.CheckKeyAt(key);
            Assert(win.KeyWorks&&!win.ReadyToMove,"key alone does not imply readiness");
            await Snap(win,"key");
            await Click(win,"HomeTab");await Click(win,"VerifyHome");Assert(win.ReadyToMove,"verified key plus current full verification");
            await win.CheckKeyAt(key+".missing");Assert(!win.ReadyToMove&&!win.KeyWorks,"new failed attempt invalidates positive state");
            await Click(win,"MemoryTab");await Click(win,"MemoryMode0");await Click(win,"MakePreview");await Click(win,"EditNote");
            Control<TextBox>(win,"Note").Text="VAULT-ONLY";await Click(win,"SaveNote");
            var original=win.vault;win.AdoptNew(Path.Combine(mock,"different"));await Click(win,"KeepDraft");await Wait(win);
            Assert(!win.draft.Pending&&win.chosenVersion==null&&win.book==null&&win.testedFile==null,"switching archives drops stale in-memory state");
            win.SwitchVault(original,true);await Wait(win);Assert(win.draft.Edits.Values.Contains("VAULT-ONLY"),"switch back to original draft");
            win.allowExit=true;
        }
        win.Close();
    }
}
