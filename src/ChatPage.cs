using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using System.Globalization;

namespace CodexVault;
public partial class MainWindow
{
    ChatCatalog? chats;
    string? chatVersion,chatId,accountFilter,projectFilter;
    string chatSearch="";
    DateTime? startDay,endDay;
    int archiveFilter;
    bool chatAttempted;
    readonly HashSet<string> markedChats=[];
    void ResetChats(){
        chats=null;chatAttempted=false;
        chatId=accountFilter=projectFilter=chatVersion=null;startDay=endDay=null;archiveFilter=0;chatSearch="";markedChats.Clear();
    }
    async Task LoadChats(string? version,string? trace=null){
        if(job!=null)return;
        var snap=versions.Find(v=>v.Id==version&&!v.Tags.Contains(Backup.MindTag));
        ResetChats();chatVersion=version;chatAttempted=true;
        ChatCatalog? value=null;
        if(await Run(async(progress,ct)=>{
            if(version==null)value=ChatCatalog.Local(sources,progress,ct);
            else{
                CheckTarget(true);
                if(snap==null)throw new IOException(T("该版本没有原始聊天。","No chats in this version."));
                value=await ChatCatalog.History(vault,snap,progress,ct);
            }
        })){
            chats=value;
            if(trace!=null){
                chatId=trace;
                if(!chats!.Rows.Any(x=>x.Id==trace)){
                    chatSearch=trace;
                    Notice(T("未找到来源聊天","Source chat not found"),T("这条记忆可能来自更早版本。请从历史列表查找。","This memory may come from an older backup. Try an earlier version."),true);
                }
            }
        }
        Render();
    }
    void OpenChats(string? version,string? id=null){
        if(Veil.IsVisible)CloseSheet();
        if(page==1&&notifyLeave&&draft.Pending){LeaveDraft(()=>OpenChats(version,id));return;}
        ResetChats();chatAttempted=true;chatVersion=version;Navigate(8);_=LoadChats(version,id);
    }
    static UniformGrid Fields(params FrameworkElement[] children){
        var panel=new UniformGrid{Columns=children.Length,Rows=1};
        for(int i=0;i<children.Length;i++)panel.Children.Add(children[i].Margin(r:i==children.Length-1?0:9));
        return panel;
    }
    void ChatsPage(){
        var libraries=versions.Where(v=>!v.Tags.Contains(Backup.MindTag)).ToList();
        var options=new List<string>{T("本机资料","This PC")};
        options.AddRange(libraries.Select(v=>v.Label));
        var source=Choices(options,1+libraries.FindIndex(v=>v.Id==chatVersion),"ChatSource",T("聊天来源","Chat source"));
        source.SelectionChanged+=async(_,_)=>{
            if(page==8&&source.SelectedIndex>=0)await LoadChats(source.SelectedIndex==0?null:libraries[source.SelectedIndex-1].Id);
        };
        Header(Line(Link(T("切换本机目录","Local folder"),ChangeSource,"ChatHome").Margin(r:8),
            Link(T("重新读取","Reload"),()=>_=LoadChats(chatVersion),"ReloadChats","Refresh")));
        var top=Stack(source);
        if(chats is not ChatCatalog data){
            Body.Content=Fill(top,Stack(Section(T("在本机查看对话","Read conversations locally")),Hint(
                T("可选择本机或完整备份。只在内存中整理可读文字，打开其他页面后释放。","Choose this PC or a full backup. Chats are held in memory only while browsing.")).Margin(t:9,b:16),
                Main(T("读取聊天","Load chats"),()=>_=LoadChats(chatVersion),"ReadNow").Left()).Margin(t:26));
            if(!chatAttempted){
                chatAttempted=true;Dispatcher.BeginInvoke(new Action(async()=>{if(page==8&&job==null&&chats==null)await LoadChats(chatVersion);}));
            }
            return;
        }
        string stats=T($"可读对话 {data.Rows.Count(x=>x.Readable)}   ·   仅输入 {data.Rows.Count(x=>x.Inputs>0&&x.Answers==0)}   ·   后台 {data.Background}   ·   原始文件 {data.Raw}",
            $"Chats {data.Rows.Count(x=>x.Readable)}   ·   Input only {data.Rows.Count(x=>x.Inputs>0&&x.Answers==0)}   ·   Background {data.Background}   ·   Files {data.Raw}");
        int different=data.Rows.Count(x=>x.SourcesDiffer);
        if(different>0)stats+=T($"   ·   来源差异 {different}",$"   ·   Sources differ {different}");
        if(data.Warnings>0)stats+=T($"   ·   {data.Warnings} 处待核对",$"   ·   {data.Warnings} warnings");
        var note=Txt(stats,13,data.Warnings>0?"Amber":"Mute",false,true).Named("ChatStats",stats);
        var info=Link(T("统计说明","About counts"),()=>Sheet(T("聊天与账号识别","Chats and accounts"),"Hint",
            Hint(T("可读对话同时有输入与回复。后台记录不展示正文。没有可读文字、解析不完整、仅输入分别标明。“来源有差异”表示日志和数据库各有额外消息，只展示一份连续记录。账号短编号仅从记录里的创建者字段生成，缺少字段时标为待确认。筛选只影响浏览和导出，不改变整库备份。日期以索引最近更新时间或记录文件时间为准。",
                "Readable chats have input and replies. Background records are excluded. When sources differ, the log and database each have extra messages. One sequence is shown. Account codes use explicit creator fields only. Unknown owners stay unconfirmed. Filters affect display and export, never the backup. Dates use last update or file time.")),End(Cancel())),"ChatCounts");
        top.Children.Add(Pair(note,info).Margin(t:5,b:4));
        var list=Stack();
        var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        var scroll=Scroll(list);
        string DisplayProject(string name)=>name.Length==0?T("其他会话","Other chats"):name;
        var projectsList=data.Rows.Select(x=>x.Project).Distinct().Order().ToList();
        var owners=data.Rows.Select(x=>x.Account).Distinct().Order().ToList();
        var proj=Choices(new[]{T("全部项目","All projects")}.Concat(projectsList.Select(DisplayProject)),1+projectsList.IndexOf(projectFilter??"\0"),"ChatProject",T("项目","Project"));
        var owner=Choices(new[]{T("全部账号","All accounts")}.Concat(owners.Select(x=>x==""?T("待确认","Unconfirmed"):T("账号 ","Account ")+x)),1+owners.IndexOf(accountFilter??"\0"),"ChatAccount",T("账号","Account"));
        var status=Choices(new[]{T("全部状态","Any status"),T("已归档","Archived"),T("未归档","Not archived"),T("仅有输入","Input only"),T("解析问题或空记录","Partial or empty"),T("来源有差异","Sources differ")},archiveFilter,"ChatArchive",T("归档状态","Archive status"));
        var range=Btn(startDay==null&&endDay==null?T("日期范围","Dates"):T("已筛日期","Filtered"),ChatDates,"Btn",null,"ChatDates");
        top.Children.Add(Fields(proj,owner,status,range).Margin(b:8));
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(220)};
        var find=SearchBox(chatSearch,T("搜索标题、正文或会话编号","Search titles, messages or IDs"),q=>{chatSearch=q;timer.Stop();timer.Start();},"FindChat");
        var count=Txt("",13,"Mute").Named("FoundChats");
        var all=Link(T("全选结果","Select results"),()=>{},"MarkChats");
        var export=Btn(T("导出所选","Export selected"),()=>ExportChats(data.Rows.Where(x=>markedChats.Contains(x.Id)).ToList()),"Btn",null,"SaveChats");
        top.Children.Add(SearchField(find).Margin(b:8));
        var bottom=Pair(Line(all,count.Margin(l:7)),export).Margin(t:8);
        var column=Box(scroll.Margin(r:8));column.BorderBrush=B("Rule");column.BorderThickness=new(0,0,1,0);
        Body.Content=Fill(top,Pair(column,host.Margin(l:compact?12:20),compact?226:Math.Min(350,Math.Max(272,Root.ActualWidth*.27))),bottom);
        var visible=new List<ChatEntry>();int limit=50;
        timer.Tick+=(_,_)=>{timer.Stop();if(page==8&&chats==data)Draw();};
        void Summary(){
            export.IsEnabled=markedChats.Count>0;
            all.Content=visible.Count>0&&markedChats.Count==visible.Count?T("取消全选","Clear"):T("全选结果","Select results");
            count.Text=T($"共 {visible.Count} 条，已选 {markedChats.Count}",$"{visible.Count} found · {markedChats.Count} selected");
        }
        void Show(ChatEntry? current){
            host.Content=null;
            if(current==null){host.Content=Hint(T("没有符合条件的对话。请调整筛选项。","No matching chats. Try other filters.")).Margin(t:15);return;}
            var label=Txt(current.Label,16,"Ink",true);
            var save=Link(chatVersion==null?T("导出本条","Export"):T("单独提取","Extract"),()=>ExportChats([current]),"SaveOneChat","Restore");
            var head=Stack(Pair(label.Margin(r:9),save),Hint(DisplayProject(current.Project)+"   ·   "+current.Status+"   ·   "+current.Owner).Margin(b:5),Rule());
            var transcript=current.Body;
            int first=transcript.IndexOf("── ",StringComparison.Ordinal);
            if(first>=0&&transcript.AsSpan(0,first).Contains("会话编号",StringComparison.Ordinal)&&
                (chatSearch.Length==0||!transcript[..first].Contains(chatSearch,StringComparison.OrdinalIgnoreCase)))transcript=transcript[first..];
            var read=Reader(transcript.Replace("── 我 ──",T("我","You")).Replace("── Codex ──","Codex")).Named("ChatTranscript");read.FontSize=14;
            label.ToolTip=current.Label+"\n"+current.Id;
            if(chatSearch.Length>0){
                int at=read.Text.IndexOf(chatSearch,StringComparison.OrdinalIgnoreCase);
                if(at>=0){read.Select(at,chatSearch.Length);read.IsInactiveSelectionHighlightEnabled=true;
                    read.Loaded+=(_,_)=>{int line=read.GetLineIndexFromCharacterIndex(at);if(line>=0)read.ScrollToLine(line);};}
            }
            host.Content=Fill(head,read);
        }
        void Populate(){
            list.Children.Clear();
            var current=visible.Find(x=>x.Id==chatId)??visible.FirstOrDefault();chatId=current?.Id;
            foreach(var item in visible.Take(limit)){
                var check=Check("",markedChats.Contains(item.Id),b=>{if(b)markedChats.Add(item.Id);else markedChats.Remove(item.Id);Summary();},"PickChat"+item.Id);
                System.Windows.Automation.AutomationProperties.SetName(check,item.Label);
                var link=Link(item.Label,()=>{chatId=item.Id;Populate();},"Chat"+item.Id);
                var first=Txt(item.Label,14,item==current?"Blue":"Ink");first.ToolTip=item.Label;
                var second=Txt((item.Date==default?"—":item.Date.ToString("yyyy-MM-dd"))+"  ·  "+item.Status,12.5,"Mute");
                link.Content=Stack(first,second.Margin(t:4));link.HorizontalContentAlignment=HorizontalAlignment.Stretch;link.Padding=new(5,7,5,7);
                list.Children.Add(Box(Before(check.Margin(l:6),link),item==current?"Pick":"#00000000",1,7).Margin(b:3));
            }
            if(limit<visible.Count)list.Children.Add(Link(T("加载更多","Show more"),()=>{limit+=50;Populate();},"MoreChats"));
            Summary();Show(current);
        }
        void Draw(){
            visible=data.Filter(chatSearch,projectFilter,startDay,endDay,archiveFilter,accountFilter).ToList();
            if(chatId!=null&&visible.FindIndex(x=>x.Id==chatId) is int index&&index>=50){
                var selected=visible[index];visible.RemoveAt(index);visible.Insert(0,selected);
            }
            markedChats.IntersectWith(visible.Select(x=>x.Id));limit=50;Populate();scroll.ScrollToTop();
        }
        all.Click+=(_,_)=>{if(visible.Count==markedChats.Count)markedChats.Clear();else markedChats.UnionWith(visible.Select(x=>x.Id));Populate();};
        proj.SelectionChanged+=(_,_)=>{projectFilter=proj.SelectedIndex>0?projectsList[proj.SelectedIndex-1]:null;Draw();};
        status.SelectionChanged+=(_,_)=>{archiveFilter=status.SelectedIndex;Draw();};
        owner.SelectionChanged+=(_,_)=>{accountFilter=owner.SelectedIndex>0?owners[owner.SelectedIndex-1]:null;Draw();};
        Draw();
    }
    void ChatDates(){
        var begin=new TextBox{Text=startDay?.ToString("yyyy-MM-dd")??""}.Named("FromDay");
        var end=new TextBox{Text=endDay?.ToString("yyyy-MM-dd")??""}.Named("ToDay");
        var error=Txt("",13,"Red");
        DateTime? Day(TextBox t)=>string.IsNullOrWhiteSpace(t.Text)?null:DateTime.ParseExact(t.Text.Trim(),"yyyy-MM-dd",CultureInfo.InvariantCulture);
        Sheet(T("筛选日期","Filter dates"),"Home",Stack(Hint(T("按 YYYY-MM-DD 填写。包含开始和结束当天，留空不限。","YYYY-MM-DD. Both dates are included. Blank means no limit.")).Margin(b:12),
            Fields(Stack(Hint(T("从","From")),begin),Stack(Hint(T("到","To")),end)),error.Margin(t:8)),Pair(Link(T("清空日期","Reset dates"),()=>{startDay=endDay=null;CloseSheet();Render();},"ResetDates"),
            Main(T("应用","Apply"),()=>{
                try{
                    var a=Day(begin);var b=Day(end);if(a>b)throw new FormatException();
                    startDay=a;endDay=b;CloseSheet();Render();
                }catch(FormatException){error.Text=T("请检查日期和起止顺序。","Check both dates and their order.");}
            },"ApplyDates")),540);
    }
    void ExportChats(List<ChatEntry> selected){
        if(selected.Count==0)return;
        Confirm(T("导出可读聊天","Export readable chats"),T($"将导出 {selected.Count} 条对话的明文副本。自动过滤可能遗漏私人信息，请保存在私有目录，分享前逐一核对。",
            $"Export {selected.Count} readable conversations. Private information may remain. Use a private folder and review before sharing."),T("选择目录","Choose folder"),async()=>{
            var parent=Folder(T("选择私有导出位置","Choose a private folder"));if(parent==null)return;
            string? result=null;
            if(await Run((_,ct)=>{result=ChatCatalog.Export(selected,parent,sources,vault,ct);return Task.CompletedTask;}))
                Notice(T("聊天已单独导出","Chats exported"),result!,false,()=>OpenFolder(result!),T("打开目录","Open folder"));
        });
    }
}
