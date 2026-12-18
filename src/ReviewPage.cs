using System.Text;
using System.Windows;
using System.Windows.Controls;
namespace CodexVault;

public partial class MainWindow
{
    void ReviewHub(MemoryBook current,int mode=0,string query="",int filter=0,int start=0){
        var rows=current.Items();
        var panel=Stack();
        var tabs=Tabs([T("逐条核对","Review"),T("全文搜索","Search"),T("版本变化","Compare")],mode,i=>ReviewHub(current,i),"ReviewTab");
        var body=Stack(tabs.Margin(b:12));
        var pager=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        if(mode==2){
            var available=versions.Where(v=>!historyMode||v.Id!=bookId).ToList();
            var now=historyMode?versions.Find(x=>x.Id==bookId)?.Label:T("本机预览","Local preview");
            body.Children.Add(Hint(T("当前内容   ","Current   ")+now));
            if(available.Count==0)body.Children.Add(Hint(T("尚无其他版本可比较。","No other version is available.")).Margin(t:15));
            else{
                int prior=historyMode?versions.FindIndex(x=>x.Id==bookId):0;
                var options=Choices(available,Math.Clamp(prior,0,available.Count-1),"CompareMemory",T("比较版本","Compare to"));
                body.Children.Add(Hint(T("与以下版本比较","Compare against")).Margin(t:9));
                body.Children.Add(Pair(options,Btn(T("比较","Compare"),async()=>{
                    if(options.SelectedItem is not Snapshot earlier)return;
                    CloseSheet();
                    MemoryBook? before=null;
                    if(await Run(async(_,ct)=>{
                        CheckTarget(true);using var temp=new WorkFolder();before=await MemoryBook.Read(vault,temp.Root,earlier,ct);
                    })){
                        var words=MemoryBook.Changes(current,before!);
                        Sheet(T("记忆库变化","Memory changes"),"Book",Stack(Hint(earlier.Label+"\n→ "+now),
                            Reader(words).Size(double.NaN,compact?220:350).Margin(t:12)),End(Btn(T("继续比较","Compare again"),()=>ReviewHub(current,2)),Cancel().Margin(l:10)),750);
                    }
                },"Btn",null,"CompareNotes").Margin(l:10)).Margin(t:8,b:12));
            }
        }else{
            var state=Choices(new[]{T("全部候选","All items"),T("待确认","Pending"),T("已确认","Confirmed"),T("重要","Important"),T("已忽略","Ignored"),T("多次出现","Duplicates"),T("纠错","Corrections")},filter,"ReviewStatus",T("状态","Status")).Size(146);
            var search=SearchBox(query,T("搜索记忆或来源","Search notes or sources"),s=>{query=s;start=0;Draw();},"SearchMemory");
            state.SelectionChanged+=(_,_)=>{filter=state.SelectedIndex;start=0;Draw();};
            body.Children.Add(mode==0?Pair(SearchField(search),state.Margin(l:8)):SearchField(search));
            body.Children.Add(Scroll(panel).Size(double.NaN,compact?210:325).Margin(t:9));
            body.Children.Add(pager.Margin(t:8));
            void Draw(){
                panel.Children.Clear();
                bool Has(string text)=>text.Contains(query,StringComparison.OrdinalIgnoreCase);
                if(mode==1){
                    for(int i=0;i<MemoryBook.Sections.Length;i++){
                        int index=i;string content=current.Pages[MemoryBook.Sections[i]];
                        var hits=content.Split('\n').Where(l=>l.Trim().Length>0&&Has(l)).ToArray();
                        if(hits.Length==0)continue;
                        string note=hits.First().Trim();if(note.Length>120)note=note[..120]+"…";
                        panel.Children.Add(DataRow("Book",TitleOf(i)+T($"  ·  {hits.Length} 行",$"  ·  {hits.Length} lines"),
                            Link(T("查看结果","Matches"),()=>Sheet(TitleOf(index),"Find",Reader(string.Join("\n\n",hits)).Size(double.NaN,280),
                            End(Btn(T("返回搜索","Back"),()=>ReviewHub(current,1,query)).Margin(r:10),
                            Main(T("打开原文","Open page"),()=>{category=index;CloseSheet();Render();},"OpenPage")),700),"ViewHits"+i),note));
                    }
                    if(panel.Children.Count==0)panel.Children.Add(Hint(T("没有匹配的内容。","No results.")));
                    return;
                }
                var found=rows.Where(x=>(filter switch{1=>x.Choice==null,2=>x.Choice!=null&&!x.Hidden,3=>x.Choice?.Important==true&&!x.Hidden,4=>x.Hidden,5=>x.Threads.Length>1,6=>x.Original.Category==8,_=>!x.Hidden})
                    &&(Has(x.Text)||Has(x.Original.Text)||Has(x.Scope)||x.Threads.Any(k=>Has(current.Sources[k].Title)))).ToList();
                const int group=20;
                foreach(var item in found.Skip(start).Take(group)){
                    string label=(item.Choice?.Important==true?"★  ":"")+TitleOf(item.Original.Category)+"   ·   "+
                        (item.Hidden?T("已忽略","Ignored"):item.Choice==null?T("待确认","Pending"):item.Scope)+"   ·   "+T($"{item.Threads.Length} 个来源",$"{CountEn(item.Threads.Length,"source")}");
                    var edit=Link(T("核对","Review"),()=>ItemEditor(current,rows,item,()=>ReviewHub(current,mode,query,filter,start)),"Review"+item.Id);
                    panel.Children.Add(DataRow("Book",label,edit,item.Text));
                }
                if(found.Count==0)panel.Children.Add(Hint(T("没有符合条件的记录。","No matching items.")));
                var prev=Link(T("上一页","Previous"),()=>{start=Math.Max(start-group,0);Draw();});prev.IsEnabled=start>0;
                var next=Link(T("下一页","Next"),()=>{start+=group;Draw();});next.IsEnabled=start+group<found.Count;
                pager.Content=Pair(Hint(T($"共 {found.Count} 条  ·  相同原话合并显示",$"{found.Count} items  ·  Identical observations grouped")),Line(prev,next));
                if(panel.Parent is ScrollViewer scroller)scroller.ScrollToTop();
            }
            Draw();
        }
        Sheet(T("管理个人记忆","Manage memories"),"Book",body,End(Btn(T("完成","Done"),CloseSheet,"Btn",null,"EndReview")),765);
    }
    void ItemEditor(MemoryBook current,List<MemoryItem> rows,MemoryItem item,Action back){
        bool editable=!historyMode||bookId==versions.FirstOrDefault()?.Id;
        var input=Reader(item.Text);input.IsReadOnly=!editable;input.Height=83;input.MaxLength=1500;
        input.BorderBrush=B("Rule");input.BorderThickness=new(1);input.Padding=new(10,5,8,4);input.Named("ItemText");
        var scope=Choices(new[]{T("请选择适用范围","Choose scope"),T("长期偏好","Long-term preference"),T("仅限一个项目","Specific project")},
            item.Choice==null||item.Hidden?0:item.Choice.Project.Length==0?1:2,"ItemScope",T("适用范围","Scope"));
        var initial=scope.SelectedIndex;
        var project=new TextBox{Text=item.Choice?.Project??"",MaxLength=140}.Named("ItemProject",T("项目名","Project name"));
        var important=Check(T("重要","Important"),item.Choice?.Important==true,_=>{},"Important");
        scope.IsEnabled=important.IsEnabled=editable;
        void Update(){project.IsEnabled=scope.SelectedIndex==2&&editable;project.Visibility=scope.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;}
        scope.SelectionChanged+=(_,_)=>Update();Update();
        var error=Txt("",13,"Red",false,true);
        var panel=Stack(Hint(T("原话   ","Original   ")+item.Original.Text).Margin(b:8),input,Pair(scope,important.Margin(l:10)).Margin(t:8),project.Margin(t:5),
           Hint(T("限定项目时填写项目名。相同原话的来源会一起处理。","Name the project when limiting scope. Identical quotes are handled together.")).Margin(t:6),error);
        foreach(var other in rows.Where(x=>MemoryBook.Conflict(item,x)).Take(2))
            panel.Children.Add(Txt(T("可能冲突，请核对范围   ","Possible conflict   ")+other.Text,13,"Amber",false,true).Margin(t:7));
        if(item.Choice is Decision prior)panel.Children.Add(Hint(T("上次修订   ","Last edit   ")+CheckTime(prior.At)).Margin(t:7));
        panel.Children.Add(Section(T("来源聊天","Source conversations")).Margin(t:12,b:6));
        foreach(string id in item.Threads){
            var source=current.Sources[id];
            bool memoryOnly=historyMode&&versions.Any(x=>x.Id==bookId&&x.Tags.Contains(Backup.MindTag));
            var trace=Link(memoryOnly?T("本机按编号查找","Look up locally"):T("查看对话","View chat"),()=>{
                if(Dirty()){error.Text=T("请先保存修改或返回。","Save or return first.");return;}
                cancelEdit=null;
                OpenChats(historyMode&&!memoryOnly?bookId:null,id);
            },"Trace"+id);
            panel.Children.Add(Pair(Txt(source.Title+"   "+source.Day+"   "+id[..8],14,"Mute"),trace));
        }
        bool Dirty()=>input.Text!=item.Text||scope.SelectedIndex!=initial||project.Text!=(item.Choice?.Project??"")||important.IsChecked!=(item.Choice?.Important==true);
        void SaveItem(bool ignore){
            if(!ignore&&(scope.SelectedIndex==0||scope.SelectedIndex==2&&string.IsNullOrWhiteSpace(project.Text))){
                error.Text=T("请选择适用范围，限定项目时请填写项目名称。","Choose a scope and specify a project if applicable.");return;
            }
            string value=ignore?item.Original.Text:input.Text.Trim();
            var choice=new Decision(value,!ignore&&scope.SelectedIndex==2?project.Text.Trim():"",!ignore&&important.IsChecked==true,ignore,DateTimeOffset.Now);
            var changes=new Dictionary<string,Decision>{{item.Id,choice}};
            try{
                var updated=Reviewed(current,[],changes);
                if(historyMode){cancelEdit=null;CloseSheet();RequestBackup(true,[],false,changes);}
                else CommitLocal(updated,draft.With([],changes));
            }catch(Exception e){error.Text=Friendly(e);}
        }
        var buttons=End();
        if(editable){
            if(!item.Hidden)buttons.Children.Add(Link(T("永久忽略","Always ignore"),()=>SaveItem(true),"IgnoreItem").Margin(r:12));
            buttons.Children.Add(Main(T("确认并保存","Confirm & save"),()=>SaveItem(false),"ConfirmItem"));
        }else buttons.Children.Add(Hint(T("历史版本只读","Read-only version")));
        Sheet(T("核对一条记忆","Review a memory"),"Book",panel,Pair(Btn(T("返回","Back"),()=>{if(Dirty())CloseSheet();else{cancelEdit=null;back();}}),buttons),720);
        if(editable)GuardEditor(Dirty);
    }
}
