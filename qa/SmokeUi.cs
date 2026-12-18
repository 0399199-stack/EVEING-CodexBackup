using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Text.Json;

namespace CodexVault;
public static class SmokeUi
{
    public static async void Start(App app,string[] args){
        app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        string folder=Path.GetFullPath(args[0]);Directory.CreateDirectory(folder);
        string log=Path.Combine(folder,"ui.log");File.WriteAllText(log,"");
        void Log(string s)=>File.AppendAllText(log,s+Environment.NewLine);
        app.DispatcherUnhandledException+=(_,e)=>{Log(e.Exception.ToString());e.Handled=true;app.Shutdown(2);};
        try{if(args.Length>1)await MainWindow.Exercise(folder,Log,args[1]);else await MainWindow.Test(folder,Log);Log("DONE");app.Shutdown(0);}
        catch(Exception e){Log(e.ToString());app.Shutdown(1);}
    }
}
public partial class MainWindow
{
    internal static async Task Test(string folder,Action<string> log)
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
        async Task<MainWindow> New(string file,string profile,string? codeHome,int width=1100,int height=760,string[]? drives=null){
            var w=new MainWindow(file,profile,codeHome,drives??[]){WindowStartupLocation=WindowStartupLocation.Manual,
              Left=-4200,Top=-4200,ShowActivated=false,ShowInTaskbar=false,Width=width,Height=height};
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
        async Task Snap(MainWindow w,string name){
            await Wait(w);
            var root=w.Root;
            int x=(int)Math.Ceiling(root.ActualWidth),y=(int)Math.Ceiling(root.ActualHeight);
            var bmp=new RenderTargetBitmap(x,y,96,96,PixelFormats.Pbgra32);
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
            var b=Control<ButtonBase>(w,id);if(!b.IsEnabled){
                log($"STATE {id} busy={w.job!=null} enabled={w.Pages.IsEnabled} modal={w.Veil.IsVisible} page={w.page} verifying={w.verifying} scan={w.folderScan!=null}");
                await Snap(w,"disabled-"+id);throw new Exception("Disabled "+id);
            }
            if(b is CheckBox check)check.IsChecked=check.IsChecked!=true;
            if(b is RadioButton radio)radio.IsChecked=true;
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));await Wait(w);
        }
        var win=await New(prefs,profile,alt);
        Assert(win.Veil.IsVisible&&win.guideTopic==0,"first launch tutorial");
        await Snap(win,"01-guide");await Click(win,"GuideTab1");await Snap(win,"02-account");
        Assert(win.guideTopic==1&&Kids(win.Dialog).OfType<TextBlock>().Any(t=>t.Text.Contains("换 Codex 账号")),"Codex account label");
        await Click(win,"GuideTab2");await Snap(win,"03-move");
        await Click(win,"AlwaysGuide");await Click(win,"SkipGuide");
        Assert(Settings.Read(prefs).Guide==true&&!win.Veil.IsVisible,"skip and remember always show");
        win.Close();
        win=await New(prefs,profile,alt);
        Assert(win.Veil.IsVisible,"tutorial appears on next launch");
        await Click(win,"NeverGuide");await Click(win,"GuideGo");
        Assert(Settings.Read(prefs).Guide==false&&win.page==0&&!win.vault.Initialized,"disabling startup guide and navigation creates no vault");
        await Snap(win,"04-first");
        await Click(win,"KeyShortcut");Assert(win.page==5&&!win.HasLibrary,"always-visible key shortcut before first backup");
        await Click(win,"NewBackup");
        Assert(win.sources.Home==alt&&win.inv.Sessions.Count==1&&win.inv.MemoryCount==0&&win.inv.CustomSkills==9,"custom source, no memory, own data");
        Assert(win.vault.Root==Path.Combine(profile,"Codex备份")&&win.existing.Length==0,"no E drive scenario");
        await Click(win,"PreviewData");await Snap(win,"05-source");await Click(win,"CloseSheet");
        await Click(win,"SettingsTab");await Snap(win,"06-zh");
        Assert(Control<CheckBox>(win,"AutoVerify").IsChecked==false,"automatic full verification defaults off in Settings");
        await Click(win,"Lang1");await Snap(win,"07-en");
        Assert(win.Title.Contains("Assistant")&&Settings.Read(prefs).English,"switch to English");
        await Click(win,"ToggleImages");Assert(!win.prefs.Images,"disable image scope");
        await Click(win,"Lang0");await Click(win,"ToggleImages");Assert(win.prefs.Images,"re-enable image scope");
        ((ScrollViewer)win.Body.Content).ScrollToEnd();await Snap(win,"08-tutorial-settings");
        await Click(win,"Tutorial1");Assert(win.guideTopic==1&&win.Veil.IsVisible,"reopen tutorial from Settings");
        await Click(win,"CloseSheet");await Click(win,"ProjectsTab");await Click(win,"SelectAllProjects");
        Assert(win.SelectedCount==paths.Length,"one-click all available");
        await Snap(win,"09-projects");
        var row=Kids(win.Body).OfType<CheckBox>().First(x=>x.Tag as string=="CheckedProject"&&x.IsEnabled);
        row.IsChecked=false;row.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,row));await Wait(win);
        Assert(win.SelectedCount==paths.Length-1&&Control<CheckBox>(win,"SelectAllProjects").IsChecked==null,"manual deselect and mixed selection");
        await Click(win,"SelectedOnly");Assert(Control<ListBox>(win,"ProjectList").Items.Count==paths.Length-1,"selected only filters rows");
        await Click(win,"SelectedOnly");await Click(win,"SelectAllProjects");
        Assert(win.projects.Count(p=>p.Estimated>0)==paths.Length,"per-project size on selected roots");
        Control<TextBox>(win,"ProjectSearch").Text="海报";await Wait(win);
        await Click(win,"ClearProjects");Assert(win.SelectedCount==paths.Length-1,"filtered clear");
        await Click(win,"SelectAllProjects");Assert(win.SelectedCount==paths.Length,"all matching");
        Control<TextBox>(win,"ProjectSearch").Clear();await Wait(win);
        await Click(win,"ConfirmProjects");Assert(win.page==0&&Settings.Read(prefs).Selected.Length==paths.Length,"persist confirmed projects");
        await Click(win,"SkillsTab");await Snap(win,"10-skills");
        Control<TextBox>(win,"SearchSkills").Text="MV";await Wait(win);await Click(win,"ViewSkill");await Snap(win,"11-skill-view");
        Assert(win.Veil.IsVisible&&win.selectedSkill!.EndsWith("demo-mv"),"read local SKILL.md without running scripts");
        await Click(win,"CloseSkillView");
        Put(Path.Combine(alt,"skills/demo-mv/.env"),"private-local-example");
        Put(Path.Combine(alt,"skills/demo-mv/.git/config"),"excluded");
        var single=Path.Combine(mock,"技能分享.zip");var multi=Path.Combine(mock,"技能合集.zip");
        await Click(win,"ExportSkills");await Snap(win,"34-export");
        Assert(win.share is {Files.Count:3,Scripts:1,Skipped.Count:2}&&win.share.Files.All(x=>x.StartsWith("demo-mv/")),"single skill preview lists payload, flags script and excludes private files");
        await Click(win,"ShareList1");Assert(Control<TextBox>(win,"ShareFiles").Text.Contains(".env"),"inspect excluded names before sharing");
        await Click(win,"ShareList0");await win.SaveSharedZip(single);await Wait(win);
        Assert(File.Exists(single)&&win.share==null&&win.FootTitle.Text.Contains("校验"),"save only current skill as verified ZIP without creating archive");
        await Snap(win,"35-saved");
        await Click(win,"ExportSkills");await Click(win,"ChooseSkills");
        await Click(win,"ShareClear");Assert(!Control<Button>(win,"ReviewShare").IsEnabled,"empty share disabled");
        await Click(win,"ShareAll");await Snap(win,"36-batch");
        await Click(win,"ReviewShare");
        Assert(win.share?.Files.Count==11&&win.share.Skipped.Count==2,"all nine personal skills in preview");
        Assert(win.share!.Review.Count==1&&!Control<Button>(win,"SaveSkillZip").IsEnabled,"ambiguous example requires explicit review before export");
        await Click(win,"AllowShare");Assert(Control<Button>(win,"SaveSkillZip").IsEnabled,"review check enables export");
        await win.SaveSharedZip(multi);await Wait(win);Assert(File.Exists(multi),"multi-skill ZIP saved");
        await Click(win,"ExportSkills");await Click(win,"CancelDialog");Assert(win.share==null,"cancel export closes preview and removes private staging");
        await Click(win,"Scope2");Assert(win.selectedSkill!=null&&!Control<Button>(win,"ExportSkills").IsEnabled,"managed skills are visible but cannot be shared");
        await Click(win,"Scope0");await Click(win,"AddSkill");await Click(win,"InstallTab2");await Snap(win,"12-github");await Click(win,"CancelDialog");
        string skill=Path.Combine(mock,"new-skill");Put(Path.Combine(skill,"SKILL.md"),"---\nname: design-check\ndescription: 交付前逐项核对尺寸、文字和素材清单。\n---");
        Put(Path.Combine(skill,"scripts/sample.py"),"raise RuntimeError('never run')");
        win.origin="design-check.zip";win.PrepareSkills((_,_,_)=>Task.FromResult(new List<Skill>{Skill.Inspect(skill,SkillScope.Personal)}));
        await Wait(win);await Snap(win,"13-install");
        await Click(win,"ConfirmInstall");
        Assert(File.Exists(Path.Combine(alt,"skills/design-check/SKILL.md"))&&win.skills.Any(x=>x.Name=="design-check"),"confirmed install and auto refresh in isolated custom home");
        await Click(win,"MemoryTab");await Click(win,"MakePreview");await Snap(win,"14-memory");
        Assert(win.preview!=null&&!win.vault.Initialized&&win.preview.Pages[MemoryBook.Sections[0]].Contains("效果图"),"local memory preview independent of archive");
        await Click(win,"CopyNote");
        Assert(Control<TextBox>(win,"HandoffDraft").Text==win.preview!.Pages[MemoryBook.Sections[0]],"preview of complete handoff text");
        await Click(win,"CancelDialog");await Click(win,"EditNote");
        Control<TextBox>(win,"Note").Text="先看首页，再决定其他页面。";await Click(win,"SaveNote");
        Assert(win.preview!.Pages[MemoryBook.Sections[0]].Contains("先看首页"),"manual preview change");
        await Click(win,"UpdateMind");if(win.Veil.IsVisible)await Click(win,"Confirm");
        Assert(win.versions.Count==1&&win.book!=null&&win.book.Pages[MemoryBook.Sections[0]].Contains("先看首页"),"manual edit saved in encrypted history");
        await Click(win,"HomeTab");await Click(win,"BackupNow");
        Assert(win.Latest?.Count("extra-")==paths.Length&&win.vault.Unlocked,"UI backup of selected projects with memory");
        await Click(win,"KeyShortcut");Assert(win.page==5&&Control<Button>(win,"SaveKey").IsEnabled,"key shortcut opens save action after backup");
        win.SaveKeyTo(Path.Combine(mock,"test-key.txt"));await Wait(win);
        var saved=Settings.Read(prefs);
        Assert(saved.CurrentKeyFolder==mock&&Control<Button>(win,"OpenKeyFolder").IsEnabled&&!File.ReadAllText(prefs).Contains("test-key.txt"),"settings remember only folder for current key");
        win.SaveKeyTo(Path.Combine(mock,"test-key.txt"));Assert(win.FootTitle.Text.Contains("失败"),"existing key cannot be overwritten");
        win.SaveKeyTo(Path.Combine(mock,"test-key-copy.txt"));
        Assert(File.ReadAllBytes(Path.Combine(mock,"test-key.txt")).SequenceEqual(File.ReadAllBytes(Path.Combine(mock,"test-key-copy.txt"))),"additional key copy preserves original access");
        await Click(win,"HomeTab");await Click(win,"KeyShortcut");
        Assert(win.page==5&&Control<TextBlock>(win,"KeyState").Text.Contains("另存过"),"key management shortcut stays visible after key saved");
        await Click(win,"HomeTab");
        win.Foot.Visibility=Visibility.Collapsed;await Snap(win,"15-overview");
        Assert(win.verification?.Last==null&&Control<TextBlock>(win,"HealthState").Text=="尚未完整校验","default backup completes basic check only");
        await Click(win,"RestoreTab");await Snap(win,"16-restore");
        await Click(win,"CheckRepo");Assert(win.FootTitle.Text.Contains("通过"),"verify archive action");
        Assert(win.verification is {Health:ArchiveHealth.Healthy,Last.Automatic:false,Last.Versions:2},"manual full verification updates all versions");
        await Click(win,"HomeTab");await Snap(win,"44-healthy");
        Assert(Control<TextBlock>(win,"HealthState").Text=="正常"&&Control<TextBlock>(win,"LastVerification").Text.Contains("通过"),"overview reflects time and success");
        await Click(win,"ViewReport");await Snap(win,"45-passed-report");
        Assert(Control<TextBlock>(win,"CheckErrors").Text=="0"&&Control<TextBlock>(win,"CheckPacks").Text==win.verification!.Last!.Packs.ToString(),"report displays engine counts");
        await Click(win,"CloseReport");
        await Click(win,"SettingsTab");await Click(win,"AutoVerify");await Snap(win,"46-auto-on");
        Assert(Settings.Read(prefs).VerifyAfterBackup,"UI enables and saves automatic verification");
        await Click(win,"RestoreTab");
        await Click(win,"ApplyFresh");Assert(win.FootTitle.Text.Contains("已有"),"block overwrite of active profile");
        await Click(win,"KeysTab");await Snap(win,"17-key");
        await Click(win,"AboutTab");await Snap(win,"18-about");
        Assert(Control<TextBlock>(win,"Credit").Text=="© 2026 EVEING"&&Control<TextBlock>(win,"Address").Text=="0399199@gmail.com","about attribution");
        var where=win.vault.Root;
        win.Close();
        win=await New(prefs,profile,alt,860,594);
        Assert(!win.Veil.IsVisible&&win.IsOpen&&win.versions.Count==2&&win.SelectedCount==paths.Length,"restart remembers changed destination, projects and no guide");
        await Snap(win,"19-small");
        Assert(Control<TextBlock>(win,"HealthState").Text=="正常"&&win.prefs.VerifyAfterBackup,"healthy report and toggle survive restart");
        await Click(win,"SettingsTab");await Click(win,"Lang1");
        await Click(win,"ProjectsTab");await Snap(win,"20-en-projects");
        await Click(win,"SkillsTab");await Snap(win,"21-en-skills");
        await Click(win,"ExportSkills");await Snap(win,"37-en-share");await Click(win,"CancelDialog");
        await Click(win,"KeysTab");await Snap(win,"38-en-keys");
        Assert(win.prefs.CurrentKeyFolder==mock&&win.vault.HasExport,"key folder persists through app restart and language change");
        await Click(win,"MemoryTab");await Click(win,"MemoryMode1");await Snap(win,"22-en-memory");
        await Click(win,"SettingsTab");await Click(win,"Tutorial1");await Snap(win,"23-en-guide");await Click(win,"CloseSheet");
        await Click(win,"RestoreTab");await Snap(win,"24-en-restore");
        await Click(win,"HomeTab");await Snap(win,"25-en-small");
        await Click(win,"ViewReport");await Snap(win,"47-en-report");await Click(win,"CloseReport");
        var observedFile=Directory.GetFiles(Path.Combine(win.vault.Repo,"data"),"*",SearchOption.AllDirectories).First();
        if(!Format.Within(observedFile,where)||!Format.Within(where,mock))throw new IOException("synthetic archive only");
        File.SetLastWriteTimeUtc(observedFile,File.GetLastWriteTimeUtc(observedFile).AddSeconds(4));
        await win.RefreshVerificationScope();await Wait(win);
        Assert(Control<TextBlock>(win,"HealthState").Text=="Not fully verified","returning to an externally changed archive invalidates old green status");
        File.AppendAllText(session,Row("新版本覆盖校验范围测试。"));
        await Click(win,"BackupNow");
        Assert(win.verification is {Health:ArchiveHealth.Healthy,Last.Automatic:true,Last.Versions:3}&&win.verification.Entries.Count==2&&win.FootTitle.Text.Contains("passed"),"new full backup automatically verified including memory version");
        await Click(win,"ViewReport");
        Control<ComboBox>(win,"ReportHistory").SelectedIndex=1;await Wait(win);
        Assert(Control<TextBlock>(win,"CheckRange").Text.StartsWith("2 versions"),"earlier scope independently selectable");
        await Click(win,"CloseReport");
        var running=win.VerifyArchive(false);
        win.FootClick(win.FootAction,new RoutedEventArgs());await running;await Wait(win);
        Assert(win.verification?.Last?.Outcome==CheckOutcome.Cancelled&&Control<TextBlock>(win,"HealthState").Text=="Not fully verified"&&win.versions.Count==3,"manual cancel replaces healthy without losing backup");
        await Click(win,"ViewReport");await Snap(win,"48-en-cancel");await Click(win,"CloseReport");
        await Click(win,"SettingsTab");await Click(win,"AutoVerify");await Click(win,"Lang0");
        await Click(win,"HomeTab");await Click(win,"VerifyHome");
        Assert(win.verification?.Health==ArchiveHealth.Healthy,"manual action on overview verifies all data");
        File.AppendAllText(session,Row("下一次只进行基础检查。"));
        await Click(win,"BackupNow");
        Assert(win.versions.Count==4&&win.verification!.Entries.Count==4&&win.verification.Health==ArchiveHealth.Unchecked&&Control<TextBlock>(win,"LastVerification").Text.Contains("有变化"),"new backup with option off does not reuse earlier healthy result");
        win.Foot.Visibility=Visibility.Collapsed;await Snap(win,"49-new-scope");
        win.Width=1100;win.Height=760;await Wait(win);
        await Click(win,"SettingsTab");await Click(win,"AutoVerify");await Click(win,"HomeTab");
        File.AppendAllText(session,Row("自动校验取消后保留这一份。"));
        win.RequestBackup(false);
        for(int n=0;n<600&&!win.verifying&&win.Busy;n++)await Task.Delay(75);
        Assert(win.verifying&&win.job!=null,"auto verification starts only after writing the new version");
        win.FootClick(win.FootAction,new RoutedEventArgs());await Wait(win);
        Assert(win.verification?.Last is {Automatic:true,Outcome:CheckOutcome.Cancelled}&&win.versions.Count==5&&win.FootTitle.Text.Contains("备份已保存"),"cancel automatic read leaves completed backup and clearly identifies unfinished verification");
        await Click(win,"ViewReport");await Snap(win,"52-auto-cancel");await Click(win,"CloseReport");
        win.Close();
        var blank=Path.Combine(mock,"other user");
        string newSettings=Path.Combine(blank,"prefs.json");
        new Settings{Guide=false}.Save(newSettings);
        var friend=await New(newSettings,blank,null);
        await Snap(friend,"26-no-data");
        Assert(!friend.inv.HasData&&friend.versions.Count==0&&friend.page==0&&!friend.prefs.English,"blank profile doesn't load previous owner's data");
        await Click(friend,"WelcomeTab1");await Snap(friend,"27-open");
        await Click(friend,"KeyShortcut");Assert(friend.page==5,"restore welcome tab links to key page");friend.Close();
        var familiar=Path.Combine(profile,"Codex恢复钥匙");Directory.CreateDirectory(familiar);
        friend=await New(newSettings,blank,null,drives:[profile]);await Snap(friend,"39-existing");
        Assert(friend.existing.SequenceEqual([where])&&!friend.HasLibrary,"old archive detected without automatically opening it");
        await Click(friend,"FoundBackup");await Click(friend,"KeyShortcut");await Snap(friend,"40-legacy-key");
        Assert(friend.page==5&&friend.IsOpen&&friend.prefs.CurrentKeyFolder==null&&Control<Button>(friend,"OpenKeyFolder").IsEnabled,"legacy key directory is labelled unverified without reading the key");
        friend.Close();
        if(!Format.Within(where,mock))throw new Exception("fixture path");
        Directory.Move(Path.Combine(where,"设备解锁"),Path.Combine(mock,"old-device"));
        new Settings{Guide=false}.Save(newSettings);
        friend=await New(newSettings,blank,null,drives:[profile]);await Click(friend,"KeyShortcut");await Snap(friend,"41-found-key");
        Assert(Control<Button>(friend,"OpenKeyFolder").IsEnabled&&!friend.HasLibrary,"key folder accessible before opening old archive");
        await Click(friend,"OpenKeyArchive");await Snap(friend,"28-locked");
        Assert(!friend.IsOpen&&friend.page==5&&friend.HasLibrary,"unknown Windows identity needs independent recovery key");
        await friend.vault.Unlock(Path.Combine(mock,"test-key.txt"),default);await friend.Reload();await Click(friend,"MemoryTab");
        await Snap(friend,"29-new-user-memory");
        Assert(friend.book!=null&&friend.Reading!=null&&!friend.inv.HasData,"read memory with no local data after unlock");
        await Click(friend,"HomeTab");
        Assert(friend.verification?.Last==null,"another local profile does not inherit owner's report");
        var damaged=Directory.GetFiles(Path.Combine(friend.vault.Repo,"data"),"*",SearchOption.AllDirectories).MaxBy(x=>new FileInfo(x).Length)!;
        if(!Format.Within(damaged,where)||!Format.Within(where,mock))throw new IOException("isolated UI fixture only");
        using(var file=new FileStream(damaged,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
            long pos=file.Length/2;file.Position=pos;int old=file.ReadByte();file.Position=pos;file.WriteByte((byte)(old^0x35));
        }
        await Click(friend,"VerifyHome");await Snap(friend,"50-issues");
        Assert(Control<TextBlock>(friend,"HealthState").Text=="异常"&&friend.verification?.Last?.BrokenPacks==1,"damage reported by engine maps to abnormal in overview");
        Assert(Control<TextBlock>(friend,"MainState").Text.Contains("需要检查"),"abnormal overview directs user to report");
        await Click(friend,"IssueReport");await Snap(friend,"51-damage-report");
        Assert(Control<TextBlock>(friend,"CheckDamage").Text.Contains("1 个异常数据包"),"report shows one affected pack without raw pack identifier");
        await Click(friend,"CloseReport");
        friend.Close();
        var local=Sources.Resolve(blank,null);
        Put(Path.Combine(local.Home,"sessions","my-thread.jsonl"),Row("我喜欢使用简体中文进行沟通"));
        string otherSettings=Path.Combine(blank,"my-prefs.json");
        var disconnected=new Settings{Guide=false,Destination=Path.Combine(mock,"missing","unplugged"),Identity="vault:old"};disconnected.Save(otherSettings);
        friend=await New(otherSettings,blank,null,1350,882);
        Assert(!friend.ready&&friend.inv.Sessions.Count==1&&friend.inv.CustomSkills==0,"disconnected archive doesn't hide another user's local source");
        await Snap(friend,"30-disconnected");
        await Click(friend,"KeyShortcut");Assert(Control<TextBlock>(friend,"KeyState").Text.Contains("重新连接"),"offline key shortcut explains disconnected location");
        await Click(friend,"MemoryTab");await Click(friend,"MakePreview");
        Assert(friend.Reading!=null&&friend.Reading.Pages[MemoryBook.Sections[0]].Contains("简体中文")&&!friend.Reading.Pages[MemoryBook.Sections[0]].Contains("先看首页"),"new user generates own memory when original disk is absent");
        friend.Close();
        string varied=Path.Combine(blank,"new-settings.json");
        new Settings{Guide=false}.Save(varied);
        friend=await New(varied,blank,alt);
        Assert(friend.MultipleHomes&&friend.inv.Sessions.Count==1&&friend.inv.CustomSkills==10,"automatic custom source priority without combining local profile");
        await Click(friend,"ReviewSources");await Snap(friend,"31-choose-source");
        friend.SetSource(local.Home);await Wait(friend);
        Assert(friend.sources.Home==local.Home&&friend.inv.CustomSkills==0&&friend.inv.Sessions.Count==1,"manual switch selects only Windows user's folder");
        friend.Close();
        friend=await New(varied,blank,alt);
        Assert(friend.sources.Home==local.Home,"manual source retained across restart");
        await Click(friend,"ChangeSource");await Click(friend,"AutoDetect");
        Assert(friend.sources.Home==alt&&friend.prefs.Home==null,"restore automatic source detection");
        friend.Close();
        var bulkDir=Path.Combine(mock,"bulk");
        var bulkSettings=Path.Combine(bulkDir,"prefs.json");
        var all=Enumerable.Range(0,136).Select(n=>Path.Combine(bulkDir,$"项目{n:000}")).ToArray();
        foreach(var path in all.Take(132))Put(Path.Combine(path,"data.txt"),"file");
        new Settings{Guide=false,Manual=all}.Save(bulkSettings);
        friend=await New(bulkSettings,blank,null);
        await Click(friend,"ProjectsTab");await Click(friend,"SelectAllProjects");
        Assert(friend.projects.Count==136&&friend.SelectedCount==132,"UI select 132 of 136, includes offscreen rows");
        await Snap(friend,"32-bulk");
        await Click(friend,"ShowUnavailable");
        Assert(Control<ListBox>(friend,"ProjectList").Items.Count==4&&friend.SelectedCount==132,"direct jump to skipped rows preserves selection");
        await Snap(friend,"33-unavailable");await Click(friend,"ShowUnavailable");
        Assert(Control<ListBox>(friend,"ProjectList").Items.Count==136,"return from skipped projects");
        
        Control<TextBox>(friend,"ProjectSearch").Text="项目01";await Wait(friend);await Click(friend,"ClearProjects");
        Assert(friend.SelectedCount==122,"UI filtered clear leaves 122 hidden projects");
        await Click(friend,"SelectAllProjects");await Click(friend,"ConfirmProjects");
        Assert(Settings.Read(bulkSettings).Selected.Length==132,"UI persists 132 available items only");
        friend.Close();
        string recipient=Path.Combine(mock,"friend-install"),recipientPrefs=Path.Combine(recipient,"prefs.json");
        new Settings{Guide=false}.Save(recipientPrefs);
        friend=await New(recipientPrefs,recipient,null);
        await Click(friend,"SkillsTab");Assert(!Control<Button>(friend,"ExportSkills").IsEnabled,"no skills disables export");
        await Click(friend,"AddSkill");await Click(friend,"InstallTab1");friend.LoadSkillSource(single,true);await Wait(friend);
        await Snap(friend,"42-friend-install");
        Assert(friend.install?.Files.Count==3&&friend.install.Scripts&&friend.skills.Count==0,"fresh friend sees reviewed ZIP and scripts before installation");
        await Click(friend,"ConfirmInstall");await Snap(friend,"43-installed");
        Assert(friend.skills.Count==1&&friend.skills[0].Id=="demo-mv"&&File.Exists(Path.Combine(friend.skills[0].Folder,"references/demo.md"))&&!Path.Exists(Path.Combine(friend.skills[0].Folder,".env")),"friend installs exported single ZIP with references but no excluded data");
        await Click(friend,"AddSkill");await Click(friend,"InstallTab1");friend.LoadSkillSource(multi,true);await Wait(friend);
        var options=Control<ComboBox>(friend,"SkillCandidates");
        Assert(options.Items.Count==9,"friend sees all skills from batch export");
        options.SelectedItem=friend.candidates.Single(x=>x.Name=="demo-review");await Click(friend,"ReviewSkill");await Click(friend,"ConfirmInstall");
        Assert(friend.skills.Count==2&&friend.skills.Any(x=>x.Name=="demo-review")&&!friend.HasLibrary,"choose one skill from a batch without importing any backup");
        friend.Close();
    }
}
