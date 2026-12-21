using System;
using System.IO;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Win32;

partial class GreenRelay {
    void ReplaceProfile(string[] next) {
        Refresh();
        if(tunnel!=""&&running){Alert("Deactivate the current WireGuard tunnel before switching. Then click again.");return;}
        string[] old=Ready?File.ReadAllLines(settings):null;
        if(!Confirm("Start the new bridge now? This replaces the active configuration. Keep its matching WireGuard file private."))return;
        using(var p=FindEngine()){
            if(p!=null){p.Kill();if(!p.WaitForExit(4000))throw new Exception();}
        }
        Directory.CreateDirectory(home);
        if(old!=null) File.WriteAllLines(backup,old);
        File.WriteAllLines(settings,next);
        ReadSettings();Start();
        if(!running&&old!=null){
            File.WriteAllLines(settings,old);ReadSettings();Start();
            Alert("The new engine failed to start. Previous settings restored.");
        }
    }
    void Restore(){
        try{
            string[] old=File.ReadAllLines(backup);
            if(old.Length!=3||!File.Exists(old[1])||Digest(old[0])!=old[2])throw new Exception();
            ReplaceProfile(old);
        }catch {Alert("Could not restore the previous files. Check Bridge settings.");}
    }
    void ImportDialog(){
        Window dialog;
        using(var xml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Import.xaml"))
            dialog=(Window)XamlReader.Load(xml);
        dialog.Owner=window;dialog.Icon=window.Icon;
        var links=(TextBox)dialog.FindName("Links");
        var extra=(TextBox)dialog.FindName("Extra");
        var mode=(ComboBox)dialog.FindName("Mode");
        var info=(TextBlock)dialog.FindName("Info");
        var check=(Button)dialog.FindName("Check");
        var existing=Existing(config);
        ((ComboBoxItem)mode.Items[1]).IsEnabled=existing.Count>0;
        mode.SelectedIndex=existing.Count>0?1:0;
        Result result=null;
        string exe=engine,digest=hash;
        Action reset=delegate{
            result=null;check.Content="Check configs";
            info.Text="Only import trusted links. Exported profiles contain a private key.";
        };
        links.TextChanged+=delegate{reset();};extra.TextChanged+=delegate{reset();};
        mode.SelectionChanged+=delegate{
            extra.Visibility=mode.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;reset();
        };
        check.Click+=async delegate {
            try{
                if(result!=null){
                    Refresh();
                    if(tunnel!=""&&running){info.Text="Deactivate your WireGuard tunnel first. Then return here to save and start.";return;}
                    var pick=new SaveFileDialog{Title="Keep this file private",Filter="WireGuard profile|*.conf",FileName="Relay-"+DateTime.Now.ToString("MMddHHmmss")+".conf"};
                    if(pick.ShowDialog(dialog)!=true)return;
                    Directory.CreateDirectory(home);
                    string target=Path.Combine(home,Guid.NewGuid().ToString("N")+".bin");
                    File.WriteAllBytes(target,ProtectedData.Protect(result.data,null,DataProtectionScope.CurrentUser));
                    File.WriteAllText(pick.FileName,result.profile,Encoding.ASCII);
                    ReplaceProfile(new[]{exe,target,digest});
                    if(config==target&&running){
                        dialog.Close();
                        Alert("Bridge running. In WireGuard, import "+Path.GetFileName(pick.FileName)+" and click Activate.");
                        OpenWG();
                    } else info.Text="Profile saved. It only works with its matching bridge settings.";
                    return;
                }
                if(String.IsNullOrWhiteSpace(links.Text)){info.Text="Paste a subscription or proxy links first.";return;}
                if(!File.Exists(exe)){
                    var choose=new OpenFileDialog{Title="Choose a trusted, dedicated copy of sing-box.exe",Filter="sing-box.exe|sing-box.exe"};
                    if(choose.ShowDialog(dialog)!=true)return;
                    if(!String.Equals(Path.GetFileName(choose.FileName),"sing-box.exe",StringComparison.OrdinalIgnoreCase))return;
                    exe=choose.FileName;digest=Digest(exe);
                }
                if(Digest(exe)!=digest){info.Text="The engine has changed. Check Bridge settings.";return;}
                string input=links.Text;
                string relay=mode.SelectedIndex==2?extra.Text.Trim():null;
                var list=mode.SelectedIndex==1?existing:new List<Dictionary<string,object>>();
                links.IsEnabled=extra.IsEnabled=mode.IsEnabled=check.IsEnabled=false;
                info.Text="Testing HTTPS via each node. This can take a minute…";
                result=await Task.Run(()=>Build(exe,input,list,relay));
                info.Text=String.Format("{0} accepted, {1} skipped, {2} extra relays. HTTPS checks passed for the included routes.",result.count,result.skipped,result.extra);
                check.Content="Save .conf and start bridge";
            }catch(System.IO.InvalidDataException failure){info.Text=failure.Message=="relay"?"No relay reached ChatGPT. Try another ss:// link or turn off the extra proxy.":"No node passed the HTTPS test. Check connectivity and try again.";}
            catch(WebException){info.Text="Could not fetch this subscription. Check HTTPS access or paste the links directly.";}
            catch(FormatException){info.Text="Check the link format, transport and extra relay. Use public IPv4 endpoints.";}
            catch(Exception){info.Text="Check the engine version, config fields and file permissions. No keys are shown.";}
            finally {links.IsEnabled=extra.IsEnabled=mode.IsEnabled=check.IsEnabled=true;}
        };
        dialog.ContentRendered+=delegate{links.Focus();};
        dialog.ShowDialog();
    }
}
