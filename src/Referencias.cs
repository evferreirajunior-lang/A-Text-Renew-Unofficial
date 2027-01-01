using System;
using System.Collections;

namespace AdvanceText {
  internal sealed partial class Rom {
    int PhysicalTarget(int position){
      if(position<Header || position>Data.Length-4 || (Data[position+3]&0xFE)!=8)return -1;
      int n=Data[position] | (Data[position+1]<<8) | (Data[position+2]<<16) | ((Data[position+3]&1)<<24);
      return n>=Header && n<Data.Length?n:-1;
    }
    // Sequência fixa nas duas variantes de Add Script. Inclui o 00 final,
    // que em Emerald também é o padrão usado pelo alocador.
    bool IsDialog(int pos){
      return pos>=Header && pos<=Data.Length-13 &&
             Data[pos]==0x6A && Data[pos+1]==0x5A && Data[pos+2]==15 && Data[pos+3]==0 &&
             PhysicalTarget(pos+4)>=0 && Data[pos+8]==9 && Data[pos+9]==3 &&
             Data[pos+10]==0x6C && Data[pos+11]==2 && Data[pos+12]==0;
    }
    // Comando de mensagem seguido da chamada padrão. Também existe sem
    // o invólucro completo criado por Add Script (ex. LeafGreen 1BEE08).
    int MessageTarget(int pos){
      if(pos<Header || pos>Data.Length-8 || Data[pos]!=15 || Data[pos+1]!=0 ||
         Data[pos+6]!=9 || (Data[pos+7]!=3 && Data[pos+7]!=4))return -1;
      return PhysicalTarget(pos+2);
    }
    // Sem metadados de tipos, a evidência mínima da tabela são dois
    // endereços físicos consecutivos. Inclui tabelas não alinhadas.
    bool TableCell(int ptr){
      return PhysicalTarget(ptr)>=0 &&
             (PhysicalTarget(ptr-4)>=0 || PhysicalTarget(ptr+4)>=0);
    }
    bool TableOverlap(int start,int size){
      int end=Math.Min(start+size,Data.Length-3);
      for(int i=Math.Max(start-3,Header);i<end;i++){
        if((Data[i+3]&0xFE)==8 && TableCell(i))return true;
      }
      return false;
    }
    int CheckTextTarget(int pos){
      CheckRange(pos,1);
      if(TableOverlap(pos,1))throw new InvalidOperationException("This offset is inside a pointer table.");
      if(Bounds.Inside(pos))
        throw new InvalidOperationException("This offset is inside a text control. Select the start of the text.");
      int limit=Math.Min(Data.Length,pos+10000);
      int end=TextTable.End(Data,pos,limit,true,Code=="AXVE" || Code=="AXPE");
      if(end>=limit)throw new InvalidOperationException("Missing text terminator in the editable range.");
      if(TableOverlap(pos,end-pos+1))throw new InvalidOperationException("The selection overlaps a pointer table.");
      // Inclui o interior de uma instrução, não só o primeiro byte do script.
      for(int start=Math.Max(Header,pos-12);start<=end;start++)
        if(IsDialog(start) || (start+8>pos && MessageTarget(start)>=0))throw new InvalidOperationException("This is a dialog script. Select its text offset instead.");
      return end-pos;
    }
    // Coincidência desalinhada entre cinco instruções Thumb conectadas:
    // LDRB, MOV do byte carregado para registrador alto, dois ADD, LDRB.
    // Não descartar referências apenas por falta de alinhamento.
    bool ThumbLoad(int ptr){
      if((ptr&1)==0 || ptr<Header+3 || ptr>Data.Length-7)return false;
      int load=BitConverter.ToUInt16(Data,ptr-3),mov=BitConverter.ToUInt16(Data,ptr-1);
      int inc=BitConverter.ToUInt16(Data,ptr+1),sum=BitConverter.ToUInt16(Data,ptr+3);
      int read=BitConverter.ToUInt16(Data,ptr+5);
      return (load&0xF800)==0x7800 && (mov&0xFFC0)==0x4680 && (mov&7)<5 &&
             ((mov>>3)&7)==(load&7) && (inc&0xFE00)==0x1C00 &&
             (sum&0xFE00)==0x1800 && (((sum>>3)&7)==(inc&7) || ((sum>>6)&7)==(inc&7)) &&
             (read&0xF800)==0x7800 && ((read>>3)&7)==(sum&7);
    }
    // Os campos em scripts e tabelas compactas podem começar em qualquer
    // byte. Fora desses contextos, recusar correspondências ambíguas.
    bool CanRepoint(int ptr){
      // Um casamento de quatro bytes pode cruzar a instrução que precede
      // o endereço real. O alinhamento não autoriza alterar o comando.
      for(int j=Math.Max(Header,ptr-12);j<=ptr+3;j++)
        if((IsDialog(j) && ptr!=j+4) ||
           (ptr!=j+2 && j+8>ptr && MessageTarget(j)>=0))return false;
      for(int j=Math.Max(Header,ptr-3);j<=ptr+3;j++)
        if(j!=ptr && TableCell(j))return false;
      if(ThumbLoad(ptr))return false;
      if((ptr&3)==0)return true;
      if(ptr>=Header+2 && Data[ptr-2]==15 && Data[ptr-1]==0)return true;
      if(ptr>Header && ptr+4<Data.Length && Data[ptr-1]==0x67 && Data[ptr+4]==0x66)return true;
      if(PhysicalTarget(ptr-4)>=0 || PhysicalTarget(ptr+4)>=0)return true;
      // Campo isolado em uma reserva com preenchimento uniforme de ambos os lados.
      if(ptr<Header+4 || ptr>Data.Length-8)return false;
      for(int j=0;j<4;j++)
        if(Data[ptr-4+j]!=Data[ptr-1] || Data[ptr+4+j]!=Data[ptr-1])return false;
      return true;
    }
    // Uma posição por bit, sem guardar uma lista de referências por ocorrência.
    // Nunca reutilizar um mapa após uma gravação.
    sealed class References {
      internal readonly BitArray Taken;
      internal bool Interior;
      BitArray messages;
      internal bool InMessage(int ptr){
        if(messages==null)return false;
        for(int i=ptr;i<ptr+4;i++)if(messages[i])return true;
        return false;
      }
      // Tabelas de dados também usam ponteiros. Limitar a reserva de
      // mensagens ao intervalo editável e exigir um terminador completo.
      BitArray examined;
      // Nas imagens expandidas, quatro bytes do banco original podem
      // apontar para o meio do preenchimento da extensão. Tratar como
      // indício fraco só um prefixo uniforme não nulo, com continuidade
      // anterior e mudança exatamente no começo selecionado pelo INI.
      bool prefixOnly;
      static bool UniformPrefix(byte[] data,int target,int old){
        if(target<Header+16 || old-target<64)return false;
        byte value=data[target];
        if(value==0 || value>=250 || data[old]==value)return false;
        int first=target-16;
        const int bank=1<<24;
        // Nos primeiros bytes do banco 09 a sequência uniforme pode
        // começar na própria expansão, após o fim preenchido com FF.
        if(target>=bank && first<bank){
          for(int j=bank-16;j<bank;j++)if(data[j]!=255)return false;
          first=bank;
        }
        for(int j=first;j<old;j++)if(data[j]!=value)return false;
        return true;
      }

