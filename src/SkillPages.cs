using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using Microsoft.Win32;
namespace CodexVault;

public partial class MainWindow
{
    int skillTab;
    string? selectedSkill;
    string skillQuery="";
    WorkFolder? package;
    int installSource;
    string origin="";
    string? installProject;
    SkillInstall? install;
    List<Skill> candidates=[];
    void SkillsPage(){
        var export=Btn(T("导出技能","Export skills"),()=>{
            var current=skills.FirstOrDefault(s=>s.Folder==selectedSkill);
            if(current!=null)BeginShare([current]);
        },"Btn","Backup","ExportSkills");
        Header(Line(Link(T("重新扫描","Rescan"),async()=>await Reload(),"SkillScan","Refresh").Margin(r:9),export.Margin(r:10),
            Main(T("安装技能","Install skill"),()=>{installProject=null;InstallPage(0);},"AddSkill","Plus")));
        var tabs=Tabs([T("我的技能 ","My skills ")+skills.Count(s=>s.Scope==SkillScope.Personal),T("项目技能","Project skills"),T("内置与托管","Built-in & managed")],
            skillTab,i=>{skillTab=i;skillQuery="";selectedSkill=null;Render();},"Scope");
        var list=Stack();
        var detail=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var search=SearchBox(skillQuery,T("搜索技能","Search skills"),text=>{skillQuery=text;ShowList();},"SearchSkills");
        var left=Fill(Stack(SearchField(search).Margin(b:7),Check(T("只看收藏","Favorites only"),favoritesOnly,x=>{favoritesOnly=x;ShowList();},"OnlyFavorites").Margin(l:5,b:8)),Scroll(list));
        var split=Pair(left,detail.Margin(l:compact?13:20),compact?207:Math.Clamp(Root.ActualWidth*.235,235,325));
        Body.Content=Fill(tabs.Margin(b:17),split);
        void ShowList(){
            list.Children.Clear();
            var entries=skills.Where(s=>(int)s.Scope==skillTab&&(!favoritesOnly||Starred(s))&&
                (s.Id.Contains(skillQuery,StringComparison.OrdinalIgnoreCase)||s.Title.Contains(skillQuery,StringComparison.OrdinalIgnoreCase)||
                 s.Description.Contains(skillQuery,StringComparison.OrdinalIgnoreCase)||s.Name.Contains(skillQuery,StringComparison.OrdinalIgnoreCase)||SkillHistory.Purpose(s,prefs).Contains(skillQuery,StringComparison.OrdinalIgnoreCase))).OrderByDescending(Starred).ToList();
            var current=entries.FirstOrDefault(s=>s.Folder==selectedSkill)??entries.FirstOrDefault();
            selectedSkill=current?.Folder;
            export.IsEnabled=current is {Valid:true,Disabled:false,Scope:not SkillScope.Managed};
            ToolTipService.SetShowOnDisabled(export,true);
            export.ToolTip=export.IsEnabled?T("导出当前技能，或再选择多个技能打包。","Export the selected skill or add more to the ZIP."):
                T("仅可导出有完整说明的个人或项目技能。","Select a valid personal or project skill.");
            if(current==null){
                list.Children.Add(Hint(T("没有匹配的技能。","No skills found.")).Margin(9,14));
                detail.Content=Scroll(Stack(Art(3,130,130).Center().Margin(t:35),Section(T("查看或安装技能","View or install skills")).Center().Margin(t:13),
                    Hint(skillTab==1?T("从已识别工程的 .agents/skills 中读取，也可以添加工程。","Project skills are read from .agents/skills. Add the folder to Projects if it is missing."):
                        T("可选择本地目录、ZIP、公开 GitHub 仓库或自己的备份。","Use a local folder, ZIP, public GitHub repository or your backup.")).Margin(22,10,18,14),
                    skillTab==1?Btn(T("选择工程","Select projects"),()=>Navigate(3)).Center():Link(T("安装技能","Install skill"),()=>InstallPage(0)).Center()));return;
            }
            foreach(var s in entries){
                var item=Link(s.Title,()=>{selectedSkill=s.Folder;ShowList();},"SkillItem");
                item.Padding=new Thickness(10,9,9,9);item.Background=B(s==current?"Pick":"#00000000");
                item.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var glyph=s.Id.Contains("design")?"Rules":s.Id.Contains("poster")?"Image":s.Id.Contains("mv")?"Backup":"Skill";
                var name=Txt((Starred(s)?"★  ":"")+s.Title+(s.Disabled?T(" · 停用"," · Off"):""),15,s==current?"Blue":"Ink");
                string info=s.Id==s.Title?(s.Scope==SkillScope.Project?Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(s.Folder)))!):s.Description):s.Id;
                item.Content=Before(Badge(glyph,s==current?"Pick":"HintBlue","Blue",31).Margin(r:10),
                    Stack(name,Txt(info,12.5,"Mute").Margin(t:3)));
                item.ToolTip=s.Name+"\n"+s.Folder;list.Children.Add(item.Margin(b:2,r:4));
            }
            detail.Content=SkillDetail(current);
        }
        ShowList();
    }
    FrameworkElement SkillDetail(Skill s){
        var headline=Stack(Txt(s.Title,19,"Ink",true,true),Txt(s.Disabled?T("已停用","Disabled"):s.Valid?T("已在本机找到","Found locally"):T("已找到，需检查说明","Check SKILL.md"),14,s.Valid?"Green":"Amber").Margin(t:5),
            Txt(s.Id,13,"Mute").Margin(t:5));
        var name=s.Id.EndsWith("-mv",StringComparison.OrdinalIgnoreCase)?Pair(headline,Art(3,94,88)):Pair(headline,Badge("Skill","HintBlue","Blue",48));
        string scope=s.Scope switch{SkillScope.Managed=>T("托管 · 只读","Managed · read-only"),SkillScope.Project=>T("指定项目","Project"),_=>T("当前用户","Current user")};
        string description=s.Description;
        if(description.Length>230)description=description[..(char.IsHighSurrogate(description[228])?228:229)]+"…";
        var content=Stack(name,SkillTools(s),Hint(description).Margin(t:10,b:11),Rule(),Pair(Hint(T("适用范围","Scope")),Txt(scope,14)).Margin(t:12,b:10),
            Hint(T("所在目录","Folder")),Txt(s.Folder,13,"Ink",false,true).Margin(t:3,b:14),Rule(),Txt(T("技能文件","Skill files"),15,"Ink").Margin(t:15,b:5));
        var show=Btn(T("查看说明","Read guide"),()=>ViewFiles(s),"Btn",null,"ViewSkill");
        var open=Btn(T("打开文件夹","Open folder"),()=>OpenFolder(s.Folder),"Btn",null,"OpenSkillFolder");
        foreach(string namePart in new[]{s.Disabled?Skill.Paused:"SKILL.md","scripts","references","assets","agents"}){
            var file=Path.Combine(s.Folder,namePart);if(!Path.Exists(file))continue;
            var line=Link(namePart,()=>ViewFiles(s,namePart),"SkillEntry");
            line.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            line.Content=Pair(Line(Glyph(namePart=="SKILL.md"?"Book":"Folder",16).Margin(r:10),Txt(namePart,14)),Glyph("Next",12,"Mute"));
            content.Children.Add(line);
        }
        return Box(Fill(new Border(),Scroll(content),Line(show.Margin(r:9),open).Margin(t:14)),"Soft",compact?13:20,13,"Rule");
    }
    void ViewFiles(Skill s,string selected="SKILL.md",Action? back=null){
        try{
            var files=Skill.FilesOf(s.Folder,false);
            if(files.Count==0)throw new IOException("未找到 SKILL.md。请选择技能文件夹。");
            if(s.Disabled&&selected=="SKILL.md")selected=Skill.Paused;
            int index=Math.Max(0,files.FindIndex(f=>f.StartsWith(selected,StringComparison.OrdinalIgnoreCase)));
            var combo=Choices(files,index,"SkillFiles",T("技能文件","Skill file"));
            var text=Reader("");text.Height=compact?214:310;text.FontSize=14;
            void Read(){
                if(combo.SelectedItem is not string file)return;
                try{
                    var path=Path.Combine(s.Folder,file);
                    Format.NoLinks(Path.GetDirectoryName(path)!);
                    if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)||new FileInfo(path).Length>1024*1024||
                        file!=Skill.Paused&&!System.Text.RegularExpressions.Regex.IsMatch(path,@"(?i)\.(md|txt|json|toml|yaml|yml|ini|py|rb|ps1|js|ts|mjs|sh|csv|xml|css|html|bat|cmd)$")){
                        text.Text=T("此文件仅列出名称，未运行或打开。","This file is listed only. No execution or external viewer.");return;}
                    text.Text=File.ReadAllText(path);text.ScrollToHome();
                }catch(Exception ex){text.Text=Friendly(ex);}
            }
            combo.SelectionChanged+=(_,_)=>Read();Read();
            Sheet(T("查看技能文件","Skill files"),"Skill",Stack(combo,Hint(T("只读文本预览，不会执行脚本。","Read-only preview. No scripts run.")).Margin(t:9,b:6),text),
                End(Main(back==null?T("关闭","Close"):T("返回确认","Back to review"),back??CloseSheet,"CloseSkillView")),740,back==null?null:DisposePackage);
        }catch(Exception e){CloseSheet();Notice(T("无法预览文件","Cannot preview file"),Friendly(e),true);}
    }
    void DisposePackage(){
        package?.Dispose();package=null;install=null;candidates=[];batch=[];
    }
    void InstallPage(int index){
        installSource=index;installProject=null;
        var body=Stack(Tabs([T("本地文件夹","Folder"),T("ZIP 压缩包","ZIP file"),"GitHub",T("从备份恢复","From backup")],index,InstallPage,"InstallTab").Margin(b:18));
        Button go;
        if(index is 0 or 1){
            body.Children.Add(Hint(index==0?T("选择包含 SKILL.md 的文件夹。请先核对来源，安装前可逐个查看文件。","Choose a folder containing SKILL.md. Only install a skill you trust."):
                T("选择 ZIP 文件。助手会在独立临时目录中检查文件，不会执行脚本。","Select a ZIP file. Contents are inspected in an isolated temporary folder.")));
            go=Main(index==0?T("选择文件夹","Select folder"):T("选择 ZIP","Select ZIP"),()=>{
                string? path;
                if(index==0)path=Folder(T("选择技能文件夹","Select a skill folder"));
                else{var d=new OpenFileDialog{Filter="ZIP (*.zip)|*.zip",CheckFileExists=true};path=d.ShowDialog(this)==true?d.FileName:null;}
                if(path==null)return;
                LoadSkillSource(path,index==1);
            },"PickSkillSource","Folder");
        }else if(index==2){
            var url=new TextBox{Height=40}.Named("GitHubAddress");var branch=new TextBox{Text="main",Height=40}.Named("GitHubRef");
            var sub=new TextBox{Height=40}.Named("GitHubFolder");
            body.Children.Add(Stack(Hint(T("公开仓库或技能目录网址","Public GitHub repository or folder URL")),url.Margin(t:5,b:9),
                Pair(Stack(Hint(T("版本 / 分支","Revision")),branch.Margin(t:4,r:11)),Stack(Hint(T("仓库内的子目录（可选）","Subfolder (optional)")),sub.Margin(t:4)),170),
                Hint(T("仅点「下载并检查」后联网访问 GitHub。目录链接中的版本和路径优先生效，不读取本机登录信息。","Only Download & inspect connects to GitHub. A folder URL takes precedence over these fields. No account credentials are sent.")).Margin(t:12)));
            go=Main(T("下载并检查","Download & inspect"),()=>{
                string address=url.Text.Trim(),reference=branch.Text.Trim(),path=sub.Text.Trim();
                try{var req=Skill.Github(address,reference,path);origin="GitHub · "+req.Download.AbsolutePath.Trim('/')+"  "+req.Sub;}
                catch(Exception e){MessageBox.Show(this,Friendly(e),T("检查地址","Check address"));return;}
                CloseSheet();
                PrepareSkills(async(work,_,ct)=>Skill.InPackage(await Skill.Download(address,reference,path,work,ct)));
            },"DownloadSkill");
        }else{
            var saved=versions.Where(x=>!x.Tags.Contains(Backup.MindTag)).ToList();
            var combo=Choices(saved,saved.Count>0?0:-1,"SkillSnapshot",T("选择备份版本","Choose a version"));
            body.Children.Add(Hint(saved.Count>0?T("选择完整备份的时间，只提取技能文件。","Select a full backup. Only skill folders will be extracted."):
                T("请先打开并解锁含有技能的完整备份。","Open and unlock a full backup that includes skills.")));
            if(saved.Count>0)body.Children.Add(combo.Margin(t:12));
            go=Main(saved.Count>0?T("查看备份中的技能","List saved skills"):T("打开备份库","Open backup"),()=>{
                CloseSheet();
                if(combo.SelectedItem is not Snapshot snap){if(HasLibrary&&!IsOpen)Navigate(5);else ChooseExisting();return;}
                origin=snap.Label;
                PrepareSkills((work,r,ct)=>{CheckTarget(true);return Skill.FromBackup(vault,snap,work,r,ct);});
            },"ReadSkillsFromBackup");
        }
        Sheet(T("安装技能","Install skill"),"Skill",body,End(Cancel(),go),710);
    }
    void LoadSkillSource(string path,bool zip){
        origin=path;CloseSheet();
        PrepareSkills((work,_,ct)=>{
            if(!zip)return Task.FromResult(new List<Skill>{Skill.Inspect(path,SkillScope.Personal)});
            string expanded=Path.Combine(work,"zip");
            Skill.ExtractZip(path,expanded,ct);return Task.FromResult(Skill.InPackage(expanded));
        });
    }
    async void PrepareSkills(Func<string,IProgress<Step>,CancellationToken,Task<List<Skill>>> load){
        DisposePackage();
        bool ok=await Run(async(r,ct)=>{
            package=new WorkFolder();
            candidates=await load(package.Root,r,ct);
            if(candidates.Count==0)throw new IOException(T("未找到可安装的技能。请检查 SKILL.md。","No installable skills found. Check SKILL.md."));
        });
        if(!ok){DisposePackage();return;}
        if(candidates.Count==1){PrepareCandidate(candidates[0]);return;}
        var pick=Choices(candidates,0,"SkillCandidates",T("选择技能","Select a skill"));
        Sheet(T("选择要安装的技能","Choose a skill"),"Skill",Stack(Hint(origin).Margin(b:9),pick,Hint(T("可安装选中的一个技能，或从合集中选择多个。","Review this skill or select multiple skills from this package.")).Margin(t:12)),End(Cancel(),Btn(T("批量选择","Select multiple"),PickBatch,"Btn",null,"SelectBatch").Margin(r:12),Main(T("查看文件和范围","Review files & scope"),()=>{
            if(pick.SelectedItem is not Skill current)return;
            sheetClosed=null;CloseSheet();PrepareCandidate(current);
        },"ReviewSkill")),650,DisposePackage);
    }
    async void PrepareCandidate(Skill source){
        if(package==null)return;
        bool ok=await Run((_,ct)=>{install=new SkillInstall(source,package.Root,ct);return Task.CompletedTask;});
        if(!ok){DisposePackage();return;}ConfirmSkill();
    }
    void ConfirmSkill(){
        if(install==null)return;
        var chosen=install.Candidate;string target=install.Target(sources,installProject);
        var clash=install.Conflict(sources,installProject);
        var previewBox=Box(Stack(Txt(chosen.Name,19,"Ink",true,true),Hint(chosen.Description).Margin(t:5)),"Banner",15,12);
        var position=Switcher([T("当前用户","Current user"),T("指定项目","Project only")],installProject==null?0:1,i=>{
            if(i==0)installProject=null;
            else{
                var path=Folder(T("选择目标工程","Select the target project"));if(path==null)return;
                try{Backup.ValidateExtra(path,vault,sources);installProject=path;}
                catch(Exception e){MessageBox.Show(this,Friendly(e),T("无法使用这个目录","Cannot use this folder"));return;}
            }
            ConfirmSkill();
        },"SkillRange");
        var fileLink=Link(T("查看文件","View files"),()=>ViewFiles(chosen,"SKILL.md",ConfirmSkill),"ShowPackage");
        var alert=install.Scripts?T("含脚本。请核对来源，安装不会运行脚本。","Contains scripts. Review the source. Installation runs no scripts."):
            T("只安装你信任的技能。请先核对来源和文件。","Only install trusted skills. Read the files first.");
        var body=Stack(Hint(origin).Margin(b:10),previewBox.Margin(b:7),
            DataRow("Folder",T("安装范围","Scope"),position),
            DataRow("Check",T("文件检查","Files"),Txt(T($"已找到 SKILL.md，共 {install.Files.Count} 个文件",$"SKILL.md found · {CountEn(install.Files.Count,"file")}"),14)),
            DataRow("Skill",T("同名技能","Name conflict"),Txt(clash?T("已有同名，默认跳过","Name exists · skipped"):T("未发现冲突","None found"),14,clash?"Red":"Green")),
            Hint(target).Margin(t:10,b:11),Box(Pair(Hint(alert),fileLink),"HintAmber",9,9));
        var targetSkill=Replaceable(install,installProject);
        body.Children.Add(DataRow("Book",T("文件差异与依赖","File changes & dependencies"),
            Link(T("查看差异","Inspect changes"),()=>InspectChanges(install,targetSkill,ConfirmSkill),"InspectChanges"),
            SkillHistory.Requirements(chosen,install.Files)));
        if(clash&&targetSkill!=null)body.Children.Add(Link(T("核对差异并更新，保留当前版","Review update and keep current version"),()=>ReviewReplacement(targetSkill,install,false),"ReviewReplacement").Left());
        var confirm=Main(T("确认安装","Install skill"),FinishInstall,"ConfirmInstall");confirm.IsEnabled=!clash;
        var again=Link(T("重新选择","Change source"),()=>{CloseSheet();InstallPage(installSource);},"ReselectSkill");
        Sheet(T("安装技能","Install skill"),"Skill",body,Pair(again,End(Cancel(),confirm)),714,DisposePackage);
    }
    async void FinishInstall(){
        if(install==null)return;
        sheetClosed=null;CloseSheet();
        try{
            string? where=null;
            bool ok=await Run((_,ct)=>{where=install.Install(sources,installProject,ct);return Task.CompletedTask;});
            if(!ok)return;
            if(installProject!=null&&!prefs.Manual.Contains(installProject,StringComparer.OrdinalIgnoreCase)){prefs.Manual=[..prefs.Manual,installProject];Save();}
            skillTab=installProject==null?0:1;skillQuery="";selectedSkill=where;if(!draft.Pending)preview=null;
            await Reload();
            Notice(T("技能文件安装完成","Skill files installed"),T("请在 Codex 中确认是否已识别，必要时重新启动 Codex。","Check in Codex. Restart Codex if the skill does not appear."),false,
                ()=>OpenFolder(where!),T("打开文件夹","Open folder"));
        }finally{DisposePackage();}
    }
}
