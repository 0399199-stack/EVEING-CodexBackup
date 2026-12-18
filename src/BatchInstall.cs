using System.Windows;
using System.Windows.Controls;
namespace CodexVault;
public partial class MainWindow
{
    sealed class InstallRow(SkillInstall item,Skill? previous,SkillChanges diff,bool conflict,bool duplicate){
        public SkillInstall Item=>item;
        public Skill? Previous=>previous;
        public SkillChanges Changes=>diff;
        public bool Conflict=>conflict;
        public bool Blocked=>duplicate||conflict&&(previous==null||diff.Before==diff.After);
        public bool Include {get;set;}=!duplicate&&!conflict;
    }
    List<InstallRow> batch=[];
    void PickBatch(){
        var choices=new List<CheckBox>();
        var list=Stack();
        var picked=new HashSet<Skill>();
        var go=Main(T("检查所选技能","Review selected"),()=>ReviewBatch(picked.ToList()),"PrepareBatch");
        void Refresh(){
            go.IsEnabled=picked.Count>0;
            go.Content=T($"检查所选技能  {picked.Count}",$"Review selected  {picked.Count}");
        }
        foreach(var s in candidates){
            var check=Check(s.Name,false,on=>{
                if(on)picked.Add(s);else picked.Remove(s);Refresh();
            },"BatchPick"+choices.Count);
            check.IsEnabled=s.Valid&&!s.Disabled&&s.Scope!=SkillScope.Managed;
            check.Content=Stack(Txt(s.Name,15),Txt(SkillHistory.Purpose(s,prefs),13,"Mute").Margin(t:3));
            check.ToolTip=s.Description;
            list.Children.Add(check.Margin(t:8,b:8));list.Children.Add(Rule());choices.Add(check);
        }
        void All(bool enable){
            picked.Clear();
            for(int n=0;n<choices.Count;n++){
                choices[n].IsChecked=enable&&choices[n].IsEnabled;
                if(choices[n].IsChecked==true)picked.Add(candidates[n]);
            }
            Refresh();
        }
        Refresh();
        var scope=Hint(installProject??T("当前 Windows 用户","Current Windows user"));
        var switcher=Link(T("更改范围","Change scope"),()=>{
            if(installProject!=null){installProject=null;scope.Text=T("当前 Windows 用户","Current Windows user");return;}
            var folder=Folder(T("选择工程目录","Select project folder"));if(folder==null)return;
            try{Backup.ValidateExtra(folder,vault,sources);installProject=folder;scope.Text=folder;}
            catch(Exception e){scope.Text=Friendly(e);}
        },"BatchScope");
        Sheet(T("选择要安装的技能","Choose skills"),"Skill",
            Stack(Hint(origin),Pair(scope,switcher).Margin(t:5,b:4),Rule(),Scroll(list).Size(double.NaN,compact?195:310)),
            Pair(Line(Link(T("全选","Select all"),()=>All(true),"AllInstall"),Link(T("清空","Clear"),()=>All(false),"ClearInstall")),End(Cancel(),go)),702,DisposePackage);
    }
    async void ReviewBatch(List<Skill> selected){
        if(package==null||selected.Count==0)return;
        sheetClosed=null;CloseSheet();batch=[];
        bool ok=await Run((report,ct)=>{
            var current=Skill.Scan(sources,installProject==null?[]:[installProject]);
            foreach(var s in selected){
                ct.ThrowIfCancellationRequested();
                report.Report(new(T("检查所选技能","Checking selected skills"),s.Name,(double)batch.Count/selected.Count));
                var candidate=new SkillInstall(s,package.Root,ct);
                var same=current.Where(o=>o.Name==s.Name).ToList();
                bool conflict=same.Count>0||Path.Exists(candidate.Target(sources,installProject))||
                    Skill.UserRoots(sources).Any(dir=>Path.Exists(Path.Combine(dir,s.Name)));
                var prior=same.Count==1&&same[0] is {Scope:not SkillScope.Managed,Valid:true,Disabled:false} old&&
                    SkillProject(old)==installProject?old:null;
                var diff=SkillHistory.Difference(prior,candidate.Candidate,ct);
                batch.Add(new(candidate,prior,diff,conflict,selected.Count(x=>x.Name==s.Name)>1));
            }
            return Task.CompletedTask;
        });
        if(!ok){DisposePackage();return;}BatchReady();
    }
    void BatchReady(){
        var list=Stack();
        var confirm=Main(T("确认安装","Install"),FinishBatch,"ConfirmBatch");
        var count=Hint("");
        void Summary(){
            int updates=batch.Count(x=>x.Conflict&&x.Include),added=batch.Count(x=>!x.Conflict&&x.Include);
            confirm.IsEnabled=updates+added>0;
            count.Text=T($"新增 {added}  ·  更新 {updates}  ·  跳过 {batch.Count-updates-added}",$"New {added} · Update {updates} · Skip {batch.Count-updates-added}");
        }
        for(int n=0;n<batch.Count;n++){
            var row=batch[n];var entry=row.Item;
            string note=row.Blocked?T("重复、相同或只读，已跳过","Duplicate, identical or read-only · skipped"):row.Conflict?T("同名，勾选后保留旧版并更新","Conflict · check to update and keep old"):T("安装","Install");
            var toggle=Check(note,row.Include,v=>{row.Include=v;Summary();},"BatchUse"+n);
            toggle.IsEnabled=!row.Blocked;
            var first=Pair(Txt(entry.Candidate.Name,15,"Ink"),Link(T("查看差异","Review files"),()=>InspectChanges(entry,row.Previous,BatchReady),"BatchDiff"+n));
            list.Children.Add(Stack(first,Hint(row.Changes.Summary),
                Txt((entry.Scripts?T("含脚本　","Scripts   "):"")+SkillHistory.Requirements(entry.Candidate,entry.Files),13,entry.Scripts?"Amber":"Mute",false,true).Margin(t:3),
                toggle.Margin(t:7,b:10),Rule()).Margin(b:6));
        }
        Summary();
        Sheet(T("逐项核对安装","Review each skill"),"Skill",Stack(Hint(installProject??Path.Combine(sources.Home,"skills")),
            Hint(T("仅安装可信内容。冲突默认跳过，勾选更新前请查看差异。不会运行脚本。","Review changes before selecting an update. Conflicts are skipped by default. Scripts will not run.")).Margin(t:6,b:10),
            Scroll(list).Size(double.NaN,compact?198:335)),Pair(count,End(Cancel(),confirm)),758,DisposePackage);
    }
    async void FinishBatch(){
        if(package==null||batch.All(x=>!x.Include))return;
        sheetClosed=null;CloseSheet();
        var failures=new List<string>();var installed=new List<string>();
        try{
            bool ok=await Run((report,ct)=>{
                foreach(var row in batch.Where(b=>b.Include&&!b.Blocked)){
                    ct.ThrowIfCancellationRequested();
                    report.Report(new(T("安装所选技能","Installing skills"),row.Item.Candidate.Name));
                    try{
                        if(row.Previous!=null){
                            SkillHistory.Replace(row.Previous,row.Item,row.Changes,sources,installProject,ct);
                            installed.Add(row.Previous.Folder);
                        }else{
                            if(SkillHistory.Difference(null,row.Item.Candidate,ct).After!=row.Changes.After)throw new IOException();
                            installed.Add(row.Item.Install(sources,installProject,ct));
                        }
                    }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){
                        failures.Add(row.Item.Candidate.Name);
                    }
                }
                return Task.CompletedTask;
            });
            if(installed.Count>0&&installProject!=null&&!prefs.Manual.Contains(installProject,StringComparer.OrdinalIgnoreCase)){
                prefs.Manual=[..prefs.Manual,installProject];Save();
            }
            skillTab=installProject==null?0:1;skillQuery="";favoritesOnly=false;selectedSkill=installed.FirstOrDefault();
            if(!draft.Pending)preview=null;
            await Reload();
            int skipped=batch.Count-installed.Count-failures.Count;
            Notice(!ok?T("安装已中断","Installation interrupted"):failures.Count!=0?T("部分安装失败","Some installs failed"):T("安装完成","Installation complete"),
                T($"完成 {installed.Count}  ·  跳过 {skipped}  ·  失败 {failures.Count}  ",$"Done {installed.Count} · Skipped {skipped} · Failed {failures.Count}  ")+
                string.Join(", ",failures.Take(15))+T(" 请在 Codex 中核对。"," Verify in Codex."),!ok||failures.Count>0);
        }finally{DisposePackage();}
    }
}
