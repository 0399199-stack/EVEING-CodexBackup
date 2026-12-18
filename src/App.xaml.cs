using System.Windows;

namespace CodexVault;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
#if !VERIFY_UI
        DispatcherUnhandledException+=(_,args)=>{
            MessageBox.Show(T("操作没有完成。请检查磁盘和文件后重试。","The operation could not be completed.")+"\n\n"+Friendly(args.Exception),T("Codex 备份助手","Codex Backup Assistant"),MessageBoxButton.OK,MessageBoxImage.Warning);
            args.Handled=true;
        };

        MainWindow=new MainWindow();
        if(e.Args is ["--start-after-login"])MainWindow.WindowState=WindowState.Minimized;
        MainWindow.Show();
#else
        SmokeUi.Start(this,e.Args);
#endif
    }
}
