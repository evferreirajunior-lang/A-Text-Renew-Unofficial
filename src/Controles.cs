using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("Advance-Text 3.2.1")]
[assembly: AssemblyProduct("Advance-Text (reconstrução independente)")]
[assembly: AssemblyVersion("3.2.1.0")]
[assembly: AssemblyFileVersion("3.2.1.0")]

namespace AdvanceText {
  static class Art {
    static readonly Dictionary<string,Image> images=new Dictionary<string,Image>();
    public static Stream Resource(string n){return Assembly.GetExecutingAssembly().GetManifestResourceStream(n);}
    // A decodificação JPEG do VB6 usa o objeto OLE de imagem, não o interpolador do GDI+.
    [DllImport("shlwapi.dll")] static extern IntPtr SHCreateMemStream(byte[] bytes,uint size);
    [DllImport("oleaut32.dll",PreserveSig=false)]
    static extern void OleLoadPicture(IntPtr input,int size,bool run,ref Guid iid,[MarshalAs(UnmanagedType.IDispatch)]out object obj);
    static Bitmap OleJpeg(string name){
      using(var stream=Resource(name)){
        var bytes=new byte[stream.Length];stream.Read(bytes,0,bytes.Length);
        IntPtr input=SHCreateMemStream(bytes,(uint)bytes.Length);
        object obj=null;
        try{
          Guid id=new Guid("7BF80981-BF32-101A-8BBB-00AA00300CAB");
          OleLoadPicture(input,bytes.Length,false,ref id,out obj);
          int handle=Convert.ToInt32(obj.GetType().InvokeMember("Handle",BindingFlags.GetProperty,null,obj,null));
          return Bitmap.FromHbitmap(new IntPtr(handle));
        }finally{
          if(obj!=null)Marshal.ReleaseComObject(obj);
          if(input!=IntPtr.Zero)Marshal.Release(input);
        }
      }
    }
    [DllImport("user32.dll",ExactSpelling=true)]
    static extern bool SystemParametersInfoW(uint action,uint data,out uint result,uint flags);
    // As duas paletas foram observadas na mesma máquina. Consultar as
    // configurações sem mudar o contraste nem a sessão do usuário.
    internal static readonly bool Clear1200=UsesClear1200();
    static bool UsesClear1200(){
      uint enabled,mode,contrast,orientation;
      return SystemParametersInfoW(0x004A,0,out enabled,0) && enabled!=0 &&
             SystemParametersInfoW(0x200A,0,out mode,0) && mode==2 &&
             SystemParametersInfoW(0x200C,0,out contrast,0) && contrast==1200 &&
             SystemParametersInfoW(0x2012,0,out orientation,0) && orientation==1;
    }
    static int LiveColor(int c){
      if(Clear1200){
        switch(c){
          case 43:return 57;
          case 85:return 102;
          case 128:return 143;
          case 170:return 182;
          case 212:return 219;
        }
      }
      return c==43 || c==128?c-1:c;
    }
    public static Image ImageOf(string name) {
      if(Clear1200 && name.StartsWith("xp_",StringComparison.Ordinal) && !name.StartsWith("xp_jp",StringComparison.Ordinal))name="ct1200_"+name;
      if(!images.ContainsKey(name)){
        Bitmap b;
        if(name.EndsWith(".jpg")){
          try{b=OleJpeg(name);}catch{b=new Bitmap(Resource(name));}
        }else b=new Bitmap(Resource(name));
        if(name.EndsWith(".bmp") || name=="tools.gif" || name=="sobre.gif"){b=new Bitmap(b);b.MakeTransparent(Color.Magenta);}
        if(name=="live.png"){
          // A paleta do texto do PictureBox muda ao imprimir o formulário completo no VB6.
          for(int x=0;x<180;x++)for(int y=0;y<b.Height;y++){
            Color c=b.GetPixel(x,y);
            b.SetPixel(x,y,Color.FromArgb(LiveColor(c.R),LiveColor(c.G),LiveColor(c.B)));
          }
        }
        images.Add(name,b);
      }
      return images[name];
    }
    public static Font Tahoma=new Font("Tahoma",8.25f);
    public static Font Verdana=new Font("Verdana",8.25f);
    public static Font Bold=new Font("Verdana",8.25f,FontStyle.Bold);
    public static Color Slate=SystemColors.GrayText;
    // O VB6 escolhe os quadros com paleta de 256 cores no ICO com várias resoluções.
    public static Icon PaletteIcon(int size){
      using(var reader=new BinaryReader(Resource("app.ico"))){
        byte[] src=reader.ReadBytes((int)reader.BaseStream.Length);
        for(int i=0;i<BitConverter.ToUInt16(src,4);i++){
          int at=6+16*i;
          if(src[at]!=size || BitConverter.ToUInt16(src,at+6)!=8)continue;
          int len=BitConverter.ToInt32(src,at+8),pos=BitConverter.ToInt32(src,at+12);
          var data=new byte[22+len];
          Buffer.BlockCopy(src,0,data,0,6);data[4]=1;data[5]=0;
          Buffer.BlockCopy(src,at,data,6,16);BitConverter.GetBytes(22).CopyTo(data,18);
          Buffer.BlockCopy(src,pos,data,22,len);
          return new Icon(new MemoryStream(data));
        }
        return new Icon(Resource("app.ico"),size,size);
      }
    }
    public static readonly Icon App=PaletteIcon(32);
    public static readonly Icon Small=new Icon(Resource("live.ico"));
    public static readonly Image Jp=new Icon(Resource("jp.ico"),16,16).ToBitmap();
  }
  sealed class XP : Button {
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    // Os XPButton principais e Add Script começam com as marcas visíveis
    // mesmo quando a janela informa 3. Depois acompanham as mudanças reais
    // de estado. WM_UPDATEUISTATE atua só no botão, sem alterar a janela.
    internal void InitialIndicators(){
      SendMessage(Handle,0x128,(IntPtr)0x30002,IntPtr.Zero);
    }
    // Cada desenho corresponde a um XPButton do programa original, nas medidas nativas.
    static readonly Dictionary<string,string> faces=new Dictionary<string,string>{
      {"&Open ROM","open"},{"&Exit","exit"},{"&Search","search"},{"&About","about"},
      {"S&ave Text","save"},{"Search","go"},{"Resume","resume"},{"Write to INI","write"},{"","jp"},
      {"&Add to INI","add"},{"Add Script","script"},{"&Check","check"},{"&Close","close"}};
    string Face(){
      string key;
      if(Text=="&Open ROM" && !Focused && !down)return "openidle";
      if(Text=="Add Script" && Focused && !down)return "scriptfocus";
      if(Text=="&Cancel")return Width==81?(Enabled?"canceladd":"canceladdoff"):"cancel";
      if(Text=="&OK"){
        if(Width==425)return "ok";
        if(Width==353)return "okmenu";
        if(Width==785)return "okcolor";
      }
      // O tema possui Check e CheckDown, mas não CheckOff.
      // Durante a consulta usar o desenho desabilitado do próprio botão.
      if(!Enabled && Text=="&Check")return null;
      if(!faces.TryGetValue(Text,out key))return null;
      return Enabled?key:key+"off";
    }
    [DllImport("user32.dll")]static extern short GetKeyState(int key);
    bool hot,down,pressWithoutCapture;
    protected override void WndProc(ref Message m){
      // O UserControl do VB6 ignora BM_CLICK nos XPButtons.
      if(m.Msg==0xf5){m.Result=IntPtr.Zero;return;}
      // O XPButton do VB6 recebe foco e muda o desenho mesmo quando a
      // fila já indica o botão esquerdo solto. Nesse caso não toma a
      // captura e a soltura seguinte não executa o comando.
      if(m.Msg==0x201){
        pressWithoutCapture=GetKeyState(1)>=0;
        if(pressWithoutCapture){
          Focus();down=true;Invalidate();return;
        }
      }
      if(m.Msg==0x202 && pressWithoutCapture){
        pressWithoutCapture=false;down=false;Invalidate();return;
      }
      base.WndProc(ref m);
    }
    public XP() {
      SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
      Font=Art.Verdana;Cursor=Cursors.Hand;
    }
    protected override void OnSizeChanged(EventArgs e){
      base.OnSizeChanged(e);
      if(Width<5 || Height<5)return;
      var mask=new Region(ClientRectangle);
      foreach(int y in new[]{0,1,Height-2,Height-1}){
        int n=(y==0 || y==Height-1)?2:1;
        mask.Exclude(new Rectangle(0,y,n,1));mask.Exclude(new Rectangle(Width-n,y,n,1));
      }
      Region=mask;
    }
    protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Space){down=true;Invalidate();}base.OnKeyDown(e);}
    protected override void OnKeyUp(KeyEventArgs e){down=false;Invalidate();base.OnKeyUp(e);}
    protected override void OnLostFocus(EventArgs e){down=false;Invalidate();base.OnLostFocus(e);}
    protected override void OnMouseLeave(EventArgs e){hot=false;down=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnPaint(PaintEventArgs e) {
      var g=e.Graphics;
      int w=Width-1,h=Height-1;
      bool over=hot && Enabled;
      string face=Face();
      if(face!=null){
        Image control=Art.ImageOf("xp_"+face+(down && Enabled?"down":"")+".png");
        if(control.Size==Size){
          g.DrawImageUnscaled(control,0,0);
          return;
        }
      }
      g.Clear(SystemColors.Control);
      var border=Enabled?Color.FromArgb(0,60,116):Color.FromArgb(172,168,153);
      var top=down?Color.FromArgb(211,211,205):Color.White;
      var bottom=down?Color.White:Color.FromArgb(224,224,218);
      using(var b=new LinearGradientBrush(ClientRectangle,top,bottom,90)){
        if(!down)b.InterpolationColors=new ColorBlend{Colors=new[]{top,Color.FromArgb(241,241,239),bottom,Color.FromArgb(193,193,184)},Positions=new[]{0f,.68f,.93f,1f}};
        if(Enabled)g.FillRectangle(b,1,1,w-1,h-1);
        else using(var gray=new SolidBrush(Color.FromArgb(232,231,225)))g.FillRectangle(gray,1,1,w-1,h-1);
      }
      using(var p=new Pen(border)){
        g.DrawLines(p,new[]{new Point(2,0),new Point(w-2,0),new Point(w,2),new Point(w,h-2),new Point(w-2,h),new Point(2,h),new Point(0,h-2),new Point(0,2),new Point(2,0)});
      }
      if(Enabled){
        using(var p=new Pen(over?Color.FromArgb(255,194,97):Color.FromArgb(183,206,246),1))g.DrawRectangle(p,1,1,w-2,h-2);
        if(!over){g.DrawLine(Pens.White,2,2,w-2,2);g.DrawLine(Pens.Silver,2,h-1,w-2,h-1);}
      }
      int shift=down?1:0;
      int wide=TextRenderer.MeasureText(Text,Font,new Size(999,999),TextFormatFlags.NoPadding).Width;
      int left=2+(Width-wide-(Image==null?0:Image.Width+4))/2+shift;
      if(Image!=null){
        int iy=(Height-Image.Height)/2+shift;
        if(Enabled)g.DrawImageUnscaled(Image,left,iy);else ControlPaint.DrawImageDisabled(g,Image,left,iy,BackColor);
        left+=Image.Width+4;
      }
      TextRenderer.DrawText(g,Text,Font,new Rectangle(left,shift,wide+4,Height),Enabled?Color.Black:Color.FromArgb(160,155,138),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter);
    }
  }
  sealed class OffsetTree : TreeView {
    public event Action<TreeNode> Chosen;
    TreeNode pressed;
    Point pressedAt;
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,int w,int l);
    readonly System.Windows.Forms.Timer reveal=new System.Windows.Forms.Timer();
    TreeNode partial;
    internal OffsetTree(){
      // A linha sob o ponteiro parado fica cortada por um intervalo de
      // duplo clique. Depois a árvore VB6 rola só na vertical.
      reveal.Interval=SystemInformation.DoubleClickTime;
      reveal.Tick+=(s,e)=>{
        reveal.Stop();
        var row=partial;
        partial=null;
        if(row!=null && row.TreeView==this && SelectedNode==row &&
           row.Bounds.Top<ClientSize.Height && row.Bounds.Bottom>ClientSize.Height)
          SendMessage(Handle,277,1,0);
      };
    }
    protected override void Dispose(bool disposing){
      if(disposing)reveal.Dispose();
      base.Dispose(disposing);
    }
    static bool IsItem(TreeViewHitTestInfo hit){
      return hit.Node!=null && (hit.Location & (TreeViewHitTestLocations.Image|TreeViewHitTestLocations.Label))!=0;
    }
    protected override void OnAfterSelect(TreeViewEventArgs e){
      base.OnAfterSelect(e);
      if(e.Action==TreeViewAction.ByKeyboard && e.Node!=null && Chosen!=null)Chosen(e.Node);
    }
    protected override void WndProc(ref Message m){
      // Pelo mouse, o VB6 dispara NodeClick até ao repetir um clique na mesma linha.
      int msg=m.Msg;TreeNode node=null;
      if(pressed!=null && msg==514){
        var pt=unchecked((int)m.LParam.ToInt64());
        var hit=HitTest((short)pt,(short)(pt>>16));
        var target=IsItem(hit)?hit.Node:pressed;
        bool moved=pressedAt!=new Point((short)pt,(short)(pt>>16));
        var origin=pressed;
        pressed=null;
        Capture=false;
        if(target.TreeView==this){
          // Ao pressionar a última linha parcial, a árvore pode rolar uma
          // linha sob o mouse parado. A marcação muda ao soltar, mas o
          // texto continua sendo o que foi lido ao pressionar.
          var first=TopNode;
          if(SelectedNode!=target)SelectedNode=target;
          if(!moved && target!=origin && first!=null && TopNode!=first){
            SendMessage(Handle,277,0,0);
            reveal.Stop();
            partial=target;
            reveal.Start();
          }
          if(moved && target!=origin && Chosen!=null)Chosen(target);
        }
        return;
      }
      if(msg==533 || msg==31)pressed=null;
      if(msg==517)return;
      if(msg==513 || msg==516){
        int pt=m.LParam.ToInt32();
        var point=new Point((short)pt,(short)(pt>>16));
        if(msg==516){
          // No VB6 o menu já aparece ao pressionar o botão. Recuos e áreas
          // vazias só dão foco à árvore. Clicar no mesmo item relê o texto.
          Focus();
          var hit=HitTest(point);
          if(hit.Node==null || (hit.Location & (TreeViewHitTestLocations.Image|TreeViewHitTestLocations.Label))==0)return;
          SelectedNode=hit.Node;
          if(Chosen!=null)Chosen(hit.Node);
          if(ContextMenu!=null && !IsDisposed)ContextMenu.Show(this,point);
          return;
        }
        // O VB6 lê o item no botão pressionado. Um arraste até outro
        // rótulo ou ícone provoca uma segunda leitura ao soltar.
        var start=HitTest(point);
        if(IsItem(start)){
          Focus();
          pressed=start.Node;
          pressedAt=point;
          if(SelectedNode!=pressed)SelectedNode=pressed;
          Capture=true;
          if(Chosen!=null)Chosen(start.Node);
          return;
        }
        node=GetNodeAt(point);
      }
      base.WndProc(ref m);
      if(msg==513 && node!=null && Chosen!=null){
        Chosen(node);
      }
    }
  }
  sealed class ClassicFrame : GroupBox {
    internal bool Credits;
    protected override void OnPaint(PaintEventArgs e){
      if(Credits)foreach(int yy in new[]{80,136,208})
        for(int x=168;x<375;x+=6)e.Graphics.FillRectangle(Brushes.Black,x,yy,3,1);
      int y=6;
      using(var p=new Pen(Color.FromArgb(220,220,220)))e.Graphics.DrawRectangle(p,0,y,Width-1,Height-y-2);
      if(Text.Length>0 && (Text==L.T("Information") || Parent is ScriptDialog || Parent is ColorDialogAT)){
        using(var b=new SolidBrush(BackColor))e.Graphics.FillRectangle(b,7,0,Width-8,13);
        int end=Raster.Caption(e.Graphics,Text,9,0)+11;
        using(var p=new Pen(Color.FromArgb(220,220,220)))if(end<Width)e.Graphics.DrawLine(p,end,y,Width-1,y);
      }else if(Text.Length>0){
        var opts=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine;
        Size size=TextRenderer.MeasureText(e.Graphics,Text,Font,new Size(1000,50),opts);
        using(var b=new SolidBrush(BackColor))e.Graphics.FillRectangle(b,7,0,Math.Min(size.Width+4,Width-9),size.Height);
        var save=e.Graphics.Save();e.Graphics.SetClip(new Rectangle(8,0,Width-8,Height));
        TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(9,0,Width-9,Height),Enabled?ForeColor:SystemColors.GrayText,opts|TextFormatFlags.PreserveGraphicsClipping);
        e.Graphics.Restore(save);
      }
    }
  }
  // As legendas sem janela do VB6 usam o arredondamento das intensidades de GDI.
  // O mapeamento só afeta a cobertura dos glifos nos três pares de cores medidos.
  class VBLabel : Label {
    [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,byte[] info,uint usage,out IntPtr buf,IntPtr section,uint offset);
    [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,uint rop);
    [DllImport("gdi32.dll")]static extern bool GdiFlush();
    protected virtual void RenderLabel(PaintEventArgs e){base.OnPaint(e);}
    protected override void OnPaint(PaintEventArgs e){
      if(Width<1 || Height<1)return;
      Color paper=BackColor.A==255?BackColor:Parent.BackColor;
      if(paper.A!=255)paper=SystemColors.Control;
      if(paper.R!=paper.G || paper.B!=paper.G || (paper.R!=240 && paper.R!=255)){
        RenderLabel(e);return;
      }
      byte[] header=new byte[40];
      header[0]=40;BitConverter.GetBytes(Width).CopyTo(header,4);BitConverter.GetBytes(-Height).CopyTo(header,8);header[12]=1;header[14]=32;
      IntPtr dst=e.Graphics.GetHdc(),dc=CreateCompatibleDC(dst),buffer;
      IntPtr bitmap=CreateDIBSection(dc,header,0,out buffer,IntPtr.Zero,0);
      IntPtr previous=SelectObject(dc,bitmap);
      try{
        BitBlt(dc,0,0,Width,Height,dst,0,0,0x00CC0020);
        using(var g=Graphics.FromHdc(dc))using(var pe=new PaintEventArgs(g,ClientRectangle))RenderLabel(pe);
        GdiFlush();
        int fg=ForeColor.R;
        byte[] remap=new byte[256];for(int i=0;i<256;i++)remap[i]=(byte)i;
        if(Art.Clear1200 && paper.R==255){
          if(fg==0){remap[58]=57;remap[144]=143;}
          if(fg==109)remap[232]=231;
          if(fg==105){remap[132]=131;remap[158]=157;remap[184]=183;}
        }else if(Art.Clear1200){
          if(fg==0){remap[54]=53;remap[135]=134;}
          if(fg==109){remap[131]=130;remap[175]=174;remap[153]=152;}
          if(fg==105){remap[129]=128;remap[153]=152;remap[176]=175;}
        }else if(paper.R==255){
          if(fg==0){remap[43]=42;remap[128]=127;}
          if(fg==109){remap[231]=230;remap[158]=157;}
          if(fg==105)remap[130]=129;
        }else{
          if(fg==0){remap[40]=39;remap[200]=199;remap[120]=119;}
          if(fg==109){remap[131]=130;remap[175]=174;remap[153]=152;}
          if(fg==105){remap[128]=127;remap[173]=172;remap[218]=217;}
        }
        byte[] rgb=new byte[4*Width*Height];Marshal.Copy(buffer,rgb,0,rgb.Length);
        for(int i=0;i<rgb.Length;i++)rgb[i]=remap[rgb[i]];
        Marshal.Copy(rgb,0,buffer,rgb.Length);
        int clip=Text==L.T("Textbox-Border")?17:0;
        if(Text.StartsWith("Downloaded:") || Text==L.T("Loaded ROM:") || Text==L.T("Text offset (Hex):") || (TextAlign==ContentAlignment.MiddleLeft && Parent is ClassicFrame && ((ClassicFrame)Parent).Credits))clip=3;
        if(Width>clip)BitBlt(dst,clip,0,Width-clip,Height,dc,clip,0,0x00CC0020);
      }finally{
        SelectObject(dc,previous);DeleteObject(bitmap);DeleteDC(dc);e.Graphics.ReleaseHdc(dst);
      }
    }
  }
  internal static class Raster {
    [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr CreateFont(int h,int w,int escapement,int orientation,int weight,uint italic,uint underline,uint strike,uint charset,uint precision,uint clip,uint quality,uint pitch,string name);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")]static extern int SetBkMode(IntPtr dc,int mode);
    [DllImport("gdi32.dll")]static extern int SetTextColor(IntPtr dc,int color);
    [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]static extern int GetTextExtentPoint32(IntPtr dc,string s,int n,out Size size);
    [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]static extern bool TextOut(IntPtr dc,int x,int y,string s,int n);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,IntPtr wp,int lp);
    static readonly IntPtr sans=CreateFont(-11,0,0,0,400,0,0,0,1,0,0,0,0,"MS Sans Serif");
    internal static void FontFor(Control c){
      c.HandleCreated+=(s,e)=>SendMessage(c.Handle,48,sans,1);
      if(c.IsHandleCreated)SendMessage(c.Handle,48,sans,1);
    }
    internal static Size MeasureOption(Graphics g,string caption){
      IntPtr dc=g.GetHdc(),old=SelectObject(dc,sans);
      try{Size size;GetTextExtentPoint32(dc,caption,caption.Length,out size);return size;}
      finally{SelectObject(dc,old);g.ReleaseHdc(dc);}
    }
    internal static int Caption(Graphics g,string s,int x,int y){
      IntPtr dc=g.GetHdc(),old=SelectObject(dc,sans);int mode=SetBkMode(dc,1),color=SetTextColor(dc,0);
      try{
        Size size;GetTextExtentPoint32(dc,s,s.Length,out size);TextOut(dc,x,y,s,s.Length);return size.Width;
      }finally{SetTextColor(dc,color);SetBkMode(dc,mode);SelectObject(dc,old);g.ReleaseHdc(dc);}
    }
  }
  // O OptionButton do formulário de script desenha o foco em preto no contorno do texto.
  sealed class ScriptOption : RadioButton {
    [DllImport("user32.dll")]static extern int SendMessage(IntPtr h,int m,int w,int l);
    protected override void WndProc(ref Message m){
      base.WndProc(ref m);
      if(m.Msg==7 || m.Msg==8 || m.Msg==0x128){Invalidate();return;}
      bool print=m.Msg==0x318 || m.Msg==0x317;
      if((m.Msg!=15 && !print) || !Focused || (SendMessage(Handle,0x129,0,0)&1)!=0)return;
      using(var g=print && m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):CreateGraphics()){
        Size label=Raster.MeasureOption(g,Text);
        int left=15,top=(Height-label.Height)/2-1,right=left+label.Width+1,bottom=top+label.Height+1;
        for(int x=left;x<=right;x++){
          if(((x+top)&1)==1)g.FillRectangle(Brushes.Black,x,top,1,1);
          if(((x+bottom)&1)==1)g.FillRectangle(Brushes.Black,x,bottom,1,1);
        }
        for(int y=top+1;y<bottom;y++){
          if(((left+y)&1)==1)g.FillRectangle(Brushes.Black,left,y,1,1);
          if(((right+y)&1)==1)g.FillRectangle(Brushes.Black,right,y,1,1);
        }
      }
    }
  }
  sealed class OffsetLabel : VBLabel {
    // A tabulação na legenda do VB6 participa da medida, mas não
    // aparece como um glifo na saída. São 11 px na fonte do painel.
    const int TabWidth=11;
    static string Ink(string text,out int indent){
      string flat=text.Replace("\t","");
      indent=(text.Length-flat.Length)*TabWidth;
      return flat;
    }
    int FirstLine(Graphics g,string text,int edge,out int skip){
      int last=0;
      skip=0;
      const TextFormatFlags measure=TextFormatFlags.SingleLine|TextFormatFlags.NoPadding;
      for(int i=0;i<text.Length;i++){
        if(text[i]!=' ' && text[i]!='\t' && i+1<text.Length)continue;
        int indent;
        string part=Ink(text.Substring(0,i+1),out indent);
        int width=TextRenderer.MeasureText(g,part,Font,new Size(32767,32767),measure).Width;
        if(width+indent>edge){
          // Quando é o próprio separador que excede a largura, ele
          // desaparece entre as duas linhas, sem deslocar a palavra.
          if(text[i]==' ' || text[i]=='\t'){
            string word=Ink(text.Substring(0,i),out indent);
            if(last==0 || TextRenderer.MeasureText(g,word,Font,new Size(32767,32767),measure).Width+indent<=edge){
              skip=1;
              return i;
            }
          }
          if(last>0)return last;
        }
        last=i+1;
      }
      return text.Length;
    }
    protected override void RenderLabel(PaintEventArgs e){
      // O VB6 mantém na linha o espaço que antecede uma quebra. Se não
      // houver separador, recorta à esquerda sem partir o endereço.
      Graphics g=e.Graphics;
      var old=g.Save();
      int edge=Width-4;
      g.SetClip(new Rectangle(0,0,edge,Height));
      string rest=Text;
      for(int y=0;y<Height && rest.Length!=0;y+=13){
        int skip,indent;
        int count=FirstLine(g,rest,edge,out skip);
        string line=Ink(rest.Substring(0,count),out indent);
        rest=rest.Substring(count+skip);
        if(indent<edge)TextRenderer.DrawText(g,line,Font,new Rectangle(-16,y,Width+16-indent,15),ForeColor,
          TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
          TextFormatFlags.PreserveGraphicsClipping);
      }
      g.Restore(old);
    }
  }
  sealed class CompactLabel : VBLabel {
    protected override void RenderLabel(PaintEventArgs e){
      TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(2,0,Width-2,Height),ForeColor,
        TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter);
    }
  }
  partial class Legacy : Form {
    [DllImport("user32.dll")] static extern short GetKeyState(int keyCode);
    protected override void WndProc(ref Message m){
      // Tab preserva os indicadores nestes formulários, inclusive no
      // cadastro chamado pela árvore, pesquisa, script ou Alt+F.
      if((this is MainForm || this is SearchDialog || this is ScriptDialog ||
          this is AddDialog || this is AboutDialog || this is JapaneseDialog) &&
         (m.Msg==0x127 || m.Msg==0x128) && m.WParam.ToInt32()==0x10002 &&
         GetKeyState((int)Keys.Tab)<0){
        // Com Ctrl+Tab na árvore o controle nativo torna o foco visível.
        if(!(ActiveControl is OffsetTree && GetKeyState((int)Keys.ControlKey)<0))return;
      }
      base.WndProc(ref m);
    }
    internal readonly ToolTip tip=new ToolTip();
    internal Legacy(string title,int w,int h,FormBorderStyle style=FormBorderStyle.FixedToolWindow) {
      AutoScaleMode=AutoScaleMode.None;Text=title;Icon=Art.App;Font=Art.Tahoma;
      FormBorderStyle=style;MaximizeBox=false;MinimizeBox=false;ClientSize=new Size(w,h);
      StartPosition=FormStartPosition.CenterScreen;ShowInTaskbar=false;DoubleBuffered=true;
    }
    protected override void Dispose(bool disposing){if(disposing)tip.Dispose();base.Dispose(disposing);}
    internal T Add<T>(T c,int x,int y,int w,int h,Control parent=null) where T:Control {
      c.SetBounds(x,y,w,h);(parent??this).Controls.Add(c);return c;
    }
    internal XP Btn(string caption,int x,int y,int w,int h,Action onClick,Image image=null) {
      var b=Add(new XP{Text=caption,Image=image},x,y,w,h);
      if(!(this is MainForm))b.GotFocus+=(s,e)=>SearchDialog.ButtonFocused();
      b.Click+=(s,e)=>Try(onClick);return b;
    }
    internal Label Lab(string s,int x,int y,int w,int h=16,ContentAlignment align=ContentAlignment.MiddleLeft,Color? fg=null,Control parent=null) {
      return Add(new VBLabel{Text=s,TextAlign=align,BackColor=Color.Transparent,ForeColor=fg??Color.Black,UseMnemonic=false},x,y,w,h,parent);
    }
    internal GroupBox Frame(string title,int x,int y,int w,int h){
      return Add(new ClassicFrame{Text=title},x,y,w,h);
    }
    sealed class VBEdit : TextBox {
      [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,int w,int l);
      protected override void OnGotFocus(EventArgs e){
        // A prévia e os campos de Add Dialog-Script mantêm o cursor
        // ou a seleção anterior, inclusive no primeiro foco por Tab.
        if((ReadOnly && FindForm() is SearchDialog) || FindForm() is ScriptDialog){
          int start=SelectionStart,length=SelectionLength;
          base.OnGotFocus(e);
          if(SelectionStart!=start || SelectionLength!=length)Select(start,length);
          return;
        }
        base.OnGotFocus(e);
      }
      internal bool ScriptOffset;
      // Em From Offset, o texto já passou pela página ANSI ao chegar ao
      // controle, inclusive na comparação de WM_SETTEXT com o valor atual.
      [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
      static extern int WideCharToMultiByte(uint page,uint flags,string text,int size,
        IntPtr bytes,int capacity,IntPtr replacement,IntPtr used);
      static string OffsetAnsi(string value){
        // Usa as aproximações da página ANSI do Windows, inclusive para
        // letras e algarismos de largura total, antes de comparar o texto.
        int count=WideCharToMultiByte(0,0,value,-1,IntPtr.Zero,0,IntPtr.Zero,IntPtr.Zero);
        if(count==0)return value;
        IntPtr bytes=Marshal.AllocHGlobal(count);
        try{
          if(WideCharToMultiByte(0,0,value,-1,bytes,count,IntPtr.Zero,IntPtr.Zero)!=count)return value;
          return Marshal.PtrToStringAnsi(bytes);
        }finally{Marshal.FreeHGlobal(bytes);}
      }
      protected override void WndProc(ref Message m){
        if(ScriptOffset){
          if((m.Msg==12 || m.Msg==0xC2) && m.LParam!=IntPtr.Zero){
            string raw=Marshal.PtrToStringUni(m.LParam);
            string text=OffsetAnsi(raw);
            if(raw!=text){
              IntPtr ptr=Marshal.StringToHGlobalUni(text);
              try{
                Message local=m;
                local.LParam=ptr;
                EditMessage(ref local);
                m.Result=local.Result;
              }finally{Marshal.FreeHGlobal(ptr);}
              return;
            }
          }else if(m.Msg==0x102){
            long code=m.WParam.ToInt64();
            if(code>=128 && code<=65535){
              string text=OffsetAnsi(((char)code).ToString());
              if(text.Length==1 && text[0]!=code){
                Message local=m;
                local.WParam=new IntPtr((int)text[0]);
                EditMessage(ref local);
                m.Result=local.Result;
                return;
              }
            }
          }
        }
        EditMessage(ref m);
      }
      void EditMessage(ref Message m){
        // No editor e na consulta o menu do programa abre ao pressionar
        // o botão direito. WM_CONTEXTMENU avulsa pertence ao EDIT.
        if((m.Msg==0x204 || m.Msg==0x7B) && ContextMenu!=null){
          if(m.Msg==0x7B){DefWndProc(ref m);return;}
          // Ao pressionar o botão direito o VB6 desativa e reativa o campo.
          // Se já havia foco, o próximo controle o recebe por um instante.
          if(Enabled){
            Enabled=false;
            Enabled=true;
          }
          if(!Focused)Focus();
          // O EDIT recebe a pressão antes de a janela do menu tomar a captura.
          DefWndProc(ref m);
          var search=FindForm() as SearchDialog;
          if(search!=null)search.ShowTermMenu(true);
          else ((MainForm)FindForm()).ShowEditorMenu(this);
          // O EDIT já recebeu a pressão antes da abertura do menu.
          return;
        }
        // Nas janelas de consulta e script, repetir o texto idêntico por
        // WM_SETTEXT preserva a seleção e o próximo Ctrl+Z do controle VB6.
        if(m.Msg==12 && IsHandleCreated && m.LParam!=IntPtr.Zero){
          Form owner=FindForm();
          if((owner is SearchDialog || owner is ScriptDialog) &&
             Text==Marshal.PtrToStringUni(m.LParam)){
            m.Result=new IntPtr(1);
            return;
          }
        }
        base.WndProc(ref m);
        // No EDIT multilinha o WM_SETTEXT externo não envia EN_CHANGE.
        if(m.Msg==12 && Multiline && Parent is MainForm)OnTextChanged(EventArgs.Empty);
      }
      protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        if(Multiline)SendMessage(Handle,0xd3,3,0);
      }
    }
    internal TextBox Box(int x,int y,int w,int h=19,bool multi=false,Control parent=null,bool scriptOffset=false) {
      return Add(new VBEdit{ScriptOffset=scriptOffset,Multiline=multi,AutoSize=false,AcceptsReturn=multi,ScrollBars=multi?ScrollBars.Vertical:ScrollBars.None,MaxLength=0,HideSelection=true},x,y,w,h,parent);
    }
    internal RadioButton Radio(string text,int x,int y,int w,int h,Control parent=null) {
      RadioButton option=this is ScriptDialog?(RadioButton)new ScriptOption():new RadioButton();
      option.Text=text;option.FlatStyle=FlatStyle.System;option.BackColor=Color.Transparent;
      // Espaço e BM_CLICK no OptionButton do VB6 dão foco até à
      // opção já marcada, mesmo com o texto ainda em edição.
      option.Click+=(s,e)=>{if(option.Enabled)option.Focus();};
      return Add(option,x,y,w,h,parent);
    }
    internal PictureBox Pic(string image,int x,int y){
      Image b=Art.ImageOf(image);return Add(new PictureBox{Image=b,BackColor=Color.Transparent},x,y,b.Width,b.Height);
    }
    internal void Try(Action a){
      try{a();}
      catch(Exception err){Msg(err.Message,"Advance-Text",MessageBoxIcon.Exclamation);}
    }
    internal void Msg(string s,string caption="Advance-Text",MessageBoxIcon icon=MessageBoxIcon.Information){
      MessageBox.Show(this,L.T(s),L.T(caption),MessageBoxButtons.OK,icon);
    }
    internal bool Ask(string s,string caption="Advance-Text"){
      return MessageBox.Show(this,L.T(s),L.T(caption),MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;
    }
    internal void ShowChild(Form f,Form anchor=null){
      using(f){
        // Os formulários CenterOwner usam a área externa da janela
        // anterior e limitam o resultado à tela inteira.
        var parent=anchor??this;
        Rectangle screen=Screen.FromControl(parent).Bounds;
        Rectangle area=f is UpdateDialog ? screen : parent.Bounds;
        f.StartPosition=FormStartPosition.Manual;
        f.Location=new Point(
          Math.Max(screen.Left,Math.Min(screen.Right-f.Width,area.Left+(area.Width-f.Width)/2)),
          Math.Max(screen.Top,Math.Min(screen.Bottom-f.Height,area.Top+(area.Height-f.Height)/2)));
        f.ShowDialog(this);
      }
    }
    sealed class InputButton:Button {
      protected override CreateParams CreateParams {
        get{CreateParams p=base.CreateParams;p.Style&=~0x2f00;return p;}
      }
    }
    internal string Prompt(string question,string caption,string initial){
      using(var f=new Legacy(caption,357,120,FormBorderStyle.FixedDialog)){
        f.ShowIcon=false;var note=f.Add(new Label{Text=question,UseMnemonic=false,FlatStyle=FlatStyle.System},9,10,267,73);
        // A InputBox do VB6 aceita 255 caracteres digitados e devolve até 254.
        var edit=f.Box(9,91,339,20);edit.MaxLength=255;edit.Text=initial;edit.SelectAll();
        var yes=f.Add(new InputButton{FlatStyle=FlatStyle.System,Text="OK",DialogResult=DialogResult.OK},288,10,60,23);
        var no=f.Add(new InputButton{FlatStyle=FlatStyle.System,Text="Cancel",DialogResult=DialogResult.Cancel},288,37,60,23);
        Raster.FontFor(note);
        edit.Font=yes.Font=no.Font=new Font("Microsoft Sans Serif",8.25f);
        f.AcceptButton=yes;f.CancelButton=no;f.ActiveControl=edit;
        // InputBox fica a um terço do espaço vertical útil.
        Rectangle area=Screen.FromControl(this).WorkingArea;
        f.StartPosition=FormStartPosition.Manual;
        f.Location=new Point(area.Left+(area.Width-f.Width)/2,area.Top+(area.Height-f.Height)/3);
        if(f.ShowDialog(this)!=DialogResult.OK)return null;
        string answer=edit.Text;
        return answer.Length>254?answer.Substring(0,254):answer;
      }
    }
    internal void MenuFor(TextBox box,bool export) {
      var m=new ContextMenu();
      m.MenuItems.Add("Copy",(s,e)=>box.Copy());m.MenuItems.Add("Paste",(s,e)=>box.Paste());m.MenuItems.Add("-");
      var ins=m.MenuItems.Add("Insert Special");
      Action<MenuItem,string,string> add=(parent,label,tag)=>parent.MenuItems.Add(label,(s,e)=>{int pos=box.SelectionStart;box.SelectedText=tag;box.Focus();box.Select(pos+tag.Length,0);});
      add(ins,"Player name","[PLAYER]");add(ins,"Rival name","[RIVAL]");add(ins,"TEAM 1 name","[TEAM1]");
      add(ins,"TEAM 2 name","[TEAM2]");add(ins,"Word: POKéBLOCK","[POKéBLOCK]");ins.MenuItems.Add("-");
      add(ins.MenuItems.Add("Translating"),"Small Font (Japanese Games)","[SMALL]");
      var colors=ins.MenuItems.Add("Colors (Fire-Red/Leaf-Green/Emerald only)");
      add(colors,"Red","[RED]");add(colors,"Blue","[BLUE]");add(colors,"Black","[BLACK]");ins.MenuItems.Add("-");
      ins.MenuItems.Add("Hex character",(s,e)=>{
        string input=Prompt("Insert the character:\r\n\r\n(Example: A1)","Insert HEX character","");
        if(string.IsNullOrEmpty(input))Msg("Why does it have to end like this?\r\n\r\nDon't you love me anymore? :(");
        else box.SelectedText="[&H"+input+"]";
      });
      if(export){
        m.MenuItems.Add("-");m.MenuItems.Add("Export Text",(s,e)=>Try(()=>{
          using(var dlg=new SaveFileDialog{OverwritePrompt=false,Title=L.T("Select location to export to..."),Filter=L.T("Advance-Text Export")+" (*.txt)|*.txt",DefaultExt="txt"}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            var form=this as MainForm;
            Rom.ExportText(form==null?null:form.ActiveRom,dlg.FileName,box.Text,
                           question=>Ask(question,"Export Text"));
            Msg("Text exported successfully!","Export done!");
          }
        }));
      }
      m.MenuItems.Add("-");m.MenuItems.Add("w00t! o.o").Enabled=false;
      box.ContextMenu=m;
    }
  }
}