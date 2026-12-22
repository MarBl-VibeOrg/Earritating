using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

class Levels {
    readonly string path;
    readonly Dictionary<string,int> values=new Dictionary<string,int>();
    public static string FileName {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Earritating","levels.txt");}}
    public bool Automatic=true;
    public bool Recovered,RecoveryUnsaved;
    public int Default=100,TransitionMs=350;
    public static void Migrate(){
        string oldFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TeamsSpeakerMixer");
        string folder=Path.GetDirectoryName(FileName);
        Migrate(oldFolder,folder);
    }
    internal static void Migrate(string oldFolder,string folder){
        if(!Directory.Exists(oldFolder))return;
        string done=Path.Combine(folder,"migration-complete");
        if(File.Exists(done))return;
        Directory.CreateDirectory(folder);
        foreach(string name in new[]{"levels.txt","window.txt"}){
            string original=Path.Combine(oldFolder,name);
            string dest=Path.Combine(folder,name);
            if(!File.Exists(original) || File.Exists(dest))continue;
            string stage=Path.Combine(folder,name+".migrating");
            File.Copy(original,stage,true);
            File.Move(stage,dest);
        }
        File.WriteAllText(done,"1");
    }
    public Levels(string file,string legacy=null){
        path=Path.GetFullPath(file);
        if(!File.Exists(path))return;
        string text=File.ReadAllText(path);
        if(Read(text))return;
        Recovered=true;
        // A backup is usable only if it is complete and agrees with the
        // surviving prefix. Never merge stale rows into unrelated settings.
        bool restored=false;
        if(File.Exists(path+".lastgood")){
            try{
                string copy=File.ReadAllText(path+".lastgood");
                if(copy.StartsWith(text,StringComparison.Ordinal)){
                    Reset();
                    restored=Read(copy);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        if(!restored){
            Reset();
            if(ReadEntries(CompleteLines(text))==0 && legacy!=null && File.Exists(legacy)){
                try{ReadEntries(CompleteLines(File.ReadAllText(legacy)));}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        Automatic=false;
        RecoveryUnsaved=true;
        try{Save();}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void Reset(){
        values.Clear();Default=100;TransitionMs=350;Automatic=false;
    }
    static string[] CompleteLines(string text){
        // An unterminated numeric value might be only the first digit.
        int end=text.LastIndexOf('\n');
        if(end<0)return new string[0];
        return text.Substring(0,end).Split('\n').Select(line=>line.TrimEnd('\r')).ToArray();
    }
    bool Read(string text){
        if(!text.EndsWith("\n",StringComparison.Ordinal))return false;
        var lines=CompleteLines(text);
        bool framed=lines.Length>0 && lines[0]=="format=2";
        bool complete=framed && lines.Length>=5 && lines[lines.Length-1]=="complete="+(lines.Length-2);
        if(complete)lines=lines.Skip(1).Take(lines.Length-2).ToArray();
        int valid=ReadEntries(lines);
        bool globals=lines.Length>=3 && lines[0].StartsWith("default=") &&
            lines[1].StartsWith("transitionMs=") && lines[2].StartsWith("automatic=");
        return valid==lines.Length && globals && (!framed || complete) && lines.Length==values.Count+3;
    }
    int ReadEntries(string[] lines){
        int valid=0;
        foreach(string line in lines){
            var fields=line.Split('=');
            int n;
            if(fields.Length!=2 || !int.TryParse(fields[1],out n) || n<0 || n>2000)continue;
            if(fields[0]=="automatic" && n<=1)Automatic=n==1;
            else if(fields[0]=="transitionMs")TransitionMs=n;
            else if(n>100)continue;
            else if(fields[0]=="default")Default=n;
            else if(Regex.IsMatch(fields[0],"^[A-F0-9]{64}$"))values[fields[0]]=n;
            else continue;
            valid++;
        }
        return valid;
    }
    public static string Normalize(string name){return Regex.Replace((name??"").Trim(),@"\s+"," ");}
    static string Key(string name){
        using(var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Normalize(name).ToUpperInvariant()))).Replace("-","");
    }
    public int? Get(string name){int n;return values.TryGetValue(Key(name),out n)?(int?)n:null;}
    public void Set(string name,int? level){
        if(level.HasValue)values[Key(name)]=level.Value;
        else values.Remove(Key(name));
    }
    public void Save(){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var lines=new List<string>{"default="+Default,"transitionMs="+TransitionMs,"automatic="+(Automatic?1:0)};
        foreach(var pair in values)lines.Add(pair.Key+"="+pair.Value);
        lines.Add("complete="+lines.Count);
        lines.Insert(0,"format=2");
        Write(path,lines,RecoveryUnsaved?path+".corrupt-"+Guid.NewGuid().ToString("N"):null);
        RecoveryUnsaved=false;
        // The primary save already succeeded. A missing mirror must not
        // prevent recovery from complete records in the primary file.
        try{Write(path+".lastgood",lines,null);}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void Write(string file,List<string> lines,string backup){
        string temp=file+".new";
        File.WriteAllLines(temp,lines);
        if(File.Exists(file))File.Replace(temp,file,backup);
        else File.Move(temp,file);
    }
}
