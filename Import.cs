using System;
using System.IO;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Web;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.Win32;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class GreenRelay {
    static readonly string backup=Path.Combine(home,"previous.txt");
    static string Decode(string s) {
        s=s.Replace('-','+').Replace('_','/').Trim();
        return new UTF8Encoding(false,true).GetString(Convert.FromBase64String(s.PadRight((s.Length+3)/4*4,'=')));
    }
    static string Download(string link) {
        var url=new Uri(link);
        if(url.Scheme!="https"||url.UserInfo!=""||url.IsLoopback)throw new FormatException();
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.AllowAutoRedirect=false;req.UserAgent="v2rayNG/1.9.0";
        req.Timeout=15000;req.ReadWriteTimeout=15000;
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        using(var response=(HttpWebResponse)req.GetResponse())
        using(var input=response.GetResponseStream())
        using(var buffer=new MemoryStream()) {
            if(response.StatusCode!=HttpStatusCode.OK)throw new FormatException();
            byte[] data=new byte[8192];int n;
            while((n=input.Read(data,0,data.Length))>0){
                if(buffer.Length+n>1048576)throw new FormatException();
                buffer.Write(data,0,n);
            }
            return Encoding.UTF8.GetString(buffer.ToArray()).TrimStart('\uFEFF');
        }
    }
    static bool PublicIP(IPAddress ip) {
        var b=ip.GetAddressBytes();
        return b.Length==4&&b[0]>0&&b[0]<224&&b[0]!=10&&b[0]!=127&&
            !(b[0]==172&&b[1]>=16&&b[1]<32)&&!(b[0]==192&&b[1]==168)&&
            !(b[0]==169&&b[1]==254)&&!(b[0]==100&&b[1]>=64&&b[1]<=127);
    }
    static Map Node(string raw,string tag) {
        string s=raw.Split('#')[0];
        if(s.StartsWith("ss://")&&!s.Contains("@"))s="ss://"+Decode(s.Substring(5));
        Uri a=new Uri(s);
        if((a.Scheme!="ss"&&a.Scheme!="vless")||a.Port<1||a.Host==""||a.UserInfo=="")throw new FormatException();
        string user=Uri.UnescapeDataString(a.UserInfo);
        var q=HttpUtility.ParseQueryString(a.Query);
        var v=new Map{{"tag",tag},{"server_port",a.Port}};
        if(a.Scheme=="ss"){
            if(q["plugin"]!=null)throw new FormatException();
            if(!user.Contains(":"))user=Decode(user);
            int k=user.IndexOf(':');
            string method=user.Substring(0,k),password=user.Substring(k+1);
            if(password==""||!new[]{"aes-128-gcm","aes-256-gcm","chacha20-ietf-poly1305","2022-blake3-aes-128-gcm","2022-blake3-aes-256-gcm","2022-blake3-chacha20-poly1305"}.Contains(method)) throw new FormatException();
            v["type"]="shadowsocks";v["method"]=method;v["password"]=password;
        }else{
            if(q["type"]!="ws"||q["security"]!="tls"||!String.IsNullOrEmpty(q["flow"])||
               (q["encryption"]!=null&&q["encryption"]!="none")||q["allowInsecure"]=="1"||q["allowInsecure"]=="true")throw new FormatException();
            string host=q["host"]??q["sni"]??a.Host, sni=q["sni"]??host;
            if(Uri.CheckHostName(host)==UriHostNameType.Unknown||Uri.CheckHostName(sni)==UriHostNameType.Unknown)throw new FormatException();
            var tls=new Map{{"enabled",true},{"server_name",sni}};
            if(!String.IsNullOrEmpty(q["fp"]))tls["utls"]=new {enabled=true,fingerprint=q["fp"]};
            v["type"]="vless";v["uuid"]=Guid.Parse(user).ToString();v["tls"]=tls;
            v["transport"]=new {type="ws",path=q["path"]??"/",headers=new {Host=host}};
        }
        var ips=Dns.GetHostAddresses(a.Host).Where(PublicIP).OrderBy(ip=>ip.ToString()).ToArray();
        int slot=tag.StartsWith("v")?int.Parse(tag.Substring(1)):0;
        v["server"]=ips[slot%ips.Length].ToString();
        return v;
    }
    // Split only prefixes that contain an upstream to avoid routing loops.
    static void Routes(uint addr,int bits,List<uint> omit,List<string> result) {
        if(omit.Count==0){
            result.Add(new IPAddress(new[]{(byte)(addr>>24),(byte)(addr>>16),(byte)(addr>>8),(byte)addr})+"/"+bits);return;
        }
        if(bits==32)return;
        uint half=1u<<(31-bits);
        Routes(addr,bits+1,omit.Where(x=>x<addr+half).ToList(),result);
        Routes(addr+half,bits+1,omit.Where(x=>x>=addr+half).ToList(),result);
    }
    static string[] Keys(string exe) {
        var start=new ProcessStartInfo(exe,"generate wg-keypair"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
        using(var p=Process.Start(start)){
            if(!p.WaitForExit(6000)){p.Kill();throw new Exception();}
            var keys=p.StandardOutput.ReadToEnd().Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)
                .Select(x=>x.Substring(x.IndexOf(':')+1).Trim()).ToArray();
            if(keys.Length!=2||keys.Any(x=>Convert.FromBase64String(x).Length!=32))throw new Exception();
            return keys;
        }
    }
    static List<Map> Existing(string file) {
        var list=new List<Map>();
        try{
            var json=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser));
            var obj=new JavaScriptSerializer().Deserialize<Map>(json);
            foreach(Map item in (System.Collections.IEnumerable)obj["outbounds"])
                if((string)item["type"]=="shadowsocks"&&item.ContainsKey("detour")&&(string)item["detour"]=="pool"){
                    list.Add(new Map{{"type","shadowsocks"},{"method",item["method"]},{"password",item["password"]},{"server",item["server"]},{"server_port",item["server_port"]},{"tag","relay"+list.Count},{"detour","pool"}});
                }
        } catch {list.Clear();}
        return list;
    }
    class Result {
        public byte[] data;public string profile;public int count,skipped,extra;
    }
    static Result Build(string exe,string text,List<Map> relays,string extra){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        text=text.Trim();
        if(text.StartsWith("https://",StringComparison.OrdinalIgnoreCase)&&!text.Contains("\n"))text=Download(text).Trim();
        if(!text.Contains("://"))text=Decode(text);
        var lines=text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).Where(x=>x!=""&&!x.StartsWith("#")).ToArray();
        var nodes=new List<Map>();
        foreach(var line in lines.Where(x=>x.StartsWith("vless://")||x.StartsWith("ss://")).Distinct().Take(32)){
            try{nodes.Add(Node(line,"v"+nodes.Count));}catch{}
            if(nodes.Count>=12)break;
        }
        if(nodes.Count==0)throw new FormatException();
        if(extra!=null){
            if(!extra.StartsWith("ss://"))throw new FormatException();
            var v=Node(extra,"relay0");v["detour"]="pool";relays.Add(v);
        }
        nodes=TestNodes(exe,nodes,null);
        if(nodes.Count==0)throw new InvalidDataException("nodes");
        if(relays.Count>0){
            relays=TestNodes(exe,relays,nodes);
            if(relays.Count==0)throw new InvalidDataException("relay");
        }
        var outs=new List<object>();
        outs.Add(new {type="urltest",tag="pool",outbounds=nodes.Select(x=>x["tag"]).ToArray(),url="https://www.gstatic.com/generate_204",interval="5m",idle_timeout="10m"});
        outs.AddRange(nodes);
        var rules=new List<object>{new {port=53,action="hijack-dns"}};
        if(relays.Count>0){
            outs.AddRange(relays);
            outs.Add(new {type="urltest",tag="chat",outbounds=relays.Select(x=>x["tag"]).ToArray(),url="https://chatgpt.com/",interval="15m",idle_timeout="30m",tolerance=600});
            string[] domains={"chatgpt.com","openai.com","oaistatic.com","oaiusercontent.com"};
            rules.Add(new {port=443,action="sniff",sniffer=new[]{"tls","quic"},timeout="1s"});
            rules.Add(new {network="udp",port=443,domain_suffix=domains,action="reject"});
            rules.Add(new {network="tcp",port=443,protocol="tls",domain_suffix=domains,action="route",outbound="chat"});
        }
        var client=Keys(exe);var server=Keys(exe);
        var omit=nodes.Select(x=>IPAddress.Parse((string)x["server"]).GetAddressBytes().Aggregate(0u,(a,b)=>(a<<8)|b)).Distinct().ToList();
        var routes=new List<string>();Routes(0,0,omit,routes);
        int port;
        using(var udp=new UdpClient(0,AddressFamily.InterNetwork))port=((IPEndPoint)udp.Client.LocalEndPoint).Port;
        var endpoint=new {type="wireguard",tag="wg",address=new[]{"10.93.7.1/32"},private_key=server[0],peers=new[]{new {public_key=client[1],allowed_ips=new[]{"10.93.7.2/32"}}},listen_port=port,mtu=1280,system=false};
        var dns=new {servers=new[]{new {type="https",tag="secure",server="8.8.8.8",tls=new {enabled=true,server_name="dns.google"},detour="pool"}},reverse_mapping=true};
        var root=new {log=new {level="error"},endpoints=new[]{endpoint},outbounds=outs,route=new {final="pool",rules=rules},dns=dns};
        byte[] data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(root));
        using(var p=Launch(exe,data,true)){
            if(!p.WaitForExit(10000)){p.Kill();throw new Exception();}
            if(p.ExitCode!=0)throw new Exception();
        }
        var profile="[Interface]\r\nPrivateKey = "+client[0]+"\r\nAddress = 10.93.7.2/32\r\nDNS = 8.8.8.8\r\nMTU = 1280\r\n\r\n[Peer]\r\nPublicKey = "+server[1]+"\r\nAllowedIPs = "+String.Join(", ",routes)+"\r\nEndpoint = 127.0.0.1:"+port+"\r\nPersistentKeepalive = 25\r\n";
        return new Result{data=data,profile=profile,count=nodes.Count,skipped=lines.Length-nodes.Count,extra=relays.Count};
    }
}
