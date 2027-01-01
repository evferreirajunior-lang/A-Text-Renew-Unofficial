// Reconstrução comportamental de Advance-Text 3.2.1. Não executa o binário VB6.
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Reflection;

namespace AdvanceText {
  internal static partial class TextTable {
    internal static string[][] Maps=new string[][]{new string[250],new string[250]};
    static readonly Dictionary<string,byte> single=new Dictionary<string,byte>(StringComparer.Ordinal);
    static readonly Dictionary<string,string> codes=new Dictionary<string,string> {
      { "[PLAYER]",@"\v[&H01]" },{ "[RIVAL]",@"\v[&H06]" },{ "[POKéBLOCK]","[PO][Ke][BL][OC][K]" },
      { "[VERSION]",@"\v[&H07]" },{ "[TEAM1]",@"\v[&H08]" },{ "[TEAM2]",@"\v[&H09]" },
      { "[LEADER1]",@"\v[&H0A]" },{ "[LEADER2]",@"\v[&H0B]" },{ "[LEGEND1]",@"\v[&H0C]" },
      { "[LEGEND2]",@"\v[&H0D]" },{ "[SMALL]",@"\c[&H06][&H02]" },{ "[RED]",@"\c[&H01][&H06]" },
      { "[BLUE]",@"\c[&H01][&H08]" },{ "[BLACK]",@"\c[&H01][&H02]" }
    };
    static TextTable() {
      using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("tabelas.tsv"),Encoding.UTF8)){
        r.ReadLine();
        for(int i=0;i<250;i++){
          string[] row=r.ReadLine().Split('\t');
          Maps[0][i]=row[1];Maps[1][i]=row[2];
          single[row[1]]=(byte)i;
        }
      }
      single["[.]"]=176;single["[\"]"]=177;single["[']"]=179;
    }
    internal static int Length(byte[] data,int start){
      if(start<0 || start>=data.Length)throw new ArgumentOutOfRangeException("offset");
      return End(data,start,data.Length)-start;
    }
    internal static string Decode(byte[] data,int start,bool japanese=false) {
      int end=start+Length(data,start);
      var b=new StringBuilder();
      string[] map=Maps[japanese?1:0];
      for(int i=start;i<end;i++){
        byte x=data[i];
        if(x<250)b.Append(map[x]);
        else if(x==250 || x==254)b.Append("\r\n");
        else if(x==251)b.Append("\r\n\r\n");
        else i=AppendControl(b,data,i,end)-1;
      }
      foreach(var kv in codes)b.Replace(kv.Value,kv.Key);
      return b.ToString();
    }
    internal static byte[] Encode(string text,bool special=false,bool strict=false) {
      return EncodeExpanded(Expand(text),special,strict,null);
    }
    // As equivalências valem só onde o usuário digitou o próprio símbolo.
    // Códigos explícitos e argumentos dos controles são valores literais.
    internal static byte[] SearchTerm(string text,out byte[] map,out List<int> exact){
      var variants=new List<int>();
      byte[] term=EncodeExpanded(Expand(text),false,true,null,variants);
      map=null;exact=null;
      if(variants.Count==0)return term;
      var natural=new bool[term.Length];
      foreach(int i in variants)natural[i]=true;
      for(int i=0;i<term.Length;){
        int width=Width(term,i,term.Length,false);
        for(int k=1;k<width;k++)natural[i+k]=false;
        i+=width;
      }
      map=new byte[256];
      for(int j=0;j<256;j++)map[j]=(byte)j;
      foreach(int i in variants){
        if(!natural[i])continue;
        switch(term[i]){
          case 250:case 251:case 254:map[250]=map[251]=254;break;
          case 0x2C:case 0xAF:map[0x2C]=0xAF;break;
          case 0xB1:case 0xB2:map[0xB2]=0xB1;break;
          case 0xB3:case 0xB4:map[0xB3]=0xB4;break;
        }
      }
      exact=new List<int>();
      for(int i=0;i<term.Length;i++){
        if(natural[i])continue;
        byte v=term[i];
        if((v==250 || v==251 || v==254) && map[250]==254 ||
           (v==0x2C || v==0xAF) && map[0x2C]==0xAF ||
           (v==0xB1 || v==0xB2) && map[0xB2]==0xB1 ||
           (v==0xB3 || v==0xB4) && map[0xB3]==0xB4)exact.Add(i);
      }
      return term;
    }
    static byte[] EncodeExpanded(string text,bool special,bool strict,Dictionary<int,Mark> keep,List<int> variants=null){

      var bytes=new List<byte>();bool line=false,quote=false;
      for(int i=0;i<text.Length;i++){
        char x=text[i];byte v=0;
        Mark m;
        if(keep!=null && keep.TryGetValue(i,out m)){
          bytes.AddRange(m.Bytes);
          if(x=='"')quote=!quote;
          else if(x=='\r')line=m.Bytes[m.Bytes.Length-1]!=251;
          i=m.End-1;
          continue;
        }
        if(x=='\n'){
          if(strict)throw new InvalidOperationException("Invalid line break.");
          v=255;
        }
        else if(x=='\r'){
          if(i+1==text.Length || text[i+1]!='\n'){
            if(strict)throw new InvalidOperationException("Invalid line break.");
            bytes.Add(0);continue;
          }
          i++;
          if(!special && i+2<text.Length && text[i+1]=='\r' && text[i+2]=='\n'){
            i+=2;line=false;v=251;
          }else {v=(byte)(special||!line?254:250);line=true;}
        } else if(x=='\\' && i+1<text.Length && (text[i+1]=='c'||text[i+1]=='v')){
          if(strict && (i+8>text.Length || text.Substring(i+2,3)!="[&H" || text[i+7]!=']'))
            throw new InvalidOperationException(L.F("Missing control code at position {0}.",i+1));
          v=(byte)(text[++i]=='c'?252:253);
        } else if(x=='['){
          bool known=false;
          int j=text.IndexOf(']',i+1,Math.Min(5,text.Length-i-1));
          if(j>0 && j-i<=5){
            string token=text.Substring(i,j-i+1);
            if(single.TryGetValue(token,out v) || (token.Length==6 && token.StartsWith("[&H",StringComparison.Ordinal) && byte.TryParse(token.Substring(3,2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out v))){i=j;known=true;}
          }
          if(strict && !known)throw new InvalidOperationException(L.F("Invalid control code at position {0}.",i+1));
        } else if(x=='"'){v=(byte)(quote?178:177);quote=!quote;}
        else if(!single.TryGetValue(x.ToString(),out v) && strict)
          throw new InvalidOperationException(L.F("Unsupported character at position {0}.",i+1));
        if(variants!=null && (x=='\r'||x=='·'||x=='"'||x=='\''))variants.Add(bytes.Count);
        bytes.Add(v);
      }
      return bytes.ToArray();
    }
  }
  internal sealed class OffsetEntry {
    public string Section,Key,Hex;
    public int Address {
      get {
        if(string.IsNullOrEmpty(Hex))return 0;
        // O formulário converte a expressão completa com o prefixo &H.
        // Um espaço depois do prefixo não equivale ao espaço no fim.
        int n;
        if(Rom.VarI4FromStr("&H"+Hex,0x400,0,out n)<0)
          throw new FormatException("Error: Type mismatch!");
        return n;
      }
    }
  }
  internal sealed class Section {
    public string Name;
    public List<OffsetEntry> Entries=new List<OffsetEntry>();
  }
  internal static class Ini {
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,SetLastError=true)]
    static extern bool WritePrivateProfileString(string sect,string key,string value,string path);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi)]
    static extern uint GetPrivateProfileString(string section,string key,string fallback,
                                               StringBuilder value,uint capacity,string path);
    internal static string Offset(string path,string section,string key) {
      // A árvore conserva nomes. Sem a chave ou o arquivo, o VB6 lê
      // endereço vazio, que leva o Get ao primeiro byte da ROM.
      // O limite inclui o terminador. Com 255 dígitos o último se perde.
      var value=new StringBuilder(255);
      GetPrivateProfileString(section,key,"",value,(uint)value.Capacity,Path.GetFullPath(path));
      return value.ToString();
    }
    internal static bool Write(string path,string section,string key,string value) {
      return WritePrivateProfileString(section,key,value,Path.GetFullPath(path));
    }
    internal static readonly Encoding Ansi=Encoding.GetEncoding(1252);
    [DllImport("kernel32.dll",EntryPoint="GetPrivateProfileStringA",CharSet=CharSet.Ansi,ExactSpelling=true)]
    static extern uint ProfileList(string section,string key,string fallback,
                                   [Out] byte[] names,uint capacity,string path);
    internal static IEnumerable<string> Names(string path,string section=null){
      // O perfil do Windows enumera cabeçalhos com a grafia original,
      // mas consulta a primeira seção de mesmo nome ao obter as chaves.
      // Só os nomes completos entram quando a lista excede o buffer.
      var bytes=new byte[8192];
      int used=(int)ProfileList(section,null,"",bytes,(uint)bytes.Length,Path.GetFullPath(path));
      int start=0;
      for(int i=0;i<used;i++){
        if(bytes[i]!=0)continue;
        // Uma seção [] é omitida. Já a chave vazia (=offset)
        // continua aparecendo entre os filhos da seção.
        if(section!=null || i>start)yield return Ansi.GetString(bytes,start,i-start);
        start=i+1;
      }
    }
    internal static List<Section> Load(string path,bool withValues=true) {
      var list=new List<Section>();
      foreach(string name in Names(path)){
        var group=new Section{Name=name};
        foreach(string key in Names(path,name)){
          group.Entries.Add(new OffsetEntry{Section=name,Key=key,Hex=withValues?Offset(path,name,key):null});
        }
        list.Add(group);
      }
      return list;
    }
    internal static string Header(Rom rom) {
      string sep="'********************************************'";
      var country=new Dictionary<char,string>{{'E',"English"},{'J',"Japanese"},{'D',"German"},{'F',"French"},{'I',"Italian"},{'S',"Spanish"}};
      var company=new Dictionary<string,string>{{"01","Nintendo"},{"08","Capcom"},{"A4","Konami"},{"B2","Bandai"},{"9B","Tecmo"},{"70","Infograms"},{"AF","Universal I. S."}};
      string language,maker;
      if(!country.TryGetValue(rom.Code[3],out language))language="Unknown";
      if(!company.TryGetValue(Ansi.GetString(rom.Data,176,2),out maker))maker="Unknown";
      return string.Join("\r\n",new[]{sep,"'","' Advance-Text Offset-file","'","' Created with Advance-Text Version: 3.2.1","'","' Created on: "+DateTime.Now.ToString("G"),"'",sep,"'","' ROM Name     : "+Ansi.GetString(rom.Data,160,12).Replace('\0',' ').Replace('\r',' ').Replace('\n',' '),"' ROM Code     : "+rom.Code,"' ROM Language : "+language,"' ROM Maker    : "+maker,"'",sep});
    }
  }
  internal sealed class Result {
    internal int Offset,Length,Next;
    internal string Text;
  }
  internal sealed partial class Rom {
    const int SearchBlock=5000;
    [DllImport("oleaut32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    internal static extern int VarI4FromStr(string text,uint lcid,uint flags,out int result);
    internal string FileName,Code,IndexPath,SettingsPath;
    internal byte[] Data;
    internal Rom(string file,string dir){
      FileName=Path.GetFullPath(file);
      using(var input=Locked(FileName,false)){
        if(input.Length>MaxSize || input.Length<Header)
          throw new InvalidOperationException("Unsupported ROM size.");
        Data=new byte[(int)input.Length];
        if(GetBlock(input,Data)!=Data.Length)throw Changed();
      }
      Code=Ini.Ansi.GetString(Data,172,4);
      if(Code.IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new FormatException("Error: Type mismatch!");
      IndexPath=Path.Combine(dir,Code+".ini");SettingsPath=Path.Combine(dir,"settings.ini");
      try{allocationSettings=File.ReadAllBytes(SettingsPath);}
      catch(IOException){allocationSettings=null;}
      catch(UnauthorizedAccessException){allocationSettings=null;}
    }
    static int GetBlock(FileStream f,byte[] b){
      int total=0;
      while(total<b.Length){
        int n=f.Read(b,total,b.Length-total);
        if(n==0){Array.Clear(b,total,b.Length-total);break;}
        total+=n;
      }
      return total;
    }
    void ConfirmSource(){
      using(var stream=Locked(FileName,false))Verify(stream,Data);
    }
    Result Preview(int pos,bool jp,bool preview){
      if(pos<0 || pos>=Data.Length)throw Changed();
      int count=Math.Min(Data.Length-pos,10000);
      var block=new byte[count];Buffer.BlockCopy(Data,pos,block,0,count);
      return new Result{Offset=pos,Text=TextTable.Decode(block,0,jp),Length=TextTable.Length(block,0)};
    }
    internal Result Read(int pos,bool jp=false,bool preview=false) {
      ConfirmSource();
      return Preview(pos,jp,preview);
    }
    // Procurar com prefixos da sequência normalizada e conferir as posições
    // literais nas consultas mistas. Uma rejeição preserva o próximo prefixo.
    // FA e FE ocupam uma linha visual. FB ocupa duas, mas não pode
    // ser dividido entre dois resultados. A posição de Resume é física.
    int FindLines(byte[] raw,int start,byte[] map,List<int> exact,bool literal){
      int size=raw.Length;
      foreach(byte b in raw)if(b==251)size++;
      var key=new byte[size];
      var back=new int[size];
      var index=new int[size];
      var require=new List<int>();
      int cursor=0,check=0;
      for(int i=0;i<raw.Length;i++){
        if(check<exact.Count && exact[check]==i){
          require.Add(cursor);check++;
        }
        index[cursor]=i;key[cursor++]=map[raw[i]];
        if(raw[i]==251)key[cursor++]=254;
      }
      for(int i=1,j=0;i<size;i++){
        while(j>0 && key[i]!=key[j])j=back[j-1];
        if(key[i]==key[j])j++;
        back[i]=j;
      }
      var source=new int[size];
      int head=0,matched=0;
      for(int pos=start;pos<Data.Length;pos++){
        byte b=map[Data[pos]];
        int units=Data[pos]==251?2:1;
        for(int k=0;k<units;k++){
          source[head]=k==0?pos:~pos;
          if(++head==size)head=0;
          while(matched>0 && key[matched]!=b)matched=back[matched-1];
          if(key[matched]!=b || ++matched!=size)continue;
          matched=back[matched-1];
          if(source[head]<0 || k+1<units || (!literal && (Bounds.Inside(source[head]) || TableOverlap(source[head],pos+1-source[head]))))continue;
          bool ok=true;
          foreach(int unit in require){
            int at=source[(head+unit)%size];
            if(at<0 || Data[at]!=raw[index[unit]]){ok=false;break;}
          }
          if(ok)return source[head];
        }
      }
      return -1;
    }
    int FindText(byte[] raw,int start,byte[] map,List<int> exact,bool literal){
      if(raw.Length==0 || raw.Length>SearchBlock || start<0)return -1;
      if(map!=null && map[250]==254)return FindLines(raw,start,map,exact,literal);
      byte[] key=raw;
      if(map!=null){
        key=new byte[raw.Length];
        for(int i=0;i<key.Length;i++)key[i]=map[raw[i]];
      }
      int[] back=new int[key.Length];
      for(int i=1,j=0;i<key.Length;i++){
        while(j>0 && key[i]!=key[j])j=back[j-1];
        if(key[i]==key[j])j++;
        back[i]=j;
      }
      for(int pos=start,matched=0;pos<Data.Length;pos++){
        byte b=map==null?Data[pos]:map[Data[pos]];
        while(matched>0 && key[matched]!=b)matched=back[matched-1];
        if(key[matched]!=b || ++matched!=key.Length)continue;
        int at=pos+1-key.Length;
        if(!literal && (Bounds.Inside(at) || TableOverlap(at,key.Length))){matched=back[matched-1];continue;}
        if(exact==null || exact.Count==0)return at;
        int j=0;
        while(j<exact.Count && raw[exact[j]]==Data[at+exact[j]])j++;
        if(j==exact.Count)return at;
        // Conferir primeiro o byte que rejeitou o último candidato.
        int failed=exact[j];exact[j]=exact[0];exact[0]=failed;
        matched=back[matched-1];
      }
      return -1;
    }
    internal Result Search(string text,int start,bool begin,bool jp) {
      if(string.IsNullOrEmpty(text) || start<0)return null;
      byte[] map;List<int> exact;
      byte[] term=TextTable.SearchTerm(text,out map,out exact);
      // A ocorrência, a prévia e o eventual cadastro devem usar a mesma versão.
      ConfirmSource();
      // A notação hexadecimal inicial permite localizar o byte físico.
      bool literal=text.StartsWith("[&H",StringComparison.Ordinal);
      int match=FindText(term,Math.Max(start,1),map,exact,literal);
      if(match<0)return null;
      int offset=begin?Bounds.Beginning(match,this):match;
      var result=Preview(offset,jp,true);
      result.Next=match+1;
      return result;
    }
  }
}
