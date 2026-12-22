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
        path=file;
        if(!File.Exists(path))return;
        string text=File.ReadAllText(path);
        var records=new List<string>();
        using(var reader=new StringReader(text)){
            string line;
            while((line=reader.ReadLine())!=null)records.Add(line);
        }
        var lines=records.ToArray();
        bool framed=lines.Length>0 && lines[0]=="format=2";
        bool complete=framed && lines.Length>=5 && lines[lines.Length-1]=="complete="+(lines.Length-2);
        if(complete)lines=lines.Skip(1).Take(lines.Length-2).ToArray();
        int valid=ReadEntries(lines);
        bool globals=lines.Length>=3 && lines[0].StartsWith("default=") &&
            lines[1].StartsWith("transitionMs=") && lines[2].StartsWith("automatic=");
        if(valid==lines.Length && globals && (!framed || complete) &&
            lines.Length==values.Count+3 && text.EndsWith("\n"))return;
        Recovered=true;
        if(valid==0 && legacy!=null && File.Exists(legacy)){
            try{ReadEntries(File.ReadAllLines(legacy));}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
        // A legacy file without the switch is indistinguishable from a truncated one.
        Automatic=false;
        // Retain the original bytes even when only one record was truncated.
        RecoveryUnsaved=true;
        try{Save();}catch(IOException){}catch(UnauthorizedAccessException){}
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
        string temp=path+".new";
        File.WriteAllLines(temp,lines);
        if(File.Exists(path))File.Replace(temp,path,RecoveryUnsaved?path+".corrupt-"+Guid.NewGuid().ToString("N"):null);
        else File.Move(temp,path);
        RecoveryUnsaved=false;
    }
}
