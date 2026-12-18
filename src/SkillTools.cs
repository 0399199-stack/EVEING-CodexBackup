using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;

namespace CodexVault;
public partial class MainWindow
{
    bool favoritesOnly;
    bool Starred(Skill s)=>prefs.Favorites.Contains(SkillHistory.Key(s));
    static string? SkillProject(Skill s)=>s.Scope==SkillScope.Project?Directory.GetParent(s.Folder)!.Parent!.Parent!.FullName:null;
    Skill? Replaceable(SkillInstall pending,string? project){
        var matches=Skill.Scan(sources,project==null?[]:[project]).Where(s=>s.Name==pending.Candidate.Name).ToList();
        return matches.Count==1&&matches[0] is {Scope:not SkillScope.Managed,Valid:true,Disabled:false} match&&
            SkillProject(match)==project?match:null;
    }
    FrameworkElement SkillTools(Skill skill){
        string id=SkillHistory.Key(skill);
        var actions=Line(Link(Starred(skill)?T("取消收藏","Unstar"):T("收藏","Favorite"),()=>{
            if(!prefs.Favorites.Remove(id))prefs.Favorites.Add(id);
            Save();Render();
        },"FavoriteSkill"),Link(T("中文用途","Usage note"),()=>EditPurpose(skill),"EditPurpose").Margin(l:6));
        var panel=Stack(actions);
        if(!English||prefs.SkillNotes.ContainsKey(id))panel.Children.Add(Hint(SkillHistory.Purpose(skill,prefs)).Margin(t:4));
        int duplicates=skills.Count(x=>x.Name.Equals(skill.Name,StringComparison.OrdinalIgnoreCase));
        if(duplicates>1)panel.Children.Add(Txt(T($"发现 {duplicates} 个同名技能，请核对生效范围。",$"{duplicates} skills share this name. Check their scope."),13,"Amber",false,true).Margin(t:5));
        if(skill.Scope!=SkillScope.Managed&&skill.Valid){
            actions.Children.Add(Link(T("版本","Versions"),()=>VersionsFor(skill),"SkillVersions").Margin(l:5));
            actions.Children.Add(Link(skill.Disabled?T("启用","Enable"):T("停用","Disable"),()=>{
                string change=skill.Disabled?Skill.Paused+" → SKILL.md":"SKILL.md → "+Skill.Paused;
                Confirm(skill.Disabled?T("启用该技能","Enable skill"):T("停用该技能","Disable skill"),skill.Folder+"\n\n"+change+"\n"+
                    T("将重命名该技能的入口文件，其他文件保留。请重启 Codex 核对。在项目内会改变工作区文件。","Renames the entry file only. Restart Codex and check. Project files will change for project skills."),
                    T("确认","Confirm"),async()=>{
                        if(await Run((_,ct)=>{ct.ThrowIfCancellationRequested();SkillHistory.Toggle(skill,sources,SkillProject(skill));return Task.CompletedTask;})){
                            await Reload();Notice(T("入口文件已更新","Entry file changed"),T("请重启 Codex，核对生效范围。","Restart Codex and check the scope."));
                        }
                    });
            },"ToggleSkill").Margin(l:5));
        }
        return panel;
    }
    void EditPurpose(Skill skill){
        string id=SkillHistory.Key(skill);
        var input=new TextBox{Text=prefs.SkillNotes.GetValueOrDefault(id,""),MaxLength=300,Height=110,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalContentAlignment=VerticalAlignment.Top}.Named("PurposeText");
        Sheet(T("中文用途","Local usage note"),"Skill",Stack(Hint(T("只保存在这台电脑，留空可清除。不会修改技能原文。","Local to this PC. Clear to remove. The skill is unchanged.")).Margin(b:10),input),
            End(Cancel(),Main(T("保存","Save"),()=>{
                string value=Portable.Clean(input.Text.Trim());
                if(value.Length==0)prefs.SkillNotes.Remove(id);else prefs.SkillNotes[id]=value;
                Save();CloseSheet();Render();
            },"SavePurpose")),570);
    }
    async void VersionsFor(Skill skill){
        List<SkillRevision> records=[];string current="",needs="";
        if(!await Run((_,ct)=>{
            var changes=SkillHistory.Difference(null,skill,ct);
            current=changes.After[..10];needs=SkillHistory.Requirements(skill,changes.Added);
            records=SkillHistory.Versions(skill);return Task.CompletedTask;
        }))return;
        var panel=Stack(Section(skill.Title),Hint(T("当前内容编号   ","Current content   ")+current).Margin(t:6,b:9),
            Hint(T("依赖检查   ","Dependencies   ")+needs),Rule().Margin(t:15,b:10),
            Hint(T("每次确认同名更新后，原目录保留在技能根目录外。回滚前会再次核对文件。仅在本机保留这些历史版本。","Each confirmed update preserves the previous folder outside skill discovery. Rollback verifies the files again. Versions stay on this PC.")));
        foreach(var prior in records){
            var rollback=Btn(T("核对并回滚","Review rollback"),async()=>{
                CloseSheet();DisposePackage();
                if(!await Run((_,ct)=>{package=new WorkFolder();install=SkillHistory.Previous(skill,prior,package.Root,ct);return Task.CompletedTask;})){DisposePackage();return;}
                ReviewReplacement(skill,install!,true);
            },"Btn",null,"ReviewRollback");rollback.IsEnabled=!skill.Disabled;
            panel.Children.Add(DataRow("Home",CheckTime(prior.Time),rollback,prior.Hash[..10]));
        }
        if(records.Count==0)panel.Children.Add(Hint(T("还没有通过本助手保存的旧版。","No previous versions saved by the assistant.")).Margin(t:15));
        if(skill.Disabled)panel.Children.Add(Hint(T("请先启用，再管理旧版。","Enable first to roll back.")));
        Sheet(T("技能版本","Skill versions"),"Home",panel,End(Btn(T("完成","Done"),CloseSheet,"Btn",null,"CloseVersions")));
    }
    async void InspectChanges(SkillInstall next,Skill? previous,Action back){
        sheetClosed=null;CloseSheet();
        SkillChanges? diff=null;
        if(!await Run((_,ct)=>{diff=SkillHistory.Difference(previous,next.Candidate,ct);return Task.CompletedTask;})){DisposePackage();return;}
        Sheet(T("文件差异与依赖","File changes and dependencies"),"Folder",Stack(Section(diff!.Summary),
            Hint(SkillHistory.Requirements(next.Candidate,next.Files)).Margin(t:8,b:10),Reader(diff.Listing).Size(double.NaN,235)),
            End(Btn(T("查看文件内容","Read files"),()=>ViewFiles(next.Candidate,"SKILL.md",back)).Margin(r:10),Main(T("返回核对","Back"),back,"BackToPackage")),706,DisposePackage);
    }
    async void ReviewReplacement(Skill old,SkillInstall next,bool rollback){
        sheetClosed=null;CloseSheet();SkillChanges? changes=null;
        if(!await Run((_,ct)=>{changes=SkillHistory.Difference(old,next.Candidate,ct);return Task.CompletedTask;})){DisposePackage();return;}
        var diff=changes!;
        var panel=Stack(Section(old.Name),Hint(old.Folder).Margin(t:5),Hint(diff.Summary).Margin(t:10,b:6),
            Reader(diff.Listing).Size(double.NaN,165),Hint(SkillHistory.Requirements(next.Candidate,next.Files)).Margin(t:8),
            Txt(T("请核对脚本和来源，旧目录将保留在本机。助手不会执行技能脚本。","Review scripts and origin. The previous folder is retained. Scripts are never executed."),13,"Amber",false,true).Margin(t:7));
        var go=Main(rollback?T("确认回滚","Roll back"):T("保留旧版并更新","Keep old and update"),async()=>{
            sheetClosed=null;CloseSheet();
            try{
                if(await Run((_,ct)=>{SkillHistory.Replace(old,next,diff,sources,SkillProject(old),ct);return Task.CompletedTask;})){
                    selectedSkill=old.Folder;await Reload();
                    Notice(T("技能已更新，原版已保留","Updated, previous version retained"),T("请在 Codex 中重新核对。","Check the change in Codex."));
                }
            }finally{DisposePackage();}
        },"ConfirmReplace");
        if(diff.After==diff.Before){go.IsEnabled=false;go.Content=T("内容相同","Identical files");}
        Sheet(rollback?T("回滚技能","Roll back skill"):T("更新同名技能","Update existing skill"),"Skill",panel,
            Pair(Link(T("查看文件","View files"),()=>ViewFiles(next.Candidate,"SKILL.md",()=>ReviewReplacement(old,next,rollback))),End(Cancel(),go)),710,DisposePackage);
    }
}
