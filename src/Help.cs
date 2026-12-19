using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CodexVault;

public partial class MainWindow
{
    static string[] Topics=>[T("备份教程","Back up"),T("换 Codex 账号","Switch Codex account"),T("换电脑","Move to a new PC")];
    void Guide(int chapter){
        guideTopic=chapter;
        var content=Stack(Tabs(Topics,chapter,Guide,"GuideTab"));
        var headings=new[]{T("第一次备份，跟着做三步","Your first backup in three steps"),
            T("让新账号了解你的习惯","Share your preferences"),T("把备份带到新电脑","Move your backup safely")};
        var steps=chapter switch{
            0=>new[]{
                (T("确认本机资料","Check local data"),T("核对聊天和记忆，需要工程文件时可以全选。","Review your chats and memory. Select projects to include their files.")),
                (T("选择备份位置","Choose where to save"),T("选择空间充足的文件夹，点击「创建我的备份」。","Choose a folder with enough space and click Create my backup.")),
                (T("另存备份钥匙","Save your recovery key"),T("点「备份钥匙」单独存一份，换机前做一次完整校验。","Open Recovery Key and save a separate copy. Verify your backup before switching computers."))},
            1=>new[]{
                (T("复制完整交接说明","Copy the entire handoff"),T("打开「个人 AI 记忆库」，核对隐私后复制整篇。","Open AI Memory. Review the whole note for private details, then copy it.")),
                (T("粘贴到新账号的 Codex","Start a new Codex chat"),T("登录新账号，新建对话，粘贴完整内容并发送。","Sign in to your new Codex account, start a chat and send the entire note.")),
                (T("核对它的理解","Check what Codex understood"),T("请它复述你的工作习惯，再纠正遗漏或误解。","Ask it to summarize your habits. Correct anything it got wrong."))},
            _=>new[]{
                (T("旧电脑上完成备份","Finish on your old PC"),T("确认工程已选，完成备份后做一次完整校验。","Select the projects you need, back up and run a full verification.")),
                (T("带走备份库和备份钥匙","Take the archive and key"),T("复制整个备份文件夹，钥匙放在另一处安全位置。","Copy the entire backup folder. Carry your recovery key separately.")),
                (T("新电脑上解锁并提取","Unlock and extract on the new PC"),T("点「恢复已有备份」，用钥匙解锁，先提取到空目录。","Choose Restore a backup. Unlock it and extract to a separate folder."))}
        };
        var intro=Stack(Txt(headings[chapter],compact?17:19,"Ink",true,true).Margin(t:14,b:12));
        UIElement Row(int i){
            var digit=Box(Txt((i+1).ToString(),17,"Blue",true).Center(),"HintBlue",0,22).Size(40,40).Margin(r:15);
            digit.VerticalAlignment=VerticalAlignment.Top;
            return Before(digit,Stack(Txt(steps[i].Item1,15,"Ink",false,true),Hint(steps[i].Item2).Margin(t:3)));
        }
        intro.Children.Add(Row(0));
        content.Children.Add(Pair(intro,chapter==0?Art(-1,166,120).Margin(5,12):Art(chapter-1,138,136).Margin(4,5)).Margin(b:compact?12:19));
        content.Children.Add(Row(1));
        content.Children.Add(((FrameworkElement)Row(2)).Margin(t:compact?13:19));
        if(chapter!=0)content.Children.Add(Before(Glyph("Hint",16).Margin(r:10),Hint(chapter==1?
            T("交接说明只提供参考，不会自动迁移云端记忆。","The note gives context to this chat. It does not transfer cloud memory."):
            T("确认新电脑能正常使用前，请保留旧电脑上的原始资料。","Keep your original files until the new PC works as expected."))).Margin(t:14));

        var yes=new RadioButton{Content=T("每次都显示","Show every time"),IsChecked=prefs.Guide==true,GroupName="Guide",VerticalContentAlignment=VerticalAlignment.Center}.Named("AlwaysGuide");
        var no=new RadioButton{Content=T("不再自动显示","Don't show again"),IsChecked=prefs.Guide!=true,GroupName="Guide",VerticalContentAlignment=VerticalAlignment.Center}.Named("NeverGuide");
        yes.Checked+=(_,_)=>{prefs.Guide=true;Save();};no.Checked+=(_,_)=>{prefs.Guide=false;Save();};
        var frequency=Line(Txt(T("下次启动","On startup"),15,"Ink").Margin(r:24),yes.Margin(r:28),no);
        string next=chapter==0?T("去备份","Go to backup"):chapter==1?T("去看交接说明","View handoff"):T("去恢复","Go to restore");
        void Go(){
            CloseSheet();
            if(chapter==0){showRestore=false;Navigate(0);}
            else if(chapter==1){category=0;historyMode=versions.Count>0;Navigate(1);}
            else{showRestore=true;Navigate(First?0:4);}
        }
        var actions=Pair(Before(Glyph("Settings",16,"Mute").Margin(r:8),Hint(T("可在「设置」中重看教程","Replay this guide in Settings"))),
            End(Link(T("跳过","Skip"),CloseSheet,"SkipGuide").Margin(r:16),Main(next,Go,"GuideGo")));
        Sheet(T("新手教程","Quick guide"),"Book",content,Stack(Rule().Margin(b:12),frequency,Rule().Margin(t:12,b:13),actions),English?760:716,()=>{
            if(!prefs.Guide.HasValue){prefs.Guide=false;Save();}
            if(page==6)Render();
        });
    }
    void SettingsPage(){
        Header(Line(Glyph("Check",17,"Green"),Txt(T("已保存","Saved"),14,"Mute").Margin(8)));
        var panel=Stack();
        var scroller=Scroll(panel);
        var lang=Switcher(["简体中文","English"],English?1:0,i=>SetLanguage(i==1),"Lang").Size(compact?202:258);
        panel.Children.Add(Pair(Before(Glyph("Globe",26).Margin(r:17),Stack(Section(T("界面语言","Language")),Hint(T("切换后立即生效，原始资料保持不变。","Applies immediately. Files stay unchanged.")).Margin(t:4))),lang).Margin(t:6,b:19));
        var theme=Switcher([T("跟随系统","System"),T("浅色","Light"),T("深色","Dark")],prefs.Theme,ThemeChanged,"Theme").Size(English?270:258);
        panel.Children.Add(DataRow("Appearance",T("外观","Appearance"),theme));
        panel.Children.Add(UpdateRow());
        panel.Children.Add(DataRow("Hint",T("脱敏诊断报告","Redacted diagnostics"),Link(T("生成并预览","Preview"),Diagnostics,"Diagnostics")));
        panel.Children.Add(Section(T("备份位置","Backup location")).Margin(t:21,b:12));
        var path=Txt(vault.Root,compact?15:17,"Ink");path.ToolTip=vault.Root;
        panel.Children.Add(Banner(Stack(Before(Glyph("Disk",22,"Mute").Margin(r:11),path),DiskLine().Margin(t:8,b:11),
            Line(Btn(T("选择其他目录","Choose folder"),ChooseNew,"Btn","Folder","SettingsChoose"),
                Link(T("复制已有备份","Copy existing backup"),CopyArchive,"SettingsCopy").Margin(9))),
                compact?null:Art(-1,183,122).Margin(r:13),18));
        panel.Children.Add(Pair(Hint(T("切换目录不会移动旧备份，也不会删除历史版本。","Changing folders won't move or delete earlier backups.")),Link(T("打开已有备份","Open a backup"),ChooseExisting,"SettingsOpen")).Margin(t:9));
        panel.Children.Add(DataRow("Home",AutoLabel,Btn(T("设置计划","Schedule"),AutoPanel,"Btn",null,"AutoSettings"),AutoDescription()));
        panel.Children.Add(DataRow("Shield",T("备份后自动完整校验","Verify after every new backup"),
            Check(T("备份后自动完整校验","Verify after every new backup"),prefs.VerifyAfterBackup,x=>{prefs.VerifyAfterBackup=x;Save();},"AutoVerify",true),
            T("新增备份或保存新版记忆库后回读全部数据。备份越大，耗时越长。","Rereads the entire archive after each new version, including memory updates. Large backups take longer."),"HintGreen","Green").Margin(t:8));
        panel.Children.Add(Section(T("备份范围","What to back up")).Margin(t:16,b:6));
        panel.Children.Add(DataRow("Chat",T("聊天记录与长期记忆","Chats and long-term memory"),Line(Glyph("Lock",16,"Mute").Margin(r:8),Txt(T("始终备份","Always included"),14,"Mute"))));
        async void Changed(){double prev=scroller.VerticalOffset;Save();if(!draft.Pending)preview=null;await Reload();if(Body.Content is ScrollViewer next)next.ScrollToVerticalOffset(prev);}
        panel.Children.Add(DataRow("Rules",T("全局规则与自定义技能","Global rules and custom skills"),
            Check(T("备份规则和技能","Include rules and skills"),prefs.Rules,x=>{prefs.Rules=x;Changed();},"ToggleRules",true),null,"HintAmber","Amber"));
        panel.Children.Add(DataRow("Image",T("图片与附件","Images and attachments"),
            Check(T("备份图片和附件","Include images and attachments"),prefs.Images,x=>{prefs.Images=x;Changed();},"ToggleImages",true),null,"HintGreen","Green"));
        panel.Children.Add(ProjectSummary());
        panel.Children.Add(Section(T("新手教程","Quick guide")).Margin(t:26,b:13));
        panel.Children.Add(Banner(Stack(Txt(T("启动时显示教程","Show the guide at startup"),16,"Ink"),Hint(T("关闭后仍可在这里随时查看。","You can always reopen it here.")).Margin(t:5,b:10),
            Switcher([T("每次都显示","Every launch"),T("不再自动显示","Don't show again")],prefs.Guide==true?0:1,i=>{
                var pos=scroller.VerticalOffset;prefs.Guide=i==0;Save();Render();if(Body.Content is ScrollViewer s)s.ScrollToVerticalOffset(pos);
            },"GuideChoice").Size(English?320:270).Left()),compact?null:Art(2,146,137).Margin(r:12),18));
        for(int j=0;j<3;j++){
            int i=j;string label=T("查看教程","View guide");
            var open=Link(label,()=>Guide(i),"Tutorial"+i);
            open.Content=Line(Txt(label,14,"Blue"),Glyph("Next",11).Margin(l:9));
            panel.Children.Add(DataRow(new[]{"Disk","Chat","Restore"}[i],Topics[i],open));
        }
        panel.Children.Add(Section(T("本机数据来源","Local data sources")).Margin(t:24,b:10));
        panel.Children.Add(DataRow("Folder",T("Codex 数据目录","Codex data folder"),Btn(T("更改目录","Change folder"),ChangeSource,"Btn",null,"SettingsSource"),
            (prefs.Home==null?T("自动识别","Detected"):T("手动指定","Custom"))+"  ·  "+sources.Home));
        panel.Children.Add(DataRow("Folder",T("工程目录","Project folders"),Btn(T("管理目录","Manage folders"),()=>Navigate(3))));
        Body.Content=scroller;
    }
    void HelpPage(){
        var panel=Stack(Banner(Stack(Section(T("第一次使用","First steps")),Hint(T("先选一个目标，按步骤核对资料、备份和钥匙。","Choose a goal and follow the steps to review files, backups and keys.")).Margin(t:7)),compact?null:Art(2,140,130)));
        for(int n=0;n<3;n++){
            int i=n;
            panel.Children.Add(DataRow(new[]{"Disk","Chat","Restore"}[n],Topics[n],Link(T("查看教程","Open guide"),()=>Guide(i),"HelpGuide"+i)));
        }
        panel.Children.Add(DataRow("Restore",T("跟随向导换电脑","Move step by step"),Main(T("换机向导","Move wizard"),()=>StartMove(0),"HelpMove")));
        panel.Children.Add(DataRow("Hint",T("脱敏诊断报告","Redacted diagnostics"),Link(T("本机预览","Preview"),Diagnostics,"HelpDiagnostics")));
        panel.Children.Add(DataRow("Key",T("检查换机钥匙","Test a key file"),Link(T("备份钥匙","Recovery key"),()=>Navigate(5)),T("选择要带走的文件，单独测试解锁。","Check your actual copy independently.")));
        panel.Children.Add(DataRow("Book",T("分享技能","Share skills"),Link(T("技能管理","Skills"),()=>Navigate(2)),T("选择技能并导出 ZIP。分享前核对隐私与脚本。","Select skills and export a ZIP. Review scripts and privacy first.")));
        Body.Content=Scroll(panel);
    }
    void About(){
        Body.Content=Scroll(Stack(Banner(Stack(Txt(T("Codex 备份助手","Codex Backup Assistant"),20,"Ink",true),
            Txt(Updates.Installed+"   ·   Windows x64",15,"Mute").Named("BuildVersion").Margin(t:8),Hint(T("增量备份、个人记忆和独立恢复，资料由你保管。","Local incremental backup, personal memory and independent recovery.")).Margin(t:8)),
            compact?null:Art(-1,205,133)),
            UpdateRow(),
            DataRow("Globe",T("GitHub 仓库","GitHub repository"),RepositoryLink("AboutRepo")),
            DataRow("Hint",T("软件版权","Copyright"),Txt("© 2026 EVEING",15,"Ink").Named("Credit")),
            DataRow("Chat",T("联系作者","Contact"),Line(Txt("0399199@gmail.com").Named("Address"),Link(T("复制","Copy"),()=>Copy("0399199@gmail.com",T("已复制联系邮箱。","Contact address copied."))))),
            DataRow("Book",T("新手教程","Quick guide"),Link(T("查看教程","Open guide"),()=>Guide(0))),
            Section(T("隐私与安全","Privacy & safety")).Margin(t:24,b:10),
            Hint(T("程序在本地整理资料，不会自动上传聊天、记忆或工程。选择 GitHub 技能或检查更新时会连接公开来源。导出文档和恢复后的文件可以直接阅读，请先检查隐私。联系作者时请勿发送钥匙、账号凭据或整份备份。",
                "Your data is processed locally. Optional GitHub skill imports and update checks use the network. Exported and restored files are readable. Never send the author your keys, credentials or backups.")),
            Hint(T("本工具由 EVEING 独立制作，与 OpenAI 无隶属关系。应用源码使用 MIT 许可。restic 0.20.0、ZstdSharp.Port 和 .NET 的许可见随附说明。","An independent EVEING application, unaffiliated with OpenAI. Source licensed under MIT. See the bundled notices for restic 0.20.0, ZstdSharp.Port and .NET.")).Margin(t:14)));
    }
}
