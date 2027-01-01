using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdvanceText {
  internal static partial class TextTable {
    // Guardar apenas os símbolos que têm mais de uma escrita binária.
    // Cada trecho é um símbolo, ou a sequência inteira de quebras adjacentes.
    sealed class Mark {
      internal int Start,End;
      internal string Glyph;
      internal byte[] Bytes;
    }
    static List<Mark> Marks(string text){
      var marks=new List<Mark>();
      for(int i=0;i<text.Length;){
        int start=i;
        switch(text[i]){
          case '[':
            int close=text.IndexOf(']',i+1);
            if(close<0)throw new InvalidOperationException("Unclosed control code.");
            i=close+1;continue;
          case '\r':
            while(i+1<text.Length && text[i]=='\r' && text[i+1]=='\n')i+=2;
            if(i==start)throw new InvalidOperationException("Invalid line break.");
            break;
          case '"':case '\'':case '·':i++;break;
          default:i++;continue;
        }
        marks.Add(new Mark{Start=start,End=i,Glyph=text.Substring(start,i-start)});
      }
      return marks;
    }
    static string Expand(string text){
      foreach(var kv in codes)text=text.Replace(kv.Key,kv.Value);
      return text;
    }
    // Cria o mapa ao decodificar, antes das abreviações como [PLAYER].
    static List<Mark> Originals(byte[] data,int start,int length,out string visual){
      var marks=new List<Mark>();
      var view=new StringBuilder();
      int limit=start+length;
      for(int i=start;i<limit;){
        int pos=i,at=view.Length;byte b=data[i++];
        if(b==252 || b==253){
          i=AppendControl(view,data,pos,limit);
          continue;
        }
        if(b==250 || b==251 || b==254){
          view.Append(b==251?"\r\n\r\n":"\r\n");
          while(i<limit && (data[i]==250 || data[i]==251 || data[i]==254))
            view.Append(data[i++]==251?"\r\n\r\n":"\r\n");
        }else{
          view.Append(Maps[0][b]);
          if(b!=0x2c && b!=0xaf && (b<0xb1 || b>0xb4))continue;
        }
        byte[] original=new byte[i-pos];Buffer.BlockCopy(data,pos,original,0,i-pos);
        marks.Add(new Mark{Start=at,End=view.Length,Glyph=view.ToString(at,view.Length-at),Bytes=original});
      }
      visual=view.ToString();
      return marks;
    }
    // Alinhar cada símbolo separadamente. Uma aspa nova não deve reescrever
    // pontos, apóstrofos e quebras que ficaram entre duas alterações.
    static string Context(string text,Mark item,int left,int right){
      if(item.Start<left || text.Length-item.End<right)return null;
      return text.Substring(item.Start-left,left)+text.Substring(item.End,right);
    }
    static Dictionary<string,Mark> Windows(string text,List<Mark> marks,int left,int right){
      var unique=new Dictionary<string,Mark>(StringComparer.Ordinal);
      foreach(var m in marks){
        string key=Context(text,m,left,right);
        if(key!=null)unique[key]=unique.ContainsKey(key)?null:m;
      }
      return unique;
    }
    static void Align(string display,string current,List<Mark> old,List<Mark> next,Dictionary<int,Mark> keep){
      if(old.Count==0 || next.Count==0)return;
      // Associar vizinhanças únicas mesmo se duas frases trocaram de
      // posição sem mudar a contagem. Priorizar o contexto dos dois lados.
      bool uniform=old.All(m=>m.Bytes.SequenceEqual(old[0].Bytes));
      if(uniform && old.Count>=next.Count){
        for(int i=0;i<next.Count;i++)keep[next[i].Start]=old[i];
        return;
      }
      if(old.Count>1 || next.Count>1){
        for(int side=0;side<3;side++){
          foreach(int width in new[]{6,3,2,1}){
            int left=side==1?0:width,right=side==2?0:width;
            var a=Windows(display,old,left,right);
            var b=Windows(current,next,left,right);
            var used=new HashSet<Mark>();
            foreach(var pair in b){
              Mark found;
              if(pair.Value==null || !a.TryGetValue(pair.Key,out found) || found==null)continue;
              keep[pair.Value.Start]=found;used.Add(found);
            }
            if(used.Count>0){
              old.RemoveAll(m=>used.Contains(m));
              next.RemoveAll(m=>keep.ContainsKey(m.Start));
              if(next.Count==0 || old.Count==0)return;
            }
          }
        }
      }
      if(old.Count==next.Count){
        for(int i=0;i<next.Count;i++)keep[next[i].Start]=old[i];
        return;
      }
      if(next.Count<old.Count && old.All(m=>m.Bytes.SequenceEqual(old[0].Bytes))){
        for(int i=0;i<next.Count;i++)keep[next[i].Start]=old[i];
        return;
      }
      // As grafias restantes não podem ser distinguidas pelo texto exibido.
      // Aceitar a forma explícita em vez de trocar silenciosamente um byte.
      string glyph=next[0].Glyph;
      string codes=glyph=="·"?"[&H2C] or [&HAF]":glyph=="\""?"[&HB1] or [&HB2]":
                   glyph=="'"?"[&HB3] or [&HB4]":"[&HFA], [&HFB] or [&HFE]";
      throw new InvalidOperationException(L.F("Ambiguous repeated symbol at position {0}. Use {1} to specify the intended bytes.",next[0].Start+1,codes));
    }
    internal static byte[] Edited(byte[] data,int start,int length,string input,bool special){
      string display;
      var original=Originals(data,start,length,out display);
      string current=Expand(input);
      if(current==display && !special){
        var exact=new byte[length];Buffer.BlockCopy(data,start,exact,0,length);
        return exact;
      }
      var updated=Marks(current);
      int prefix=0,suffix=0;
      while(prefix<display.Length && prefix<current.Length && display[prefix]==current[prefix])prefix++;
      while(suffix<display.Length-prefix && suffix<current.Length-prefix &&
            display[display.Length-suffix-1]==current[current.Length-suffix-1])suffix++;
      var known=new Dictionary<int,Mark>();
      foreach(Mark m in original){
        if(m.End<=prefix)known[m.Start]=m;
        else if(m.Start>=display.Length-suffix)known[m.Start+current.Length-display.Length]=m;
      }
      var keep=new Dictionary<int,Mark>();
      var used=new HashSet<Mark>();
      var groups=new Dictionary<string,List<Mark>>(StringComparer.Ordinal);
      foreach(Mark m in updated){
        if(special && m.Glyph[0]=='\r')continue;
        Mark old;
        if(known.TryGetValue(m.Start,out old) && m.Glyph==old.Glyph){
          keep[m.Start]=old;used.Add(old);continue;
        }
        List<Mark> group;
        if(!groups.TryGetValue(m.Glyph,out group))groups[m.Glyph]=group=new List<Mark>();
        group.Add(m);
      }
      var available=original.Where(m=>!used.Contains(m)).ToLookup(m=>m.Glyph,StringComparer.Ordinal);
      foreach(var pair in groups)Align(display,current,available[pair.Key].ToList(),pair.Value,keep);
      // EncodeExpanded avança pelas posições no texto novo.
      foreach(Mark m in updated){
        Mark prior;
        if(keep.TryGetValue(m.Start,out prior)){m.Bytes=prior.Bytes;keep[m.Start]=m;}
      }
      return EncodeExpanded(current,special,true,keep);
    }
  }
}
