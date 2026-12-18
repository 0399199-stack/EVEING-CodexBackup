using System.Text.RegularExpressions;
namespace CodexVault;

internal static class L
{
    internal static bool English {get;set;}
    public static string T(string cn,string en)=>English?en:cn;
    public static string CountEn(int n,string singular)=>$"{n:N0} {singular}"+(n==1?"":"s");
    static bool Han(string text)=>Regex.IsMatch(text,@"[\u4e00-\u9fff]");
    public static string ProgressName(string title)=>!English?title:title switch{
        "Preparing skill ZIP"=>title,"检查本机数据"=>"Checking local data","统计工程大小"=>"Measuring projects","复制已有备份"=>"Copying archive",
        "保存数据库快照"=>"Saving databases","更新个人 AI 记忆库"=>"Updating AI memory","整理换账号资料"=>"Organizing chats",
        "加密增量备份"=>"Encrypting changes","检查备份"=>"Checking backup","备份完成"=>"Backup completed","完整校验"=>"Verifying archive",
        "保存个人修订"=>"Saving changes","提取并逐个校验"=>"Extracting and verifying","整理恢复目录"=>"Preparing recovered files","核对提取内容"=>"Checking extracted files",
        "读取备份"=>"Reading backup","已提取到独立文件夹"=>"Extraction complete","导入本机资料"=>"Importing local data",
        "核对新电脑的路径"=>"Checking new paths","本机资料已导入"=>"Import complete",_=>"Working"};
    public static string ProgressDetail(string detail)=>English&&detail=="正在核对备份版本和数据包…"?"Listing versions and data packs…":
        English&&detail=="正在读取备份库中的每个数据块…"?"Reading and verifying all backup data…":
        English&&detail=="校验所有版本的数据块"?"Reading every backup version…":!English||!Han(detail)||Settings.LocalPath(detail)?detail:
        detail.Contains("个文件")?string.Join(" · ",Regex.Matches(detail,@"[\d,.]+\s*(?:[KMGTP]iB|B)?").Select(x=>x.Value))+" files":"Keep your drive connected.";
    public static string Friendly(Exception e)
    {
        if(e is UnauthorizedAccessException)return T("没有访问权限。请选择当前用户可以访问的文件夹。","Access denied. Choose a folder your Windows profile can access.");
        if(e is DirectoryNotFoundException)return T("找不到文件夹，请检查磁盘和路径。","Folder unavailable. Check the drive and path.");
        if(e is System.Net.Http.HttpRequestException)return T("无法访问 GitHub，请检查连接，或使用本地 ZIP 文件。","Cannot reach GitHub. Check the connection or use a local ZIP.");
        if(e is OperationCanceledException)return T("操作已取消或超时。","Cancelled or timed out.");
        string s=e.Message;
        if(!English||!Han(s))return s;
        bool Any(params string[] words)=>words.Any(s.Contains);
        if(Any("同名技能"))return "A skill with this name already exists. Nothing was overwritten.";
        if(Any("SKILL.md"))return "Choose a skill with a valid SKILL.md, including a name and description.";
        if(Any("压缩","长度异常","链接","越界","相对路径","超出目标"))return "Invalid path, link or archive. Choose a local folder or an intact package.";
        if(Any("空间不足"))return "Not enough free space. Check both the temporary and backup drives.";
        if(Any("私密","凭据","敏感"))return "Remove possible credentials or sensitive text first.";
        if(Any("大","过多","层级","6000"))return "This item exceeds size or file limits. Select a smaller item.";
        if(Any("工程目录无效","分开放置","位置重叠","以外","原备份以外"))return "Choose a separate folder outside your data, recovery keys and backup location.";
        if(Any("目录没有","没有找到符合"))return "No matching files were found in this version or folder.";
        if(Any("记忆已有更新"))return "A newer version exists. Open the latest version and try again.";
        if(Any("另存钥匙","钥匙需要"))return "Save your recovery key in a separate location first.";
        if(Any("钥匙","解锁"))return "Check that your recovery key matches this backup.";
        if(Any("请先完全退出"))return "Quit Codex, related terminals and editor extensions before importing.";
        if(Any("已有 Codex","默认 Codex"))return "Import requires an empty default Codex profile. Extract a separate copy instead.";
        if(Any("备份版本","校验","不完整","备份编号","索引","异常","配置","备份清单"))return "Verification failed. Keep the original backup and check your version and files.";
        if(Any("空文件夹","其他文件"))return "Choose an empty folder or open an existing backup.";
        if(Any("磁盘","盘符","本地","路径"))return "Check the drive and select an accessible local folder.";
        if(Any("GitHub","仓库"))return "Check the public GitHub URL, revision and subfolder or use a ZIP file.";
        if(Any("使用中","锁定"))return "This backup is in use. Please try again later.";
        if(Any("技能"))return "Verify the source, files and target of this skill.";
        if(Any("Vault"))return "Select a folder containing Vault.";
        if(Any("记忆","资料","Codex"))return "Check the Codex source or choose your data folder manually.";
        return "Check the selected folder, permissions and free space. The task did not complete.";
    }
}
