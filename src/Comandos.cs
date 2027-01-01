using System;
using System.Text;

namespace AdvanceText {
  internal static partial class TextTable {
    // Número de argumentos depois do identificador de um controle FC.
    // A tabela de formatos e os limites por família estão em documentacao.
    internal static int Args(int id){
      switch(id){
        case 0x04:return 3;
        case 0x0b:case 0x10:return 2;
        case 0x01:case 0x02:case 0x03:case 0x05:case 0x06:case 0x08:
        case 0x0c:case 0x0d:case 0x0e:case 0x11:case 0x12:case 0x13:case 0x14:return 1;
        case 0:case 7:case 9:case 10:case 15:case 21:case 22:case 23:case 24:return 0;
        default:return -1;
      }
    }
    internal static int Width(byte[] bytes,int at,int end,bool strict){
      int symbol=bytes[at];
      if(symbol!=0xFC && symbol!=0xFD)return 1;
      if(at+1<end){
        int id=bytes[at+1];
        int extra=symbol==0xFD?(id==255?-1:0):Args(id);
        if(extra>=0 && extra<=end-at-2)return 2+extra;
      }
      if(strict)throw new InvalidOperationException(L.F("Unknown or incomplete control at byte {0}.",at+1));
      return 1;
    }
    internal static void ValidateCodes(byte[] bytes,bool early){
      for(int i=0;i<bytes.Length;){
        if(bytes[i]==255)throw new InvalidOperationException(L.F("Embedded FF terminator at byte {0}.",i+1));
        int width=Width(bytes,i,bytes.Length,true);
        if(early && bytes[i]==252 && bytes[i+1]>22)
          throw new InvalidOperationException("Unsupported text control for this ROM.");
        i+=width;
      }
    }
    internal static int End(byte[] data,int start,int end,bool strict=false,bool early=false){
      for(int i=start;i<end;){
        if(data[i]==255)return i;
        int step=Width(data,i,end,strict);
        if(early && data[i]==252 && data[i+1]>22)
          throw new InvalidOperationException("Unsupported text control for this ROM.");
        i+=step;
      }
      return end;
    }
    internal static int AppendControl(StringBuilder view,byte[] bytes,int at,int end){
      int width=Width(bytes,at,end,false);
      if(width==1)view.Append("[&H"+bytes[at].ToString("X2")+"]");
      else{
        view.Append(bytes[at]==252?@"\c":@"\v");
        for(int j=at+1;j<at+width;j++)view.Append("[&H"+bytes[j].ToString("X2")+"]");
      }
      return at+width;
    }
  }
}
