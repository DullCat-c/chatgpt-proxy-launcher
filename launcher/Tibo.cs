using System;
using System.IO;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal sealed class TiboNotice {
    const string Source="https://codex-reset.com/api/feed";
    internal string Id,Text,Url;
    internal DateTimeOffset Published;
    internal static TiboNotice Fetch(){return FromJson(Online.Json(Source),DateTimeOffset.UtcNow);}
    static bool Upcoming(string body){
        foreach(var sentence in Regex.Split(body,@"(?<=[.!?;])\s+|[\r\n]+")){
            string s=sentence.ToLowerInvariant().Replace('’','\'');
            if(!Regex.IsMatch(s,@"\bresets?\b")||s.Contains("?"))continue;
            if(Regex.IsMatch(s,@"\b(no|not|never|won't|can't|cannot|isn't|unlikely|maybe|might|could|should|if|wish|hope|button|cancelled|canceled|cancelling|expired|rumou?r|speculation|joke)\b"))continue;
            if(Regex.IsMatch(s,@"\b(have|has|had|already|just|was|were)\s+(been\s+)?reset\b|\breset\s+(is\s+)?(landed|complete[d]?|done|live|rolling out)\b"))continue;
            if(Regex.IsMatch(s,@"\b(will|going to|about to|we'll|planning to)\b.{0,65}\bresets?\b|\bresets?\b.{0,90}\b(lands?|landing|coming|incoming|scheduled|planned|soon|later|tomorrow|tonight|next|will|on the way|by\s+\d|at\s+\d|in\s+(\d+|a few|an?)\s*(h|hr|hours?|minutes?|mins?))\b"))return true;
        }
        return false;
    }
    internal static TiboNotice FromJson(string json,DateTimeOffset now){
        var doc=Online.Parse(json);
        if(!object.Equals(doc["version"],1)||doc.Text("source_scope")!="timeline"||
           ((Map)doc["profile"]).Text("handle")!="thsottiaux"||!object.Equals(doc["stale"],false))
            throw new InvalidDataException("预告来源异常");
        var age=now-doc.Date("fetched_at");
        if(age.TotalMinutes< -10||age.TotalHours>3)throw new InvalidDataException("预告来源未更新");
        var signal=doc["signal"] as Map;
        if(signal==null||!object.Equals(signal["active"],true)||signal.Text("kind")!="signal")return null;
        string id=signal.Text("tweet_id");
        string url="https://x.com/thsottiaux/status/"+id;
        if(!Regex.IsMatch(id,@"\A[0-9]{15,22}\z")||signal.Text("url")!=url)return null;
        object events;
        if(doc.TryGetValue("events",out events)&&events is object[])
            foreach(Map ev in (object[])events){
                if(ev.Text("id")!=id)continue;
                if(ev.Text("type")!="reset"||Closed(ev))return null;
            }
        foreach(Map post in (object[])doc["tweets"]){
            if(post.Text("id")!=id||post.Text("url")!=url||post.Text("kind")!="signal"||Closed(post))continue;
            var at=post.Date("at");
            if(at!=signal.Date("at")||(now-at).TotalHours>48||(now-at).TotalMinutes< -10)return null;
            var raw=post.Text("text");
            if(raw.Length>6000)return null;
            string text=Regex.Replace(raw,@"https?://\S+|[\p{Cf}]","").Trim();
            if(!Upcoming(text))return null;
            text=Regex.Replace(text,@"\s+"," ");
            if(text.Length>180)text=text.Substring(0,177)+"…";
            return new TiboNotice{Id=id,Url=url,Published=at,Text=text};
        }
        return null;
    }
    static bool Closed(Map entry){
        return Regex.IsMatch(entry.Text("reset_verification_status"),@"^(expired|confirmed|completed|canceled|cancelled|rejected|failed)$",RegexOptions.IgnoreCase);
    }
}
