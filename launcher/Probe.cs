using System;
using System.IO;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal static class Probe {
    const string Target="chatgpt.com";
    static byte[] Read(Stream stream,int count) {
        var bytes=new byte[count];
        for(int i=0;i<count;){
            int n=stream.Read(bytes,i,count-i);
            if(n==0) throw new IOException("代理断开，请检查协议和端口。");
            i+=n;
        }
        return bytes;
    }
    static void Send(Stream stream,byte[] buf){stream.Write(buf,0,buf.Length);stream.Flush();}
    internal static void Handshake(Stream stream,bool socks) {
        if(socks){
            Send(stream,new byte[]{5,1,0});
            var reply=Read(stream,2);
            if(reply[0]!=5)throw new IOException("请确认端口支持 SOCKS5。");
            if(reply[1]!=0)throw new IOException("请选择免认证代理。");
            var request=new MemoryStream();
            Send(request,new byte[]{5,1,0,3,(byte)Target.Length});
            Send(request,Encoding.ASCII.GetBytes(Target));
            Send(request,new byte[]{1,187});
            Send(stream,request.ToArray());
            reply=Read(stream,4);
            if(reply[0]!=5 || reply[1]!=0)throw new IOException("代理无法连接 chatgpt.com。");
            int size=reply[3]==1?4:reply[3]==4?16:reply[3]==3?(int)Read(stream,1)[0]:0;
            if(size==0)throw new IOException("SOCKS5 返回的地址无效。");
            Read(stream,size+2);
        } else {
            Send(stream,Encoding.ASCII.GetBytes("CONNECT "+Target+":443 HTTP/1.1\r\nHost: "+Target+":443\r\n\r\n"));
            var data=new byte[16384];
            for(int i=0;i<data.Length;i++){
                int b=stream.ReadByte();
                if(b<0)break;
                data[i]=(byte)b;
                if(i>=3 && b==10 && data[i-1]==13 && data[i-2]==10 && data[i-3]==13){
                    var m=Regex.Match(Encoding.ASCII.GetString(data,0,i+1),@"^HTTP/1\.[01] (\d{3})\b");
                    if(!m.Success)break;
                    string code=m.Groups[1].Value;
                    if(code=="407")throw new IOException("代理需要密码，请换用免认证代理。");
                    if(code!="200")throw new IOException("代理返回 HTTP "+code+"，未能连接 chatgpt.com。");
                    return;
                }
            }
            throw new IOException("HTTP 响应无效，请检查协议和端口。");
        }
    }
    static SslStream Secure(Stream stream,string host){
        var tls=new SslStream(stream,false);
        try { tls.AuthenticateAsClient(host,null,SslProtocols.None,false); return tls; }
        catch(IOException ex){tls.Dispose();throw new AuthenticationException("TLS handshake interrupted",ex);}
        catch {tls.Dispose();throw;}
    }
    internal static void Check(Settings s,TcpClient tcp) {
        tcp.Connect(s.Host,s.Port);
        tcp.SendTimeout=tcp.ReceiveTimeout=7000;
        using(Stream net=tcp.GetStream()){
            using(Stream tunnel=s.Protocol=="https"?Secure(net,s.Host):net) {
                Handshake(tunnel,s.Protocol=="socks5");
                using(var tls=Secure(tunnel,Target)) {
                    if(!tls.IsAuthenticated || !tls.IsEncrypted)throw new AuthenticationException();
                }
            }
        }
    }
    public static async Task<string> Run(Settings s) {
        using(var tcp=new TcpClient(s.Host.Contains(":")?AddressFamily.InterNetworkV6:AddressFamily.InterNetwork)){
            var test=Task.Run(()=>{try{Check(s,tcp);return "";}
                catch(AuthenticationException){return "TLS 连接失败，请检查代理协议、线路和证书。";}
                catch(SocketException){return "代理不可用，请检查地址和端口。";}
                catch(IOException ex){return ex.InnerException==null?ex.Message:"代理连接中断，请检查协议和线路。";}
                catch(Exception){return "连接失败，请核对代理配置。";}});
            if(await Task.WhenAny(test,Task.Delay(12000))!=test)return "连接超时，请检查代理。";
            return await test;
        }
    }
}
