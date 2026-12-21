using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Text;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class GreenRelay {
    // Loopback listeners exist only for the duration of this check.
    static bool Probe(int port,string url){
        try {
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.Proxy=new WebProxy("127.0.0.1",port);
            req.AllowAutoRedirect=false;
            req.Timeout=9500;req.ReadWriteTimeout=9500;
            req.KeepAlive=false;req.UserAgent="GreenRelay/1.0";
            using(var r=(HttpWebResponse)req.GetResponse())return (int)r.StatusCode==(url.Contains("generate_204")?204:200);
        }catch{return false;}
    }
    static List<Map> TestNodes(string exe,List<Map> nodes,List<Map> upstream){
        var ports=new List<int>();var ins=new List<object>();var rules=new List<object>();
        var outs=new List<object>();
        foreach(var v in nodes){
            var listener=new TcpListener(IPAddress.Loopback,0);
            listener.Start();
            int port=((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            if(ports.Contains(port))throw new Exception();
            ports.Add(port);
            var tag="probe"+port;
            ins.Add(new {type="http",tag=tag,listen="127.0.0.1",listen_port=port});
            rules.Add(new {inbound=new[]{tag},action="route",outbound=v["tag"]});
            outs.Add(v);
        }
        if(upstream!=null){
            outs.Add(new {type="urltest",tag="pool",outbounds=upstream.Select(n=>n["tag"]).ToArray(),url="https://www.gstatic.com/generate_204"});
            outs.AddRange(upstream);
        }
        var config=new {log=new {disabled=true},inbounds=ins,outbounds=outs,route=new {rules=rules}};
        var data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(config));
        using(var p=Launch(exe,data,false)){
            try{
                if(p.WaitForExit(1350)) throw new Exception();
                var results=new bool[ports.Count];
                Parallel.For(0,ports.Count,new ParallelOptions{MaxDegreeOfParallelism=6},i=>{
                    string url=upstream==null?"https://www.gstatic.com/generate_204":"https://chatgpt.com/";
                    results[i]=Probe(ports[i],url)||Probe(ports[i],url);
                });
                return nodes.Where((v,i)=>results[i]).ToList();
            }finally{if(!p.HasExited){p.Kill();p.WaitForExit(3000);}}
        }
    }
}
