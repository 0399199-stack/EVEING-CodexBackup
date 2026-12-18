global using static CodexVault.L;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Controls.Primitives;

namespace CodexVault;

static class UI
{
    public static T Named<T>(this T e,string id,string? label=null) where T:FrameworkElement{
        if(id.Length>0)AutomationProperties.SetAutomationId(e,id);
        if(label!=null)AutomationProperties.SetName(e,label);
        return e;
    }
    public static T Margin<T>(this T e,double l=0,double t=0,double r=0,double b=0)where T:FrameworkElement{
        e.Margin=new Thickness(l,t,r,b);return e;
    }
    public static T Center<T>(this T e)where T:FrameworkElement{e.HorizontalAlignment=HorizontalAlignment.Center;return e;}
    public static T Left<T>(this T e)where T:FrameworkElement{e.HorizontalAlignment=HorizontalAlignment.Left;return e;}
    public static T Size<T>(this T e,double width,double height=double.NaN)where T:FrameworkElement{
        e.Width=width;e.Height=height;return e;
    }
}

public partial class MainWindow
{
    static Brush B(string name)
    {
        if(!name.StartsWith('#'))return (Brush)Application.Current.FindResource(name);
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(name));brush.Freeze();return brush;
    }
    static Style StyleOf(string name)=>(Style)Application.Current.FindResource(name);
    static TextBlock Txt(string s,double size=15,string color="Ink",bool bold=false,bool wrap=false)
    {
        var txt=new TextBlock{Text=s,FontSize=size,Foreground=B(color),TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,
            FontWeight=bold?(size>=24||English?FontWeights.SemiBold:FontWeights.Medium):FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
        if(wrap)txt.LineHeight=Math.Round(size*1.54);
        return txt;
    }
    static TextBlock Hint(string s)=>Txt(s,14,"Mute",false,true);
    static TextBlock Section(string s)=>Txt(s,17,"Ink",true);
    static StackPanel Stack(params UIElement[] items){
        var panel=new StackPanel();foreach(var item in items)panel.Children.Add(item);return panel;
    }
    static StackPanel Line(params UIElement[] items){
        var panel=Stack(items);panel.Orientation=Orientation.Horizontal;panel.VerticalAlignment=VerticalAlignment.Center;return panel;
    }
    static Grid Pair(UIElement left,UIElement right,double leftWidth=double.NaN,bool fixedRight=true){
        var g=new Grid();
        var star=new GridLength(1,GridUnitType.Star);
        g.ColumnDefinitions.Add(new(){Width=!double.IsNaN(leftWidth)?new(leftWidth):fixedRight?star:GridLength.Auto});
        g.ColumnDefinitions.Add(new(){Width=!double.IsNaN(leftWidth)||!fixedRight?star:GridLength.Auto});
        g.Children.Add(left);Grid.SetColumn(right,1);g.Children.Add(right);return g;
    }
    static Grid Before(UIElement left,UIElement rest)=>Pair(left,rest,fixedRight:false);
    static DockPanel Fill(UIElement top,UIElement middle,UIElement? bottom=null){
        var g=new DockPanel();DockPanel.SetDock(top,Dock.Top);g.Children.Add(top);
        if(bottom!=null){DockPanel.SetDock(bottom,Dock.Bottom);g.Children.Add(bottom);}
        g.Children.Add(middle);return g;
    }
    static ScrollViewer Scroll(UIElement body)=>new(){Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,PanningMode=PanningMode.VerticalOnly,CanContentScroll=false};
    static Border Box(UIElement child,string bg="#00000000",double pad=0,double radius=0,string? outline=null){
        var b=new Border{Background=B(bg),CornerRadius=new(radius),Padding=new(pad),Child=child};
        if(outline!=null){b.BorderThickness=new(1);b.BorderBrush=B(outline);}
        return b;
    }
    static Border Rule()=>new(){Height=1,Background=B("Rule")};
    static FrameworkElement Glyph(string key,double size=19,string color="Blue")
        =>new System.Windows.Shapes.Path{Style=StyleOf("LineIcon"),Data=(Geometry)Application.Current.FindResource(key+"Icon"),
            Width=size,Height=size,Stroke=B(color),StrokeThickness=size<16?1.45:1.65};
    static Border Badge(string key,string bg="HintBlue",string fg="Blue",double side=35)
        =>Box(Glyph(key,side*.54,fg),bg,0,side*.24).Size(side,side);
    static readonly Dictionary<string,BitmapSource> ArtCache=[];
    static Image Art(int id,double width,double height){
        string name=id<0?"drive":"icons";
        if(!ArtCache.TryGetValue(name,out var source)){
            var pic=new BitmapImage();
            pic.BeginInit();pic.CacheOption=BitmapCacheOption.OnLoad;pic.UriSource=new Uri("pack://application:,,,/Assets/"+name+".png");
            pic.DecodePixelWidth=id<0?820:860;pic.EndInit();pic.Freeze();source=pic;ArtCache[name]=pic;
        }
        if(id>=0){
            int n=source.PixelWidth/2;source=new CroppedBitmap(source,new(n*(id%2),n*(id/2),n,n));source.Freeze();
        }
        var image=new Image{Source=source,Width=width,Height=height,Stretch=Stretch.Uniform,IsHitTestVisible=false};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);return image;
    }
    Button Btn(string text,Action click,string kind="Btn",string? glyph=null,string id=""){
        double size=kind=="Primary"?15:14;
        var btn=new Button{Style=StyleOf(kind),Content=text,FontSize=size}.Named(id,text);
        if(glyph!=null)btn.Content=Line(Glyph(glyph,16,kind=="Primary"?"#FFFFFF":"Blue").Margin(r:9),Txt(text,size,kind=="Primary"?"#FFFFFF":kind=="Link"?"Blue":"Ink"));
        btn.Click+=(_,_)=>click();return btn;
    }
    Button Link(string label,Action go,string id="",string? glyph=null)=>Btn(label,go,"Link",glyph,id);
    Button Main(string label,Action go,string id="",string? glyph=null)=>Btn(label,go,"Primary",glyph,id);
    CheckBox Check(string caption,bool? selected,Action<bool> changed,string id="",bool toggle=false){
        var b=new CheckBox{Content=caption,IsChecked=selected,VerticalAlignment=VerticalAlignment.Center}.Named(id,caption);
        if(toggle)b.Style=StyleOf("Switch");
        b.Click+=(_,_)=>changed(b.IsChecked==true);
        return b;
    }
    FrameworkElement Switcher(string[] labels,int selected,Action<int> select,string prefix){
        var g=new UniformGrid{Rows=1,Columns=labels.Length};
        for(int i=0;i<labels.Length;i++){
            int tab=i;var b=Btn(labels[i],()=>select(tab),"Link",null,prefix+i);
            b.MinHeight=34;b.Padding=new Thickness(11,4,11,4);b.FontWeight=FontWeights.Normal;
            b.Foreground=B(i==selected?"Blue":"Mute");b.Background=B(i==selected?"Panel":"#00000000");
            b.BorderBrush=B(i==selected?"Edge":"#00000000");g.Children.Add(b);
        }
        var track=Box(g,"Track",3,10);track.VerticalAlignment=VerticalAlignment.Center;return track;
    }
    FrameworkElement Tabs(string[] labels,int selected,Action<int> select,string prefix){
        var panel=Line();
        for(int i=0;i<labels.Length;i++){
            int tab=i;var b=Link(labels[i],()=>select(tab),prefix+i);
            b.Foreground=B(i==selected?"Blue":"Mute");b.FontSize=15;b.FontWeight=FontWeights.Normal;
            b.Padding=new Thickness(5,3,5,8);
            var marker=new Border{BorderBrush=B(i==selected?"Blue":"#00000000"),BorderThickness=new(0,0,0,2.5),Child=b};
            panel.Children.Add(marker.Margin(r:24));
        }
        return Stack(panel,Rule());
    }
    TextBox SearchBox(string text,string placeholder,Action<string> onChange,string id){
        var b=new TextBox{Text=text,Height=40,FontSize=14,Padding=new(36,6,12,6)}.Named(id,placeholder);
        b.Tag=placeholder;b.TextChanged+=(_,_)=>onChange(b.Text.Trim());return b;
    }
    static Grid SearchField(TextBox box){
        var g=new Grid();g.Children.Add(box);
        var icon=Glyph("Find",16,"Mute").Margin(12);icon.HorizontalAlignment=HorizontalAlignment.Left;icon.IsHitTestVisible=false;g.Children.Add(icon);
        var placeholder=Txt((string)box.Tag,14,"Mute").Margin(37);placeholder.IsHitTestVisible=false;g.Children.Add(placeholder);
        void Update()=>placeholder.Visibility=box.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        box.TextChanged+=(_,_)=>Update();Update();return g;
    }
    static ComboBox Choices<TItem>(IEnumerable<TItem> items,int index,string id,string label){
        return new ComboBox{ItemsSource=items.ToList(),SelectedIndex=index,MinHeight=39}.Named(id,label);
    }
    static FrameworkElement DataRow(string icon,string title,UIElement end,string? note=null,string bg="HintBlue",string fg="Blue"){
        var left=Stack(Txt(title,15,"Ink"));
        if(note!=null)left.Children.Add(Txt(note,13,"Mute",false,true).Margin(t:3));
        left.VerticalAlignment=VerticalAlignment.Center;
        var pair=Pair(Before(Badge(icon,bg,fg).Margin(r:14),left.Margin(r:14)),end);
        pair.MinHeight=60;
        return Stack(pair,Rule());
    }
}
