using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

// Run under the Windows CLR 4 runtime, independently of Git and WebView2.
internal static class Setup {
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\PartTree";
    static readonly string Version=Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
    static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Root=Path.Combine(Local,@"Programs\PartTree");
    static readonly string Exe="PartTree-NAS-"+Version+".exe";
    static readonly string Menu=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"PartTree.lnk");
    static readonly string Self=Assembly.GetExecutingAssembly().Location;
    static readonly string Maintenance=Path.Combine(Root,"PartTree-Setup.exe");
    static readonly string[] GitDirs={Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Path.Combine(Local,"Programs")};
    static bool Browser(){
        const string suffix=@"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        foreach(var path in new[]{@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\",@"HKEY_CURRENT_USER\SOFTWARE\",@"HKEY_LOCAL_MACHINE\SOFTWARE\"}){
            System.Version v;
            if(System.Version.TryParse(Registry.GetValue(path+suffix,"pv","") as string,out v)&&v.Major>0)return true;
        }
        return false;
    }
    static bool[] Detect(){
        return new[]{
            Environment.Is64BitOperatingSystem && String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432")??Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"),"AMD64",StringComparison.OrdinalIgnoreCase),
            Convert.ToInt32(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full","Release",0))>=528040,
            Browser(),
            GitDirs.Any(d=>File.Exists(Path.Combine(d,@"Git\cmd\git.exe"))),
            GitDirs.Any(d=>File.Exists(Path.Combine(d,@"Git\mingw64\bin\git-credential-manager.exe"))||File.Exists(Path.Combine(d,@"Git\mingw64\libexec\git-core\git-credential-manager.exe")))
        };
    }
    static void EnsureFolder(string dir){
        Directory.CreateDirectory(dir);
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("安装目录包含链接，请检查 "+dir);
    }
    static void ReplaceFile(Stream source,string path){
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))source.CopyTo(output);
        try{
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static void Package(string root,bool remove){
        EnsureFolder(root);
        using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("package.zip"))
        using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
            if(zip.GetEntry(Exe)==null)throw new InvalidDataException("缺少主程序");
            foreach(var entry in zip.Entries){
                var file=Path.GetFullPath(Path.Combine(root,entry.FullName));
                if(!file.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                var dir=Path.GetDirectoryName(file);
                EnsureFolder(dir);
                if(remove)File.Delete(file);
                else using(var stream=entry.Open())ReplaceFile(stream,file);
            }
        }
    }
    static void Shortcut(string path,string root){
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(path);
        link.TargetPath=Path.Combine(root,Exe);
        link.WorkingDirectory=root;
        link.Save();
    }
    static void Install(){
        Package(Root,false);
        if(!Self.Equals(Maintenance,StringComparison.OrdinalIgnoreCase))
            using(var stream=File.OpenRead(Self))ReplaceFile(stream,Maintenance);
        using(var reg=Registry.CurrentUser.CreateSubKey(Key)){
            reg.SetValue("DisplayName","PartTree");
            reg.SetValue("DisplayVersion",Version);
            reg.SetValue("InstallLocation",Root);
            reg.SetValue("DisplayIcon",Path.Combine(Root,Exe));
            reg.SetValue("UninstallString","\""+Maintenance+"\" /uninstall");
        }
        Shortcut(Menu,Root);
    }
    static void Uninstall(){
        // The installed setup is in use. Run a copy to remove only the packaged files.
        var copy=Path.Combine(Path.GetTempPath(),"PartTree-"+Guid.NewGuid().ToString("N")+".exe");
        File.Copy(Self,copy);
        Process.Start(copy,"/remove "+Process.GetCurrentProcess().Id);
    }
    static void Remove(int pid){
        try{if(!Process.GetProcessById(pid).WaitForExit(10000))return;}catch(ArgumentException){}
        using(var reg=Registry.CurrentUser.OpenSubKey(Key)){
            if(reg==null||!Root.Equals(reg.GetValue("InstallLocation"))||!Version.Equals(reg.GetValue("DisplayVersion")))return;
        }
        if(MessageBox.Show("卸载 PartTree "+Version+"？项目存档、设置和工作目录将保留。","PartTree",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        Package(Root,true);
        File.Delete(Menu);
        File.Delete(Maintenance);
        Registry.CurrentUser.DeleteSubKey(Key,false);
        MessageBox.Show("PartTree 已卸载，项目和设置已保留。","PartTree");
    }
    static void Wizard(){
        var form=new Form{Text="PartTree 安装向导",ClientSize=new Size(592,468),Font=new Font("Microsoft YaHei UI",10),BackColor=Color.White,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,StartPosition=FormStartPosition.CenterScreen,Icon=Icon.ExtractAssociatedIcon(Self)};
        form.Controls.Add(new Label{Text="PartTree   "+Version+"    /    安装前检查",Font=new Font(form.Font.FontFamily,15,FontStyle.Bold),
            ForeColor=Color.White,BackColor=Color.FromArgb(22,43,72),TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(20,0,0,0),Bounds=new Rectangle(0,0,592,66)});
        string[] names={"Windows x64",".NET Framework 4.8","Microsoft Edge WebView2 Runtime","Git for Windows","Git Credential Manager"};
        string[] urls={"","https://dotnet.microsoft.com/download/dotnet-framework/net48","https://developer.microsoft.com/microsoft-edge/webview2/","https://git-scm.com/download/win","https://git-scm.com/download/win"};
        var statuses=new List<Label>();var links=new List<LinkLabel>();
        for(int i=0;i<names.Length;i++){
            int y=85+39*i;
            form.Controls.Add(new Label{Text=names[i],Bounds=new Rectangle(24,y,295,30)});
            var status=new Label{Bounds=new Rectangle(327,y,105,30)};statuses.Add(status);form.Controls.Add(status);
            var url=urls[i];
            var link=new LinkLabel{Text="官方下载",Bounds=new Rectangle(465,y,100,30)};
            link.LinkClicked+=(s,e)=>Process.Start(url);links.Add(link);form.Controls.Add(link);
        }
        var note=new Label{Bounds=new Rectangle(24,286,545,65)};
        var path=new Label{Text="当前用户安装目录  "+Root,AutoEllipsis=true,Bounds=new Rectangle(24,352,546,28)};
        var retry=new Button{Text="重新检测",Bounds=new Rectangle(300,398,116,42)};
        var install=new Button{Text="安装 PartTree",Bounds=new Rectangle(428,398,140,42),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(32,89,187),ForeColor=Color.White};
        form.Controls.AddRange(new Control[]{note,path,retry,install});
        Action refresh=()=>{
            var checks=Detect();
            for(int i=0;i<checks.Length;i++){
                statuses[i].Text=checks[i]?"已就绪":i==0?"不兼容":"未检测到";
                statuses[i].ForeColor=checks[i]?Color.Teal:Color.Firebrick;
                links[i].Visible=i>0&&!checks[i];
            }
            install.Enabled=checks.All(x=>x);
            note.Text=install.Enabled?"安装前请完全退出旧版。安装后可在开始菜单打开 PartTree。\n首次使用需要 GitHub 账号。SolidWorks 和 eDrawings 为可选组件。":"请安装缺少的组件，再点击「重新检测」。Git 请使用默认路径并勾选 Git Credential Manager。此版本仅支持 Windows x64。";
        };
        retry.Click+=(s,e)=>refresh();
        install.Click+=(s,e)=>{
            try{
                refresh();if(!install.Enabled)return;
                Install();
                if(MessageBox.Show("安装成功。现在启动 PartTree？","PartTree",MessageBoxButtons.YesNo)==DialogResult.Yes)Process.Start(Path.Combine(Root,Exe));
                form.Close();
            }catch(Exception ex){MessageBox.Show("安装未完成，请完全退出旧版后重试。\n"+ex.Message,"PartTree");}
        };
        refresh();Application.Run(form);
    }
    [STAThread] static int Main(string[] args){
        try{
            if(args.Length==1&&args[0]=="/check")return Detect().All(x=>x)?0:2;
            Application.EnableVisualStyles();
            if(args.Length==1&&args[0]=="/uninstall")Uninstall();
            else if(args.Length==2&&args[0]=="/remove"&&Path.GetDirectoryName(Self).Equals(Path.GetTempPath().TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))Remove(int.Parse(args[1]));
            else Wizard();
            return 0;
        }catch(Exception ex){if(args.Length==0||args[0]!="/check")MessageBox.Show(ex.Message,"PartTree Setup");return 1;}
    }
}
