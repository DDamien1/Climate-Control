using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ClimateControl {
static class Data {
 public static Dictionary<string,object> Dict(object x) { return x as Dictionary<string,object> ?? new Dictionary<string,object>(); }
 public static object Get(object x,string k) { object v; return Dict(x).TryGetValue(k,out v)?v:null; }
 public static string Str(object x,string fallback="") { return x==null?fallback:Convert.ToString(x,CultureInfo.InvariantCulture); }
 public static List<object> List(object x) { var a=x as IEnumerable; return a==null||x is string||x is IDictionary?new List<object>():a.Cast<object>().ToList(); }
 public static double Num(object x) { double d; return double.TryParse(Str(x),NumberStyles.Float,CultureInfo.InvariantCulture,out d)?d:double.NaN; }
 public static bool IsTrue(object x) { return x is bool && (bool)x; }
 public static string Label(string x) { var names=new Dictionary<string,string>{{"heat","Chauffage"},{"cool","Climatisation"},{"auto","Automatique"},{"dry","Déshumidification"},{"fan","Ventilation"},{"low","Faible"},{"medium","Moyenne"},{"high","Forte"},{"quiet","Silencieux"},{"turbo","Turbo"},{"stopped","Arrêtée"},{"rangeful","Oscillation"},{"fixedTop","Haut"},{"fixedBottom","Bas"}}; return names.ContainsKey(x)?names[x]:x; }
}
class Device {
 public Dictionary<string,object> Raw; public Device(object raw){Raw=Data.Dict(raw);}
 public string Id {get{return Data.Str(Data.Get(Raw,"id"));}}
 public string Name {get{return Data.Str(Data.Get(Data.Get(Raw,"room"),"name"),Data.Str(Data.Get(Raw,"roomName"),Id));}}
 public object State {get{return Data.Get(Raw,"acState");}}
 public bool Online {get{var a=Data.Get(Data.Get(Raw,"connectionStatus"),"isAlive")??Data.Get(Raw,"isAlive");return !(a is bool)|| (bool)a;}}
 public bool On {get{return Data.IsTrue(Data.Get(State,"on"));}}
 public string Mode {get{return Data.Str(Data.Get(State,"mode"));}}
 public string Unit {get{return Data.Str(Data.Get(State,"temperatureUnit"),"C");}}
 public double Target {get{return Data.Num(Data.Get(State,"targetTemperature"));}}
 public Dictionary<string,object> Modes {get{return Data.Dict(Data.Get(Data.Get(Raw,"remoteCapabilities"),"modes"));}}
 public object ModeInfo {get{return Data.Get(Modes,Mode);}}
 public List<string> Options(string key){return Data.List(Data.Get(ModeInfo,key)).Select(x=>Data.Str(x)).Where(x=>x!="").Distinct().ToList();}
 public List<double> Temps(){return Data.List(Data.Get(Data.Get(Data.Get(ModeInfo,"temperatures"),Unit),"values")).Select(Data.Num).Where(x=>!double.IsNaN(x)).Distinct().OrderBy(x=>x).ToList();}
 public double Step(int direction){var list=Temps();return direction>0?list.Where(x=>x>Target).DefaultIfEmpty(double.NaN).First():list.Where(x=>x<Target).DefaultIfEmpty(double.NaN).Last();}
 public double RoomTemp {get{return Data.Num(Data.Get(Data.Get(Raw,"measurements"),"temperature"));}}
 public double Humidity {get{return Data.Num(Data.Get(Data.Get(Raw,"measurements"),"humidity"));}}
 public override string ToString(){return Name;}
}
public class Settings {
 public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ClimateControl");
 static string KeyFile=Path.Combine(Folder,"key.bin"), Config=Path.Combine(Folder,"settings.json");
 public bool Demo {get;set;} public string DeviceId {get;set;}
 public Dictionary<string,Profile> Profiles {get;set;}
 public bool WidgetVisible {get;set;} public int? WidgetX {get;set;} public int? WidgetY {get;set;}
 public Settings(){Demo=true;DeviceId="";Profiles=new Dictionary<string,Profile>();}
 public static Settings Load(){try{return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(Config))??new Settings();}catch{return new Settings();}}
 public void Save(){Directory.CreateDirectory(Folder);File.WriteAllText(Config,new JavaScriptSerializer().Serialize(this));}
 public static string Key(){try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyFile),null,DataProtectionScope.CurrentUser));}catch{return "";}}
 public static void StoreKey(string key){Directory.CreateDirectory(Folder);File.WriteAllBytes(KeyFile,ProtectedData.Protect(Encoding.UTF8.GetBytes(key),null,DataProtectionScope.CurrentUser));}
}
class Api : IDisposable {
 const string Root="https://home.sensibo.com/api/v2";
 const string Fields="id,room,acState,measurements,remoteCapabilities,connectionStatus";
 HttpClient client; JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=8000000};
 public Api(string key){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var handler=new HttpClientHandler{AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate,AllowAutoRedirect=false};
  client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(15)};
  client.DefaultRequestHeaders.Add("X-Api-Key",key);
  client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip");
 }
 async Task<object> Request(string method,string path,object body=null){
  using(var req=new HttpRequestMessage(new HttpMethod(method),Root+path)){
   if(body!=null)req.Content=new StringContent(json.Serialize(body),Encoding.UTF8,"application/json");
   using(var resp=await client.SendAsync(req)){
    int status=(int)resp.StatusCode;
    if(status==401||status==403)throw new InvalidOperationException("Clé API refusée. Vérifie-la dans les paramètres.");
    if(status==429)throw new InvalidOperationException("Limite Sensibo atteinte. Réessaie dans une minute.");
    if(!resp.IsSuccessStatusCode)throw new InvalidOperationException("Sensibo a répondu HTTP "+status+".");
    var text=await resp.Content.ReadAsStringAsync();
    if(String.IsNullOrWhiteSpace(text))return null;
    var obj=json.DeserializeObject(text);
    if(Data.Str(Data.Get(obj,"status"))=="error")throw new InvalidOperationException("Sensibo a refusé la commande.");
    return Data.Get(obj,"result");
   }
  }
 }
 public async Task<List<Device>> Devices(){var result=await Request("GET","/users/me/pods?fields="+Fields);return Data.List(result).Select(x=>new Device(x)).Where(d=>d.Id!=""&&d.State!=null).ToList();}
 public async Task<Device> Read(string id){return new Device(await Request("GET","/pods/"+Uri.EscapeDataString(id)+"?fields="+Fields));}
 public async Task Set(string id,string property,object value){await Request("PATCH","/pods/"+Uri.EscapeDataString(id)+"/acStates/"+Uri.EscapeDataString(property),new Dictionary<string,object>{{"newValue",value}});}
 public void Dispose(){client.Dispose();}
}
class Choice {public string Value; public Choice(string value){Value=value;} public override string ToString(){return Data.Label(Value);}}
static class Demo {
 public static Device Create(){
 string raw="{\"id\":\"demo\",\"room\":{\"name\":\"Bureau (démo)\"},\"connectionStatus\":{\"isAlive\":true},\"measurements\":{\"temperature\":20.4,\"humidity\":46},\"acState\":{\"on\":true,\"mode\":\"heat\",\"targetTemperature\":22,\"temperatureUnit\":\"C\",\"fanLevel\":\"auto\",\"swing\":\"stopped\"}}";
 var d=new Device(new JavaScriptSerializer().DeserializeObject(raw));
 var modes=new Dictionary<string,object>();foreach(var m in new[]{"heat","cool","dry","fan","auto"}){
 var info=new Dictionary<string,object>{{"fanLevels",new[]{"auto","low","medium","high"}},{"swing",new[]{"stopped","rangeful"}}};
 if(m!="fan"&&m!="dry")info["temperatures"]=new Dictionary<string,object>{{"C",new Dictionary<string,object>{{"values",Enumerable.Range(16,15).ToArray()}}}};
 modes[m]=info;}
 d.Raw["remoteCapabilities"]=new Dictionary<string,object>{{"modes",modes}};return d;
 }
}
class MainForm:Form {
 static readonly Color Bg=Theme.Bg, Card=Theme.Card, Ink=Theme.Ink, Muted=Theme.Muted, Accent=Theme.Cyan, Green=Theme.Green;
 Settings cfg=Settings.Load(); string key=Settings.Key(); Device device; List<Device> devices=new List<Device>(); bool busy,updating,stale=true,exit;
 ModernSelector rooms, fans, swings; ModeBar modes; Label roomTemp, humidity, target, status, badge, stateLabel, modeNote; Button power,minus,plus,refresh,settings,widgetButton,timerButton,historyButton; NotifyIcon tray; Timer timer,clock;
 GlassWidget widget; HistoryStore history=new HistoryStore(); HistoryGraph graph;
 Label timerLabel,profileNote,historyNote; ModernSelector profileChoice,rangeChoice,metricChoice;
 Button saveProfile,applyProfile; DateTime? offAt; string offId; bool offDemo;
 readonly string[] profileNames={"Gaming","Bureau","Nuit"};
 static Label TextLabel(string s,int size,Color color, bool bold=false){return new Label{Text=s,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=color,AutoSize=false,BackColor=Color.Transparent,TextAlign=ContentAlignment.MiddleLeft};}
 void Place(Control parent,Control c,int x,int y,int w,int h){c.SetBounds(x,y,w,h);parent.Controls.Add(c);}
 Button Btn(string s){return Theme.Button(s);}
 ModernSelector Combo(){return new ModernSelector();}
 Panel PanelCard(int x,int y,int w,int h){var p=new ArcadePanel();Place(this,p,x,y,w,h);return p;}
 public MainForm(){
 SuspendLayout();Text="Climate Control • Neon Arcade";ClientSize=new Size(780,648);BackColor=Bg;ForeColor=Ink;Font=new Font("Segoe UI",10);StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96F,96F);Icon=Theme.AppIcon();DoubleBuffered=true;
 var appName=TextLabel("CLIMATE CONTROL",22,Ink,true);Place(this,appName,22,10,415,40);
 Place(this,TextLabel("NEON ARCADE",10,Theme.Pink,true),24,50,300,22);
 badge=TextLabel("DÉMO",10,Accent,true);badge.TextAlign=ContentAlignment.MiddleRight;Place(this,badge,490,18,266,25);
 rooms=Combo();Place(this,rooms,22,82,328,32);
 settings=Btn("⚙");Place(this,settings,357,80,57,35);
 widgetButton=Btn("◈ Widget");Place(this,widgetButton,430,80,148,35);
 refresh=Btn("Actualiser");Place(this,refresh,588,80,168,35);
 var p=PanelCard(20,128,396,113);
 Place(p,TextLabel("TEMPÉRATURE AMBIANTE",9,Muted,true),18,12,230,25);
 roomTemp=TextLabel("—",32,Ink,true);Place(p,roomTemp,18,37,220,62);
 Place(p,TextLabel("HUMIDITÉ",9,Muted,true),257,12,120,25);
 humidity=TextLabel("—",25,Accent,true);Place(p,humidity,257,39,125,58);
 var q=PanelCard(20,253,396,160);
 stateLabel=TextLabel("État",10,Muted,true);Place(q,stateLabel,17,13,215,30);
 power=Btn("Marche / Arrêt");Place(q,power,238,11,140,38);
 target=TextLabel("—",37,Ink,true);target.TextAlign=ContentAlignment.MiddleCenter;Place(q,target,82,55,231,69);
 minus=Btn("−");plus=Btn("+");minus.Font=new Font("Segoe UI",19,FontStyle.Bold);plus.Font=minus.Font;Place(q,minus,17,67,61,49);Place(q,plus,317,67,61,49);
 var t=TextLabel("Consigne",10,Muted);t.TextAlign=ContentAlignment.MiddleCenter;Place(q,t,88,124,219,24);
 var controls=PanelCard(20,425,396,169);
 Place(controls,TextLabel("MODE",9,Theme.Pink,true),18,13,160,20);modes=new ModeBar();Place(controls,modes,18,35,360,54);
 Place(controls,TextLabel("VENTILATION",9,Muted,true),18,91,180,20);Place(controls,TextLabel("VOLETS",9,Muted,true),205,91,180,20);
 fans=Combo();swings=Combo();Place(controls,fans,18,113,170,31);Place(controls,swings,205,113,173,31);
 modeNote=TextLabel("",9,Muted);Place(controls,modeNote,18,146,360,19);
 var presets=PanelCard(428,128,330,183);
 Place(presets,TextLabel("PROFILS",12,Ink,true),16,10,290,30);
 profileChoice=Combo();profileChoice.SetValues(profileNames,0);Place(presets,profileChoice,16,43,298,31);
 profileNote=TextLabel("Aucun profil enregistré",10,Muted);Place(presets,profileNote,16,79,298,39);
 saveProfile=Btn("Mémoriser");applyProfile=Btn("Appliquer");Place(presets,saveProfile,16,128,144,36);Place(presets,applyProfile,170,128,144,36);
 var shutdown=PanelCard(428,322,330,98);
 Place(shutdown,TextLabel("MINUTEUR D’EXTINCTION",10,Theme.Pink,true),16,10,298,25);
 timerLabel=TextLabel("Inactif",11,Ink,true);Place(shutdown,timerLabel,16,40,164,43);
 timerButton=Btn("Programmer");Place(shutdown,timerButton,180,42,134,36);
 var hc=PanelCard(428,431,330,163);
 Place(hc,TextLabel("HISTORIQUE LOCAL",10,Ink,true),16,8,298,25);
 metricChoice=Combo();metricChoice.SetValues(new[]{"Température","Humidité"},0);Place(hc,metricChoice,16,35,168,28);
 rangeChoice=Combo();rangeChoice.SetValues(new[]{"24 h","7 jours"},0);Place(hc,rangeChoice,193,35,121,28);
 graph=new HistoryGraph{Font=new Font("Segoe UI",8)};Place(hc,graph,16,68,298,74);
 historyNote=TextLabel("Collecte toutes les 5 minutes",8,Muted);Place(hc,historyNote,16,141,298,15);
 status=TextLabel("Initialisation…",9,Muted);Place(this,status,22,606,734,32);
 profileChoice.SelectedIndexChanged+=(a,b)=>DrawProfile();
 saveProfile.Click+=(a,b)=>SaveProfile();
 applyProfile.Click+=async(a,b)=>await ApplyProfile();
 widgetButton.Click+=(a,b)=>ShowWidget(true);
 timerButton.Click+=(a,b)=>ConfigureTimer();
 rangeChoice.SelectedIndexChanged+=(a,b)=>UpdateHistory(false);
 metricChoice.SelectedIndexChanged+=(a,b)=>UpdateHistory(false);
 settings.Click+=async(s,e)=>await Configure();
 refresh.Click+=async(s,e)=>await Refresh(true);
 power.Click+=async(s,e)=>{if(device!=null)await Change("on",!device.On);};
 minus.Click+=async(s,e)=>{if(device!=null)await Change("targetTemperature",device.Step(-1));};
 plus.Click+=async(s,e)=>{if(device!=null)await Change("targetTemperature",device.Step(1));};
 rooms.SelectedIndexChanged+=async(s,e)=>{if(updating||busy||!(rooms.SelectedItem is Device))return;device=(Device)rooms.SelectedItem; CancelTimerIfChanged(); if(!cfg.Demo) {cfg.DeviceId=device.Id;try{cfg.Save();}catch{status.Text="Impossible de mémoriser le choix.";}} DrawState();if(!cfg.Demo)await Refresh(false);};
 modes.ModeSelected+=async(value)=>{if(!updating)await Change("mode",value);};
 fans.SelectionChangeCommitted+=async(s,e)=>await ChoiceChange(fans,"fanLevel");
 swings.SelectionChangeCommitted+=async(s,e)=>await ChoiceChange(swings,"swing");
 tray=new NotifyIcon{Icon=Theme.AppIcon(),Text="Climate Control",Visible=true};
 var menu=new ContextMenuStrip();menu.Items.Add("Ouvrir",null,(s,e)=>Restore());menu.Items.Add("Afficher le widget",null,(s,e)=>ShowWidget(true));menu.Items.Add("Masquer le widget",null,(s,e)=>HideWidget());menu.Items.Add("Quitter",null,(s,e)=>{exit=true;Close();});tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>Restore();
 Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized)Hide();};
 FormClosing+=(s,e)=>{if(!exit&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}else{timer.Stop();clock.Stop();InvalidateStatus();if(widget!=null&&!widget.IsDisposed)widget.Dispose();tray.Visible=false;tray.Dispose();}};
 timer=new Timer{Interval=30000};timer.Tick+=async(s,e)=>await Refresh(false);clock=new Timer{Interval=1000};clock.Tick+=async(s,e)=>await TickTimer();
 Shown+=async(s,e)=>{if(cfg.Demo||String.IsNullOrWhiteSpace(key))StartDemo();else await Refresh(true);timer.Start();clock.Start();if(cfg.WidgetVisible)ShowWidget(false);};
 DrawState();ResumeLayout(true);
 }
 void Restore(){Show();WindowState=FormWindowState.Normal;Activate();}
 void StartDemo(){offAt=null;cfg.Demo=true;devices=new List<Device>{Demo.Create()};device=devices[0];stale=false;SetRooms();DrawState();status.Text="Simulation locale • aucune commande réelle";}
 void SetRooms(){updating=true;rooms.SetItems(devices.Cast<object>(),device);updating=false;}
 void Fill(ModernSelector c,IEnumerable<string> options,string selected){var items=options.Select(x=>new Choice(x)).ToList();c.SetItems(items.Cast<object>(),items.FirstOrDefault(x=>x.Value==selected));}
 string Measure(double v,string suffix){return double.IsNaN(v)?"—":v.ToString("0.#",CultureInfo.GetCultureInfo("fr-FR"))+suffix;}
 void DrawState(){
 updating=true;badge.Text=cfg.Demo?"DÉMO":stale?"NON SYNCHRO":device!=null&&device.Online?"CONNECTÉ":"HORS LIGNE";badge.ForeColor=cfg.Demo?Accent:!stale&&device!=null&&device.Online?Green:Muted;
 bool valid=device!=null&&!stale&&device.Online&&!busy;bool run=valid&&device.On;
 roomTemp.Text=device==null?"—":Measure(device.RoomTemp," °C");humidity.Text=device==null?"—":Measure(device.Humidity," %");
 stateLabel.Text=device==null?"Aucun appareil":device.On?"● EN MARCHE":"● À L’ARRÊT";stateLabel.ForeColor=device!=null&&device.On?Green:Muted;
 target.Text=device==null||device.Temps().Count==0?"—":Measure(device.Target,"°"+device.Unit);
 power.Text=device!=null&&device.On?"Éteindre":"Allumer";power.BackColor=device!=null&&device.On?Color.FromArgb(103,27,105):Color.FromArgb(25,63,92);
 power.Enabled=valid;minus.Enabled=run&&!double.IsNaN(device.Step(-1));plus.Enabled=run&&!double.IsNaN(device.Step(1));
 if(device!=null){modes.SetModes(device.Modes.Keys,device.Mode,run);Fill(fans,device.Options("fanLevels"),Data.Str(Data.Get(device.State,"fanLevel")));Fill(swings,device.Options("swing"),Data.Str(Data.Get(device.State,"swing")));}
 else{modes.SetModes(new string[0],"",false);fans.SetValues(new object[0],-1);swings.SetValues(new object[0],-1);}
 fans.Enabled=run&&fans.Count>0;swings.Enabled=run&&swings.Count>0;
 modeNote.Text=device!=null&&device.Modes.Count==0?"Capacités non disponibles : commande marche/arrêt seule.":"";
 rooms.Enabled=!busy&&rooms.Count>0;refresh.Enabled=!busy;settings.Enabled=!busy;updating=false;
 DrawProfile();UpdateHistory(false);UpdateTimerLabel();
 if(cfg.Demo||stale||device==null||!device.Online)InvalidateStatus();
 if(widget!=null&&!widget.IsDisposed)widget.UpdateState(device,cfg.Demo,valid,minus.Enabled,plus.Enabled);
 
 }
 async Task ChoiceChange(ModernSelector c,string property){if(!updating&&c.SelectedItem is Choice)await Change(property,((Choice)c.SelectedItem).Value);}
 static string Friendly(Exception e){if(e is InvalidOperationException)return e.Message;if(e is TaskCanceledException)return "Délai dépassé : vérifie la connexion Internet.";return "Connexion ou réponse Sensibo indisponible.";}
 async Task Refresh(bool all){
 if(busy||cfg.Demo)return;
 if(String.IsNullOrWhiteSpace(key)){StartDemo();return;}
 busy=true;DrawState();status.Text="Synchronisation…";
 try{using(var api=new Api(key)){
 if(all||device==null){
 devices=await api.Devices();device=devices.FirstOrDefault(d=>d.Id==cfg.DeviceId);
 if(device==null&&devices.Count==1){device=devices[0];cfg.DeviceId=device.Id;cfg.Save();}
 SetRooms();
 }else{
 var fresh=await api.Read(device.Id);if(fresh.Id==""||fresh.State==null)throw new InvalidOperationException("Appareil introuvable. Actualise la liste.");
 int index=devices.FindIndex(d=>d.Id==fresh.Id);if(index>=0)devices[index]=fresh;device=fresh;SetRooms();
 }
 stale=false;CancelTimerIfChanged();UpdateHistory(true);ExportStatus();status.Text=device==null?(devices.Count==0?"Aucun climatiseur trouvé.":"Choisis le climatiseur à piloter."):(!device.Online?"Sensibo hors ligne.":"Synchronisé à "+DateTime.Now.ToString("HH:mm:ss"));
 }}catch(Exception ex){stale=true;status.Text=Friendly(ex);}
 finally{busy=false;DrawState();}
 }
 async Task Change(string property,object value){
 if(busy||device==null||stale||!device.Online)return;
 if(property!="on"&&!device.On)return;
 if(value is double&&(double.IsNaN((double)value)||!device.Temps().Contains((double)value)))return;
 if(cfg.Demo){Data.Dict(device.State)[property]=value;DrawState();status.Text="Simulation locale • aucune commande réelle";return;}
 busy=true;DrawState();status.Text="Envoi de la commande…";
 bool sent=false;
 try{using(var api=new Api(key)){
 await api.Set(device.Id,property,value);sent=true;
 var fresh=await api.Read(device.Id);if(fresh.Id==""||fresh.State==null)throw new InvalidOperationException("État indisponible.");
 int i=devices.FindIndex(d=>d.Id==fresh.Id);if(i>=0)devices[i]=fresh;device=fresh;SetRooms();stale=false;UpdateHistory(true);ExportStatus();
 status.Text="État actualisé à "+DateTime.Now.ToString("HH:mm:ss");
 }}catch(Exception ex){stale=true;status.Text=sent?"Commande acceptée, état non vérifié.":Friendly(ex);}
 finally{busy=false;DrawState();}
 }
 public void ShowMain(){Restore();}
 public async void WidgetPower(){if(device!=null)await Change("on",!device.On);}
 public async void WidgetStep(int direction){if(device!=null)await Change("targetTemperature",device.Step(direction));}
 public async void WidgetMode(string mode){
  if(device==null||busy||stale||!device.Online||!device.On||!device.Modes.ContainsKey(mode))return;
  if(mode=="heat"||mode=="cool")await Change("mode",mode);
 }
 public async void WidgetFan(string level){
  if(device==null||busy||stale||!device.Online||!device.On||!device.Options("fanLevels").Contains(level))return;
  await Change("fanLevel",level);
 }
 void ShowWidget(bool focus){
  try{if(widget==null||widget.IsDisposed){
   widget=new GlassWidget(this);
   if(cfg.WidgetX.HasValue&&cfg.WidgetY.HasValue){
    var r=new Rectangle(cfg.WidgetX.Value,cfg.WidgetY.Value,widget.Width,widget.Height);
    if(Screen.AllScreens.Any(x=>x.WorkingArea.Contains(r)))widget.Location=r.Location;
   }
  }
  if(!widget.Visible)widget.Show();
  widget.WindowState=FormWindowState.Normal;widget.TopMost=false;widget.EnsureOnScreen();
  // Never send the tool window to the bottom of the desktop z-order:
  // normal ordering allows Chrome to cover it, but a direct request reveals it.
  if(focus){widget.BringToFront();widget.Activate();}
  cfg.WidgetVisible=true;SaveWidgetPosition();DrawState();
  }catch(Exception ex){if(widget!=null&&!widget.IsDisposed)widget.Dispose();widget=null;status.Text="Widget indisponible : "+ex.GetType().Name;cfg.WidgetVisible=false;try{cfg.Save();}catch{}if(focus)MessageBox.Show(status.Text,"Climate Control",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
 }
 public void HideWidget(){if(widget==null||widget.IsDisposed)return;cfg.WidgetVisible=false;SaveWidgetPosition();widget.Hide();}
 public void SaveWidgetPosition(){if(widget==null||widget.IsDisposed)return;cfg.WidgetX=widget.Left;cfg.WidgetY=widget.Top;try{cfg.Save();}catch{}}

 void UpdateHistory(bool record){
  if(graph==null)return;
  if(record&&!cfg.Demo&&!stale&&device!=null){try{history.Record(device);}catch{}}
  graph.Humidity=metricChoice.SelectedIndex==1;
  graph.Rows=cfg.Demo||device==null?new List<Snapshot>():history.For(device.Id,rangeChoice.SelectedIndex==1?168:24);
  historyNote.Text=cfg.Demo?"Données réelles uniquement":graph.Rows.Count+" mesure(s) · collecte 5 min";
  graph.Invalidate();
 }
 void InvalidateStatus(){try{var f=Path.Combine(Settings.Folder,"StreamDeck","status.json");if(File.Exists(f))File.Delete(f);}catch{}}
 void ExportStatus(){
  if(cfg.Demo||stale||device==null||!device.Online)return;
  try{
   var dir=Path.Combine(Settings.Folder,"StreamDeck");Directory.CreateDirectory(dir);
   File.WriteAllText(Path.Combine(dir,"temperature.txt"),Measure(device.RoomTemp," °C"),Encoding.UTF8);
   File.WriteAllText(Path.Combine(dir,"humidity.txt"),Measure(device.Humidity," %"),Encoding.UTF8);
   File.WriteAllText(Path.Combine(dir,"state.txt"),device.On?Data.Label(device.Mode):"Éteint",Encoding.UTF8);
   File.WriteAllText(Path.Combine(dir,"updated.txt"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),Encoding.UTF8);
   var snap=new Dictionary<string,object>{{"on",device.On},{"temperature",double.IsNaN(device.RoomTemp)?null:(object)device.RoomTemp},{"humidity",double.IsNaN(device.Humidity)?null:(object)device.Humidity},{"target",double.IsNaN(device.Target)?null:(object)device.Target},{"unit",device.Unit},{"mode",device.Mode},{"fanLevel",Data.Str(Data.Get(device.State,"fanLevel"))},{"utc",DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)}};
   File.WriteAllText(Path.Combine(dir,"status.json"),new JavaScriptSerializer().Serialize(snap),Encoding.UTF8);
  }catch{}
 }
 string SelectedProfile(){return profileChoice.SelectedItem as string??"Gaming";}
 Profile GetProfile(){Profile p;return cfg.Profiles!=null&&cfg.Profiles.TryGetValue(SelectedProfile(),out p)?p:null;}
 void DrawProfile(){
  if(profileChoice==null)return;var p=GetProfile();
  profileNote.Text=p==null?"Mémorise tes réglages actuels.":p.Description();
  bool ready=!busy&&!stale&&device!=null&&device.Online;
  saveProfile.Enabled=ready&&device.On&&!cfg.Demo;applyProfile.Enabled=ready&&p!=null&&!cfg.Demo;
 }
 void SaveProfile(){
  if(busy||device==null||!device.On||stale||cfg.Demo)return;
  if(GetProfile()!=null&&MessageBox.Show("Remplacer le profil "+SelectedProfile()+" ?","Climate Control",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
  if(cfg.Profiles==null)cfg.Profiles=new Dictionary<string,Profile>();
  cfg.Profiles[SelectedProfile()]=Profile.Capture(device);
  try{cfg.Save();status.Text="Profil "+SelectedProfile()+" enregistré.";}catch{status.Text="Enregistrement du profil impossible.";}DrawProfile();
 }
 async Task ApplyProfile(){
  var p=GetProfile();if(p==null||busy||stale||cfg.Demo||device==null||!device.Online)return;
  if(!device.Modes.ContainsKey(p.Mode)){status.Text="Profil incompatible avec ce climatiseur.";return;}
  if(MessageBox.Show("Appliquer "+SelectedProfile()+" ?\n"+p.Description()+"\nLe climatiseur sera allumé si nécessaire.","Climate Control",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
  busy=true;DrawState();status.Text="Application du profil…";string id=device.Id;
  bool partial=false;
  try{using(var api=new Api(key)){
   var fresh=await api.Read(id);
   if(fresh.Id==""||fresh.State==null||!fresh.Online||!fresh.Modes.ContainsKey(p.Mode))throw new InvalidOperationException("Profil incompatible ou appareil indisponible.");
   var info=Data.Get(fresh.Modes,p.Mode);
   var temps=Data.List(Data.Get(Data.Get(Data.Get(info,"temperatures"),p.Unit),"values")).Select(Data.Num).ToList();
   if(p.Target.HasValue&&(p.Unit!=fresh.Unit||!temps.Contains(p.Target.Value)))throw new InvalidOperationException("Consigne du profil incompatible.");
   if(!String.IsNullOrEmpty(p.Fan)&&!Data.List(Data.Get(info,"fanLevels")).Select(x=>Data.Str(x)).Contains(p.Fan))throw new InvalidOperationException("Ventilation du profil incompatible.");
   if(!String.IsNullOrEmpty(p.Swing)&&!Data.List(Data.Get(info,"swing")).Select(x=>Data.Str(x)).Contains(p.Swing))throw new InvalidOperationException("Volets du profil incompatibles.");
   if(!fresh.On){await api.Set(id,"on",true);partial=true;}
   if(fresh.Mode!=p.Mode){await api.Set(id,"mode",p.Mode);partial=true;}
   if(p.Target.HasValue){await api.Set(id,"targetTemperature",p.Target.Value);partial=true;}
   if(!String.IsNullOrEmpty(p.Fan)){await api.Set(id,"fanLevel",p.Fan);partial=true;}
   if(!String.IsNullOrEmpty(p.Swing)){await api.Set(id,"swing",p.Swing);partial=true;}
   fresh=await api.Read(id);if(fresh.Id==""||fresh.State==null)throw new InvalidOperationException("État non vérifié.");
   int i=devices.FindIndex(d=>d.Id==id);if(i>=0)devices[i]=fresh;device=fresh;SetRooms();stale=false;UpdateHistory(true);ExportStatus();status.Text="Profil appliqué · état actualisé.";
  }}catch(Exception ex){stale=true;status.Text=partial?"Profil partiellement envoyé : actualise pour vérifier.":Friendly(ex);}
  finally{busy=false;DrawState();}
 }
 void CancelTimerIfChanged(){if(offAt.HasValue&&(device==null||offId!=device.Id||offDemo!=cfg.Demo)){offAt=null;UpdateTimerLabel();}}
 void UpdateTimerLabel(){
  if(timerLabel==null)return;var remaining=offAt.HasValue?offAt.Value-DateTime.UtcNow:TimeSpan.Zero;
  timerLabel.Text=!offAt.HasValue?"Inactif":remaining.TotalSeconds<=0?"En attente…":((int)Math.Min(99,remaining.TotalHours)).ToString("00")+":"+remaining.Minutes.ToString("00")+":"+remaining.Seconds.ToString("00");
  timerButton.Text=offAt.HasValue?"Annuler":"Programmer";
  timerButton.Enabled=offAt.HasValue||(!busy&&!stale&&device!=null&&device.Online&&device.On&&!cfg.Demo);
 }
 void ConfigureTimer(){
  if(offAt.HasValue){offAt=null;UpdateTimerLabel();status.Text="Minuteur annulé.";return;}
  if(busy||stale||device==null||!device.On||cfg.Demo)return;
  using(var f=new Form{Text="Extinction programmée",ClientSize=new Size(360,169),BackColor=Bg,ForeColor=Ink,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96F,96F)}){
   Place(f,TextLabel("Éteindre dans combien de minutes ?",12,Ink,true),14,8,332,36);
   var n=new NumericUpDown{Minimum=1,Maximum=720,Value=30,BackColor=Card,ForeColor=Ink,Font=new Font("Segoe UI",12)};Place(f,n,15,51,330,30);
   Place(f,TextLabel("Garde Climate Control ouvert (même en arrière-plan).",9,Muted),15,87,330,29);
   var b=Btn("Démarrer");Place(f,b,15,120,330,35);b.Click+=(s,e)=>f.DialogResult=DialogResult.OK;f.AcceptButton=b;
   if(f.ShowDialog(this)!=DialogResult.OK)return;
   offAt=DateTime.UtcNow.AddMinutes((double)n.Value);offId=device.Id;offDemo=cfg.Demo;UpdateTimerLabel();status.Text="Extinction locale programmée.";
  }
 }
 async Task TickTimer(){
  UpdateTimerLabel();if(!offAt.HasValue||DateTime.UtcNow<offAt.Value||busy)return;
  var due=offAt.Value;offAt=null;UpdateTimerLabel();
  if(DateTime.UtcNow-due>TimeSpan.FromMinutes(2)||device==null||device.Id!=offId||cfg.Demo!=offDemo||stale||!device.Online){status.Text="Minuteur expiré sans commande (indisponibilité).";return;}
  if(!device.On){status.Text="Minuteur terminé : climatiseur déjà éteint.";return;}
  await Change("on",false);
 }
 async Task Configure(){
 using(var dialog=new Form{Text="Connexion Sensibo",ClientSize=new Size(398,220),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Bg,ForeColor=Ink,Font=Font,AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96F,96F)}){
 Place(dialog,TextLabel("Clé API Sensibo",15,Ink,true),18,12,360,36);
 var link=new LinkLabel{Text="Générer une clé sur le site officiel",LinkColor=Accent,ActiveLinkColor=Ink,AutoSize=false};Place(dialog,link,18,53,360,25);link.LinkClicked+=(s,e)=>System.Diagnostics.Process.Start("https://home.sensibo.com/me/api");
 var input=new TextBox{UseSystemPasswordChar=true,Font=new Font("Segoe UI",12),BackColor=Card,ForeColor=Ink,Text=key};Place(dialog,input,18,87,362,30);
 Place(dialog,TextLabel("Stockage chiffré par Windows, pour ton compte uniquement.",9,Muted),18,123,362,29);
 var connect=Btn("Connecter");var demo=Btn("Mode démo");Place(dialog,connect,18,166,174,38);Place(dialog,demo,206,166,174,38);
 connect.Click+=(s,e)=>{dialog.DialogResult=DialogResult.OK;};demo.Click+=(s,e)=>{dialog.DialogResult=DialogResult.No;};dialog.AcceptButton=connect;
 var r=dialog.ShowDialog(this);
 if(r==DialogResult.No){cfg.Demo=true;try{cfg.Save();}catch{}StartDemo();return;}
 if(r!=DialogResult.OK)return;
 var candidate=input.Text.Trim();if(candidate.Length==0){MessageBox.Show("Renseigne une clé API.",Text);return;}
 busy=true;DrawState();status.Text="Vérification de la clé…";
 try{using(var api=new Api(candidate)){
 var found=await api.Devices();if(found.Count==0)throw new InvalidOperationException("Aucun climatiseur associé à ce compte.");
 Settings.StoreKey(candidate);key=candidate;cfg.Demo=false;devices=found;device=found.FirstOrDefault(d=>d.Id==cfg.DeviceId);
 if(device==null&&found.Count==1)device=found[0];cfg.DeviceId=device==null?"":device.Id;cfg.Save();stale=false;SetRooms();CancelTimerIfChanged();UpdateHistory(true);ExportStatus();status.Text=device==null?"Choisis ton climatiseur.":"Connexion réussie.";
 }}catch(Exception ex){status.Text=Friendly(ex);MessageBox.Show(status.Text,"Connexion Sensibo",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
 finally{busy=false;DrawState();}
 }
 }
}
static class Program {
 [STAThread] static void Main(string[] args){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  if(args.Length>0){bool silent=args.Contains("--silent");try{Command(args).GetAwaiter().GetResult();Environment.ExitCode=0;}catch(Exception ex){Environment.ExitCode=1;if(!silent)MessageBox.Show(ex is InvalidOperationException?ex.Message:"Commande impossible. Vérifie Climate Control et Internet.","Climate Control",MessageBoxButtons.OK,MessageBoxIcon.Warning);}return;}
  Application.Run(new MainForm());
 }
 static async Task Command(string[] args){
  var cfg=Settings.Load();var key=Settings.Key();
  if(cfg.Demo||key==""||cfg.DeviceId=="")throw new InvalidOperationException("Connecte d'abord ton Sensibo et sélectionne un appareil dans Climate Control.");
  using(var api=new Api(key)){
   var d=await api.Read(cfg.DeviceId);if(d.Id==""||d.State==null||!d.Online)throw new InvalidOperationException("Sensibo hors ligne ou indisponible.");
   var cmd=args[0].ToLowerInvariant();string prop;object value;
   if(cmd=="--toggle"||cmd=="--on"||cmd=="--off"){prop="on";value=cmd=="--toggle"?!d.On:cmd=="--on";}
   else{
    if(!d.On)throw new InvalidOperationException("Allume d'abord le climatiseur.");
    if(cmd=="--up"||cmd=="--down"){prop="targetTemperature";var n=d.Step(cmd=="--up"?1:-1);if(double.IsNaN(n))return;value=n;}
    else if(cmd=="--heatcool"){
     if(!d.Modes.ContainsKey("heat")||!d.Modes.ContainsKey("cool"))throw new InvalidOperationException("Le climatiseur ne propose pas les deux modes chaud et froid.");
     prop="mode";value=d.Mode=="heat"?"cool":"heat";
    }
    else if(cmd=="--fan-low"||cmd=="--fan-medium"||cmd=="--fan-high"||cmd=="--fan-auto"||cmd=="--fan-cycle"){
     var supported=d.Options("fanLevels");if(supported.Count==0)throw new InvalidOperationException("Ventilation non réglable dans ce mode.");
     prop="fanLevel";
     if(cmd=="--fan-cycle"){
      var preferred=new[]{"auto","quiet","low","medium_low","medium","medium_high","high","turbo"};
      var ordered=preferred.Where(x=>supported.Contains(x)).Concat(supported.Where(x=>!preferred.Contains(x))).ToList();
      var idx=ordered.IndexOf(Data.Str(Data.Get(d.State,"fanLevel")));value=ordered[(idx+1)%ordered.Count];
     }else {
      value=cmd.Substring(6);
      if(!supported.Contains((string)value))throw new InvalidOperationException("Cette vitesse de ventilation n’est pas disponible dans ce mode.");
     }
    }
    else if(cmd=="--heat"||cmd=="--cool"||cmd=="--fan"||cmd=="--dry"||cmd=="--auto"){prop="mode";value=cmd.Substring(2);if(!d.Modes.ContainsKey((string)value))throw new InvalidOperationException("Mode non pris en charge par ce climatiseur.");}
    else throw new InvalidOperationException("Commande inconnue.");
   }
   await api.Set(d.Id,prop,value);
  }
 }
}
}
