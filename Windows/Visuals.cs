using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using System.Globalization;
using System.Text;
using System.IO;
using System.Web.Script.Serialization;

namespace ClimateControl {
static class Theme {
 public static Color Bg=Color.FromArgb(14,12,30), Card=Color.FromArgb(29,23,53), Ink=Color.FromArgb(248,244,255), Muted=Color.FromArgb(169,162,200), Cyan=Color.FromArgb(70,230,252), Pink=Color.FromArgb(255,73,203), Purple=Color.FromArgb(118,94,255), Green=Color.FromArgb(108,235,184);
 public static GraphicsPath Round(RectangleF r,float rad){
  float d=Math.Min(Math.Min(r.Width,r.Height),rad*2);
  var p=new GraphicsPath();
  p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 public static void Rounded(Control c,int rad){if(c.Width<2||c.Height<2)return;using(var path=Round(new RectangleF(0,0,c.Width,c.Height),rad)){var old=c.Region;c.Region=new Region(path);if(old!=null)old.Dispose();}}
 public static void Quality(Graphics g){g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.CompositingQuality=CompositingQuality.HighQuality;g.InterpolationMode=InterpolationMode.HighQualityBicubic;}
 // Walk past transparent intermediary controls so the surface behind a button
 // is exactly the same gradient as its card or glass widget.
 public static Control Surface(Control child,out Point offset){offset=child.Location;var parent=child.Parent;while(parent!=null&&parent.BackColor==Color.Transparent&&parent.Parent!=null){offset.Offset(parent.Left,parent.Top);parent=parent.Parent;}return parent;}
 public static void Glow(Graphics g,GraphicsPath p,Color a,Color b){
  for(int i=6;i>=2;i-=2)using(var pen=new Pen(Color.FromArgb(12,a),i))g.DrawPath(pen,p);
  using(var brush=new LinearGradientBrush(p.GetBounds(),a,b,40f))using(var pen=new Pen(brush,1.3f))g.DrawPath(pen,p);
 }
 public static Icon AppIcon(){try{return Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch{return SystemIcons.Application;}}
 public static Label Label(string t,int size,Color c,bool bold=false){return new Label{Text=t,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=c,AutoSize=false,BackColor=Color.Transparent,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};}
 public static Button Button(string t){var b=new ArcadeButton{Text=t,Font=new Font("Segoe UI",10,FontStyle.Bold),ForeColor=Ink,BackColor=Card,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};b.FlatAppearance.BorderSize=0;return b;}
}
class ArcadePanel:Panel {
 public ArcadePanel(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);BackColor=Theme.Bg;}
 protected override void OnPaintBackground(PaintEventArgs e){
  var g=e.Graphics;g.Clear(Parent==null?Theme.Bg:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;if(Width<3||Height<3)return;
  var r=new RectangleF(3,3,Width-6,Height-6);
  using(var p=Theme.Round(r,17))using(var b=new LinearGradientBrush(r,Color.FromArgb(38,28,69),Color.FromArgb(19,21,43),32f)){
   g.FillPath(b,p);Theme.Glow(g,p,Theme.Pink,Theme.Cyan);
  }
 }
}
// Antialiased shapes are drawn over the exact underlying card surface; no binary native Region is needed.
class ArcadeButton:Button {
 bool hover,pressed; public bool Glass; public bool Selected; public string Glyph="";
 public ArcadeButton(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.ResizeRedraw|ControlStyles.SupportsTransparentBackColor,true);SetStyle(ControlStyles.Opaque,false);}
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;pressed=false;Invalidate();}
 protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
 protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
 protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
 protected override void OnPaintBackground(PaintEventArgs e){
  Point offset;var surface=Theme.Surface(this,out offset);if(surface==null){e.Graphics.Clear(Theme.Bg);return;}
  var st=e.Graphics.Save();try{e.Graphics.TranslateTransform(-offset.X,-offset.Y);InvokePaintBackground(surface,new PaintEventArgs(e.Graphics,new Rectangle(offset,Size)));}finally{e.Graphics.Restore(st);}
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;Theme.Quality(g);if(Width<6||Height<6)return;
  var r=new RectangleF(1f,1f,Width-2f,Height-2f);float rad=Math.Min(r.Height/2f,r.Width/2f);
  Color top=Glass?(hover?Color.FromArgb(119,103,159):Selected?Color.FromArgb(143,56,141):Color.FromArgb(82,73,125)):(Selected?Color.FromArgb(88,31,104):hover?Color.FromArgb(66,38,96):BackColor);
  Color bottom=Glass?Color.FromArgb(48,44,80):Color.FromArgb(29,25,54);
  if(!Enabled){top=Glass?Color.FromArgb(63,57,91):Color.FromArgb(34,30,51);bottom=top;}
  if(pressed&&Enabled)top=Color.FromArgb(53,42,86);
  using(var p=Theme.Round(r,rad))using(var b=new LinearGradientBrush(r,top,bottom,90f)){
   g.FillPath(b,p);
   using(var rim=new LinearGradientBrush(r,Enabled?(Glass?Color.FromArgb(180,212,222,255):Selected?Theme.Pink:Theme.Purple):Color.FromArgb(75,67,103),Enabled?Theme.Cyan:Color.FromArgb(62,54,93),45f))
   using(var pen=new Pen(rim,Selected?1.8f:1.1f))g.DrawPath(pen,p);
  }
  Color fg=Enabled?(Selected&&!Glass?Theme.Pink:ForeColor):Color.FromArgb(140,132,165);
  if(!String.IsNullOrEmpty(Glyph)){
   Color iconColor=Enabled?(GlyphIcons.ColorFor(Glyph,fg)):fg;
   if(!String.IsNullOrEmpty(Text)){
    int sz=Math.Max(12,(int)(Height*.49));int pad=Math.Max(4,(int)(Height*.07));GlyphIcons.Draw(g,Glyph,new RectangleF((Width-sz)/2f,pad,sz,sz),iconColor);
    TextRenderer.DrawText(g,Text,Font,new Rectangle(1,sz+pad,Width-2,Height-sz-pad-3),fg,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
   }else{int sz=Math.Max(10,(int)(Math.Min(Width,Height)*.54));GlyphIcons.Draw(g,Glyph,new RectangleF((Width-sz)/2f,(Height-sz)/2f,sz,sz),iconColor);}
  }else TextRenderer.DrawText(g,Text,Font,ClientRectangle,fg,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
  if(Focused&&ShowFocusCues){using(var fp=Theme.Round(new RectangleF(3,3,Width-7,Height-7),Math.Max(1,rad-3)))using(var pen=new Pen(Theme.Cyan,1.3f))g.DrawPath(pen,fp);}
 }
}
static class GlyphIcons {
 public static Color ColorFor(string g,Color fallback){switch(g){case "heat":return Color.FromArgb(255,176,112);case "cool":return Theme.Cyan;case "dry":return Color.FromArgb(116,237,204);case "fan":return Color.FromArgb(183,167,255);case "auto":return Theme.Pink;default:return fallback;}}
 public static void Draw(Graphics g,string icon,RectangleF r,Color color){
  if(r.Width<1||r.Height<1)return;
  int w=Math.Max(4,(int)Math.Ceiling(r.Width*4)),h=Math.Max(4,(int)Math.Ceiling(r.Height*4));
  using(var bmp=new Bitmap(w,h,PixelFormat.Format32bppPArgb)){
   using(var vg=Graphics.FromImage(bmp)){vg.Clear(Color.Transparent);Theme.Quality(vg);DrawVector(vg,icon,new RectangleF(3,3,w-6,h-6),color);}
   var state=g.Save();Theme.Quality(g);
   using(var ia=new ImageAttributes()){ia.SetWrapMode(WrapMode.TileFlipXY);g.DrawImage(bmp,Rectangle.Round(r),0,0,w,h,GraphicsUnit.Pixel,ia);}
   g.Restore(state);
  }
 }
 static void DrawVector(Graphics g,string icon,RectangleF r,Color color){
  var state=g.Save();g.TranslateTransform(r.X,r.Y);g.ScaleTransform(r.Width/24f,r.Height/24f);
  using(var pen=new Pen(color,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
   if(icon=="heat"){g.DrawEllipse(pen,7,7,10,10);for(int i=0;i<8;i++){double a=i*Math.PI/4;g.DrawLine(pen,12+(float)Math.Cos(a)*8,12+(float)Math.Sin(a)*8,12+(float)Math.Cos(a)*10.8f,12+(float)Math.Sin(a)*10.8f);}}
   else if(icon=="cool"){for(int i=0;i<6;i++){double a=i*Math.PI/3;float dx=(float)Math.Cos(a),dy=(float)Math.Sin(a);g.DrawLine(pen,12,12,12+dx*10,12+dy*10);g.DrawLine(pen,12+dx*7,12+dy*7,12+dx*5-dy*3,12+dy*5+dx*3);g.DrawLine(pen,12+dx*7,12+dy*7,12+dx*5+dy*3,12+dy*5-dx*3);}}
   else if(icon=="dry"){using(var p=new GraphicsPath()){p.AddBezier(12,2,7,8,4,11,5,15);p.AddBezier(5,15,5,24,19,24,19,15);p.AddBezier(19,15,20,11,16,6,12,2);p.CloseFigure();g.DrawPath(pen,p);}}
   else if(icon=="fan"){for(int i=0;i<3;i++){var st=g.Save();g.TranslateTransform(12,12);g.RotateTransform(i*120);using(var p=new GraphicsPath()){p.AddBezier(0,-2,-7,-13,7,-13,5,-5);p.AddBezier(5,-5,4,-2,2,-1,0,-2);g.DrawPath(pen,p);}g.Restore(st);}g.DrawEllipse(pen,10,10,4,4);}
   else if(icon=="auto"){g.DrawArc(pen,4,4,16,16,205,150);g.DrawArc(pen,4,4,16,16,25,150);g.DrawLines(pen,new[]{new PointF(19,5),new PointF(20,11),new PointF(14,10)});g.DrawLines(pen,new[]{new PointF(5,19),new PointF(4,13),new PointF(10,14)});}
   else if(icon=="power"){g.DrawArc(pen,4,5,16,16,-55,290);g.DrawLine(pen,12,2,12,11);}
   else if(icon=="plus"||icon=="minus"){g.DrawLine(pen,6,12,18,12);if(icon=="plus")g.DrawLine(pen,12,6,12,18);}
   else if(icon=="close"){g.DrawLine(pen,7,7,17,17);g.DrawLine(pen,17,7,7,17);}
   else if(icon=="open"){g.DrawLine(pen,7,17,17,7);g.DrawLines(pen,new[]{new PointF(8,7),new PointF(17,7),new PointF(17,16)});}
   else {g.DrawEllipse(pen,6,6,12,12);g.DrawLine(pen,12,9,12,13);}
  }g.Restore(state);
 }
}
class DarkMenuColors:ProfessionalColorTable {
 public override Color ToolStripDropDownBackground{get{return Color.FromArgb(34,27,56);}}
 public override Color ImageMarginGradientBegin{get{return ToolStripDropDownBackground;}}
 public override Color ImageMarginGradientMiddle{get{return ToolStripDropDownBackground;}}
 public override Color ImageMarginGradientEnd{get{return ToolStripDropDownBackground;}}
 public override Color MenuBorder{get{return Theme.Purple;}}
 public override Color MenuItemSelected{get{return Color.FromArgb(77,44,103);}}
 public override Color MenuItemBorder{get{return Theme.Pink;}}
 public override Color MenuItemSelectedGradientBegin{get{return MenuItemSelected;}}
 public override Color MenuItemSelectedGradientEnd{get{return MenuItemSelected;}}
}
class ModernSelector:Control {
 readonly List<object> items=new List<object>(); int index=-1; bool hover;
 public event EventHandler SelectedIndexChanged,SelectionChangeCommitted;
 public ModernSelector(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.SupportsTransparentBackColor,true);SetStyle(ControlStyles.Opaque,false);TabStop=true;Cursor=Cursors.Hand;BackColor=Theme.Card;ForeColor=Theme.Ink;Font=new Font("Segoe UI",10);}
 public int Count{get{return items.Count;}}
 public int SelectedIndex{get{return index;}set{int n=value>=0&&value<items.Count?value:-1;if(n==index)return;index=n;Invalidate();if(SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);}}
 public object SelectedItem{get{return index>=0&&index<items.Count?items[index]:null;}}
 public void SetItems(IEnumerable<object> options,object selected){items.Clear();items.AddRange(options);index=items.IndexOf(selected);Invalidate();}
 public void SetValues(IEnumerable<object> options,int selected){items.Clear();items.AddRange(options);index=selected>=0&&selected<items.Count?selected:-1;Invalidate();}
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
 protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
 protected override void OnPaintBackground(PaintEventArgs e){
  Point offset;var surface=Theme.Surface(this,out offset);if(surface==null){e.Graphics.Clear(Theme.Bg);return;}
  var st=e.Graphics.Save();try{e.Graphics.TranslateTransform(-offset.X,-offset.Y);InvokePaintBackground(surface,new PaintEventArgs(e.Graphics,new Rectangle(offset,Size)));}finally{e.Graphics.Restore(st);}
 }
 protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;Theme.Quality(g);if(Width<6||Height<6)return;
  var r=new RectangleF(1,1,Width-2,Height-2);
  using(var path=Theme.Round(r,Height/2f))using(var b=new LinearGradientBrush(r,hover&&Enabled?Color.FromArgb(64,43,91):Color.FromArgb(43,34,72),Color.FromArgb(32,27,56),90f)){
   g.FillPath(b,path);using(var p=new Pen(Enabled?hover?Theme.Cyan:Theme.Purple:Color.FromArgb(66,57,88),1.2f))g.DrawPath(p,path);
  }
  var fg=Enabled?Theme.Ink:Theme.Muted;TextRenderer.DrawText(g,SelectedItem==null?"—":SelectedItem.ToString(),Font,new Rectangle(12,0,Math.Max(0,Width-40),Height),fg,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
  using(var pen=new Pen(Enabled?Theme.Cyan:Theme.Muted,1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLines(pen,new[]{new PointF(Width-24,Height/2f-2),new PointF(Width-19,Height/2f+3),new PointF(Width-14,Height/2f-2)});
 }
 void OpenMenu(){if(!Enabled||items.Count==0)return;
  var menu=new ContextMenuStrip{Renderer=new ToolStripProfessionalRenderer(new DarkMenuColors()),ShowImageMargin=false,ShowCheckMargin=false,BackColor=Theme.Card,ForeColor=Theme.Ink,Font=Font};
  for(int i=0;i<items.Count;i++){int j=i;var item=new ToolStripMenuItem((i==index?"✓  ":"    ")+items[i].ToString()){ForeColor=i==index?Theme.Cyan:Theme.Ink};item.Click+=(a,b)=>{SelectedIndex=j;if(SelectionChangeCommitted!=null)SelectionChangeCommitted(this,EventArgs.Empty);};menu.Items.Add(item);}
  menu.Closed+=(a,b)=>menu.Dispose();menu.Show(this,new Point(0,Height+3));
 }
 protected override void OnClick(EventArgs e){base.OnClick(e);OpenMenu();}
 protected override bool IsInputKey(Keys k){return k==Keys.Up||k==Keys.Down||base.IsInputKey(k);}
 protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter||e.KeyCode==Keys.Down||e.KeyCode==Keys.Up){e.Handled=true;e.SuppressKeyPress=true;OpenMenu();}}
}
class ModeBar:Panel {
 public event Action<string> ModeSelected; readonly ToolTip tip=new ToolTip();
 readonly Dictionary<string,ArcadeButton> buttons=new Dictionary<string,ArcadeButton>(); List<string> order=new List<string>();
 static readonly string[] standard={"heat","cool","auto","dry","fan"};
 static readonly Dictionary<string,string> labels=new Dictionary<string,string>{{"heat","Chaud"},{"cool","Froid"},{"auto","Auto"},{"dry","Sec"},{"fan","Vent."}};
 public ModeBar(){SetStyle(ControlStyles.SupportsTransparentBackColor|ControlStyles.OptimizedDoubleBuffer,true);BackColor=Color.Transparent;}
 public void SetModes(IEnumerable<string> available,string selected,bool enabled){
  var supported=available.ToList();var keys=standard.Concat(supported.Where(x=>!standard.Contains(x))).Distinct().ToList();
  if(!order.SequenceEqual(keys)){
   tip.RemoveAll();foreach(Control old in Controls.Cast<Control>().ToArray()){Controls.Remove(old);old.Dispose();}buttons.Clear();order=keys;
   foreach(string key in order){string id=key;var b=(ArcadeButton)Theme.Button(labels.ContainsKey(key)?labels[key]:Data.Label(key));b.Font=new Font("Segoe UI",8.5f,FontStyle.Bold);b.Glyph=key;tip.SetToolTip(b,Data.Label(key));b.Click+=(a,c)=>{if(ModeSelected!=null)ModeSelected(id);};buttons[key]=b;Controls.Add(b);}
  }
  foreach(string key in order){var b=buttons[key];b.Selected=key==selected;b.Enabled=enabled&&supported.Contains(key);b.Invalidate();}
  LayoutButtons();
 }
 protected override void OnResize(EventArgs e){base.OnResize(e);if(buttons!=null)LayoutButtons();}
 void LayoutButtons(){if(order==null||order.Count==0)return;int gap=Math.Max(4,Height/11),w=Math.Max(1,(Width-(order.Count-1)*gap)/order.Count);for(int i=0;i<order.Count;i++)buttons[order[i]].SetBounds(i*(w+gap),0,w,Height);}
 protected override void Dispose(bool disposing){if(disposing)tip.Dispose();base.Dispose(disposing);}
}
class Snapshot {
 public string Id{get;set;} public long Time{get;set;} public double Temperature{get;set;} public double Humidity{get;set;}
}
class HistoryStore {
 readonly string file=Path.Combine(Settings.Folder,"history-v2.json");
 public List<Snapshot> Rows=new List<Snapshot>();
 public HistoryStore(){try{Rows=new JavaScriptSerializer().Deserialize<List<Snapshot>>(File.ReadAllText(file))??new List<Snapshot>();}catch{}}
 public List<Snapshot> For(string id,int hours){long min=DateTime.UtcNow.AddHours(-hours).Ticks;return Rows.Where(x=>x!=null&&x.Id==id&&x.Time>=min&&x.Time<=DateTime.UtcNow.Ticks).OrderBy(x=>x.Time).ToList();}
 public void Record(Device d){if(d==null||!d.Online||double.IsNaN(d.RoomTemp)||double.IsNaN(d.Humidity))return;var now=DateTime.UtcNow;var last=Rows.LastOrDefault(x=>x!=null&&x.Id==d.Id);if(last!=null&&now.Ticks-last.Time<TimeSpan.FromMinutes(5).Ticks)return;
  Rows.RemoveAll(x=>x==null||x.Time<now.AddDays(-7).Ticks);Rows.Add(new Snapshot{Id=d.Id,Time=now.Ticks,Temperature=d.RoomTemp,Humidity=d.Humidity});
  Directory.CreateDirectory(Settings.Folder);var j=new JavaScriptSerializer{MaxJsonLength=8000000};File.WriteAllText(file,j.Serialize(Rows));
 }
}
class HistoryGraph:Control {
 public List<Snapshot> Rows=new List<Snapshot>();public bool Humidity;
 public HistoryGraph(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Theme.Card;}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.Clear(Theme.Card);g.SmoothingMode=SmoothingMode.AntiAlias;
  if(Rows.Count<2){TextRenderer.DrawText(g,"Historique en cours de collecte",Font,ClientRectangle,Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;}
  var vals=Rows.Select(x=>Humidity?x.Humidity:x.Temperature).ToList();
  double low=Math.Floor(vals.Min()),high=Math.Ceiling(vals.Max());if(high<=low)high=low+1;
  int l=42,r=Width-12,t=12,b=Height-29;long start=Rows.First().Time,end=Rows.Last().Time;double duration=Math.Max(1d,end-start);
  for(int i=0;i<3;i++){float y=t+(b-t)*i/2f;using(var pen=new Pen(Color.FromArgb(63,57,90)))g.DrawLine(pen,l,y,r,y);TextRenderer.DrawText(g,(high-(high-low)*i/2).ToString("0.#",CultureInfo.GetCultureInfo("fr-FR")),Font,new Rectangle(2,(int)y-8,l-6,17),Theme.Muted,TextFormatFlags.Right);}
  var points=Rows.Select((x,i)=>new PointF(l+(float)((x.Time-start)/duration)*(r-l),b-(float)((vals[i]-low)/(high-low))*(b-t))).ToArray();
  using(var pen=new Pen(Color.FromArgb(55,Humidity?Theme.Pink:Theme.Cyan),7))g.DrawLines(pen,points);
  using(var pen=new Pen(Humidity?Theme.Pink:Theme.Cyan,2.4f))g.DrawLines(pen,points);
  string a=new DateTime(start,DateTimeKind.Utc).ToLocalTime().ToString("dd/MM HH:mm"),z=new DateTime(end,DateTimeKind.Utc).ToLocalTime().ToString("dd/MM HH:mm");
  TextRenderer.DrawText(g,a,Font,new Rectangle(l,b+5,120,20),Theme.Muted);
  TextRenderer.DrawText(g,z,Font,new Rectangle(r-125,b+5,125,20),Theme.Muted,TextFormatFlags.Right);
 }
}
public class Profile {
 public string Mode{get;set;}public string Fan{get;set;}public string Swing{get;set;}public string Unit{get;set;}public double? Target{get;set;}
 internal static Profile Capture(Device d){return new Profile{Mode=d.Mode,Fan=d.Options("fanLevels").Contains(Data.Str(Data.Get(d.State,"fanLevel")))?Data.Str(Data.Get(d.State,"fanLevel")):"",Swing=d.Options("swing").Contains(Data.Str(Data.Get(d.State,"swing")))?Data.Str(Data.Get(d.State,"swing")):"",Unit=d.Unit,Target=d.Temps().Contains(d.Target)?(double?)d.Target:null};}
 public string Description(){return Data.Label(Mode)+(Target.HasValue?" · "+Target.Value.ToString("0.#",CultureInfo.GetCultureInfo("fr-FR"))+"°"+Unit:"")+" · "+Data.Label(Fan??"");}
}
class GlassWidget:Form {
 readonly Label name,ambient,info,target;readonly ArcadeButton power,minus,plus,heat,cool,fan; readonly MainForm main;bool dragging;Point origin;readonly ToolTip tips=new ToolTip(); List<string> fanOptions=new List<string>();string currentFan="";
 public GlassWidget(MainForm owner){
  SuspendLayout();main=owner;Text="Climate Control • Widget";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=false;StartPosition=FormStartPosition.Manual;ClientSize=new Size(316,263);BackColor=Color.FromArgb(23,21,43);Opacity=.94;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96F,96F);Icon=Theme.AppIcon();
  var screen=Screen.FromControl(owner).WorkingArea;Location=new Point(screen.Right-Width-18,screen.Bottom-Height-18);
  name=Theme.Label("Climate Control",10,Theme.Ink,true);Add(name,18,8,194,30);
  var open=Glass("open");Add(open,233,10,30,30);open.Click+=(s,e)=>main.ShowMain();
  var close=Glass("close");Add(close,273,10,30,30);close.Click+=(s,e)=>main.HideWidget();
  ambient=Theme.Label("—",29,Theme.Ink,true);Add(ambient,16,42,186,63);
  power=Glass("power");Add(power,245,52,48,48);power.Click+=(s,e)=>main.WidgetPower();
  info=Theme.Label("",9,Theme.Muted);Add(info,18,101,278,25);
  minus=Glass("minus");plus=Glass("plus");Add(minus,22,146,43,43);Add(plus,252,146,43,43);
  target=Theme.Label("—",22,Theme.Cyan,true);target.TextAlign=ContentAlignment.MiddleCenter;Add(target,76,140,164,53);
  minus.Click+=(s,e)=>main.WidgetStep(-1);plus.Click+=(s,e)=>main.WidgetStep(1);
  heat=Glass("heat");heat.Text="Chaud";heat.Font=new Font("Segoe UI",8.5f,FontStyle.Bold);Add(heat,18,202,85,47);
  cool=Glass("cool");cool.Text="Froid";cool.Font=heat.Font;Add(cool,110,202,85,47);
  fan=Glass("fan");fan.Text="Vitesse";fan.Font=heat.Font;Add(fan,202,202,96,47);
  heat.AccessibleName="Passer en chauffage";cool.AccessibleName="Passer en climatisation";fan.AccessibleName="Choisir la vitesse de ventilation";
  tips.SetToolTip(heat,"Chauffage");tips.SetToolTip(cool,"Climatisation");tips.SetToolTip(fan,"Choisir la vitesse");
  heat.Click+=(s,e)=>main.WidgetMode("heat");cool.Click+=(s,e)=>main.WidgetMode("cool");fan.Click+=(s,e)=>OpenFanMenu();

  foreach(var c in new Control[]{this,name,ambient,info,target}){c.MouseDown+=DragDown;c.MouseMove+=DragMove;c.MouseUp+=DragUp;}
  SizeChanged+=(s,e)=>Theme.Rounded(this,Math.Max(12,Width*26/316));
  Theme.Rounded(this,26);ResumeLayout(true);
 }
 protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x00000080;return cp;}}
 public void EnsureOnScreen(){
  var screen=Screen.FromRectangle(Bounds).WorkingArea;
  if(!screen.IntersectsWith(Bounds))screen=Screen.PrimaryScreen.WorkingArea;
  Left=Math.Max(screen.Left,Math.Min(Left,screen.Right-Width));
  Top=Math.Max(screen.Top,Math.Min(Top,screen.Bottom-Height));
 }
 void OpenFanMenu(){
  if(!fan.Enabled||fanOptions.Count==0)return;
  var menu=new ContextMenuStrip{Renderer=new ToolStripProfessionalRenderer(new DarkMenuColors()),ShowImageMargin=false,ShowCheckMargin=false,BackColor=Theme.Card,ForeColor=Theme.Ink,Font=new Font("Segoe UI",10)};
  foreach(var level in fanOptions){string value=level;var item=new ToolStripMenuItem((value==currentFan?"✓  ":"    ")+Data.Label(value)){ForeColor=value==currentFan?Theme.Cyan:Theme.Ink};item.Click+=(a,b)=>main.WidgetFan(value);menu.Items.Add(item);}
  menu.Closed+=(a,b)=>menu.Dispose();menu.Show(fan,new Point(0,-3),ToolStripDropDownDirection.AboveLeft);
 }
 protected override void Dispose(bool disposing){if(disposing)tips.Dispose();base.Dispose(disposing);}
 ArcadeButton Glass(string icon){var b=(ArcadeButton)Theme.Button("");b.Glass=true;b.Glyph=icon;b.AccessibleName=icon;b.TabStop=false;return b;}
 void Add(Control c,int x,int y,int w,int h){c.SetBounds(x,y,w,h);Controls.Add(c);}
 void DragDown(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left){dragging=true;origin=Cursor.Position;}}
 void DragMove(object s,MouseEventArgs e){if(!dragging)return;var p=Cursor.Position;Location=new Point(Left+p.X-origin.X,Top+p.Y-origin.Y);origin=p;}
 void DragUp(object s,MouseEventArgs e){if(dragging){dragging=false;EnsureOnScreen();main.SaveWidgetPosition();}}
 public void UpdateState(Device d,bool demo,bool valid,bool down,bool up){
  name.Text=d==null?"Climate Control":d.Name;ambient.Text=d==null||double.IsNaN(d.RoomTemp)?"—":d.RoomTemp.ToString("0.#",CultureInfo.GetCultureInfo("fr-FR"))+" °C";
  info.Text=(demo?"DÉMO · ":"")+(d==null?"Non connecté":(!valid?"État non vérifié · ":"")+(d.On?Data.Label(d.Mode):"À l’arrêt")+" · "+(double.IsNaN(d.Humidity)?"—":d.Humidity.ToString("0.#")+" %"));
  target.Text=d==null||double.IsNaN(d.Target)||d.Temps().Count==0?"—":d.Target.ToString("0.#",CultureInfo.GetCultureInfo("fr-FR"))+"°"+d.Unit;
  power.Enabled=valid;power.Selected=d!=null&&d.On;power.Invalidate();minus.Enabled=down;plus.Enabled=up;
  bool running=valid&&d!=null&&d.On;
  heat.Enabled=running&&d.Modes.ContainsKey("heat");cool.Enabled=running&&d.Modes.ContainsKey("cool");
  heat.Selected=d!=null&&d.Mode=="heat";cool.Selected=d!=null&&d.Mode=="cool";
  fanOptions=d==null?new List<string>():d.Options("fanLevels");currentFan=d==null?"":Data.Str(Data.Get(d.State,"fanLevel"));
  fan.Enabled=running&&fanOptions.Count>0;
  fan.Text=String.IsNullOrEmpty(currentFan)?"Vitesse":Data.Label(currentFan);
  heat.Invalidate();cool.Invalidate();fan.Invalidate();

 }
 protected override void OnPaintBackground(PaintEventArgs e){
  var g=e.Graphics;Theme.Quality(g);var r=ClientRectangle;if(r.Width<4||r.Height<4)return;
  using(var b=new LinearGradientBrush(r,Color.FromArgb(125,115,153),Color.FromArgb(35,29,60),66f))g.FillRectangle(b,r);
  using(var highlight=new LinearGradientBrush(r,Color.FromArgb(70,Color.White),Color.FromArgb(0,Color.White),90f))g.FillRectangle(highlight,r);
  using(var p=Theme.Round(new RectangleF(1,1,Width-2,Height-2),25))using(var b=new LinearGradientBrush(r,Color.FromArgb(235,Color.White),Theme.Cyan,90f))using(var pen=new Pen(b,1.6f))g.DrawPath(pen,p);
 }
}
}
