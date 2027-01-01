using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace AdvanceText {
  sealed class SearchDialog : Legacy {
    readonly MainForm main;
    Rom rom {get{return main.ActiveRom;}}
    readonly TextBox term,preview;
    readonly CheckBox beginning;
    readonly RadioButton jp;
    readonly XP resume,write;
    readonly Label status;
    Result found;
    readonly Control[] tabOrder;
    bool hadButtonFocus,menuNavigation;
    readonly System.Diagnostics.Stopwatch menuClock=new System.Diagnostics.Stopwatch();
    long nextNavigation;
    // No desktop privado, a mudança de foco após o botão direito
    // seguiu ciclos a partir da abertura. 530 ms aproxima a faixa
    // medida. O EDIT só consulta o relógio quando chega uma tecla.
    const int MenuCycleMs=530;
    bool MenuNavigation {
      get {
        if(menuClock.IsRunning && menuClock.ElapsedMilliseconds>=nextNavigation){
          menuNavigation=true;
          menuClock.Reset();
        }
        return menuNavigation;
      }
    }
    internal void ShowTermMenu(bool mouse){
      // Apps conserva a navegação anterior. No menu do botão direito
      // contam os ciclos completados quando o menu já foi encerrado.
      bool measure=mouse && !hadButtonFocus && !MenuNavigation;
      if(measure){
        nextNavigation=long.MaxValue;
        menuClock.Restart();
      }
      main.ShowEditorMenu(term);
      if(measure)nextNavigation=(menuClock.ElapsedMilliseconds/MenuCycleMs+1)*MenuCycleMs;
    }
    // O foco recebido por XPButton de uma janela filha também libera
    // Tab e devolve Enter ao campo de consulta na busca que ficou aberta.
    internal static void ButtonFocused(){
      foreach(var q in Application.OpenForms.OfType<SearchDialog>())q.hadButtonFocus=true;
    }
    void TabSearch(bool reverse){
      // Tab circula após o foco em XPButton ou o cancelamento pelo mouse.
      // O envio de Espaço diretamente ao botão, sem dar foco, não basta.
      if(!hadButtonFocus && !MenuNavigation)return;
      int i=Array.FindIndex(tabOrder,c=>c.Focused);
      if(i<0)return;
      for(int n=0;n<tabOrder.Length;n++){
        i=(i+(reverse?tabOrder.Length-1:1))%tabOrder.Length;
        Control next=tabOrder[i];
        if(!next.CanSelect || (next is RadioButton && !((RadioButton)next).Checked))continue;
        next.Focus();
        return;
      }
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key){
      // Fechar também após selecionar um item no menu de contexto.
      if(key==(Keys.Alt|Keys.F4)){Close();return true;}
      if(key==Keys.Tab || key==(Keys.Shift|Keys.Tab)){
        TabSearch(key!=Keys.Tab);
        return true;
      }
      if(key==(Keys.Shift|Keys.Enter) && ActiveControl is XP)return true;
      if((ActiveControl is XP || ActiveControl is CheckBox || ActiveControl is RadioButton) &&
          (key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down))return true;
      // No VB6, ao partir de um XPButton do pai, as setas simples
      // não movem o cursor nos dois EDIT até liberar a navegação interna.
      if((term.Focused || preview.Focused) && (key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down)
          && main.ActiveControl is XP && !hadButtonFocus && !MenuNavigation)return true;
      if(key==Keys.Apps && term.Focused){
        ShowTermMenu(false);
        return true;
      }
      if(key==Keys.Enter && !(ActiveControl is XP)){
        if(term.Focused && !jp.Checked)Try(()=>Find(false));
        return true;
      }
      return base.ProcessCmdKey(ref m,key);
    }
    internal SearchDialog(MainForm m):base("Search for a text",557,201) {
      main=m;
      // O estado de navegação pode sobreviver às reaberturas enquanto
      // o mesmo controle da janela principal continua ativo.
      var origin=main.ActiveControl;
      hadButtonFocus=origin!=null && origin==main.SearchNavigationSource;
      main.SearchNavigationSource=null;
      FormClosed+=(s,e)=>{if(hadButtonFocus || MenuNavigation)main.SearchNavigationSource=origin;};
      var l=Frame("Text to search for (Full text or Parts)",8,0,265,121);
      term=Box(8,16,249,97,true,l);MenuFor(term,false);
      preview=Box(8,16,249,97,true,Frame("Text preview",288,0,265,121));preview.ReadOnly=true;preview.BackColor=Color.White;
      var grid=Btn("",8,123,33,33,()=>ShowChild(new JapaneseDialog(term)),Art.Jp);
      var go=Btn("Search",160,128,113,25,()=>Find(false));AcceptButton=go;
      resume=Btn("Resume",288,128,113,25,()=>Find(true));resume.Enabled=false;
      beginning=Add(new CheckBox{FlatStyle=FlatStyle.System,Text="Go to beginning of text*"},208,160,137,13);tip.SetToolTip(beginning,"Experimental");
      // O CheckBox do VB6 toma o foco também em uma ativação direta
      // por Espaço ou BM_CLICK, mesmo se a consulta ainda o possuía.
      beginning.Click+=(s,e)=>beginning.Focus();
      var eu=Radio("European Table",456,128,97,17);eu.Checked=true;
      jp=Radio("Japanese Table",456,144,97,17);
      tip.SetToolTip(jp,"View Text using the Japanese Table");tip.SetToolTip(eu,"View Text using the European Table");
      jp.CheckedChanged+=(s,e)=>Try(()=>{
        if(found==null){grid.Enabled=go.Enabled=!jp.Checked;return;}
        // Alternar a tabela preserva o ponto de continuação.
        // Após um resultado, a tabela japonesa desativa Search e Resume.
        preview.Text=rom.Read(found.Offset,jp.Checked,true).Text;
        grid.Enabled=go.Enabled=resume.Enabled=!jp.Checked;
      });
      status=Add(new CompactLabel(),0,179,280,21);status.Font=Art.Verdana;
      write=Btn("Write to INI",280,181,89,17,()=>{if(found!=null)main.AddOffset(found.Offset,true,this);});write.Visible=false;
      tabOrder=new Control[]{term,preview,go,resume,eu,jp,grid,beginning,write};
      term.TextChanged+=(s,e)=>{
        found=null;
        preview.Clear();status.Text="";
        write.Visible=resume.Enabled=false;
        if(!jp.Checked)go.Enabled=grid.Enabled=true;
      };
      ActiveControl=term;
    }
    protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);using(var p=new Pen(Color.FromArgb(215,215,215))){e.Graphics.DrawLine(p,0,176,Width,176);e.Graphics.DrawLine(p,556,178,556,199);}}
    void Find(bool again) {
      if(again && found==null)return;
      int start=again?found.Next:0;
      found=null;resume.Enabled=write.Visible=false;
      preview.Clear();status.Text="";
      found=rom.Search(term.Text,start,beginning.Checked,jp.Checked);
      resume.Enabled=write.Visible=found!=null;
      preview.Text=found==null?"":found.Text;
      status.Text=found==null?L.T("Result: Text could not be found!"):
        L.F(again?"Result: Found at Offset {0} (Decimal)!":"Result: Text found at Offset {0} (Decimal)!",found.Offset);
      // O clique dá foco ao botão. A ativação dirigida por Espaço mantém o foco anterior.
    }
  }
  sealed class JapaneseDialog : Legacy {
    internal JapaneseDialog(TextBox box):base("Japanese Character list (Click on a character to insert it into the Textbox)",500,558) {
      BackColor=Color.White;
      var pic=Pic("japones.gif",0,0);pic.Cursor=Cursors.Hand;
      pic.MouseClick+=(s,e)=>{
        int id=e.X/32+16*(e.Y/48);
        if(e.Button==MouseButtons.Left && id<176 && e.X%32<17 && e.Y%48<33){
          box.Text+="[&H"+id.ToString("X2")+"]";
          // Atribuir Text no formulário VB6 volta o cursor ao início.
          box.Select(0,0);
        }
      };
      Btn("&Close",32,528,433,25,Close);
    }
    protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.DrawLine(SystemPens.ControlDark,1,522,499,522);}
  }
  sealed class AddDialog : Legacy {
    readonly TextBox section,key,offset;
    readonly MainForm main;
    // A conversão do Automation respeita a localidade do Windows e os literais &H.
    [DllImport("oleaut32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int VarI4FromStr(string text,uint lcid,uint flags,out int result);
    readonly ComboBox combo;
    readonly MainForm.AddSource source;
    bool navigation;
    readonly Control[] sequence;
    void EnableNavigation(){
      navigation=true;
      main.AddNavigation=source;
      SearchDialog.ButtonFocused();
    }
    protected override bool ProcessCmdKey(ref Message m,Keys command){
      if(command==(Keys.Alt|Keys.F4) || command==Keys.Escape){Close();return true;}
      if(command==(Keys.Alt|Keys.A) || command==(Keys.Alt|Keys.C))EnableNavigation();
      if(command==Keys.Tab || command==(Keys.Shift|Keys.Tab)){
        if(navigation){
          int index=Array.FindIndex(sequence,c=>c.Focused);
          int step=command==Keys.Tab?1:sequence.Length-1;
          sequence[(index+step)%sequence.Length].Focus();
        }
        return true;
      }
      Keys arrow=command&Keys.KeyCode;
      if(arrow==Keys.Left || arrow==Keys.Right || arrow==Keys.Up || arrow==Keys.Down){
        // Antes de passar pelos botões, a lista aberta pela busca ou
        // pelo script ignora as setas simples. Home e End ainda funcionam.
        if(ActiveControl is XP ||
           (combo.Focused && !offset.Enabled && !navigation && command==arrow))return true;
      }
      if(command==Keys.Enter && !(ActiveControl is XP)){
        return true;
      }
      return base.ProcessCmdKey(ref m,command);
    }
    internal AddDialog(MainForm m,string value,bool fromPrompt=false,bool fromSearch=false):base("Add Offset to INI",184,276) {
      main=m;ControlBox=false;
      var group=Frame("Section Name (Enter or Choose)",8,8,169,81);
      section=Box(8,24,153,19,false,group);
      combo=Add(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},8,48,153,21,group);
      foreach(string name in main.ActiveRom.Sections())
        combo.Items.Add(name);
      combo.SelectedIndexChanged+=(o,e)=>section.Text=combo.Text;
      key=Box(8,24,153,19,false,Frame("Text Name (Enter)",8,96,169,65));
      var pos=Frame("Text Offset (Enter)",8,168,169,73);
      offset=Box(8,24,153,19,false,pos);offset.BackColor=Color.White;
      Lab("(Decimal)",8,46,153,16,ContentAlignment.MiddleCenter,null,pos);
      if(value!=null){offset.Text=value;offset.Enabled=false;}
      var submit=Btn("&Add to INI",8,248,81,25,Submit);
      var cancel=Btn("&Cancel",96,248,81,25,Close);
      cancel.Enabled=true;
      source=fromPrompt ? MainForm.AddSource.Prompt : fromSearch ? MainForm.AddSource.Search
        : value==null ? MainForm.AddSource.Tree : MainForm.AddSource.Script;
      navigation=fromPrompt || main.AddNavigation==source;
      if(!navigation)main.AddNavigation=MainForm.AddSource.None;
      submit.GotFocus+=(s,e)=>EnableNavigation();
      cancel.GotFocus+=(s,e)=>EnableNavigation();
      sequence=fromPrompt ? new Control[]{section,key,submit,combo,cancel}
        : value==null ? new Control[]{section,key,offset,submit,combo,cancel}
        : new Control[]{section,key,submit,combo,cancel};
    }
    void Submit(){
      int p;
      if(string.IsNullOrEmpty(key.Text)||string.IsNullOrEmpty(section.Text)||string.IsNullOrEmpty(offset.Text))return;
      if(main.ActiveRom==null || !int.TryParse(offset.Text,NumberStyles.None,CultureInfo.InvariantCulture,out p)
         || p<0xC0 || p>=main.ActiveRom.Data.Length || p>=0x2000000)
        throw new InvalidOperationException("Select a valid ROM offset.");
      main.ActiveRom.AddEntry(section.Text.Trim(),key.Text.Trim(),p);
      main.Reload(true);Msg("Text added successfully!");Close();
    }
  }
  sealed class ScriptDialog : Legacy {
    readonly RadioButton fromOffset,fromText;
    readonly XP submit;
    // O recipiente também recebe o foco quando a mensagem de clique
    // chega ao próprio PictureBox, sem marcar uma das opções.
    sealed class OptionBox : Control {
      protected override void WndProc(ref Message m){
        if(m.Msg==0x201)Focus();
        base.WndProc(ref m);
      }
    }
    readonly Control options;
    readonly TextBox address,text;
    readonly CheckBox add;
    readonly Rom rom;
    readonly MainForm main;
    protected override bool ProcessCmdKey(ref Message m,Keys command){
      if(command==Keys.Tab || command==(Keys.Shift|Keys.Tab)){
        TabScript(command!=Keys.Tab);
        return true;
      }
      if(command==Keys.Enter && !(ActiveControl is XP) && !(main.ScriptNavigation && text.Focused))return true;
      if(command==(Keys.Shift|Keys.Enter) && ActiveControl is XP)return true;
      // O VB6 começa a alternar os OptionButton pelas setas somente
      // depois do primeiro foco em Add Script. O PictureBox não alterna.
      Keys arrow=command&Keys.KeyCode;
      if(arrow==Keys.Left || arrow==Keys.Right || arrow==Keys.Up || arrow==Keys.Down){
        if(fromOffset.Focused || fromText.Focused){
          if(main.ScriptNavigation && command==arrow){
            RadioButton other=fromOffset.Focused?fromText:fromOffset;
            other.Checked=true;
            other.Focus();
          }
          return true;
        }
        if(ActiveControl is XP || ActiveControl is CheckBox || options.Focused)return true;
      }
      return base.ProcessCmdKey(ref m,command);
    }
    void TabScript(bool reverse){
      if(!main.ScriptNavigation)return;
      // O terceiro e o quarto controles podem ter a mesma origem.
      // O quarto é o PictureBox que contém as duas opções. Espaço
      // com foco na caixa não muda a opção nem desativa o campo atual.
      Control[] cycle={submit,add,fromText.Checked?fromText:fromOffset,
                       options,fromText.Checked?text:address};
      int index=Array.FindIndex(cycle,c=>c.Focused);
      if(index>=0)cycle[(index+(reverse?cycle.Length-1:1))%cycle.Length].Focus();
    }
    internal ScriptDialog(MainForm m,Rom r):base("Add Dialog-Script",295,231) {
      main=m;rom=r;
      var group=Frame("Add Text",8,8,169,41);
      options=Add(new OptionBox(),8,16,153,17,group);
      fromOffset=Radio("From Offset",0,0,81,17,options);fromOffset.Checked=true;
      fromText=Radio("From Text",80,0,81,17,options);
      // A primeira coluna da opção da direita cobre a última da esquerda.
      fromText.BringToFront();
      Raster.FontFor(fromOffset);Raster.FontFor(fromText);
      var gf=Frame("Text Offset (Hex)",184,8,105,41);
      address=Box(8,16,89,19,false,gf,scriptOffset:true);address.BackColor=Color.White;
      var gt=Frame("Text",8,56,281,113);gt.Enabled=false;
      text=Box(8,16,265,89,true,gt);text.BackColor=Color.White;
      fromText.CheckedChanged+=(s,e)=>{gf.Enabled=!fromText.Checked;gt.Enabled=fromText.Checked;(fromText.Checked?fromText:fromOffset).Focus();};
      add=Add(new CheckBox{FlatStyle=FlatStyle.System,Text="Add offset to INI file?"},8,176,281,17);
      add.Click+=(s,e)=>add.Focus();
      Raster.FontFor(add);
      submit=Btn("Add Script",104,200,89,25,Submit);
      Shown+=(s,e)=>submit.InitialIndicators();
      submit.GotFocus+=(s,e)=>main.ScriptNavigation=true;
      ActiveControl=fromOffset;
    }
    void Submit(){
      if(fromText.Checked && text.Text.Length==0)return;
      int offset=0,target;
      if(!fromText.Checked){
        string entry=address.Text;
        if(entry.Length==0)return;
        offset=IndexSnapshot.Parse(entry);
      }
      int pos=rom.Script(fromText.Checked?text.Text:null,offset,out target,address.Text);
      Msg(L.F("Saved script to offset {0}(Hex).\r\nUse this offset in the 'Script' box of your Map-Editor in order to use the script.",pos.ToString("X")));
      // O editor de texto deve apontar à mensagem, nunca às instruções.
      if(add.Checked)main.AddOffset(target,false,this);
      Close();
    }
  }
  sealed class HelpDialog : Legacy {
    internal HelpDialog():base("Menu explanation",353,276){
      BackColor=Color.White;
      var pic=Pic("menu.gif",0,0);
      Lab("Click on a menu Item to get a short description.",1,230,353,17,ContentAlignment.MiddleCenter);
      var msg=new[]{
        "This will insert the [PLAYER] tag which is used to display the players name in the game.",
        "This will insert the [RIVAL] tag which is used to display the rivals name in the game.",
        "This will insert the [TEAM1] tag which is used to display the name of the Main Team in the game.",
        "This will insert the [TEAM2] tag which is used to display the name of the Second Team in the game.",
        "This will insert the [POKéBLOCK] tag which is used to display the word 'POKéBLOCK' in the game.",
        "This will insert the [SMALL] tag which is used to alter the font in a Japanese game to make it look better.",
        "This will insert the [&Hxx] tag which is used to input hexadecimal values."
      };
      // Image2 a Image9 são controles sobrepostos. O maior índice recebe o clique na borda comum.
      var items=new[]{
        new Rectangle(104,48,73,17), new Rectangle(104,64,73,17),
        new Rectangle(104,80,73,19), new Rectangle(104,100,73,17),
        new Rectangle(104,120,105,17), new Rectangle(104,144,73,17),
        new Rectangle(104,160,217,17), new Rectangle(104,184,81,17)
      };
      if(L.Current==L.Portuguese){
        string[] labels={"Player name","Rival name","TEAM 1 name","TEAM 2 name","Word: POKéBLOCK",
                         "Translating","Colors (Fire-Red/Leaf-Green/Emerald only)","Hex character"};
        int[] y={48,65,82,99,116,143,160,186};
        for(int i=0;i<items.Length;i++)items[i]=new Rectangle(104,y[i],229,17);
        pic.Paint+=(s,e)=>{
          using(var font=new Font("Microsoft Sans Serif",8.25f)){
            Action<string,Rectangle,bool> draw=(key,rect,selected)=>{
              e.Graphics.FillRectangle(selected?SystemBrushes.Highlight:Brushes.White,rect);
              TextRenderer.DrawText(e.Graphics,L.T(key),font,rect,selected?SystemColors.HighlightText:Color.Black,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            };
            draw("Copy",new Rectangle(20,6,70,17),false);
            draw("Paste",new Rectangle(20,23,70,17),false);
            draw("Insert",new Rectangle(20,50,60,17),true);
            for(int i=0;i<items.Length;i++)draw(labels[i],new Rectangle(105,y[i],219,17),false);
          }
        };
      }
      Func<Point,int> hit=p=>Array.FindLastIndex(items,r=>r.Contains(p));
      pic.MouseMove+=(s,e)=>pic.Cursor=hit(e.Location)>=0?Cursors.Hand:Cursors.Default;
      pic.MouseClick+=(s,e)=>{
        int i=hit(e.Location);
        if(i<0 || e.Button!=MouseButtons.Left)return;
        if(i==6)ShowChild(new ColorDialogAT());
        else Msg(msg[i==7?6:i]);
      };
      Btn("&OK",0,248,353,25,Close);
    }
  }
  sealed class ColorDialogAT : Legacy {
    internal ColorDialogAT():base("Color Tag explanation",802,238){
      string[] titles={"Normal/Black Text Color","Red/Green Text Color","Blue Text Color"};
      string[] names={"preto.gif","vermelho.gif","azul.gif"};
      for(int i=0;i<3;i++){
        var frame=Frame(titles[i],8+i*264,0,257,185);
        Add(new PictureBox{Image=Art.ImageOf(names[i])},8,16,240,160,frame);
      }
      var note=Add(new Label{Text="This will insert the [RED/BLUE/BLACK] tag which is used to change the font color in the game.",FlatStyle=FlatStyle.System,TextAlign=ContentAlignment.MiddleCenter},8,192,785,17);
      Raster.FontFor(note);
      var ok=Btn("&OK",8,208,785,25,Close);ok.BringToFront();
    }
  }
  sealed class AboutDialog : Legacy {
    sealed class FocusPicture : PictureBox {
      internal FocusPicture(){SetStyle(ControlStyles.Selectable,true);TabStop=true;}
    }
    internal AboutDialog():base("About Advance-Text",441,415) {
      Pic("sobre.jpg",0,0);
      var frame=Frame("",8,72,425,305);
      var b=Add(new FocusPicture{Image=Art.ImageOf("crawdaunt.gif"),BackColor=SystemColors.Control},8,16,147,137,frame);
      tip.SetToolTip(b,"Crawdaunt");
      var p=Add(new PictureBox{Image=Art.App.ToBitmap(),SizeMode=PictureBoxSizeMode.Normal},360,16,32,32,frame);
      tip.SetToolTip(p,"Advance-Text logo");
      Label name=Lab("Crawdaunt",13,150,145,16,ContentAlignment.MiddleCenter,null,frame);
      name.Font=new Font(Art.Tahoma,FontStyle.Underline);
      Action<string,int,bool> center=(str,y,under)=>{
        var label=Lab(str,(str=="Version: 3.2.1"||str=="Special Thanx:"||str=="Filb")?169:170,y,207,16,ContentAlignment.MiddleCenter,under?Color.Black:Color.DimGray,frame);
        if(under)label.Font=name.Font;
        if(str=="Scizz"||str=="Filb"){
          string url=str=="Scizz"?"http://www.scizz.com":"http://www.filb.de";
          tip.SetToolTip(label,url);label.Cursor=Cursors.Hand;
          label.Click+=(s,e)=>Try(()=>System.Diagnostics.Process.Start(url));
        }
      };
      center("Version: 3.2.1",14,true);center("Build: 0",30,true);center("Programmed by:",62,false);center("Scizz",86,true);
      center("Special Thanx:",118,false);center("Filb",142,true);
      Lab("Interdpth",169,158,207,16,ContentAlignment.MiddleCenter,null,frame);
      center("Greetz: (alphabetical order)",190,false);
      string[] left={"Darktemplar","Glu","Jeremy","King Shuckle"},right={"LU-HO","Mau Reese","Mewthree9000","Tetsuya-san"};
      for(int i=0;i<4;i++){
        Lab(left[i],165,214+16*i,99,16,ContentAlignment.MiddleLeft,null,frame);
        Lab(right[i],281,214+16*i,100,16,ContentAlignment.MiddleRight,null,frame);
      }
      ((ClassicFrame)frame).Credits=true;
      ActiveControl=Btn("&OK",8,384,425,25,Close);
    }
  }
  sealed partial class UpdateDialog : Legacy {
    internal UpdateDialog():base("A-Text Renew Unofficial | Live-Update",495,318,FormBorderStyle.FixedDialog){
      Paint+=(s,e)=>{e.Graphics.DrawLine(Pens.White,0,58,495,58);foreach(int x in new[]{1,94}){int end=x==1?7:494;e.Graphics.DrawLine(SystemPens.ControlDark,x,279,end,279);e.Graphics.DrawLine(Pens.White,x==1?0:x,280,end,280);}};
      Icon=Art.Small;
      Pic("live.png",0,0);
      Lab("Check GitHub for the latest stable release of A-Text Renew Unofficial.",21,67,449,36);
      Lab("After confirmation, the editor will update and restart. Your ROM and INI files will stay unchanged.",21,115,449,36);
      var group=Frame("Update Check",24,168,449,89);
      bar=Add(new ProgressBar(),8,16,433,25,group);
      counter=Lab(L.F("Installed version {0}",GitHubUpdates.Current.ToString(3)),13,42,330,16,ContentAlignment.MiddleLeft,Art.Slate,group);
      status=Lab("Ready.",13,62,330,16,ContentAlignment.MiddleLeft,null,group);
      status.Font=new Font(Art.Tahoma,FontStyle.Bold);
      check=Btn("&Check",392,224,73,25,Check);
      check.BringToFront();
      Lab("Thanks to Filb",15,271,110,16,ContentAlignment.MiddleLeft,Art.Slate);
      ActiveControl=Btn("&Cancel",400,288,89,25,Close);
    }
  }
}