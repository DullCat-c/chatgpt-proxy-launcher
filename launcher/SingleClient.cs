using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

// Only a second verified desktop client is eligible for closing.
// Renderer, GPU and worker processes are filtered out in Client.Read.
internal sealed class SingleClient {
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    readonly Action<int,string> changed;
    internal Action<Client> ClientChanged;
    Client primary;
    int total;
    int started;
    internal SingleClient(Action<int,string> notify){changed=notify;}
    internal void Start(){
        if(Interlocked.Exchange(ref started,1)==0)Task.Run((Func<Task>)Watch);
    }
    internal void Stop(){stop.Cancel();}
    static bool Same(Client a,Client b){return a!=null && b!=null && a.Id==b.Id && a.Created==b.Created;}
    static int Rank(Client c){return c.HasProxy?0:c.Notification?2:1;}
    internal static Client Pick(List<Client> clients,Client previous){
        var current=clients.Find(c=>Same(c,previous));
        if(current!=null)return current;
        Client best=null;
        foreach(var c in clients){
            if(best==null || Rank(c)<Rank(best) || (Rank(c)==Rank(best) && (c.Created<best.Created || (c.Created==best.Created && c.Id<best.Id))))best=c;
        }
        return best;
    }
    async Task Watch(){
        var token=stop.Token;
        string last=null;
        int errors=0;
        int stable=0;
        try {
            while(!token.IsCancellationRequested){
                try{
                    string ids=Desktop.ProcessSet();
                    if(ids!=last || (ids.Length>0 && ++stable>=45)){
                        stable=0;
                        var list=ids.Length>0?Client.Read():new List<Client>();
                        token.ThrowIfCancellationRequested();
                        var keep=Pick(list,primary);
                        if(keep!=null && !keep.Alive()){last=null;continue;}
                        bool primaryChanged=(keep!=null || primary!=null) && !Same(keep,primary);
                        primary=keep;
                        if(primaryChanged && ClientChanged!=null)ClientChanged(keep);
                        if(list.Count>1){
                            foreach(var duplicate in list){
                                if(Same(keep,duplicate) || !keep.Alive() || !duplicate.Alive())continue;
                                token.ThrowIfCancellationRequested();
                                bool fresh=(DateTime.Now-duplicate.Created).TotalSeconds<5;
                                bool remaining=duplicate.Alive(false);
                                int wait=fresh?3:24;
                                while(remaining && wait-->0){
                                    await Task.Delay(100,token).ConfigureAwait(false);
                                    remaining=duplicate.Alive();
                                }
                                if(remaining && keep.Alive()){
                                    token.ThrowIfCancellationRequested();
                                    duplicate.Alive(true);
                                    await Task.Delay(200,token).ConfigureAwait(false);
                                }
                                if(!duplicate.Alive()){
                                    total++;
                                    changed(total,null);
                                }else throw new InvalidOperationException();
                            }
                        }
                        last=list.Count>1 || (ids.Length!=0 && list.Count==0)?null:ids;
                        if(errors>=3)changed(total,null);
                        errors=0;
                    }
                }catch(OperationCanceledException){throw;}
                catch{
                    last=null;
                    if(++errors==3)changed(total,"拦截失败，正在重试");
                }
                await Task.Delay(errors>0?1800:450,token).ConfigureAwait(false);
            }
        }catch(OperationCanceledException){}
    }
}
