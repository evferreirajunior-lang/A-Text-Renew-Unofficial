using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdvanceText {
  // Versão 3.2.0. Um índice identifica a seleção que o usuário realmente viu.
  // Não usar a conversão numérica permissiva do VB6 nem a leitura truncada do perfil.
  internal sealed partial class IndexSnapshot {
    internal readonly byte[] Bytes;
    internal readonly HashSet<int> Addresses=new HashSet<int>();
    readonly string content;
    int valueStart, valueLength;
    readonly HashSet<int> aliases=new HashSet<int>();
    internal bool Shared { get {return aliases.Contains(Address);} }
    internal int Address {get;private set;}
    internal string Hex {get;private set;}
    internal static int Parse(string value){
      int n;
      if(string.IsNullOrEmpty(value) || value.Length>8 ||
         !int.TryParse(value,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out n) ||
         n<0xC0 || n>=0x2000000)
        throw new InvalidOperationException("Invalid ROM offset. Check the INI file.");
      return n;
    }
    static bool Same(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    internal IndexSnapshot(byte[] bytes,OffsetEntry entry=null){
      Bytes=bytes;
      content=Ini.Ansi.GetString(bytes);
      if(content.IndexOf('\0')>=0 || !Ini.Ansi.GetBytes(content).SequenceEqual(bytes))
        throw new InvalidOperationException("The INI file must be an ANSI file.");
      string section=null;
      int sections=0,keys=0;
      foreach(Match line in Regex.Matches(content,@"[^\r\n]+")){
        string raw=line.Value;
        string s=raw.Trim();
        if(s.Length==0 || s.StartsWith(";"))continue;
        if(s.StartsWith("[")){
          int end=s.IndexOf(']');
          section=end>1?s.Substring(1,end-1).Trim():null;
          StartSection(section,line);
          if(entry!=null && Same(section,entry.Section))sections++;
          continue;
        }
        int eq=raw.IndexOf('=');
        if(eq<0 || section==null)continue;
        string key=raw.Substring(0,eq).Trim();
        string field=raw.Substring(eq+1);
        string hex=field.Trim();
        AddRow(key,hex,line);
        int n;
        if(hex.Length<=8 && int.TryParse(hex,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out n))
          if(!Addresses.Add(n))aliases.Add(n);
        if(entry==null || !Same(section,entry.Section) || !Same(key,entry.Key))continue;
        keys++;
        valueStart=line.Index+eq+1+field.Length-field.TrimStart().Length;
        valueLength=hex.Length;
        Hex=hex;
        Address=Parse(hex);
      }
      if(entry!=null && (string.IsNullOrWhiteSpace(entry.Section) || string.IsNullOrWhiteSpace(entry.Key) ||
          sections!=1 || keys!=1))
        throw new InvalidOperationException("Missing or ambiguous INI entry. Select a valid text.");
    }
    internal byte[] Relocate(int dest){
      return Ini.Ansi.GetBytes(content.Remove(valueStart,valueLength).Insert(valueStart,dest.ToString("X")));
    }
    // Um valor FF termina a área de um texto. Em Emerald, um intervalo
    // de zeros dentro da área pode ser uma série de espaços, não uma reserva.
    readonly List<int> starts=new List<int>(), ends=new List<int>();
    internal void Map(byte[] data,int editing){
      starts.Clear();ends.Clear();
      foreach(int address in Addresses.OrderBy(offset=>offset)){
        if(address==editing || address<0xC0 || address>=data.Length)continue;
        if(ends.Count>0 && address<ends[ends.Count-1])continue;
        int terminator=TextTable.End(data,address,data.Length);
        starts.Add(address);
        ends.Add(Math.Min(terminator+1,data.Length));
      }
    }
    internal bool Occupied(int pos,int size){
      if(size<=0)return false;
      int at=starts.BinarySearch(pos+size-1);
      if(at<0)at=~at-1;
      return at>=0 && ends[at]>pos;
    }
    internal int SkipOccupied(int pos,ref int range){
      while(range<ends.Count && ends[range]<=pos)range++;
      return range<starts.Count && pos>=starts[range]?ends[range]:pos;
    }
  }

  internal sealed partial class Rom {
    const int Header=0xC0, MaxSize=0x2000000;
    // 00 é um espaço na tabela de texto. Nunca é preenchimento livre.
    const byte FreeByte=0xFF;
    IndexSnapshot selection;
    OffsetEntry shown;
    static InvalidOperationException Changed(){
      return new InvalidOperationException("The ROM or INI changed. Reopen the ROM and select the text again.");
    }
    void CheckRange(int offset,int length){
      if(offset<Header || length<1 || Data.Length>MaxSize || offset>Data.Length-length)
        throw new InvalidOperationException("Unsafe write outside ROM data or inside the header.");
    }
    static FileStream Locked(string path,bool write){
      var stream=new FileStream(path,FileMode.Open,write?FileAccess.ReadWrite:FileAccess.Read,FileShare.Read);
      try{if(write)SingleFile(stream);return stream;}
      catch{stream.Dispose();throw;}
    }
    static void Verify(FileStream stream,byte[] expected){
      if(stream.Length!=expected.Length)throw Changed();
      stream.Position=0;
      byte[] buffer=new byte[65536];
      for(int at=0;at<expected.Length;){
        int n=stream.Read(buffer,0,Math.Min(buffer.Length,expected.Length-at));
        if(n==0)throw Changed();
        for(int i=0;i<n;i++)if(buffer[i]!=expected[at+i])throw Changed();
        at+=n;
      }
    }
    internal Result SelectText(OffsetEntry entry,bool jp){
      shown=null;selection=null;
      var index=CurrentIndex(entry);
      if(Ini.Offset(IndexPath,entry.Section,entry.Key)!=index.Hex)throw Changed();
      int pos=index.Address;
      int len=CheckTextTarget(pos);
      entry.Hex=index.Hex;
      selection=index;shown=entry;
      return new Result{Offset=pos,Length=len,Text=TextTable.Decode(Data,pos,jp)};
    }
    static byte[] Pointer(int position){
      return BitConverter.GetBytes(checked(0x08000000+position));
    }
    static bool Intersects(int a,int n,int b,int m){return a<b+m && b<a+n;}
    readonly byte[] allocationSettings;
    int Free(int count,IndexSnapshot index,int avoid,int avoidLength,References refs){
      int first;
      if(allocationSettings==null)throw new InvalidOperationException("Check settings.ini and reopen the ROM.");
      string literal=new IndexSnapshot(allocationSettings).Setting("FreeSpaceOffset");
      if(!int.TryParse(literal,NumberStyles.None,CultureInfo.InvariantCulture,out first) ||
         first<=Header || first>Data.Length)
        throw new InvalidOperationException("Invalid FreeSpaceOffset in settings.ini.");
      byte free=FreeByte;
      int run=0,range=0;
      for(int i=first-1;i<Data.Length;i++){
        int next=index.SkipOccupied(i,ref range);
        if(next>i){run=0;i=next-1;continue;}
        if(Data[i]!=free || refs.Taken[i] || (i>=avoid && i-avoid<avoidLength)){
          run=0;continue;
        }
        if(++run==count)return i-count+1;
      }
      throw new InvalidOperationException("No free space was found!");
    }
    bool Fits(int pos,int oldLen,int newLen,IndexSnapshot index,References refs){
      if(newLen<=oldLen)return true;
      int after=pos+oldLen+1, required=newLen-oldLen+1;
      if(after>Data.Length-required || index.Occupied(after,required))return false;
      for(int i=0;i<required;i++)if(Data[after+i]!=FreeByte || refs.Taken[after+i])return false;
      return true;
    }
    // O plano é construído integralmente antes do primeiro Put. Uma revisão de
    // arquivos abertos com FileShare.Read detecta inclusive alterações no diálogo.
    sealed class Part {
      internal int Pos;
      internal byte[] Bytes;
      internal Part(int pos,byte[] bytes){Pos=pos;Bytes=bytes;}
    }
    // O verificador implementa este método parcial. Sem ele, o compilador
    // remove chamadas e argumentos do executável de uso.
    static partial void Probe(string point,FileStream stream);
    static void ReplaceIndex(FileStream file,byte[] data,bool restoring=false){
      file.Position=0;
      file.Write(data,0,data.Length);
      if(!restoring)Probe("index-written",file);
      file.SetLength(data.Length);
      file.Flush(true);
      if(!restoring)Probe("index-flushed",file);
      Verify(file,data);
    }
    static IOException Restored(Exception cause){
      return new IOException("Save failed. Original data restored.",cause);
    }
    static IOException RecoveryFailed(Exception cause){
      return new IOException("Recovery failed. Check both files and restore your backup.",cause);
    }
    // Não abandonar os outros trechos se uma faixa falhar durante a restauração.
    // Repetir uma vez com os arquivos ainda bloqueados. O que vale é a releitura.
    void Restore(FileStream rom,List<Part> plan,int attempted,FileStream index,byte[] original){
      Exception last=null;
      bool romOK=false,iniOK=original==null;
      for(int pass=0;pass<2;pass++){
        if(!romOK){
          for(int i=0;i<attempted;i++){
            Part part=plan[i];
            try{
              rom.Position=part.Pos;
              Probe("restore-rom",rom);
              rom.Write(Data,part.Pos,part.Bytes.Length);
            }catch(IOException ex){last=ex;}
          }
          try{rom.Flush(true);Verify(rom,Data);romOK=true;}
          catch(Exception ex){last=ex;}
        }
        if(!iniOK){
          try{Probe("restore-index",index);ReplaceIndex(index,original,true);iniOK=true;}
          catch(Exception ex){last=ex;}
        }
        if(romOK && iniOK)return;
      }
      selection=null;shown=null;
      throw RecoveryFailed(last);
    }
    static void Rewrite(FileStream file,byte[] before,byte[] after){
      Verify(file,before);
      try{ReplaceIndex(file,after);}
      catch(Exception error){
        for(int pass=0;pass<2;pass++){
          try{Probe("restore-index",file);ReplaceIndex(file,before,true);break;}
          catch(Exception ex){if(pass==1)throw RecoveryFailed(ex);}
        }
        throw Restored(error);
      }
    }
    void Commit(IndexSnapshot index,List<Part> plan,byte[] newIndex,bool allocated){
      int end=Header;
      plan.Sort((x,y)=>x.Pos.CompareTo(y.Pos));
      foreach(Part part in plan){
        CheckRange(part.Pos,part.Bytes.Length);
        if(part.Pos<end)throw new InvalidOperationException("Overlapping ROM changes.");
        end=part.Pos+part.Bytes.Length;
      }
      using(var settings=allocated?Locked(SettingsPath,false):null)
      using(var ini=Locked(IndexPath,newIndex!=null))
      using(var rom=Locked(FileName,true)){
        if(allocated)Verify(settings,allocationSettings);
        Verify(ini,index.Bytes);
        Verify(rom,Data);
        bool changingIndex=false;
        int attempted=0;
        try{
          foreach(Part part in plan){
            rom.Position=part.Pos;
            attempted++;
            rom.Write(part.Bytes,0,part.Bytes.Length);
            Probe("rom-written",rom);
          }
          rom.Flush(true);
          Probe("rom-flushed",rom);
          foreach(Part part in plan){
            rom.Position=part.Pos;
            byte[] actual=new byte[part.Bytes.Length];
            if(GetBlock(rom,actual)!=actual.Length || !actual.SequenceEqual(part.Bytes))
              throw new IOException("Failed to verify ROM data.");
          }
          if(newIndex!=null){changingIndex=true;ReplaceIndex(ini,newIndex);}
        }catch(Exception error){
          Restore(rom,plan,attempted,ini,changingIndex?index.Bytes:null);
          throw Restored(error);
        }
        foreach(Part part in plan)part.Bytes.CopyTo(Data,part.Pos);
        boundaries=null;
        if(newIndex!=null)treeIndex=newIndex;
      }
    }
    internal int Save(OffsetEntry entry,byte[] text,int displayedLength,Action localNotice){
      IndexSnapshot index=selection;
      if(index==null || entry!=shown || entry.Hex!=index.Hex)throw Changed();
      int old=index.Address,len=TextTable.Length(Data,old);
      if(len!=displayedLength || old+len>=Data.Length)throw Changed();
      TextTable.ValidateCodes(text,Code=="AXVE" || Code=="AXPE");
      if(text.Length>=10000)
        throw new InvalidOperationException("Text is too long.");
      // Confirmar o par aberto mesmo ao salvar sem edição. Nenhuma gravação
      // ou alteração de data é necessária se os bytes já são idênticos.
      if(text.Length==len && !text.Where((b,i)=>b!=Data[old+i]).Any()){
        using(var ini=Locked(IndexPath,false))
        using(var rom=Locked(FileName,false)){
          Verify(ini,index.Bytes);Verify(rom,Data);
        }
        return old;
      }
      index.Map(Data,old);
      if(index.Occupied(old,len+1))throw new InvalidOperationException("Another indexed text overlaps the edited area.");
      var refs=new References(this,old,len);
      if(refs.Interior)
        throw new InvalidOperationException("A pointer refers to the middle of this text. The text was not changed.");
      bool move=!Fits(old,len,text.Length,index,refs);
      if(!move && text.Length>len && localNotice!=null)localNotice();
      var plan=new List<Part>();
      byte[] payload=Enumerable.Repeat((byte)255,Math.Max(text.Length,move?0:len)+1).ToArray();
      text.CopyTo(payload,0);
      int dest=old;
      byte[] nextIndex=null;
      if(move){
        if(index.Shared)throw new InvalidOperationException("Multiple INI entries use this offset. Cannot relocate.");
        // Um byte de margem antes do destino, além do terminador real.
        dest=Free(payload.Length+1,index,old,len+1,refs)+1;
        byte[] before=Pointer(old),after=Pointer(dest);
        // Procurar antes de gravar, sobre bytes brutos. Uma única passada inclui
        // referências que atravessam os blocos de 5000 e evita ciclos de releitura.
        for(int i=Header;i<=Data.Length-4;i++){
          if(Data[i]!=before[0] || Data[i+1]!=before[1] ||
             Data[i+2]!=before[2] || Data[i+3]!=before[3])continue;
          if(refs.InMessage(i) || !CanRepoint(i))throw new InvalidOperationException("An ambiguous pointer cannot be moved safely.");
          if(index.Occupied(i,4) || Intersects(i,4,old,len+1) || Intersects(i,4,dest,payload.Length))
            throw new InvalidOperationException("Overlapping pointer and text data.");
          plan.Add(new Part(i,after));
        }
        if(plan.Count==0 && index.Occupied(old+len+1,text.Length-len))
          throw new InvalidOperationException("Another indexed text would be overwritten and the original pointer was not found.");
        if(plan.Count==0)throw new InvalidOperationException("The text pointer wasn't found!\r\nThe text can't be edited!");
        plan.Add(new Part(old,Enumerable.Repeat(FreeByte,len+1).ToArray()));
        nextIndex=index.Relocate(dest);
        if(new IndexSnapshot(nextIndex,entry).Address!=dest)throw Changed();
      }
      plan.Add(new Part(dest,payload));
      Commit(index,plan,nextIndex,move);
      entry.Hex=dest.ToString("X");
      selection=null;shown=null;
      return dest;
    }
    internal int Script(string text,int address,out int target,string literal=null){
      var index=CurrentIndex();
      byte[] encoded=text==null?new byte[0]:TextTable.Encode(text,false,true);
      TextTable.ValidateCodes(encoded,Code=="AXVE" || Code=="AXPE");
      if(encoded.Length>=10000)
        throw new InvalidOperationException("Script text is too long.");
      int size=13+(text==null?0:encoded.Length+1);
      int avoidLength=0;
      if(text==null){
        if(literal!=null && IndexSnapshot.Parse(literal)!=address)throw Changed();
        avoidLength=CheckTextTarget(address)+1;
      }
      index.Map(Data,-1);
      int location=Free(size+1,index,address,avoidLength,new References(this,0,-1));
      target=text==null?address:location+13;
      byte[] script={0x6A,0x5A,0x0F,0,0,0,0,0,0x09,0x03,0x6C,2,0};
      Pointer(target).CopyTo(script,4);
      if(text!=null)script=script.Concat(encoded).Concat(new byte[]{255}).ToArray();
      Commit(index,new List<Part>{new Part(location,script)},null,true);
      return location;
    }
  }
}
