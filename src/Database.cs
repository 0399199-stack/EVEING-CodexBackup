using System.Runtime.InteropServices;

namespace CodexVault;

// Windows' built-in SQLite. The source connection is always read-only.
internal sealed class Database : IDisposable
{
    const string Lib="winsqlite3.dll";
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db,int millis);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close_v2(IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)] string sql,int n,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr stmt,int i);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_backup_init(IntPtr dest,string name,IntPtr source,string sourceName);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_step(IntPtr backup,int pages);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_remaining(IntPtr backup);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_pagecount(IntPtr backup);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_finish(IntPtr backup);

    readonly IntPtr db;
    readonly string name;
    public Database(string path,bool write=false)
    {
        name=Path.GetFileName(path);
        if(sqlite3_open_v2(path,out db,write?6:1,IntPtr.Zero)!=0)
        {
            var error=Error();Dispose();throw error;
        }
        sqlite3_busy_timeout(db,6000);
        All("PRAGMA trusted_schema=OFF");
    }
    IOException Error()=>new("读取 "+name+" 失败。"+Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
    public IEnumerable<string[]> Rows(string sql)
    {
        if(sqlite3_prepare_v2(db,sql,-1,out var s,IntPtr.Zero)!=0)throw Error();
        try{
            int width=sqlite3_column_count(s),status;
            while((status=sqlite3_step(s))==100) {
                var row=new string[width];
                for(int i=0;i<width;i++)row[i]=Marshal.PtrToStringUTF8(sqlite3_column_text(s,i))??"";
                yield return row;
            }
            if(status!=101)throw Error();
        }finally{sqlite3_finalize(s);}
    }
    public List<string[]> All(string sql)=>Rows(sql).ToList();
    public bool Table(string name)=>All($"SELECT 1 FROM sqlite_master WHERE type='table' AND name='{name}'").Count>0;
    public void Dispose()=>sqlite3_close_v2(db);

    // Only run on a private staging copy. Retain project assignments, never device pairing or resume settings.
    internal static void LimitToPortableSettings(string folder)
    {
        if(!Directory.Exists(folder))return;
        foreach(var file in Directory.EnumerateFiles(folder,"*.sqlite")){
            string name=Path.GetFileName(file);
            bool global=name==".codex-global-state.sqlite";
            if(!global&&!name.StartsWith("state_"))continue;
            using var db=new Database(file,true);
            db.All("PRAGMA secure_delete=ON");
            if(global){
                if(!db.Table("settings"))throw new InvalidDataException("本机项目数据库格式改变，已停止处理。");
                db.All("DELETE FROM settings WHERE key NOT IN ('local-projects','thread-project-assignments')");
            }
            else if(db.Table("remote_control_enrollments"))db.All("DELETE FROM remote_control_enrollments");
            db.All("VACUUM");
            db.All("PRAGMA wal_checkpoint(TRUNCATE)");
        }
    }

    public static void Snapshot(string from,string to, Action<double> progress,CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        using var src=new Database(from);
        using var dst=new Database(to,true);
        // A read transaction pins the WAL view during the incremental copy.
        src.All("BEGIN");
        src.All("SELECT count(*) FROM sqlite_master");
        IntPtr backup=sqlite3_backup_init(dst.db,"main",src.db,"main");
        if(backup==IntPtr.Zero)throw dst.Error();
        int rc;
        try {
            int retries=0,step;
            do{
                ct.ThrowIfCancellationRequested();
                step=sqlite3_backup_step(backup,2048);
                if((step==5||step==6)&&retries++<40){Thread.Sleep(150);continue;}
                if(step!=0 && step!=101)throw dst.Error();
                progress(1-sqlite3_backup_remaining(backup)/(double)Math.Max(1,sqlite3_backup_pagecount(backup)));
            }while(step!=101);
        }finally{rc=sqlite3_backup_finish(backup);}
        if(rc!=0)throw dst.Error();
        src.All("ROLLBACK");
        dst.All("PRAGMA wal_checkpoint(TRUNCATE)");
        if(dst.All("PRAGMA schema_version").Count!=1)throw dst.Error();
    }
}
