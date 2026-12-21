using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Diagnostics;
using System.Reflection;
using System.ServiceProcess;
using System.Security.Cryptography;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyTitle("GreenRelay")]
partial class GreenRelay {
    static readonly string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GreenRelay");
    static readonly string settings = Path.Combine(home,"engine.txt");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    string engine="", config="", hash="";
    Window window;
    Button power;
    CheckBox auto;
    Forms.NotifyIcon tray;
    bool running;
    string tunnel="";
    T Ui<T>(string name) where T:class { return (T)window.FindName(name); }
    static string Digest(string file) {
        using(var sha=SHA256.Create()) using(var stream=File.OpenRead(file))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    }
    static Brush ColorOf(string hex) {return (Brush)new BrushConverter().ConvertFromString(hex);}
    static void Alert(string msg) {MessageBox.Show(msg,"GreenRelay",MessageBoxButton.OK,MessageBoxImage.Information);}
    static bool Confirm(string msg) {return MessageBox.Show(msg,"GreenRelay",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;}
    bool Ready { get {return File.Exists(engine)&&File.Exists(config);} }
    void ReadSettings() {
        if(!File.Exists(settings)) return;
        var lines=File.ReadAllLines(settings);
        if(lines.Length==3) { engine=lines[0];config=lines[1];hash=lines[2]; }
    }
    // Only manage the dedicated sing-box executable chosen for this bridge.
    Process FindEngine() {
        if(engine=="") return null;
        foreach(var p in Process.GetProcessesByName("sing-box")) {
            try { if(String.Equals(p.MainModule.FileName,engine,StringComparison.OrdinalIgnoreCase)) return p; } catch {}
            p.Dispose();
        }
        return null;
    }
    static string ActiveTunnels() {
        try {
            var names=ServiceController.GetServices().Where(s=>s.ServiceName.StartsWith("WireGuardTunnel$",StringComparison.OrdinalIgnoreCase) && s.Status==ServiceControllerStatus.Running).Select(s=>s.ServiceName.Substring(16)).ToArray();
            return String.Join(", ",names);
        } catch {return "Unknown";}
    }
    void Refresh() {
        Ui<Button>("Restore").Visibility=File.Exists(backup)?Visibility.Visible:Visibility.Collapsed;
        using(var p=FindEngine()) running=p!=null;
        tunnel=ActiveTunnels();
        Ui<TextBlock>("Tunnel").Text=tunnel==""?"Inactive":tunnel;
        Ui<TextBlock>("Tunnel").ToolTip=tunnel==""?"No running tunnel service":tunnel;
        var state=running?"Bridge running":Ready?"Bridge stopped":"Set up your bridge";
        Ui<TextBlock>("State").Text=state;
        Ui<System.Windows.Shapes.Ellipse>("Dot").Fill=ColorOf(running?"#0C9B72":"#D87947");
        Ui<TextBlock>("Hint").Text=running?(tunnel==""?"Activate your profile in WireGuard.":"The proxy engine is running. Use WireGuard to switch tunnels on or off."):Ready?"Start the bridge before activating your WireGuard profile.":"Paste your subscription below or choose an existing sing-box configuration.";
        power.Content=running?"Stop bridge":Ready?"Start bridge":"Build a profile";
        power.Background=ColorOf(running?"#FCE2D9":"#116B56");
        power.Foreground=ColorOf(running?"#993817":"#FFFFFF");
        if(tray!=null) tray.Text="GreenRelay - "+state;
    }
    static Process Launch(string exe,byte[] data,bool check) {
        var info=new ProcessStartInfo(exe,(check?"check":"run")+" -c stdin");
        info.WorkingDirectory=Path.GetDirectoryName(exe);
        info.UseShellExecute=false;info.CreateNoWindow=true;info.RedirectStandardInput=true;
        var p=Process.Start(info);
        try {
            using(var input=p.StandardInput.BaseStream) input.Write(data,0,data.Length);
            return p;
        } catch {p.Dispose();throw;}
    }
    void Configure() {
        if(running) {Alert("Stop the bridge before changing its files."); return;}
        if(!Confirm("Use a dedicated copy of sing-box.exe and trusted configuration files only. GreenRelay can stop the process at this exact path. Continue?")) return;
        var pick=new OpenFileDialog{Title="Choose a dedicated sing-box.exe",Filter="sing-box.exe|sing-box.exe"};
        if(pick.ShowDialog()!=true)return;
        var exe=pick.FileName;
        if(!String.Equals(Path.GetFileName(exe),"sing-box.exe",StringComparison.OrdinalIgnoreCase))return;
        pick=new OpenFileDialog{Title="Choose your sing-box configuration",Filter="Sing-box JSON or DPAPI bridge|*.json;*.bin"};
        if(pick.ShowDialog()!=true)return;
        byte[] bytes=null;
        try {
            var digest=Digest(exe);
            bytes=File.ReadAllBytes(pick.FileName);
            if(Path.GetExtension(pick.FileName).ToLowerInvariant()==".bin")
                bytes=ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser);
            using(var p=Launch(exe,bytes,true)){
                if(!p.WaitForExit(10000)){p.Kill();throw new Exception();}
                if(p.ExitCode!=0) throw new Exception();
            }
            Directory.CreateDirectory(home);
            var target=Path.Combine(home,"profile.bin");
            File.WriteAllBytes(target,ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
            File.WriteAllLines(settings,new[]{exe,target,digest});
            ReadSettings();Refresh();
        } catch {Alert("Setup failed. Check the engine version and configuration. Encrypted files must belong to this Windows user.");}
        finally {if(bytes!=null)Array.Clear(bytes,0,bytes.Length);}
    }
    void Start() {
        Refresh();
        if(running)return;
        if(!Ready){ImportDialog();return;}
        byte[] data=null;
        try {
            if(!String.Equals(Digest(engine),hash,StringComparison.OrdinalIgnoreCase)){
                Alert("The engine file changed. Verify its source and choose it again in Bridge settings.");return;
            }
            data=ProtectedData.Unprotect(File.ReadAllBytes(config),null,DataProtectionScope.CurrentUser);
            using(var p=Launch(engine,data,false)){
                if(p.WaitForExit(900))Alert("The engine exited. Check your configuration and UDP ports.");
            }
        } catch {Alert("Could not start the bridge. Check Bridge settings and the Windows user account.");}
        finally {if(data!=null)Array.Clear(data,0,data.Length);Refresh();}
    }
    void Toggle() {
        Refresh();
        if(!running){Start();return;}
        if(tunnel!=""&&!Confirm("A WireGuard tunnel is active. Stopping the bridge may interrupt your connection. Stop anyway?"))return;
        try {using(var p=FindEngine()){if(p!=null){p.Kill();p.WaitForExit(2000);}}}
        catch {Alert("Could not stop the dedicated engine.");}
        Refresh();
    }
    void OpenWG() {
        string wg=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WireGuard","wireguard.exe");
        try {Process.Start(new ProcessStartInfo(wg){UseShellExecute=true});}
        catch {Alert("Open WireGuard manually or install WireGuard for Windows.");}
    }
    void Show() {window.Show();window.WindowState=WindowState.Normal;window.Activate();Refresh();}
    void Run(string[] args) {
        var app=new Application();
        var assembly=Assembly.GetExecutingAssembly();
        using(var xml=assembly.GetManifestResourceStream("Main.xaml"))window=(Window)XamlReader.Load(xml);
        var icon=new BitmapImage();
        using(var stream=assembly.GetManifestResourceStream("mark.png")){
            icon.BeginInit();icon.CacheOption=BitmapCacheOption.OnLoad;icon.StreamSource=stream;icon.EndInit();
        }
        Ui<Image>("Logo").Source=icon;window.Icon=icon;
        power=Ui<Button>("Power");auto=Ui<CheckBox>("Auto");
        ReadSettings();
        power.Click+=delegate {Toggle();};
        Ui<Button>("Import").Click+=delegate {ImportDialog();};
        Ui<Button>("Restore").Click+=delegate {Restore();};
        Ui<Button>("Setup").Click+=delegate {Configure();};
        Ui<Button>("OpenWG").Click+=delegate {OpenWG();};
        using(var k=Registry.CurrentUser.OpenSubKey(RunKey)) auto.IsChecked=k!=null&&k.GetValue("GreenRelay")!=null;
        auto.Click+=delegate {
            try {
                using(var k=Registry.CurrentUser.CreateSubKey(RunKey)){
                    if(auto.IsChecked==true){
                        if(!Ready){auto.IsChecked=false;Alert("Set up your bridge first.");return;}
                        k.SetValue("GreenRelay","\""+assembly.Location+"\" --startup");
                    } else k.DeleteValue("GreenRelay",false);
                }
            } catch {auto.IsChecked=auto.IsChecked!=true;Alert("Could not update startup settings.");}
        };
        Refresh();
        if(args.Length==2&&args[0]=="--preview"){
            if(tunnel!="") Ui<TextBlock>("Tunnel").Text="Demo tunnel";
            var root=Ui<StackPanel>("Panel");
            root.Measure(new Size(400,Double.PositiveInfinity));
            root.Arrange(new Rect(0,0,400,root.DesiredSize.Height));root.UpdateLayout();
            var img=new RenderTargetBitmap(800,(int)Math.Ceiling(root.ActualHeight*2),192,192,PixelFormats.Pbgra32);
            img.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));
            using(var f=File.Create(args[1]))png.Save(f);return;
        }
        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(assembly.Location),Visible=true,Text="GreenRelay"};
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Show GreenRelay",null,delegate {Show();});
        menu.Items.Add("Open WireGuard",null,delegate {OpenWG();});
        menu.Items.Add("Exit app (keep bridge running)",null,delegate {window.Close();});
        tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate {Show();};
        window.StateChanged+=delegate {if(window.WindowState==WindowState.Minimized)window.Hide();};
        window.Closed+=delegate {tray.Visible=false;tray.Dispose();app.Shutdown();};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
        timer.Tick+=delegate {if(window.IsVisible)Refresh();};timer.Start();
        if(args.Contains("--startup")&&Ready){Start();if(!running)Show();}
        else Show();
        app.Run();
    }
    [STAThread] static void Main(string[] args) {
        try {new GreenRelay().Run(args);}
        catch(Exception e){if(args.Contains("--preview")){Console.Error.WriteLine(e);Environment.ExitCode=1;}else Alert("GreenRelay could not open. Check your local settings and .NET Framework installation.");}
    }
}
