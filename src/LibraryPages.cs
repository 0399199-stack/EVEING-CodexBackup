using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Input;

namespace CodexVault;

public partial class MainWindow
{
    string projectQuery="";
    bool onlySelected;
    Dictionary<string,bool>? pending;
    void ProjectsPage(){
        pending??=projects.ToDictionary(p=>p.PathName,p=>p.Included,StringComparer.OrdinalIgnoreCase);
        Header(Line(Link(T("重新扫描","Rescan"),async()=>{pending=null;await Reload();},"ProjectScan","Refresh").Margin(r:10),
            Btn(T("添加文件夹","Add folder"),()=>AddProject(null),"Btn","Plus","AddProject")));
        var bulk=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var list=new ListBox{BorderThickness=new(0),Background=Brushes.Transparent,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            ItemTemplate=(DataTemplate)FindResource("ProjectRow")}.Named("ProjectList");
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(list,true);VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
        var itemStyle=new Style(typeof(ListBoxItem));
        itemStyle.Setters.Add(new Setter(HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
        itemStyle.Setters.Add(new Setter(PaddingProperty,new Thickness(0)));itemStyle.Setters.Add(new Setter(FocusableProperty,false));
        var itemTemplate=new ControlTemplate(typeof(ListBoxItem));
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));itemTemplate.VisualTree=presenter;
        itemStyle.Setters.Add(new Setter(TemplateProperty,itemTemplate));list.ItemContainerStyle=itemStyle;
        var empty=Hint(T("没有匹配的工程。可添加已有的项目文件夹。","No matching projects. Add a project folder manually.")).Center().Margin(10);
        var listHost=new Grid();listHost.Children.Add(list);listHost.Children.Add(empty);
        var size=Txt("",15,"Ink",false,true).Named("SelectedStats");
        var small=Hint("").Margin(t:4);
        long? draftSize=null;
        var accept=Main(T("确认选择","Confirm selection"),Accept,"ConfirmProjects");
        bool unavailableOnly=false;
        var unavailable=projects.Count(p=>!p.Available);
        var skipped=new Button{Style=StyleOf("Link")}.Named("ShowUnavailable").Margin(l:10);
        skipped.Visibility=unavailable>0?Visibility.Visible:Visibility.Collapsed;
        var bottom=Box(Pair(Stack(Before(size,skipped.Left()),small).Margin(r:12),accept),"Banner",16,12).Margin(t:13);
        var search=SearchBox(projectQuery,T("搜索工程名称或路径","Search names or paths"),q=>{projectQuery=q;Draw();},"ProjectSearch");
        var selected=Check(T("只看已选","Selected only"),onlySelected,v=>{onlySelected=v;Draw();},"SelectedOnly").Margin(l:16);
        skipped.Click+=(_,_)=>{
            unavailableOnly=!unavailableOnly;
            search.IsEnabled=selected.IsEnabled=!unavailableOnly;
            Draw();
        };
        var top=Stack(Hint(T("勾选后，工程文件会随下次备份一起保存。","Files in selected projects will be included in your next backup.")),
            Pair(SearchField(search),selected).Margin(t:14,b:11));
        top.Children.Add(bulk);top.Children.Add(Rule());
        Body.Content=Fill(top,listHost,bottom);
        list.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((_,e)=>{
            if(e.OriginalSource is not ButtonBase control||control.DataContext is not ProjectItem row)return;
            if(control.Tag as string=="Relocate"){AddProject(row);return;}
            if(!row.Available)return;
            bool value=!row.Included;
            if(projectQuery.Length>0||onlySelected)row.Included=value;else ProjectPlan.Tree(projects,row.PathName,value);
            Draw();
        }));
        void Accept(){
            projectBytes=draftSize;sizeUnavailable=false;
            var plan=ProjectPlan.From(projects);
            prefs.Selected=plan.Roots;prefs.Excluded=plan.Excluded;prefs.SelectedFor=sources.Home;
            Save();pending=null;showRestore=false;Navigate(0);
        }
        void Draw(){
            var plan=ProjectPlan.From(projects);
            bool filtered=projectQuery.Length>0||onlySelected;
            skipped.Content=unavailableOnly?T("返回全部","Back to list"):T($"查看跳过的 {unavailable} 项",$"Skipped ({unavailable})");
            AutomationProperties.SetName(skipped,skipped.Content.ToString()!);
            var shown=projects.Where(p=>unavailableOnly?!p.Available:(!onlySelected||p.Included)&&
                (p.PathName.Contains(projectQuery,StringComparison.OrdinalIgnoreCase)||p.Title.Contains(projectQuery,StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(x=>x.Available).ThenByDescending(x=>x.Origin=="手动添加").ToList();
            var pick=shown.Where(x=>x.Available).ToList();
            int chosen=pick.Count(p=>p.Included),available=pick.Count;
            bool all=chosen==available&&available>0;
            var title=projectQuery.Length>0?T("全选搜索结果","Select search results"):onlySelected?T("选择当前列表","Select visible"):T("全选可用工程","Select all available");
            var check=Check(title+"   ("+chosen+"/"+available+")",all?true:chosen==0?false:null,_=>{ProjectPlan.Select(pick,!all);Draw();},"SelectAllProjects");
            check.IsEnabled=available>0;
            var clear=Link(filtered?T(projectQuery.Length>0?"清空搜索结果的选择":"清空当前选择","Clear visible"):T("清空选择","Clear selection"),()=>{ProjectPlan.Select(pick,false);Draw();},"ClearProjects");
            clear.IsEnabled=chosen>0;
            bulk.Content=unavailableOnly?Txt(T("不可用的工程","Unavailable projects"),15,"Ink").Margin(t:6,b:10):Pair(check,clear).Margin(b:6);
            foreach(var row in projects)row.Estimated=null;
            list.ItemsSource=shown;
            empty.Visibility=shown.Count>0?Visibility.Collapsed:Visibility.Hidden;
            Estimate(plan);
        }
        async void Estimate(ProjectPlan plan){
            folderScan?.Cancel();
            var scan=new CancellationTokenSource();folderScan=scan;
            int count=SelectedCount;
            string selectedText=T($"已选 {count} 个工程",$"{CountEn(count,"project")} selected");
            small.Text=unavailableOnly?T("点击「重新定位」可更改路径。","Select Locate to change a path."):
                T("包含所选目录下的其他文件，跳过常见凭据、缓存和链接。","Includes other files under these folders. Common credentials, caches and links are skipped.");
            draftSize=null;
            size.Foreground=B("Ink");accept.IsEnabled=count==0;
            try{
                if(count==0){size.Text=T("仅保存工程路径","Project paths only");small.Text=Capacity(0);return;}
                size.Text=selectedText+T("，正在估算大小…"," · Calculating size…");
                await Task.Delay(150,scan.Token);
                var sizes=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
                var estimate=await Task.Run(()=>plan.Estimate(vault,sources,scan.Token,sizes),scan.Token);
                if(folderScan!=scan)return;
                foreach(var row in projects)if(sizes.TryGetValue(row.PathName,out long bytes))row.Estimated=bytes;
                list.Items.Refresh();
                size.Text=selectedText+"   ·   "+T("约 ","~ ")+Format.Size(estimate.Bytes);
                if(estimate.Files==0){small.Text=T("所选目录没有符合条件的文件。","No eligible files in these folders.");return;}
                draftSize=estimate.Bytes;
                if(ready&&inv.Total+estimate.Bytes+(128L<<20)>free&&Latest==null){small.Text=T("空间不足，请选择更大的磁盘或减少工程。","Not enough space. Choose a larger drive or fewer projects.");size.Foreground=B("Amber");return;}
                size.Text=selectedText+T("   ·   去重后按实际新增量占用磁盘","   ·   Only new data uses space");
                small.Text=Capacity(estimate.Bytes);
                accept.IsEnabled=true;
            }catch(OperationCanceledException){}
            catch(Exception ex){
                if(folderScan==scan){size.Text=T("部分工程无法统计，请取消勾选或重新定位。","A project could not be read. Deselect it or locate its folder.");small.Text=ex is IOException?ex.Message:Friendly(ex);small.ToolTip=small.Text;size.Foreground=B("Red");}
            }finally{if(folderScan==scan)folderScan=null;scan.Dispose();}
        }
        Draw();
    }
    void AddProject(ProjectItem? previous){
        var path=Folder(T("选择本机工程目录","Select a local project folder"));
        if(path==null)return;
        try{
            path=Format.Full(path);
            Backup.ValidateExtra(path,vault,sources);
            var row=projects.Find(p=>p.PathName.Equals(path,StringComparison.OrdinalIgnoreCase));
            if(row!=null&&!row.Available){projects.Remove(row);row=null;}
            if(previous!=null){projects.Remove(previous);prefs.Manual=prefs.Manual.Where(x=>x!=previous.PathName).ToArray();}
            if(row==null){row=new(Path.GetFileName(path),path,"手动添加",true,"");projects.Insert(0,row);}
            if(!prefs.Manual.Contains(path,StringComparer.OrdinalIgnoreCase))prefs.Manual=[..prefs.Manual,path];
            Save();ProjectPlan.Tree(projects,path,true);onlySelected=false;projectQuery="";Render();
        }catch(Exception e){Notice(T("未能添加文件夹","Could not add folder"),Friendly(e),true);}
    }
}
