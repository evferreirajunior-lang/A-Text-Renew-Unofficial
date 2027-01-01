using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace AdvanceText {
  // As listas, as verificações de duplicidade e as alterações leem o mesmo
  // documento. Não há limite de 8192 bytes nem conversão para outro formato.
  internal sealed partial class IndexSnapshot {
    internal readonly List<Section> Groups=new List<Section>();
    readonly Dictionary<object,Match> lines=new Dictionary<object,Match>();
    void StartSection(string name,Match line){
      if(string.IsNullOrEmpty(name))throw new InvalidOperationException("Invalid section in the INI file.");
      Section group=new Section{Name=name};
      Groups.Add(group);lines.Add(group,line);
    }
    void AddRow(string name,string value,Match line){
      Section group=Groups[Groups.Count-1];
      OffsetEntry row=new OffsetEntry{Section=group.Name,Key=name,Hex=value};
      group.Entries.Add(row);lines.Add(row,line);
    }
    static void CheckName(string name,bool group){
      if(string.IsNullOrWhiteSpace(name) || name!=name.Trim() ||
         name.IndexOfAny(new[]{'\r','\n','\0','[',']','='})>=0 || name[0]==';' ||
         Ini.Ansi.GetString(Ini.Ansi.GetBytes(name))!=name)
        throw new InvalidOperationException(group?"Invalid section name.":"Invalid entry name.");
    }
    Section Unique(string name,bool optional){
      var hits=Groups.Where(g=>Same(g.Name,name)).ToArray();
      if(hits.Length>1 || (!optional && hits.Length==0))
        throw new InvalidOperationException("Missing or ambiguous INI section.");
      return hits.FirstOrDefault();
    }
    int End(Match m){
      int i=m.Index+m.Length;
      if(i<content.Length && content[i]=='\r')i++;
      if(i<content.Length && content[i]=='\n')i++;
      return i;
    }
    OffsetEntry SettingRow(string name){
      var rows=Unique("Settings",false).Entries.Where(r=>Same(r.Key,name)).ToArray();
      if(rows.Length!=1 || string.IsNullOrWhiteSpace(rows[0].Hex))
        throw new InvalidOperationException(L.F("Invalid {0} in settings.ini.",name));
      return rows[0];
    }
    internal string Setting(string name){return SettingRow(name).Hex;}
    internal byte[] ReplaceSetting(string name,string value){
      var entry=SettingRow(name);
      var match=lines[entry];
      int start=match.Value.IndexOf(entry.Hex,match.Value.IndexOf('=')+1,StringComparison.Ordinal);
      if(start<0)throw new InvalidOperationException("Invalid settings.ini.");
      return Ini.Ansi.GetBytes(content.Remove(match.Index+start,entry.Hex.Length).Insert(match.Index+start,value));
    }
    internal byte[] Insert(string section,string key,int pos){
      CheckName(section,true);CheckName(key,false);
      Section group=Unique(section,true);
      if(group!=null && group.Entries.Any(e=>Same(e.Key,key)))
        throw new InvalidOperationException("An entry with this name already exists.");
      string nl=content.Contains("\r\n")?"\r\n":content.Contains("\n")?"\n":content.Contains("\r")?"\r":"\r\n";
      int at=content.Length;
      if(group!=null){
        object last=group.Entries.Count>0?(object)group.Entries.Last():group;
        at=End(lines[last]);
      }
      string prefix=at>0 && content[at-1]!='\r' && content[at-1]!='\n'?nl:"";
      if(group==null)prefix+="["+section+"]"+nl;
      byte[] output=Ini.Ansi.GetBytes(content.Insert(at,prefix+key+"="+pos.ToString("X")+nl));
      var validation=new IndexSnapshot(output,new OffsetEntry{Section=section,Key=key});
      if(validation.Address!=pos)throw new InvalidOperationException("Cannot verify the new INI entry.");
      return output;
    }
    internal byte[] Remove(string section,string key,out int count){
      Section group=Unique(section,false);
      var targets=new List<Match>();
      foreach(var row in group.Entries)if(key==null || Same(row.Key,key))targets.Add(lines[row]);
      count=targets.Count;
      if(key!=null && count!=1)throw new InvalidOperationException("Missing or ambiguous INI entry.");
      if(key==null)targets.Add(lines[group]);
      // Manter comentários, linhas em branco, espaços, ordem e bytes das demais entradas.
      var result=new StringBuilder(content);
      foreach(var m in targets.OrderByDescending(t=>t.Index))result.Remove(m.Index,End(m)-m.Index);
      return Ini.Ansi.GetBytes(result.ToString());
    }
  }

  internal sealed partial class Rom {
    byte[] treeIndex;
    internal List<Section> LoadIndex(){
      var document=new IndexSnapshot(File.ReadAllBytes(IndexPath));
      treeIndex=document.Bytes;
      return document.Groups;
    }
    internal IEnumerable<string> Sections(){
      if(treeIndex==null)throw Changed();
      return new IndexSnapshot(treeIndex).Groups.Select(group=>group.Name);
    }
    IndexSnapshot CurrentIndex(OffsetEntry entry=null){
      byte[] bytes=File.ReadAllBytes(IndexPath);
      if(treeIndex!=null && !treeIndex.SequenceEqual(bytes))throw Changed();
      return new IndexSnapshot(bytes,entry);
    }
    void ApplyIndex(byte[] before,byte[] after){
      using(var index=Locked(IndexPath,true))
      using(var rom=Locked(FileName,false)){
        Verify(rom,Data);
        Rewrite(index,before,after);
      }
      treeIndex=after;selection=null;shown=null;
    }
    internal void AddEntry(string section,string key,int pos){
      CheckTextTarget(pos);
      if(treeIndex==null)throw Changed();
      var index=new IndexSnapshot(treeIndex);
      ApplyIndex(index.Bytes,index.Insert(section,key,pos));
    }
    internal bool DeleteEntry(string section,string key,Func<string,bool> confirm){
      if(treeIndex==null)throw Changed();
      int count;
      var index=new IndexSnapshot(treeIndex);
      byte[] after=index.Remove(section,key,out count);
      string question=key==null?L.F("Delete section [{0}] with {1} entries from the INI file?",section,count)
        :L.F("Delete entry {0} in [{1}] from the INI file?",key,section);
      if(!confirm(question))return false;
      ApplyIndex(index.Bytes,after);
      return true;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct FileInfo32 {
      internal uint attributes,createdLow,createdHigh,accessLow,accessHigh,modifiedLow,modifiedHigh,
        volume,lengthHigh,lengthLow,links,idHigh,idLow;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out FileInfo32 info);
    static FileInfo32 Info(FileStream stream){
      FileInfo32 info;
      if(!GetFileInformationByHandle(stream.SafeFileHandle,out info))
        throw new IOException("Could not verify file identity.");
      return info;
    }
    static void SingleFile(FileStream stream){
      if(Info(stream).links!=1 || (File.GetAttributes(stream.Name)&FileAttributes.ReparsePoint)!=0)
        throw new IOException("Cannot overwrite a linked file.");
    }
    static bool SameFile(FileInfo32 a,FileInfo32 b){
      return a.volume==b.volume && a.idHigh==b.idHigh && a.idLow==b.idLow;
    }
    internal static void StartupWarning(string file,Action<string> warn){
      const string reminder="Always keep backup copies of your ROM and INI file before editing.";
      try{
        var cfg=new IndexSnapshot(File.ReadAllBytes(file));
        string flag=cfg.Setting("WarningShown");
        if(string.Equals(flag,"True",StringComparison.OrdinalIgnoreCase) || flag=="-1" || flag=="1")return;
        if(!string.Equals(flag,"False",StringComparison.OrdinalIgnoreCase) && flag!="0")
          throw new InvalidOperationException("Invalid WarningShown.");
        warn(reminder);
        using(var target=Locked(file,true))
          Rewrite(target,cfg.Bytes,cfg.ReplaceSetting("WarningShown","True"));
      }catch(Exception ex){
        if(!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException))throw;
        warn(L.T("Could not read or update settings.ini. Check the settings before moving any text.")+"\r\n"+L.T(reminder));
      }
    }
    internal static void CreateText(string path,byte[] content){
      string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),Path.GetRandomFileName());
      bool created=false;
      try{
        using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
          created=true;
          file.Write(content,0,content.Length);file.Flush(true);Verify(file,content);
        }
        // Move no mesmo diretório não substitui um destino criado por outro editor.
        File.Move(temp,path);created=false;
      }finally{if(created && File.Exists(temp))File.Delete(temp);}
    }
    internal static void ExportText(Rom active,string path,string text,Func<string,bool> confirm){
      path=Path.GetFullPath(path);
      if(!string.Equals(Path.GetExtension(path),".txt",StringComparison.OrdinalIgnoreCase) ||
         path.IndexOf(':',2)>=0)
        throw new InvalidOperationException("Select a .txt file to export.");
      if(active!=null && string.Equals(active.FileName,path,StringComparison.OrdinalIgnoreCase))
        throw new IOException("Cannot export over the open ROM.");
      byte[] content=Ini.Ansi.GetBytes(text);
      if(Ini.Ansi.GetString(content)!=text)
        throw new InvalidOperationException("The text cannot be exported without losing characters in Windows-1252.");
      if(!File.Exists(path)){CreateText(path,content);return;}
      FileInfo32 target;
      byte[] original;
      using(var input=Locked(path,false)){
        SingleFile(input);
        target=Info(input);
        if(active!=null){
          foreach(string protectedPath in new[]{active.FileName,active.IndexPath,active.SettingsPath}){
            if(!File.Exists(protectedPath))continue;
            using(var source=Locked(protectedPath,false))
              if(SameFile(target,Info(source)))throw new IOException("Cannot export over project files.");
          }
        }
        if(input.Length>MaxSize)throw new IOException("Please choose a new output file.");
        original=new byte[(int)input.Length];
        if(GetBlock(input,original)!=original.Length)throw Changed();
      }
      if(!confirm(L.F("Replace the existing file?\r\n{0}",path)))return;
      using(var output=Locked(path,true)){
        if(!SameFile(target,Info(output)))throw Changed();
        Rewrite(output,original,content);
      }
    }
  }
}
