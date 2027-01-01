using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AdvanceText {
  // Os catálogos contêm somente texto. Também conservamos os originais
  // ingleses como reserva para uma instalação portátil incompleta.
  internal static class L {
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Choice=Path.Combine(Root,"language.cfg");
    static readonly Encoding Utf8=new UTF8Encoding(false,true);
    internal const string Portuguese="pt-BR", English="en-US";
    internal static string Current {get;private set;}
    static Dictionary<string,string> words=new Dictionary<string,string>(StringComparer.Ordinal);

    static Dictionary<string,string> Read(string code){
      string file=Path.Combine(Root,"Lang",code+".lang");
      if(new FileInfo(file).Length>512*1024)throw new InvalidDataException("Invalid language file.");
      var map=new Dictionary<string,string>(StringComparer.Ordinal);
      foreach(string row in File.ReadAllLines(file,Utf8)){
        if(row.Length==0 || row.StartsWith("#",StringComparison.Ordinal))continue;
        int p=row.IndexOf('=');
        if(p<=0 || p==row.Length-1)throw new InvalidDataException("Invalid language file.");
        string key=row.Substring(0,p).Replace(@"\n","\r\n");
        string value=row.Substring(p+1).Replace(@"\n","\r\n");
        if(map.ContainsKey(key) || value.IndexOf('\0')>=0 || Fields(key)!=Fields(value))
          throw new InvalidDataException("Invalid language file.");
        map.Add(key,value);
      }
      if(!map.ContainsKey("Language"))throw new InvalidDataException("Invalid language file.");
      return map;
    }
    static string Fields(string value){
      var fields=new List<string>();
      foreach(Match m in Regex.Matches(value,@"\{\d+(?::N0)?\}"))fields.Add(m.Value);
      fields.Sort(StringComparer.Ordinal);
      return String.Join(" ",fields);
    }
    static bool TryRead(string code){
      try{words=Read(code);Current=code;return true;}
      catch(IOException){}catch(UnauthorizedAccessException){}
      catch(InvalidDataException){}catch(DecoderFallbackException){}
      return false;
    }
    internal static void Start(){
      Current=English;
      string code=Portuguese;
      try{
        if(File.Exists(Choice) && new FileInfo(Choice).Length<=64)
          code=File.ReadAllText(Choice,Utf8).Trim();
      }catch(IOException){}catch(UnauthorizedAccessException){}catch(DecoderFallbackException){}
      if(code==Portuguese && TryRead(Portuguese))return;
      TryRead(English);
    }
    internal static void Select(string code){
      if(code!=English && code!=Portuguese)throw new ArgumentException("code");
      var map=Read(code);
      string temp=Path.Combine(Root,".lang-"+Guid.NewGuid().ToString("N")+".tmp");
      bool created=false;
      try{
        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
          created=true;
          byte[] value=Utf8.GetBytes(code+Environment.NewLine);
          stream.Write(value,0,value.Length);stream.Flush(true);
        }
        if(File.Exists(Choice)){
          if((File.GetAttributes(Choice)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Cannot overwrite a linked file.");
          File.Replace(temp,Choice,null);
        }else File.Move(temp,Choice);
        created=false;
      }finally{if(created)File.Delete(temp);}
      words=map;Current=code;
    }
    internal static string T(string original){
      string translated;
      return original!=null && words.TryGetValue(original,out translated)?translated:original;
    }
    internal static string F(string original,params object[] args){
      var culture=CultureInfo.GetCultureInfo(Current??English);
      try{return String.Format(culture,T(original),args);}
      catch(FormatException){return String.Format(culture,original,args);}
    }
  }
  partial class Legacy {
    // Guardar as legendas de origem uma única vez. Nada de traduzir
    // o conteúdo dos campos de edição, os nós da ROM ou os nomes do INI.
    readonly List<Action> captions=new List<Action>();
    readonly HashSet<Menu> boundMenus=new HashSet<Menu>();
    void Remember(Control c){
      if(c is Label || c is ButtonBase || c is GroupBox || c is Form){
        string original=c.Text;
        if(original.Length!=0)captions.Add(()=>c.Text=L.T(original));
      }
      string hint=tip.GetToolTip(c);
      if(!String.IsNullOrEmpty(hint))captions.Add(()=>tip.SetToolTip(c,L.T(hint)));
      if(c.ContextMenu!=null)RememberMenu(c.ContextMenu);
      foreach(Control child in c.Controls)Remember(child);
    }
    protected void RememberMenu(Menu menu){
      if(!boundMenus.Add(menu))return;
      foreach(MenuItem item in menu.MenuItems){
        string original=item.Text;
        captions.Add(()=>item.Text=L.T(original));
        RememberMenu(item);
      }
    }
    protected void ApplyLanguage(){
      SuspendLayout();
      try{foreach(Action set in captions)set();}
      finally{ResumeLayout(true);}
      Invalidate(true);
    }
    protected override void OnLoad(EventArgs e){
      Remember(this);ApplyLanguage();base.OnLoad(e);
    }
  }
}