      void ReserveRow(byte[] data,int target,int old,int length){
        if(examined==null)examined=new BitArray(data.Length);
        if(examined[target])return;
        examined[target]=true;
        int limit=Math.Min(data.Length,target+10000);
        if(Array.IndexOf(data,(byte)255,target,limit-target)<0)return;
        int end=target;
        while(end<limit && data[end]!=255){
          int width=TextTable.Width(data,end,limit,false);
          if(width==1 && (data[end]==252 || data[end]==253))return;
          end+=width;
        }
        if(end>=limit || end==target)return;
        if(length>=0 && end>=old && UniformPrefix(data,target,old)){
          // Continua indisponível para alocações. Um script real ou uma
          // outra linha sobreposta conserva sua própria classificação.
          prefixOnly=true;
          for(int j=target;j<=end;j++)Taken[j]=true;
          return;
        }
        Protect(data,target,end,old,length);
      }
      void ReserveMessage(byte[] data,int target,int old,int length){
        if(messages==null)messages=new BitArray(data.Length);
        if(messages[target])return;
        Protect(data,target,TextTable.End(data,target,data.Length),old,length);
      }
      void Protect(byte[] data,int target,int end,int old,int length){
        if(messages==null)messages=new BitArray(data.Length);
        if(length>=0 && target<old && end>=old)Interior=true;
        // Reservar também os espaços internos e o terminador, mesmo sem INI.
        for(int j=target;j<=end && j<data.Length;j++)messages[j]=Taken[j]=true;
      }
      internal References(Rom rom,int old,int length){
        byte[] data=rom.Data;
        Taken=new BitArray(data.Length);
        var referencedZeros=rom.FreeByte==0?new BitArray(data.Length):null;
        int direct=0,last=-4;
        for(int hi=Header+3;hi<data.Length;hi++){
          if((data[hi]&0xFE)!=8)continue;
          int ptr=hi-3, target=rom.PhysicalTarget(ptr);
          if(target<0)continue;
          if(length>=0 && target==old && direct<2 && ptr-last>=4 &&
             !Intersects(ptr,4,old,length+1) && rom.CanRepoint(ptr)){
            direct++;
            last=ptr;
          }
          if(length>=0 && target>old && target<=old+length && !Intersects(ptr,4,old,length+1) && !rom.ThumbLoad(ptr))
            Interior=true;
          Taken[target]=true;
          if(referencedZeros!=null && data[target]==0)referencedZeros[target]=true;
          int start=ptr,end=ptr+4;
          if(rom.IsDialog(ptr-4)){
            start=ptr-4;end=start+13;
            ReserveMessage(data,target,old,length);
          }
          else if(rom.MessageTarget(ptr-2)>=0){
            start=ptr-2;end=start+8;
            ReserveMessage(data,target,old,length);
          }
          else if(rom.TableCell(ptr))ReserveRow(data,target,old,length);
          for(int j=start;j<end;j++)Taken[j]=true;
        }
        // Exigir duas referências independentes ao início da seleção.
        if(prefixOnly && direct<2)Interior=true;
        if(referencedZeros!=null){
          bool skip=false;
          for(int j=Header;j<data.Length;j++){
            if(data[j]!=0)skip=false;
            else if(skip || referencedZeros[j]){Taken[j]=true;skip=true;}
          }
        }
      }
    }
  }
}
