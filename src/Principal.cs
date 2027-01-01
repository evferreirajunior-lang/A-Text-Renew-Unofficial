using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace AdvanceText {
  sealed class MainForm : Legacy {
    readonly string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ini");
    // O primeiro foco em Add Script libera Tab, setas e Enter no texto
    // até o fim da sessão, inclusive ao reabrir o diálogo em outra ROM.
    internal bool ScriptNavigation;
    // Se o foco permanece no mesmo controle da janela principal,
    // reabrir a busca pode conservar a navegação dos XPButton.
    internal Control SearchNavigationSource;
    // O último XPButton que recebeu foco determina o comportamento
    // de Tab na próxima visita ao cadastro da mesma origem.
    internal enum AddSource { None, Tree, Search, Script, Prompt }
    internal AddSource AddNavigation;
    readonly TextBox editor;
    readonly OffsetTree tree;
    readonly RadioButton eu,jp;
    readonly CheckBox special;
    readonly Label remaining,code,offset;
    readonly XP save,find,about,menuButton,openButton,exitButton;
    readonly Button offsetButton;
    readonly ContextMenu tools=new ContextMenu();
    readonly ImageList icons=new ImageList();
    Rom rom;
    OffsetEntry current;
    bool failedRead;
    int length;
    bool busy;
    string displayedText="";
    internal MainForm():base("Advance-Text",670,459,FormBorderStyle.None) {
      Microsoft.VisualBasic.VBMath.Randomize();
      ShowInTaskbar=true;MinimizeBox=true;BackColor=Color.White;BackgroundImage=Art.ImageOf("fundo.jpg");
      BackgroundImageLayout=ImageLayout.None;
      var region=CreateRoundRectRgn(5,5,670,459,25,25);
      Region=Region.FromHrgn(region);DeleteObject(region);
      openButton=Btn("&Open ROM",8,104,137,49,Open,Art.ImageOf("abrir.bmp"));
      exitButton=Btn("&Exit",8,168,137,49,Close,Art.ImageOf("sair.bmp"));
      find=Btn("&Search",8,232,137,49,()=>ShowChild(new SearchDialog(this)),Art.ImageOf("buscar.bmp"));
      find.Enabled=false;
      tools.MenuItems.Add("Live-Update",(s,e)=>LiveUpdate());
      var script=tools.MenuItems.Add("Insert Dialog-Script",(s,e)=>ShowChild(new ScriptDialog(this,rom)));
      tools.Popup+=(s,e)=>script.Enabled=rom!=null;
      tools.MenuItems.Add("-");
      var languages=tools.MenuItems.Add("Language");
      var pt=languages.MenuItems.Add("Português (Brasil)",(s,e)=>ChooseLanguage(L.Portuguese));
      var en=languages.MenuItems.Add("English (US)",(s,e)=>ChooseLanguage(L.English));
      pt.RadioCheck=en.RadioCheck=true;
      languages.Popup+=(s,e)=>{pt.Checked=L.Current==L.Portuguese;en.Checked=L.Current==L.English;};
      RememberMenu(tools);
      menuButton=Btn("&Config",8,296,137,49,()=>tools.Show(this,new Point(133,296)),Art.ImageOf("tools.gif"));
      about=Btn("&About",8,360,137,49,()=>ShowChild(new AboutDialog()),Art.ImageOf("sobre.gif"));
      var title=Lab("Welcome to Advance-Text",165,79,474,37,ContentAlignment.MiddleCenter);
      title.Font=new Font("Verdana",21.5f,FontStyle.Bold);title.MouseDown+=Drag;
      icons.ColorDepth=ColorDepth.Depth24Bit;icons.ImageSize=new Size(16,16);
      for(int i=0;i<10;i++)icons.Images.Add(Art.ImageOf("item"+i+".bmp"));
      tree=Add(new OffsetTree{ImageList=icons,Indent=38,ItemHeight=16,Enabled=false,ShowLines=true,ShowPlusMinus=true,ShowRootLines=true,HideSelection=false},176,136,169,225);
      tree.Chosen+=node=>Try(()=>{
        if(node.Tag is OffsetEntry)Display((OffsetEntry)node.Tag);
        else ClearEntry();
      });
      var mt=new ContextMenu();
      mt.MenuItems.Add("Add new offset",(s,e)=>Try(()=>AddOffset(null)));
      mt.MenuItems.Add("-");
      var del=mt.MenuItems.Add("Delete selected",(s,e)=>Try(DeleteOffset));
      mt.Popup+=(s,e)=>del.Enabled=tree.SelectedNode!=null;
      tree.ContextMenu=mt;
      mt.Popup+=(s,e)=>{foreach(MenuItem item in mt.MenuItems)item.Visible=tree.Nodes.Count>0;};
      var info=Frame("Information",184,360,153,89);
      info.BackColor=Color.White;
      Lab("Loaded ROM:",5,15,90,15,ContentAlignment.MiddleLeft,Art.Slate,info);
      Lab("Text offset (Hex):",5,31,96,15,ContentAlignment.MiddleLeft,Art.Slate,info);
      code=Lab("",103,15,46,15,ContentAlignment.MiddleRight,Art.Slate,info);
      offset=Add(new OffsetLabel{ForeColor=Art.Slate,BackColor=Color.Transparent,
        TextAlign=ContentAlignment.MiddleRight,UseMnemonic=false},96,31,53,18,info);
      offset.BringToFront();
      editor=Box(360,136,265,113,true);editor.BackColor=Color.White;editor.Enabled=false;
      editor.TextChanged+=(s,e)=>Count();MenuFor(editor,true);
      // No formulário original o botão está coberto pelo editor, mas o mnemônico continua ativo.
      offsetButton=Add(new Button{Text="O&ffset",FlatStyle=FlatStyle.System},480,168,41,17);
      offsetButton.Click+=(s,e)=>Try(OffsetPrompt);
      offsetButton.SendToBack();
      Lab("Textbox-Border",447,118,112,17,ContentAlignment.MiddleCenter,Color.DimGray);
      remaining=Lab("0 Characters left until repoint.",361,247,265,14,ContentAlignment.MiddleCenter,Art.Slate);
      eu=Radio("European Table",360,264,97,14);jp=Radio("Japanese Table",528,264,97,14);eu.Checked=true;
      tip.SetToolTip(jp,"Use the Japanese Table file (Editing impossible)");
      tip.SetToolTip(eu,"Use the European Table file (Editing possible)");
      special=Add(new CheckBox{FlatStyle=FlatStyle.System,Text="Special Dialog*",BackColor=Color.Transparent},444,280,105,17);
      special.Click+=(s,e)=>special.Focus();
      special.CheckedChanged+=(s,e)=>{if(!busy)Count();};
      tip.SetToolTip(special,"This is a certain type of Dialog where only a specific break command will be accepted. (For example the Prolouge in Fire-Red/Leaf-Green)");
      save=Btn("S&ave Text",440,304,105,33,Save,Art.ImageOf("salvar.bmp"));
      foreach(var button in new[]{openButton,exitButton,find,menuButton,about,save}){
        button.Enter+=(s,e)=>AddNavigation=AddSource.None;
      }
      offsetButton.TabIndex=save.TabIndex+1;
      save.Enabled=special.Enabled=jp.Enabled=eu.Enabled=false;
      jp.CheckedChanged+=(s,e)=>{
        if(busy || current==null || tree.SelectedNode==null)return;
        if(tree.SelectedNode.Tag is Section){
          // Na linha parcial o título pode ficar marcado com a edição ativa.
          // A troca desabilita as opções e transfere o foco ao botão
          // encoberto, mesmo quando o clique chega direto ao OptionButton.
          offsetButton.Focus();
          ClearEntry();
        }else Try(()=>Display((OffsetEntry)tree.SelectedNode.Tag));
      };
      var help=Pic("ajuda.gif",629,176);help.Cursor=Cursors.Hand;
      tip.SetToolTip(help,"Click for help on how to use the Menu.");
      help.Click+=(s,e)=>ShowChild(new HelpDialog());
      MouseDown+=Drag;
      MouseClick+=(s,e)=>{
        if(e.Button!=MouseButtons.Left || e.Y<7 || e.Y>30)return;
        if(e.X>=640 && e.X<=662)Close();
        if(e.X>=619 && e.X<640)WindowState=FormWindowState.Minimized;
      };
      MouseMove+=(s,e)=>Cursor=(e.X>=619 && e.Y<30)?Cursors.Hand:Cursors.Default;
    }
    // O posicionamento do VB6 usa os limites da tela inteira. CenterScreen usa a
    // área útil. Ajustar antes de exibir evita o salto pela altura da barra.
    internal Func<bool> ConfirmStart;
    bool cloaked;
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    bool Cloak(bool hide){
      int value=hide?1:0;
      try{return DwmSetWindowAttribute(Handle,13,ref value,4)==0;}
      catch(DllNotFoundException){return false;}
      catch(EntryPointNotFoundException){return false;}
    }
    protected override void OnLoad(EventArgs e){
      base.OnLoad(e);
      var area=Screen.FromControl(this).Bounds;
      Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
      cloaked=Cloak(true);
      if(!cloaked)Opacity=0;
    }
    protected override void OnShown(EventArgs e){
      base.OnShown(e);
      foreach(var b in new[]{openButton,exitButton,find,menuButton,about,save})b.InitialIndicators();
      Refresh();
      if(ConfirmStart!=null && !ConfirmStart()){Close();return;}
      ConfirmStart=null;
      if(cloaked){
        if(!Cloak(false)){Hide();Show();}
        cloaked=false;
      }else Opacity=1;
    }
    internal bool PendingText {get{return editor.Text!=displayedText || (special.Enabled && special.Checked);}}
    void ChooseLanguage(string code){
      try{
        L.Select(code);
      }catch(Exception err){
        if(!(err is IOException || err is UnauthorizedAccessException || err is InvalidDataException || err is System.Text.DecoderFallbackException))throw;
        Msg(L.T("Could not change the language. Check the Lang folder and write access.")+"\r\n"+L.T(err.Message),"Config",MessageBoxIcon.Warning);
        return;
      }
      ApplyLanguage();
      Count();
    }
    void LiveUpdate(){
      var dialog=new UpdateDialog();
      ShowChild(dialog);
      if(dialog.Restarted)Close();
    }
    protected override void OnPaint(PaintEventArgs e){
      base.OnPaint(e);
      for(int x=192;x<616;x+=6)e.Graphics.FillRectangle(SystemBrushes.Highlight,x,112,3,1);
      for(int x=546;x<=558;x+=6)e.Graphics.FillRectangle(Brushes.Black,x,127,3,1);
      e.Graphics.FillRectangle(Brushes.Black,560,129,1,3);e.Graphics.FillRectangle(Brushes.Black,560,135,1,1);
    }
    [DllImport("gdi32.dll")]static extern IntPtr CreateRoundRectRgn(int l,int t,int r,int b,int w,int h);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")]static extern bool ReleaseCapture();
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int message,int wparam,int lparam);
    void Drag(object sender,MouseEventArgs e){
      if(e.Button!=MouseButtons.Left || (sender==this && e.X>=619 && e.Y<=30))return;
      ReleaseCapture();SendMessage(Handle,161,2,0);
    }
    // No VB6 uma janela oculta recebe a captura e os comandos do menu.
    [DllImport("user32.dll")]
    static extern bool TrackPopupMenu(IntPtr menu,uint flags,int x,int y,int reserved,IntPtr owner,IntPtr bounds);
    Form editorMenuOwner;
    internal void ShowEditorMenu(TextBox field){
      if(editorMenuOwner==null){
        editorMenuOwner=new Form{ShowInTaskbar=false};
        Disposed+=(s,e)=>editorMenuOwner.Dispose();
      }
      Point point=Cursor.Position;
      TrackPopupMenu(field.ContextMenu.Handle,0,point.X,point.Y,0,editorMenuOwner.Handle,IntPtr.Zero);
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key){
      if(key==Keys.Apps && editor.Focused){ShowEditorMenu(editor);return true;}
      // A janela principal do VB6 ignora Alt+F4 inclusive com foco na árvore.
      if(key==(Keys.Alt|Keys.F4))return true;
      if(key==(Keys.Alt|Keys.F)){
        offsetButton.Focus();Try(OffsetPrompt);return true;
      }
      if(key==(Keys.Alt|Keys.A)){
        // Os dois XPButton dividem a mesma letra. Só há clique com um único destino.
        if(save.Enabled){
          int tab=ActiveControl==null?-1:ActiveControl.TabIndex;
          (tab>=about.TabIndex && tab<save.TabIndex?save:about).Focus();
        }else{about.Focus();about.PerformClick();}
        return true;
      }
      if(key==(Keys.Alt|Keys.C)){menuButton.Focus();menuButton.PerformClick();return true;}
      if(key==(Keys.Alt|Keys.T) || key==(Keys.Alt|Keys.S) || key==(Keys.Alt|Keys.O)){
        XP target=key==(Keys.Alt|Keys.T)?menuButton:key==(Keys.Alt|Keys.S)?find:openButton;
        if(target.Enabled){target.Focus();target.PerformClick();}
        return true;
      }
      // Os XPButton da janela principal não navegam pelas setas.
      // Nos botões nativos e nas opções, Shift também impede a troca.
      Keys arrow=key&Keys.KeyCode;
      if(arrow==Keys.Left || arrow==Keys.Right || arrow==Keys.Up || arrow==Keys.Down){
        if(ActiveControl is XP && (key==arrow || key==(Keys.Shift|arrow)))return true;
        if(key==(Keys.Shift|arrow) && (ActiveControl==offsetButton ||
           ActiveControl==eu || ActiveControl==jp || ActiveControl==special))return true;
      }
      if(tree.Focused && key==(Keys.Shift|Keys.F10))return true;
      return base.ProcessCmdKey(ref m,key);
    }
    void OffsetPrompt(){
      if(rom==null)return;
      string p=Prompt("Enter Text Offset to view (Dec):","Text Offset","0");
      if(string.IsNullOrEmpty(p))return;
      int address;
      if(!int.TryParse(p,out address) || address<0xC0 || address>=rom.Data.Length || address>=0x2000000)
        throw new InvalidOperationException("Select a valid ROM offset.");
      p=address.ToString();
      ShowChild(new AddDialog(this,p,true));
    }
    internal void FirstRun(){
      Rom.StartupWarning(Path.Combine(dir,"settings.ini"),message=>{
        Msg(message,"Advance-Text",MessageBoxIcon.Exclamation);
        Shown+=(s,e)=>openButton.Focus();
      });
    }
    internal Rom ActiveRom {get{return rom;}}
    void Open(){OpenWithOwner(this);}
    void OpenWithOwner(Form owner){
      using(var d=new OpenFileDialog{Title=L.T("Open a Pokémon ROM..."),Filter=L.T("GameBoy Advance ROMs")+" (*.gba;*.agb;*.bin)|*.agb;*.gba;*.bin|"+L.T("All files")+" (*.*)|*.*"}){
        if(d.ShowDialog(owner)!=DialogResult.OK)return;
        var r=new Rom(d.FileName,dir);
        if(!File.Exists(r.IndexPath)){
          if(!Ask("INI file does not exist!\r\nDo you want to create one?")){
            Msg("No INI file was created.\r\nThe ROM can't be edited.");return;
          }
          Rom.CreateText(r.IndexPath,Ini.Ansi.GetBytes(Ini.Header(r)));
          Msg("Blank INI file created!\r\nUse the search function to add offsets to your new file!");
        }
        var groups=r.LoadIndex();
        rom=r;code.Text=r.Code;find.Enabled=editor.Enabled=tree.Enabled=true;
        Reload(groups:groups);
      }
    }
    void ClearEntry(){
      current=null;failedRead=false;offset.Text="";length=0;editor.Clear();displayedText="";Count();
      save.Enabled=eu.Enabled=jp.Enabled=special.Enabled=false;
    }
    internal void Reload(bool added=false,List<Section> groups=null){
      tree.BeginUpdate();
      try{
        tree.Nodes.Clear();
        ClearEntry();
        if(added)special.Checked=false;
        foreach(var group in groups??rom.LoadIndex()){
          var root=tree.Nodes.Add(group.Name);root.Tag=group;root.SelectedImageIndex=root.ImageIndex=0;
          // O primeiro e o último desenho aparecem com metade do peso.
          // Todos os textos da mesma seção usam a escolha feita para ela.
          int icon=1+Convert.ToInt32(8f*Microsoft.VisualBasic.VBMath.Rnd());
          foreach(var entry in group.Entries){
            var node=root.Nodes.Add(entry.Key);node.Tag=entry;node.SelectedImageIndex=node.ImageIndex=icon;
          }
        }
        tree.SelectedNode=added && ActiveControl==tree && tree.Nodes.Count!=0 ? tree.Nodes[0] : null;
      }finally{tree.EndUpdate();}
    }
    internal void AddOffset(int? value,bool fromSearch=false,Form anchor=null){
      ShowChild(new AddDialog(this,value.HasValue?value.Value.ToString():null,false,fromSearch),anchor);
    }
    void DeleteOffset(){
      var node=tree.SelectedNode;if(node==null)return;
      var section=node.Tag as Section;
      var row=node.Tag as OffsetEntry;
      if(row==null && section==null)return;
      if(rom.DeleteEntry(section!=null?section.Name:row.Section,row==null?null:row.Key,
                         question=>Ask(question,"Delete selected")))Reload();
    }
    void Display(OffsetEntry e){
      busy=true;
      try{
        save.Enabled=false;failedRead=true;current=null;
        Result text=rom.SelectText(e,jp.Checked);
        current=e;offset.Text=e.Hex;
        failedRead=false;
        special.Checked=false;
        length=text.Length;
        editor.Text=text.Text;displayedText=editor.Text;
        eu.Enabled=jp.Enabled=special.Enabled=true;save.Enabled=eu.Checked;Count();
      }finally{busy=false;}
    }
    byte[] EditedBytes(){
      return current!=null && !failedRead && eu.Checked
        ? TextTable.Edited(rom.Data,current.Address,length,editor.Text,special.Checked)
        : TextTable.Encode(editor.Text,special.Checked,true);
    }
    void Count(){
      int n;
      try{n=EditedBytes().Length;}
      catch(InvalidOperationException){
        remaining.Text=L.T("Invalid character or control code.");
        return;
      }
      remaining.Left=n<=length?361:360;
      remaining.Text=n<=length?L.F("{0} Characters left until repoint.",length-n):L.F("{0} Characters to repoint.",n);
    }
    bool CanSave(){
      return rom!=null && current!=null && !failedRead && eu.Checked &&
        tree.SelectedNode!=null && tree.SelectedNode.Tag==current;
    }
    void Save(){
      if(!CanSave())return;
      // O XPButton fica desabilitado até a última caixa fechar. Se estava
      // com o foco, o botão Offset coberto pelo editor o recebe.
      bool local=ContainsFocus;
      if(save.Focused)offsetButton.Focus();
      if(local)save.Enabled=false;
      try{WriteText();}
      finally{if(local && !IsDisposed)save.Enabled=CanSave();}
    }
    void WriteText(){
      byte[] b=EditedBytes();
      TextTable.ValidateCodes(b,rom.Code=="AXVE" || rom.Code=="AXPE");
      OffsetEntry entry=current;
      string caption="Do you really want to do that?";
      if(b.Length<length && !Ask("The text you entered is shorter than the old one.\r\n\r\nDo you want to continue?",caption))return;
      if(b.Length>length){
        if(!Ask("The text you entered is longer than the old one.\r\nWhen you continue, the text needs to be Re-Pointed to another location.\r\n\r\nDue the fact of that, the INI file will be changed and you can't edit the text of a clean ROM with that INI file again, until you restore it back to the original one.\r\n\r\nDo you want to Re-Point?",caption))return;
      }
      if(!CanSave() || current!=entry)return;
      int dest=rom.Save(entry,b,length,()=>{
        Msg("There's enough space after the Text.\r\nThe Text won't be re-pointed.");
        if(!CanSave() || current!=entry)throw new InvalidOperationException("Selection changed.");
      });
      offset.Text=dest.ToString("X");
      Msg("Text has been saved.","Saved!");
      special.Checked=false;
      Display(entry);
    }
  }
  static class Program {
    [STAThread] static void Main(string[] args){
      Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
      L.Start();
      if(LiveInstall.StartUpdated(args))return;
      using(var form=new MainForm()){
        form.FirstRun();Application.Run(form);
      }
    }
  }
}