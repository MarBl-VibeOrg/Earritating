using System;
using System.Collections.Generic;
using System.IO;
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
        var lines=File.ReadAllLines(path);
        int valid=ReadEntries(lines);
        if(valid==lines.Length && valid>0)return;
        Recovered=true;
        if(valid==0 && legacy!=null && File.Exists(legacy)){
            try{ReadEntries(File.ReadAllLines(legacy));}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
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
    static string Key(string name){
        using(var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Regex.Replace(name.Trim(),@"\s+"," ").ToUpperInvariant()))).Replace("-","");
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
        string temp=path+".new";
        File.WriteAllLines(temp,lines);
        if(File.Exists(path))File.Replace(temp,path,RecoveryUnsaved?path+".corrupt-"+Guid.NewGuid().ToString("N"):null);
        else File.Move(temp,path);
        RecoveryUnsaved=false;
    }
}
