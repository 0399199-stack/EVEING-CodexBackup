using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace CodexVault;

public partial class MainWindow
{
    SkillShare? share;
    void DisposeShare(){share?.Dispose();share=null;}

    void SelectShare(List<Skill> chosen){
        CloseSheet();
        var selected=chosen.ToHashSet();
        var list=Stack();
        var count=Txt("",14,"Mute").Named("ShareCount");
        var preview=Main(T("预览分享包","Review ZIP"),()=>BeginShare(skills.Where(selected.Contains).ToList()),"ReviewShare");
        var checks=new List<(Skill Skill,CheckBox Box)>();
        void Refresh(){
            count.Text=T($"已选 {selected.Count} 个技能",$"{selected.Count} selected");
            preview.IsEnabled=selected.Count is >0 and <=500;
        }
        foreach(var skill in skills.Where(s=>s.Valid&&!s.Disabled&&s.Scope!=SkillScope.Managed)){
            var entry=Check(skill.Title,selected.Contains(skill),on=>{
                if(on)selected.Add(skill);else selected.Remove(skill);
                Refresh();
            },"ShareSkill");
            string root=skill.Scope==SkillScope.Project?Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(skill.Folder)))!):
                Format.Within(skill.Folder,sources.Home)?Path.GetFileName(sources.Home):".agents";
            entry.Content=Stack(Txt(skill.Title,15),Txt(root+(skill.Scope==SkillScope.Project?" / .agents":"")+" / skills / "+skill.Id,13,"Mute").Margin(t:2));
            entry.ToolTip=skill.Folder;
            checks.Add((skill,entry));
            var tag=Txt(skill.Scope==SkillScope.Project?T("项目","Project"):T("个人","Personal"),13,"Mute");
            list.Children.Add(Pair(entry.Margin(r:9),tag).Margin(2,8,4,8));
            list.Children.Add(Rule());
        }
        void Toggle(bool on){
            selected.Clear();
            foreach(var (skill,box) in checks){box.IsChecked=on;if(on)selected.Add(skill);}
            Refresh();
        }
        Refresh();
        var top=Pair(count,Line(Link(T("全选","Select all"),()=>Toggle(true),"ShareAll"),Link(T("清空","Clear"),()=>Toggle(false),"ShareClear")));
        Sheet(T("选择要导出的技能","Choose skills"),"Skill",Stack(top.Margin(b:7),Rule(),Scroll(list).Size(double.NaN,compact?200:300),
            Hint(T("只打包勾选的技能文件夹。同名技能请分别导出。","Only the selected skill folders will be included. Export duplicate names separately.")).Margin(t:10)),
            End(Cancel(),preview),690);
    }

    async void BeginShare(List<Skill> chosen){
        CloseSheet();
        DisposeShare();
        if(!await Run((r,ct)=>{
            share=new SkillShare();
            share.Prepare(chosen,r,ct);
            return Task.CompletedTask;
        })){DisposeShare();return;}
        var zip=share!;
        string label=chosen.Count==1?chosen[0].Name+".zip":$"Codex-Skills-{chosen.Count}.zip";
        void SaveZip(){
            var picker=new SaveFileDialog{Title=T("保存技能分享包","Save skill ZIP"),FileName=label,
                DefaultExt=".zip",Filter=T("ZIP 压缩包 (*.zip)|*.zip","ZIP file (*.zip)|*.zip"),OverwritePrompt=false};
            picker.FileOk+=(_,e)=>{
                if(!Path.Exists(picker.FileName))return;
                MessageBox.Show(this,T("这里已有同名文件，请换一个名称。","A file already exists here. Choose another name."),T("保存技能分享包","Save skill ZIP"));
                e.Cancel=true;
            };
            if(picker.ShowDialog(this)==true)_=SaveSharedZip(picker.FileName);
        }
        var list=Reader("");list.FontSize=14;list.Height=compact?107:Math.Clamp(30*zip.Files.Count+26,120,184);
        var tabs=Stack();
        string[] labels=[T($"将导出 {zip.Files.Count}",$"Included {zip.Files.Count}"),T($"已跳过 {zip.Skipped.Count}",$"Skipped {zip.Skipped.Count}"),
            T($"需核对 {zip.Review.Count}",$"Check {zip.Review.Count}")];
        void Show(int n){
            tabs.Children.Clear();
            tabs.Children.Add(Tabs(labels,n,Show,"ShareList"));
            var names=n==0?zip.Files:n==1?zip.Skipped:zip.Review;
            string note=n switch{
                1=>T("敏感文件名、缓存和嵌套技能目录不会导出。","Sensitive filenames, caches and nested skills are excluded."),
                2=>T("请检查文件中的本机路径、邮箱、凭据示例或二进制内容。","Check for private paths, email addresses, credential examples or binary data."),
                _=>""
            };
            list.Text=(note==""?"":note+"\n")+(names.Count==0?T("没有此类文件。","No matching files."):string.Join("\n",names));
            list.ScrollToHome();
        }
        Show(zip.Review.Count==0?0:2);
        string summary=T($"{chosen.Count} 个技能   ·   {zip.Files.Count} 个文件   ·   {zip.Scripts} 个脚本或程序",
            $"{CountEn(chosen.Count,"skill")}   ·   {CountEn(zip.Files.Count,"file")}   ·   {zip.Scripts} {(zip.Scripts==1?"script or program":"scripts or programs")}");
        var title=Txt(label,17,"Ink");title.ToolTip=label;
        var header=Pair(Before(Badge("Backup").Margin(r:12),Stack(title,Hint(summary).Margin(t:2))),Txt(Format.Size(zip.Length),14,"Mute").Margin(l:14));
        var warning=Before(Glyph("Hint",16,"Amber").Margin(r:10),Txt(T("ZIP 未加密。分享前请核对隐私和授权。导出时不会执行脚本。",
            "This ZIP is not encrypted. Check privacy and permission to share. No scripts run during export."),13.5,"Amber",false,true));
        var body=Stack(header.Margin(b:14),tabs,list.Named("ShareFiles").Margin(t:6,b:6),Box(warning,"HintAmber",11,9));
        var change=Link(T("选择多个技能","Choose skills"),()=>SelectShare(chosen),"ChooseSkills","Plus").Left();
        var save=Main(T("保存 ZIP","Save ZIP"),SaveZip,"SaveSkillZip","Backup");
        if(zip.Review.Count>0){
            save.IsEnabled=false;
            var consent=Check(T("我已核对这些文件，可以分享","I reviewed these files and can share them"),false,on=>save.IsEnabled=on,"AllowShare");
            body.Children.Add(chosen.Count==1?Pair(consent,Link(T("打开源文件夹","Open source folder"),()=>OpenFolder(chosen[0].Folder),"OpenReview")).Margin(t:8):consent.Margin(t:12));
        }
        Sheet(T("导出技能","Export skills"),"Skill",body,Pair(change,End(Cancel(),save)),690,DisposeShare);
    }

    async Task SaveSharedZip(string path){
        if(share==null)return;
        using var current=share;share=null;CloseSheet();
        if(await Run((_,ct)=>{current.Save(path,sources,vault,ct);return Task.CompletedTask;}))
            Notice(T("技能 ZIP 已保存并校验","Skill ZIP saved and verified"),
                T("朋友打开「技能管理 → 安装技能 → ZIP 压缩包」即可选择安装。","Your friend can install it from Skills → Install skill → ZIP file."),false,
                ()=>OpenFolder(Path.GetDirectoryName(path)!),T("打开文件夹","Open folder"));
    }
}
