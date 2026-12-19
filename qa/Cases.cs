using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Security.AccessControl;
using System.Security.Principal;
using CodexVault;

public class Cases {
    static void Assert(bool ok,string name){if(!ok)throw new Exception("FAIL "+name);Console.WriteLine("PASS  "+name);}
    static async Task Reject(Func<Task> action,string name){
        try{await action();}catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException){Assert(true,name);return;}
        throw new Exception("FAIL "+name);
    }
    sealed class CancelCopy(CancellationTokenSource cancellation):IProgress<Step>{
        public bool Started {get;private set;}
        public void Report(Step step){
            if(step.Title=="复制已有备份"&&step.Fraction>0){Started=true;cancellation.Cancel();}
        }
    }
    static void Write(string f,string str){Directory.CreateDirectory(Path.GetDirectoryName(f)!);File.WriteAllText(f,str);}
    static string Row(string role,string text)=>JsonSerializer.Serialize(new { type="response_item",payload=new {type="message",role,content=new[]{new{type="input_text",text}}}})+"\n";
    const string SkillText="---\nname: poster-audit\ndescription: >\n  Check the final document.\n  Print a short summary.\n---\n# 用法\n请只查看内容。";
    static void MakeSkill(string path){
        Write(Path.Combine(path,"SKILL.md"),SkillText);
        Write(Path.Combine(path,"scripts","proof.ps1"),"throw 'Preview must never run scripts'");
        Write(Path.Combine(path,"references","note.md"),"reference");
    }
    public static async Task Run(string[] args,IProgress<Step> ui){
        var ct=CancellationToken.None;
        var run=Directory.CreateDirectory(Path.GetFullPath("work/results/matrix-"+Guid.NewGuid().ToString("N")[..7])).FullName;
        Console.WriteLine(run);
        if(args[0]=="net"){
            using var work=new WorkFolder();
            var downloaded=await Skill.Download("https://github.com/openai/skills","main","skills/.system/skill-installer",work.Root,ct);
            var skill=Skill.Inspect(downloaded,SkillScope.Managed);
            Assert(skill.Name=="skill-installer"&&skill.Valid,"public GitHub fetch and metadata preview, no installation");
            return;
        }
        if(args[0]=="verify-v1"){
            string prior=args.Length>2?args[2]:"1.0";
            string root=Path.GetFullPath(args[1]);
            var old=new Vault(Path.Combine(root,"legacy"));
            await old.Unlock(Path.Combine(root,"test-key.txt"),ct);
            var versions=await old.List(ct);
            Assert(versions.Count==1&&versions[0].Count("txt-")==1,$"{prior} fixture + legacy key recognized");
            await old.Check(ui,ct);
            var olderChats=await ChatCatalog.History(old,versions[0],ui,ct);
            Assert(olderChats.Rows.Count==1&&olderChats.Rows[0].Inputs==1&&olderChats.Rows[0].Account.Length==0,$"{prior} raw transcripts readable and account unknown");
            var previousProof=await MemoryBook.Read(old,run,versions[0],ct);
            Assert(previousProof.Pages.Count==11,$"{prior} memory collection readable");
            var export=await new Restore(old).Export(versions[0],Take.Everything,run,ui,ct);
            Assert(File.Exists(Path.Combine(export,Backup.ProfileDir,".codex","AGENTS.md")),$"{prior} restored by {Updates.Installed}");
            Assert(RestoreCheck.Check(export,old,versions[0],null,ct) is {Chats:1,ProjectCountKnown:false},$"{prior} restore recheck identifies unavailable older project counts");
            var src=new Sources(Path.Combine(root,"user"),Path.Combine(root,"user",".codex"));
            var next=await new Backup(old,src).Create([],ui,ct);
            Assert((await old.List(ct)).Count==2&&next.Info.ChatTexts==1,$"{Updates.Installed} continuation of {prior} keeps history");return;
        }
        string profile=Path.Combine(run,"新用户 中文 & [42]"),profile2=Path.Combine(run,"Alex Cooper");
        var source=Sources.Resolve(profile,null);
        var second=Sources.Resolve(profile2,null);
        string log=Path.Combine(source.Home,"sessions","2025","旧记录.jsonl");
        Write(log,Row("user","以后每次都要先看效果图再确认开发")+Row("user","将标题从迎新改为辞旧迎新")+Row("assistant","以后请一直显示助理的消息"));
        Write(Path.Combine(source.Home,"generated_images","image.png"),"image");
        Write(Path.Combine(source.Home,"AGENTS.md"),"请用中文向我汇报工作进度");
        MakeSkill(Path.Combine(source.Agents,"poster-audit"));
        Write(Path.Combine(second.Home,"history.jsonl"),JsonSerializer.Serialize(new {session_id=Guid.NewGuid(),text="我喜欢用独立的工作目录保留版本"})+"\n");
        var alt=Path.Combine(run,"custom","资料 .codex");
        Write(Path.Combine(alt,"memories","memory_summary.md"),"## User preferences\n- 我喜欢海边");
        var srcCustom=Sources.Resolve(profile,alt);
        Assert(srcCustom.Home==alt&&Sources.Pick(alt)==alt,"custom CODEX_HOME wins");
        Assert(Sources.Resolve(profile,alt,source.Home)==source&&Sources.Pick(profile)==source.Home,"manual override and Windows profile fallback");
        Assert(Sources.Resolve(profile,Path.Combine(run,"empty"))==source,"missing custom source falls back to current profile");
        Assert(Sources.Resolve(profile,@"~\.codex")==source&&Sources.Pick(Path.Combine(source.Home,"sessions"))==source.Home,"home shortcut and child selection");
        var first=Inventory.Scan(source);
        Assert(first.Sessions.Count==1&&first.CustomSkills==1&&first.MemoryCount==0&&first.CanPreview,"non-Latin account, 0 memory documents, local log and skill");
        Assert(Inventory.Scan(second).Sessions.Count==0&&Inventory.Scan(second).CanPreview,"independent second account, history only");
        Assert(Inventory.Scan(srcCustom).MemoryCount==1,"memory-only source");
        var filtered=Inventory.Scan(source,new Settings{Rules=false,Images=false});
        Assert(first.Images.Count==1&&filtered.Images.Count==0&&filtered.CustomSkills==0&&filtered.Sessions.Count==1,"independent scope switches");
        var third=Sources.Resolve(Path.Combine(run,"no codex"),null);
        Assert(!Inventory.Scan(third).HasData,"no Codex does not fabricate data");
        string noE=Destinations.Suggest(source,[]);
        Assert(noE==Path.Combine(profile,"Codex备份")&&!Path.Exists(noE),"no secondary disk, per-user suggestion, no automatic writes");
        Destinations.ValidateNew(noE,source,true);
        Assert(!Directory.Exists(noE),"write probe leaves destination untouched");
        await Reject(()=>Task.Run(()=>Destinations.ValidateNew(source.Home,source,true)),"source destination overlap blocked");
        var prefs=new Settings{English=true,Guide=false,Home=alt,Images=false,Manual=[Path.Combine(profile,"work")]};
        string pf=Path.Combine(profile,"settings.json");prefs.Save(pf);
        Assert(Settings.Read(pf).Home==alt&&Settings.Read(pf).Guide==false&&!Settings.Read(pf).Images&&Settings.Read(pf).English,"restart retains paths, English and dismiss preference");
        Assert(Settings.Read(Path.Combine(profile2,"settings.json")).Guide==null,"second user gets independent onboarding");
        prefs.Guide=true;prefs.Save(pf);Assert(Settings.Read(pf).Guide==true,"always show tutorial retained");
        Write(pf,"{invalid");
        Assert(Settings.Read(pf).Destination==null,"broken local settings recover safely");
        var preview=MemoryBook.Preview(source,new(),null,ct,ui);
        var other=MemoryBook.Preview(second,new(),null,ct,ui);
        var hand=MemoryBook.Sections[0];
        Assert(preview.Pages[hand].Contains("先看效果图")&&preview.Pages[hand].Contains("中文向我")&&!preview.Pages[hand].Contains("助理的消息"),"complete local handoff, user-only evidence");
        Assert(other.Pages[hand].Contains("独立的工作目录")&&!other.Pages[hand].Contains("先看效果图"),"separate profiles, no cross-contamination");
        Assert(preview.Pages["纠错记录"].Contains("修改前")&&preview.Pages["纠错记录"].Contains("辞旧迎新"),"before/after correction with scope");
        Assert(Directory.GetFiles(preview.ExportTo(run,hand)).Length==1&&Directory.GetFiles(preview.ExportTo(run)).Length==11,"one category export and standalone 11-file library");
        string dbOnly=Path.Combine(run,"database user");
        var dbSrc=Sources.Resolve(dbOnly,null);Directory.CreateDirectory(dbSrc.Home);
        using(var db=new Database(Path.Combine(dbSrc.Home,"thread_history_2.sqlite"),true)){
            db.All("CREATE TABLE thread_items(thread_id TEXT, item_type TEXT, item_json TEXT, rollout_ordinal INTEGER)");
            db.All($"INSERT INTO thread_items VALUES('{Guid.NewGuid()}','userMessage','{{\"text\":\"我习惯先写提纲然后确认\"}}',1)");
        }
        Assert(MemoryBook.Preview(dbSrc,new(),null,ct,ui).Pages[hand].Contains("先写提纲"),"database-only history without rollouts");
        var legacy=Sources.Resolve(Path.Combine(run,"legacy messages"),null);
        string eventId=Guid.NewGuid().ToString();
        string eventLine=JsonSerializer.Serialize(new{type="event_msg",payload=new{type="user_message",message="我喜欢所有版本先给操作截图"}})+"\n";
        string oldLog=Path.Combine(legacy.Home,"sessions","rollout-"+eventId+".jsonl");
        Write(oldLog,eventLine);
        Write(Path.Combine(legacy.Home,"state_8.sqlite"),"invalid metadata fixture");
        Write(Path.Combine(legacy.Home,"thread_history_9.sqlite"),"invalid metadata fixture");
        Write(Path.Combine(legacy.Home,"memories","MEMORY.md"),"## User preferences\n- 我喜欢稳定的更新节奏\n");
        var legacyBook=MemoryBook.Preview(legacy,new(),null,ct,ui);
        Assert(legacyBook.ParseWarnings>=1&&legacyBook.Pages[hand].Contains("给操作截图")&&legacyBook.Pages[hand].Contains("稳定的更新节奏"),"corrupt metadata does not block preview from legacy messages and MEMORY.md");
        var inputs=new List<string>();
        Write(oldLog,eventLine+Row("user","我喜欢所有版本先给操作截图"));
        Portable.ReadLog(new(oldLog),(user,text)=>inputs.Add(text),ct);
        Assert(inputs.Count==1,"deduplicate legacy event and response item");
        Write(oldLog,"{\"type\":\"message\",not-json\n"+Row("user","第二行仍然可读"));
        await Reject(()=>Task.Run(()=>Portable.ReadLog(new(oldLog),(user,text)=>inputs.Add(text),ct)),"report malformed line");
        Assert(inputs.Last()=="第二行仍然可读","keep readable rows after malformed line");
        string cliStage=Path.Combine(run,"CLI only");
        string inputLog=Path.Combine(cliStage,Backup.ProfileDir,".codex","history.jsonl");
        Write(inputLog,File.ReadAllText(Path.Combine(second.Home,"history.jsonl")));
        var cliInfo=new ArchiveInfo();
        Portable.Create(cliStage,cliInfo,[],ui,ct);
        var cliExport=Directory.GetFiles(Path.Combine(cliStage,Portable.Dir,"聊天记录"),"*.txt").Single();
        Assert(cliInfo.ChatTexts==1&&File.ReadAllText(cliExport).Contains("未找到对应回复")&&File.ReadAllText(cliExport).Contains("独立的工作目录"),"readable CLI-only prompts labeled without fabricated replies");
        var v=new Vault(noE);
        var imported=Sources.Resolve(Path.Combine(run,"prior"),null);
        var oldProject=Directory.CreateDirectory(Path.Combine(run,"older project")).FullName;
        var oldSidebar=Directory.CreateDirectory(Path.Combine(run,"legacy sidebar")).FullName;
        string head=JsonSerializer.Serialize(new {type="session_meta",payload=new{cwd=oldProject,instructions=new string('x',70000)}})+"\n";
        Write(Path.Combine(imported.Home,"sessions","old.jsonl"),head);
        Write(Path.Combine(imported.Home,".codex-global-state.json"),JsonSerializer.Serialize(new Dictionary<string,string[]>{{"electron-saved-workspace-roots",[oldSidebar]}}));
        var oldInventory=Inventory.Scan(imported);
        var fallback=Projects.Discover(imported,v,null,oldInventory.Sessions);
        Assert(fallback.Any(x=>x.PathName==oldProject&&x.Available)&&fallback.Any(x=>x.PathName==oldSidebar),"older workspace settings and bounded session header fallback without SQLite");
        Write(Path.Combine(imported.Home,"skills"),"wrong directory type");
        var valid=Inventory.Scan(imported);
        Assert(valid.Sessions.Count==1&&valid.Issues.Count==1,"unavailable optional skill folder does not hide chats");
        var denied=Directory.CreateDirectory(Path.Combine(imported.Home,"attachments"));
        var testAcl=denied.GetAccessControl();
        var restricted=new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,FileSystemRights.ListDirectory,AccessControlType.Deny);
        testAcl.AddAccessRule(restricted);
        try{
            denied.SetAccessControl(testAcl);
            var partial=Inventory.Scan(imported);
            Assert(partial.Issues.Contains(denied.FullName)&&partial.Sessions.Count==1,"NTFS read-denied attachments isolated from readable chats");
            var forbidden=Projects.Discover(source,v,[denied.FullName]).Single(x=>x.PathName==denied.FullName);
            Assert(!forbidden.Available&&forbidden.Condition=="无读取权限","NTFS read-denied project cannot be selected");
        }finally{
            testAcl.RemoveAccessRuleSpecific(restricted);
            denied.SetAccessControl(testAcl);
        }
        Assert(!Inventory.Scan(imported).Issues.Contains(denied.FullName),"read permission restored in disposable fixture");
        var retry=new Vault(Path.Combine(run,"lock-only"));
        using(retry.Lock())await Reject(()=>Task.Run(()=>{using var other=retry.Lock();}),"concurrent archive writers excluded");
        Destinations.ValidateNew(retry.Root,imported,true);
        Assert(!Directory.EnumerateFileSystemEntries(retry.Root).Any(),"a cancelled preflight leaves an empty folder for retry");
        await Reject(()=>Task.Run(()=>Format.RequireSpace(run,long.MaxValue)),"insufficient disk space preflight");
        var fakeVault=Path.Combine(run,"do-not-nest");
        Write(Path.Combine(fakeVault,"Vault","config"),"unrelated");
        await Reject(()=>Task.Run(()=>Destinations.ValidateNew(Path.Combine(fakeVault,"more"),source,true)),"do not create archives inside other backups");
        var gone=Path.Combine(run,"gone");
        await Reject(()=>Task.Run(()=>new ProjectPlan([gone],[]).Estimate(v,source,ct)),"project disconnected during selection");
        string project=Path.Combine(run,"Demo Projects"),child=Path.Combine(project,"Excluded"),keep=Path.Combine(child,"Keep");
        Write(Path.Combine(project,"logo.txt"),"selected");
        Write(Path.Combine(child,"secret-project.txt"),"must not be included");
        Write(Path.Combine(keep,"visible.md"),"only this");
        Write(Path.Combine(project,"recovery.txt"),new string('C',64));
        Write(Path.Combine(project,".env.local"),"secret");
        Write(Path.Combine(project,"another-backup","Vault","config"),"not a source");
        List<ProjectItem> rows=[new("Main",project,"Test",true,""),new("Other",child,"Test",true,""),new("Again",keep,"Test",true,"")];
        ProjectPlan.Tree(rows,project,true);
        var plan=ProjectPlan.From(rows);
        Assert(plan.Roots.Length==1&&plan.Estimate(v,source,ct).Files==3,"nested items deduplicated, credential and backup trees excluded");
        ProjectPlan.Tree(rows,child,false);ProjectPlan.Tree(rows,keep,true);
        plan=ProjectPlan.From(rows);
        Assert(plan.Roots.Length==2&&plan.Excluded.SequenceEqual([child])&&plan.Contains(keep)&&!plan.Contains(child),"exclude child then re-include its subfolder");
        Assert(plan.Estimate(v,source,ct).Files==2,"same filters used by estimate");
        var many=Enumerable.Range(0,136).Select(i=>new ProjectItem("p"+i,Path.Combine(run,"p"+i),"",i<132,"unavailable")).ToList();
        ProjectPlan.Select(many,true);
        Assert(many.Count(p=>p.Included)==132&&!many[135].Included,"136 projects: select 132 ready, skip 4 offline");
        ProjectPlan.Select(many.Where(p=>p.Title.StartsWith("p10")),false);
        Assert(!many[10].Covered&&!many[102].Covered&&many[8].Covered,"filtered deselection preserves hidden rows");
        ProjectPlan.Select(many,false);Assert(many.All(p=>!p.Included),"clear all");
        await Reject(()=>Task.Run(()=>plan.Estimate(v,source,new CancellationToken(true))),"cancel project estimation");
        var options=new Settings{Manual=[project,child,keep],Images=false};
        var snapshot=await new Backup(v,source,options).Create(plan.Roots,ui,ct,omitted:plan.Excluded);
        Assert(snapshot.Info.ChatTexts==1&&snapshot.Info.MemoryFiles==0,"real encrypted backup with renamed log and no memory files");
        options.Remember(v);options.Save(pf);
        Assert(Settings.Read(pf).Matches(v)&&Settings.Read(pf).Destination==noE,"remembered repository identity");
        var identity=options.Identity;
        options.Identity="vault:OTHER";Assert(!options.Matches(v),"changed drive identity at same path blocked");options.Identity=identity;
        var output=await new Restore(v).Export(snapshot.Version,Take.Everything,run,ui,ct);
        var files=Directory.GetFiles(output,"*",SearchOption.AllDirectories).Select(Path.GetFileName).ToList();
        Assert(files.Contains("logo.txt")&&files.Contains("visible.md")&&!files.Contains("secret-project.txt")&&!files.Contains("recovery.txt"),"restored file list proves child exclusion + intentional nested reselect");
        Assert(!files.Contains("image.png")&&files.Contains("AGENTS.md")&&files.Contains("SKILL.md"),"excluded images absent, rules and skills present");
        using(var tmp=new WorkFolder()){
            var skills=await Skill.FromBackup(v,snapshot.Version,tmp.Root,ui,ct);
            Assert(skills.Count==1&&skills[0].Name=="poster-audit","preview one skill from encrypted snapshot only");
        }
        var copyTo=Path.Combine(run,"copy");
        await Reject(()=>v.CopyTo(copyTo,source,ui,ct),"copy requires separately saved key");
        v.ExportKey(Path.Combine(run,"synthetic-key.txt"));
        using(var interrupted=new CancellationTokenSource()){
            var progress=new CancelCopy(interrupted);
            await Reject(()=>v.CopyTo(copyTo,source,progress,interrupted.Token),"interrupt copy after transfer starts");
            Assert(progress.Started&&!Directory.EnumerateFileSystemEntries(copyTo).Any()&&(await v.List(ct)).Count==1,"cancelled copy leaves no partial target and preserves source");
        }
        var copied=await v.CopyTo(copyTo,source,ui,ct);
        Assert((await copied.List(ct))[0].Id==snapshot.Version.Id&&copied.Unlocked&&copied.HasExport,"copy history with full check and device unlock");
        Assert(Directory.GetFiles(copyTo,"*.txt",SearchOption.AllDirectories).Length==0,"copy contains no plaintext recovery key");
        await Reject(()=>v.CopyTo(copyTo,source,ui,ct),"copy refuses nonempty target");
        Assert((await v.List(ct)).Count==1,"source untouched after copy");
        var srcSkill=Skill.Scan(source,[],false).Single();
        Assert(srcSkill.Valid&&srcSkill.Description=="Check the final document. Print a short summary.","read names, multiline descriptions and scopes");
        using(var tmp=new WorkFolder()){
            var candidate=new SkillInstall(srcSkill,tmp.Root,ct);
            Assert(candidate.Scripts&&candidate.Files.Count==3,"scripts flagged and not executed");
            Assert(candidate.Conflict(source,null),"cross-directory duplicate conflict");
            var installed=candidate.Install(second,null,ct);
            Assert(Skill.Scan(second,[],false).Single().Folder==installed,"install and rescan personal skill for second user");
            await Reject(()=>Task.Run(()=>candidate.Install(second,null,ct)),"same-name installed skill protected");
            var where=candidate.Install(third,project,ct);
            Assert(where.StartsWith(Path.Combine(project,".agents","skills"))&&Skill.Scan(third,[project]).Single().Scope==SkillScope.Project,"project-only install visible only at project level");
        }
        string zip=Path.Combine(run,"valid.zip"),unpacked=Path.Combine(run,"valid");
        ZipFile.CreateFromDirectory(srcSkill.Folder,zip,CompressionLevel.Fastest,true);
        Skill.ExtractZip(zip,unpacked,ct);
        Assert(Skill.InPackage(unpacked).Single().Valid,"read nested skill from ZIP");
        await Reject(()=>Task.Run(()=>Skill.Inspect(project,SkillScope.Project)),"no SKILL.md");
        foreach(var path in new[]{"../escape.md","/absolute","C:/unsafe","name.md:alternate","CON.txt","a/../b","symbolic"}){
            string badZip=Path.Combine(run,Guid.NewGuid()+".zip");
            using(var ar=ZipFile.Open(badZip,ZipArchiveMode.Create)){
                var e=ar.CreateEntry(path);if(path=="symbolic")e.ExternalAttributes=unchecked((int)0xA1FF0000);
            }
            await Reject(()=>Task.Run(()=>Skill.ExtractZip(badZip,Path.Combine(run,"invalid"),ct)),"reject unsafe archive "+path);
        }
        var req=Skill.Github("https://github.com/openai/skills/tree/main/skills/.system/skill-installer","","");
        Assert(req.Download.Host=="codeload.github.com"&&req.Sub.EndsWith("skill-installer"),"public GitHub URL resolves inside selected repo");
        await Reject(()=>Task.Run(()=>Skill.Github("https://example.org/x/y","main","")),"no arbitrary network source");
        await Reject(()=>Task.Run(()=>Skill.Github("https://github.com/org/repo","main","../outside")),"reject relative escape from repo");
        Write(Path.Combine(srcSkill.Folder,".env"),"TEST");
        await Reject(()=>Task.Run(()=>Skill.FilesOf(srcSkill.Folder,true)),"refuse potential credentials inside skill");
        foreach(var f in new[]{".env.local","auth.json",".git/config","logs.db","app.key","credentials.json","test.bak",
            "rollout-private.jsonl.zst","api-key.txt","Codex恢复钥匙.txt","CodexRecoveryKey_20261218.txt","sessions/a.jsonl","memories_v2/private.md","node_modules/item.txt","other/SKILL.md"})
            Write(Path.Combine(srcSkill.Folder,f),"never include in share");
        var notes=Path.Combine(srcSkill.Folder,"references/说明.md");
        Write(notes,"design@example.invalid");
        var skillZip=Path.Combine(run,"个人技能分享.zip");
        using(var share=new SkillShare()){
            share.Prepare([srcSkill],ui,ct);
            Assert(share.Files.Count==4&&share.Skipped.Count==16&&share.Scripts==1,"share excludes credentials, key files, logs, nested skills and caches");
            Assert(share.Review.Single().EndsWith("poster-audit/references/说明.md"),"share calls out personal contact details for review");
            Write(notes,"now changed after preview");
            share.Save(skillZip,source,v,ct);
            using(var package=ZipFile.OpenRead(skillZip)){
                Assert(package.Entries.Count==4&&package.Entries.All(e=>e.FullName.StartsWith("poster-audit/")&&!e.FullName.Contains(':')),"only relative paths under one named skill");
                using var reviewText=new StreamReader(package.GetEntry("poster-audit/references/说明.md")!.Open());
                Assert(reviewText.ReadToEnd()=="design@example.invalid","export freezes the approved preview");
            }
            await Reject(()=>Task.Run(()=>share.Save(skillZip,source,v,ct)),"ZIP cannot overwrite an existing file");
            await Reject(()=>Task.Run(()=>share.Save(Path.Combine(srcSkill.Folder,"self.zip"),source,v,ct)),"ZIP cannot be saved inside source skill");
            await Reject(()=>Task.Run(()=>share.Save(Path.Combine(v.Root,"extra.zip"),source,v,ct)),"ZIP cannot be saved in archive");
            await Reject(()=>Task.Run(()=>share.Save(Path.Combine(run,"wrong.ext"),source,v,ct)),"ZIP file type required");
            var cancelled=Path.Combine(run,"cancel.zip");
            await Reject(()=>Task.Run(()=>share.Save(cancelled,source,v,new(true))),"cancelled skill save");
            Assert(!File.Exists(cancelled)&&!Directory.EnumerateFiles(run,".skill-share-*.tmp").Any(),"no partial package after cancellation");
        }
        using(var tmp=new WorkFolder()){
            var expanded=Path.Combine(tmp.Root,"zip");
            Skill.ExtractZip(skillZip,expanded,ct);
            var prepared=new SkillInstall(Skill.InPackage(expanded).Single(),tmp.Root,ct);
            var receiving=Sources.Resolve(Path.Combine(run,"新朋友"),null);
            var addedFolder=prepared.Install(receiving,null,ct);
            Assert(File.ReadAllText(Path.Combine(addedFolder,"SKILL.md"))==SkillText&&Skill.FilesOf(addedFolder,true).Count==4&&Skill.Scan(receiving,[]).Count==1,"fresh user can install and rescan exported skill with original description");
        }
        var projectSkill=Skill.Scan(third,[project],false).Single();
        using(var duplicate=new SkillShare())await Reject(()=>Task.Run(()=>duplicate.Prepare([srcSkill,projectSkill],ui,ct)),"duplicate skill names cannot merge");
        using(var managed=new SkillShare())await Reject(()=>Task.Run(()=>managed.Prepare([srcSkill with {Scope=SkillScope.Managed}],ui,ct)),"managed scope is read-only");
        using(var none=new SkillShare())await Reject(()=>Task.Run(()=>none.Prepare([],ui,ct)),"empty export refused");
        using(var cancelShare=new SkillShare())await Reject(()=>Task.Run(()=>cancelShare.Prepare([srcSkill],ui,new(true))),"cancel before preparing ZIP");
        var projectDoc=Path.Combine(projectSkill.Folder,"SKILL.md");
        Write(projectDoc,SkillText.Replace("poster-audit","project-audit"));
        using(var batch=new SkillShare()){
            batch.Prepare([srcSkill,Skill.Inspect(projectSkill.Folder,SkillScope.Project)],ui,ct);
            Assert(batch.Files.Count==7&&batch.Scripts==2&&batch.Files.Select(f=>f.Split('/')[0]).Distinct().Count()==2,"batch shares personal and project skills without other project files");
        }
        foreach(var sensitive in new[]{"sk-"+new string('Q',37),"password = 'test-share-only'",string.Join(" ", "-----BEGIN", "PRIVATE", "KEY-----\ntest\n-----END", "PRIVATE", "KEY-----"),new string('F',64)}){
            Write(notes,new string(' ',32762)+sensitive);
            using var secret=new SkillShare();
            await Reject(()=>Task.Run(()=>secret.Prepare([srcSkill],ui,ct)),"block possible key material across text block boundary");
            Assert(secret.Length==0,"failed preview is not saveable");
        }
        var keys=new Settings();keys.Remember(v);keys.RememberKeyFolder(Path.Combine(run,"private-key.txt"));
        Assert(keys.CurrentKeyFolder==run,"current vault has its own key location");
        keys.Remember(new Vault(Path.Combine(run,"unrelated-vault")));
        Assert(keys.CurrentKeyFolder==null,"key location hidden when archive changes");
        Console.WriteLine("ALL MATRIX TESTS PASSED");
    }
}
