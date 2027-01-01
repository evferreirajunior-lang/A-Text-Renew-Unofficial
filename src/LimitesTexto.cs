using System;
using System.Collections;
using System.Collections.Generic;

namespace AdvanceText {
  internal sealed partial class Rom {
    // Um resultado textual deve começar num caractere completo, não no
    // argumento de uma cor ou no número de uma variável. Marcar sob demanda
    // uma única vez por imagem, inclusive quando Resume começa no argumento.
    sealed class TextBoundaries {
      readonly byte[] data;
      internal readonly byte[] Index;
      readonly HashSet<int> anchors;
      readonly int[] ordered;
      int anchorIndex;
      BitArray hidden;
      int next=Header;
      int indexed=-1;
      internal TextBoundaries(byte[] bytes,byte[] index){
        data=bytes;Index=index;
        anchors=index==null?new HashSet<int>():new IndexSnapshot(index).Addresses;
        ordered=new int[anchors.Count];anchors.CopyTo(ordered);Array.Sort(ordered);
      }
      bool Anchor(int pos){return pos>=Header && anchors.Contains(pos);}
      internal bool Inside(int pos){
        if(pos<=Header || pos>=data.Length)return false;
        if(next<=pos){
          bool possible=false;
          for(int k=Math.Max(Header,pos-4);k<pos;k++)
            if(data[k]==252 || data[k]==253){possible=true;break;}
          if(!possible)return false;
        }
        while(next<=pos){
          int at=next++;
          while(anchorIndex<ordered.Length && ordered[anchorIndex]<=at){
            if(ordered[anchorIndex]==at)indexed=at;
            anchorIndex++;
          }
          byte b=data[at];
          if(b==255 || at-indexed>=10000)indexed=-1;
          if(b!=252 && b!=253)continue;
          int width=TextTable.Width(data,at,data.Length,false);
          for(int i=1;i<width;i++){
            // Um byte aleatório antes de uma mensagem conhecida não pode
            // esconder seu início. Um comando da própria mensagem prevalece.
            if(indexed<0 && Anchor(at+i))break;
            if(hidden==null)hidden=new BitArray(data.Length);
            hidden[at+i]=true;
            next++;
          }
        }
        return hidden!=null && hidden[pos];
      }
      internal int Beginning(int match,Rom rom){
        int first=Math.Max(0,match-9999),candidate=-1;
        for(int i=match;i>=first;i--){
          if(i<match && data[i]==255 && !Inside(i)){candidate=i+1;break;}
          if(Anchor(i) && !Inside(i)){candidate=i;break;}
        }
        // Algumas entradas apontam para código, não para o texto. Uma
        // referência explícita mais próxima não pode cruzar um terminador.
        for(int i=Math.Max(Header,first);i+8<=match;i++){
          if(data[i]!=15)continue;
          int target=rom.MessageTarget(i);
          if(target>candidate && target>=i+8 && target<=match && !Inside(target))
            candidate=target;
        }
        return candidate<0?match:candidate;
      }
    }
    TextBoundaries boundaries;
    TextBoundaries Bounds {
      get {
        if(boundaries==null || boundaries.Index!=treeIndex)
          boundaries=new TextBoundaries(Data,treeIndex);
        return boundaries;
      }
    }
  }
}
