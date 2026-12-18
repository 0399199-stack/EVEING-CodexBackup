using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace CodexVault;

public partial class MainWindow
{
    // Follow Windows, light, dark. Only the app preference is written.
    static bool UseDark(int choice){
        if(choice!=0)return choice==2;
        try{using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");return key?.GetValue("AppsUseLightTheme") is 0;}
        catch(Exception e)when(e is UnauthorizedAccessException or IOException or System.Security.SecurityException){return false;}
    }
    bool dark;
    static readonly (string Name,string Light,string Dark)[] colors=[
        ("Ink","#10233F","#EDF3FC"),("Mute","#526782","#A9BCD3"),("Blue","#125ADB","#89B9FF"),
        ("Action","#125ADB","#2065DB"),("Rule","#DBE5F1","#2C3B50"),("Edge","#CFDAE9","#3B506A"),
        ("Red","#B1373C","#FF979C"),("Green","#08745C","#55D9B6"),("Amber","#98550B","#F6BE71"),
        ("Paper","#FFFFFF","#121A27"),("Panel","#FFFFFF","#1A2637"),("Side","#F4F7FC","#0E1521"),
        ("Soft","#F6F9FE","#172232"),("Banner","#EFF5FF","#192C47"),("Track","#EAF0F8","#0D1521"),
        ("Hover","#E9EFF7","#243247"),("Pick","#E1EDFF","#203C64"),("Chosen","#104FBE","#A6CDFF"),
        ("NavInk","#304761","#C6D3E5"),("Quiet","#425875","#C0CFE2"),("ScrollThumb","#C4D1E1","#43536B"),
        ("Tint","#101E488A","#16B5DAFF"),("Press","#3420436F","#25A4C2EF"),("Veil","#59324662","#92050B13"),
        ("HintBlue","#E9F1FF","#1A304F"),("HintGreen","#DFF8F1","#123C39"),("HintAmber","#FFF2DD","#3F3020"),
        ("Sky","#E6F6FF","#14364B"),("SkyInk","#0379AF","#76CDFF"),("FolderTint","#DCEEFF","#234264")
    ];
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int bytes);
    void TitleTheme(){
        int value=dark?1:0;
        var handle=new WindowInteropHelper(this).Handle;
        if(handle!=IntPtr.Zero)DwmSetWindowAttribute(handle,20,ref value,sizeof(int));
    }
    void ApplyTheme(){
        dark=UseDark(prefs.Theme);
        foreach(var (name,light,night) in colors){
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark?night:light));brush.Freeze();
            Application.Current.Resources[name]=brush;
        }
        TitleTheme();
    }
    void ThemeChanged(int choice){
        prefs.Theme=choice;Save();
        ApplyTheme();BuildSidebar();Render();
    }
}
