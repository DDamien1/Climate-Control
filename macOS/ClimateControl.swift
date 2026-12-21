import SwiftUI
import AppKit
import Security
import Charts
import WidgetKit
import ServiceManagement

@MainActor final class Store: ObservableObject {
    @Published var devices: [Device] = []
    @Published var device: Device?
    @Published var selected = ""
    @Published var busy = false
    @Published var stale = true
    @Published var demo = true
    @Published var status = "Connecte ton Sensibo dans les paramètres."
    @Published var profiles: [String: Profile] = [:]
    @Published var readings: [Reading] = []
    @Published var remaining = ""
    @Published var widgetVisible = false
    @Published var nativeWidgetStatus = "Active le service pour associer le widget."
    @Published var loginEnabled = false
    private var bridge: BridgeServer?
    private var bridgeCode: String?
    private var key = ""
    private var refreshTimer: Timer?
    private var clock: Timer?
    private var deadline: Date?
    private var timerID: String?
    private var panel: NSPanel?
    private var started = false
    private let defaults = UserDefaults.standard
    var ready: Bool { !busy && !stale && device?.online == true }
    var running: Bool { ready && device?.on == true }
    var hasKey: Bool { !key.isEmpty }

    func start() async {
        guard !started else { return }; started = true
        key = Keychain.read()
        if let data = defaults.data(forKey: "profiles"), let p = try? JSONDecoder().decode([String: Profile].self, from: data) { profiles = p }
        if let data = defaults.data(forKey: "readings"), let p = try? JSONDecoder().decode([Reading].self, from: data) { readings = p }
        selected = defaults.string(forKey: "selected") ?? ""
        if key.isEmpty { enterDemo() } else { demo = defaults.bool(forKey: "demo"); if demo { enterDemo() } else { await refresh(all: true) } }
        loginEnabled = SMAppService.mainApp.status == .enabled
        if let code = BridgeTokenStore.read() { startBridge(code) }
        if defaults.bool(forKey: "widgetVisible") && !defaults.bool(forKey:"launchBackground") { showWidget() }
        refreshTimer = Timer.scheduledTimer(withTimeInterval: 30, repeats: true) { [weak self] _ in Task { @MainActor in await self?.refresh() } }
        clock = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in Task { @MainActor in await self?.tick() } }
    }
    func enterDemo() {
        cancelTimer(); demo = true; defaults.set(true, forKey:"demo")
        let json = """
        {"id":"demo","room":{"name":"Bureau · Démo"},"acState":{"on":true,"mode":"heat","targetTemperature":22,"temperatureUnit":"C","fanLevel":"auto","swing":"stopped"},"measurements":{"temperature":20.4,"humidity":46},"connectionStatus":{"isAlive":true},"remoteCapabilities":{"modes":{"heat":{"temperatures":{"C":{"values":[16,17,18,19,20,21,22,23,24,25,26,27,28,29,30]}},"fanLevels":["auto","low","medium","high"],"swing":["stopped","rangeful"]},"cool":{"temperatures":{"C":{"values":[16,17,18,19,20,21,22,23,24,25,26,27,28,29,30]}},"fanLevels":["auto","low","medium","high"],"swing":["stopped","rangeful"]},"auto":{"fanLevels":["auto"]},"dry":{"fanLevels":["low"]},"fan":{"fanLevels":["low","medium","high"]}}}}
        """
        device = try? JSONDecoder().decode(Device.self, from: Data(json.utf8)); devices = device.map{[$0]} ?? []; stale = false
        status = "Simulation locale · aucune commande réelle."
        WidgetCenter.shared.reloadTimelines(ofKind: BridgeWire.kind)
    }
    func connect(_ candidate: String) async {
        let value = candidate.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !busy, !value.isEmpty else { return }
        busy = true; status = "Vérification de la clé…"; defer { busy = false }
        do {
            let found = try await API(key:value).devices()
            guard !found.isEmpty else { throw ClimateError.message("Aucun climatiseur associé à ce compte.") }
            try Keychain.save(value); key = value; cancelTimer(); demo = false; defaults.set(false, forKey:"demo")
            devices = found; device = found.first(where: {$0.id == selected}) ?? (found.count == 1 ? found.first : nil)
            selected = device?.id ?? ""; defaults.set(selected,forKey:"selected"); stale = false; status = device == nil ? "Choisis ton appareil." : "Connexion réussie."; record()
        } catch { status = error.localizedDescription }
    }
    func choose(_ id: String) async {
        guard !busy,!demo else{return}; cancelTimer(); selected=id; defaults.set(id,forKey:"selected"); device=devices.first(where: {$0.id == id}); await refresh(); WidgetCenter.shared.reloadTimelines(ofKind: BridgeWire.kind)
    }
    func refresh(all: Bool = false) async {
        guard !busy, !demo, hasKey else { return }
        busy=true; defer { busy=false }
        do {
            let api=API(key:key)
            if all || device == nil {
                devices=try await api.devices(); device=devices.first(where:{$0.id==selected}) ?? (devices.count==1 ? devices.first : nil)
                selected=device?.id ?? ""; defaults.set(selected,forKey:"selected")
            } else if let id=device?.id {
                let fresh=try await api.read(id); device=fresh
                if let i=devices.firstIndex(where:{$0.id==id}) { devices[i]=fresh }
            }
            stale=false; status=device == nil ? "Choisis ton appareil." : device?.online == false ? "Sensibo hors ligne." : "Synchronisé à "+Date().formatted(date:.omitted,time:.standard)
            record()
        } catch { stale=true; status=error.localizedDescription }
    }
    func valid(_ d: Device, _ prop: String, _ value: Any) -> Bool {
        if prop=="on" { return value is Bool }
        guard d.on else { return false }
        switch prop {
        case "mode": return d.modes[value as? String ?? ""] != nil
        case "targetTemperature": return d.temperatures.contains(value as? Double ?? -999)
        case "fanLevel": return d.current?.fanLevels?.contains(value as? String ?? "") == true
        case "swing": return d.current?.swing?.contains(value as? String ?? "") == true
        default:return false
        }
    }
    func change(_ prop: String,_ value: Any) async {
        guard ready, var d=device, valid(d, prop, value) else { return }
        if demo {
            switch prop { case "on":d.acState?.on=value as? Bool;case "mode":d.acState?.mode=value as? String;case "targetTemperature":d.acState?.targetTemperature=value as? Double;case "fanLevel":d.acState?.fanLevel=value as? String;case "swing":d.acState?.swing=value as? String;default:break }
            device=d;return
        }
        busy=true;status="Envoi…";defer{busy=false}
        do { let api=API(key:key);try await api.set(d.id,prop,value);device=try await api.read(d.id);stale=false;record();status="État actualisé.";WidgetCenter.shared.reloadTimelines(ofKind: BridgeWire.kind) }
        catch {stale=true;status=error.localizedDescription}
    }
    func step(_ n:Int) async { if let t=device?.step(n) { await change("targetTemperature",t) } }
    func saveProfile(_ name:String) {
        guard running,!demo,let d=device else{return}
        profiles[name]=Profile(mode:d.mode,temperature:d.temperatures.contains(d.acState?.targetTemperature ?? -999) ? d.acState?.targetTemperature : nil,unit:d.unit,fan:d.acState?.fanLevel,swing:d.acState?.swing)
        defaults.set(try? JSONEncoder().encode(profiles),forKey:"profiles");status="Profil \(name) enregistré."
    }
    func applyProfile(_ name:String) async {
        guard ready,!demo,let d=device,let p=profiles[name], let cap=d.modes[p.mode] else{return}
        if let t=p.temperature, p.unit != d.unit || cap.temperatures?[p.unit]?.values?.contains(t) != true {status="Profil incompatible.";return}
        if let f=p.fan,cap.fanLevels?.contains(f) != true {status="Ventilation du profil incompatible.";return}
        if let s=p.swing,cap.swing?.contains(s) != true {status="Volets du profil incompatibles.";return}
        busy=true;defer{busy=false}
        do {
            let api=API(key:key)
            if !d.on {try await api.set(d.id,"on",true)}
            if d.mode != p.mode {try await api.set(d.id,"mode",p.mode)}
            if let t=p.temperature {try await api.set(d.id,"targetTemperature",t)}
            if let f=p.fan {try await api.set(d.id,"fanLevel",f)}
            if let s=p.swing {try await api.set(d.id,"swing",s)}
            device=try await api.read(d.id);stale=false;record();status="Profil appliqué.";WidgetCenter.shared.reloadTimelines(ofKind: BridgeWire.kind)
        } catch {stale=true;status="Profil éventuellement partiel : actualise pour vérifier."}
    }
    func record(){
        guard !demo,!stale,let d=device,d.online,let t=d.measurements?.temperature,let h=d.measurements?.humidity else{return}
        let now=Date();if let last=readings.last(where:{$0.device==d.id}),now.timeIntervalSince(last.date)<300{return}
        readings.removeAll{now.timeIntervalSince($0.date)>604800};readings.append(Reading(device:d.id,date:now,temperature:t,humidity:h))
        defaults.set(try? JSONEncoder().encode(readings),forKey:"readings")
    }
    func setTimer(_ minutes:Int){guard running,!demo,let id=device?.id else{return};deadline=Date().addingTimeInterval(Double(minutes)*60);timerID=id;remaining="\(minutes) min"}
    func cancelTimer(){deadline=nil;timerID=nil;remaining=""}
    func tick() async {
        guard let end=deadline else{return};let seconds=Int(end.timeIntervalSinceNow.rounded(.up))
        if seconds>0 {remaining=String(format:"%02d:%02d:%02d",seconds/3600,(seconds%3600)/60,seconds%60);return}
        if busy{return};let same=timerID==device?.id;cancelTimer()
        guard same,ready,!demo,Date().timeIntervalSince(end)<120 else{status="Minuteur expiré sans commande.";return}
        if device?.on==true{await change("on",false)}
    }
    private func startBridge(_ code: String) {
        bridge?.stop()
        bridge = nil
        bridgeCode = code
        do {
            bridge = try BridgeServer(code:code,onStatus:{ [weak self] message in
                Task { @MainActor in self?.nativeWidgetStatus = message }
            },handler:{ [weak self] request in
                guard let self = self else { return BridgeReply(nonce:request.nonce,device:nil,message:"Service fermé.") }
                return await self.bridgeHandle(request)
            })
            nativeWidgetStatus = "Démarrage du service local…"
        } catch { nativeWidgetStatus = error.localizedDescription }
    }
    func enableNativeWidget() {
        guard ready, !demo, device != nil, hasKey else {
            nativeWidgetStatus = "Connecte un appareil réel avant d’activer le widget."; return
        }
        do {
            let code = try bridgeCode ?? BridgeTokenStore.read() ?? BridgeTokenStore.create()
            if bridge == nil { startBridge(code) }
            guard bridge != nil else { return }
            NSPasteboard.general.clearContents()
            NSPasteboard.general.setString(code,forType:.string)
            do {
                try BridgePairingFile.write(code)
                nativeWidgetStatus = "Widget associé · service local actif."
            } catch {
                nativeWidgetStatus = "Code copié. Ajoute le nouveau widget, puis réessaie. " + error.localizedDescription
            }
            WidgetCenter.shared.reloadTimelines(ofKind: BridgeWire.kind)
        } catch { nativeWidgetStatus = error.localizedDescription }
    }
    func disableNativeWidget() {
        bridge?.stop(); bridge=nil; bridgeCode=nil
        do {
            try BridgeTokenStore.remove()
            nativeWidgetStatus = "Service arrêté et code révoqué."
            WidgetCenter.shared.reloadTimelines(ofKind: BridgeWire.kind)
        } catch { nativeWidgetStatus = error.localizedDescription }
    }
    func toggleLogin() {
        do {
            if SMAppService.mainApp.status == .enabled {
                try SMAppService.mainApp.unregister()
                defaults.set(false,forKey:"launchBackground")
            } else {
                try SMAppService.mainApp.register()
                defaults.set(true,forKey:"launchBackground")
            }
            loginEnabled = SMAppService.mainApp.status == .enabled
            if !loginEnabled && SMAppService.mainApp.status == .requiresApproval {
                nativeWidgetStatus = "Autorise Climate Control dans Réglages système > Ouverture et extensions."
            }
        } catch { nativeWidgetStatus = error.localizedDescription }
    }
    private func bridgeHandle(_ request: BridgeRequest) async -> BridgeReply {
        func reply(_ d: Device?, _ error: String? = nil) -> BridgeReply {
            BridgeReply(nonce:request.nonce,device:d,message:error)
        }
        guard !demo, hasKey, let current = device, current.id == selected else {
            return reply(nil,"Connecte un appareil réel dans Climate Control.")
        }
        if request.action == "read" {
            return stale ? reply(nil,"Sensibo non synchronisé.") : reply(current,current.online ? nil : "Sensibo hors ligne.")
        }
        guard !busy, request.deviceID == current.id else { return reply(nil,"Appareil changé ou synchronisation en cours.") }
        busy=true; defer { busy=false }
        do {
            let api=API(key:key)
            let d=try await api.read(current.id)
            guard d.id == current.id, d.online, let state=d.acState, state.on != nil else {
                return reply(nil,"Sensibo indisponible.")
            }
            let prop: String
            let value: Any
            switch request.action {
            case "on","off":
                let on=request.action=="on"
                if d.on==on { device=d; stale=false; return reply(d) }
                prop="on";value=on
            case "plus","minus":
                guard d.on, let t=d.step(request.action=="plus" ? 1 : -1) else { return reply(d,"Consigne indisponible.") }
                prop="targetTemperature";value=t
            case "heat","cool":
                guard d.on,d.modes[request.action] != nil else { return reply(d,"Mode indisponible.") }
                prop="mode";value=request.action
            case "low","high":
                guard d.on,d.current?.fanLevels?.contains(request.action)==true else { return reply(d,"Vitesse indisponible.") }
                prop="fanLevel";value=request.action
            default: return reply(d,"Commande inconnue.")
            }
            guard valid(d,prop,value) else { return reply(d,"Commande incompatible.") }
            try await api.set(d.id,prop,value)
            let fresh=try await api.read(d.id)
            device=fresh;stale=false;record();status="Commande widget exécutée."
            return reply(fresh)
        } catch {
            stale=true;status=error.localizedDescription
            return reply(nil,"Commande non confirmée. Actualise Climate Control.")
        }
    }
    func showWidget(){
        if panel == nil {
            let p=NSPanel(contentRect:NSRect(x:0,y:0,width:316,height:265),styleMask:[.titled,.fullSizeContentView,.nonactivatingPanel],backing:.buffered,defer:false)
            p.titleVisibility = .hidden; p.titlebarAppearsTransparent=true; p.isMovableByWindowBackground=true; p.isReleasedWhenClosed=false; p.hidesOnDeactivate=false
            p.level = .normal; p.backgroundColor = .clear;p.isOpaque=false;p.hasShadow=true
            p.standardWindowButton(.closeButton)?.isHidden=true;p.standardWindowButton(.miniaturizeButton)?.isHidden=true;p.standardWindowButton(.zoomButton)?.isHidden=true
            p.contentView=NSHostingView(rootView:WidgetView(store:self,showClose:true));p.setFrameAutosaveName("ClimateDesktopWidget");panel=p
            if !p.setFrameUsingName("ClimateDesktopWidget"),let screen=NSScreen.main {p.setFrameOrigin(NSPoint(x:screen.visibleFrame.maxX-334,y:screen.visibleFrame.minY+18))}
        }
        panel?.orderFrontRegardless();widgetVisible=true;defaults.set(true,forKey:"widgetVisible")
    }
    func hideWidget(){panel?.orderOut(nil);widgetVisible=false;defaults.set(false,forKey:"widgetVisible")}
}

let neonPink=Color(red:1,green:0.29,blue:0.8)
let neonCyan=Color(red:0.27,green:0.9,blue:0.99)
let bg=Color(red:0.055,green:0.047,blue:0.12)
let modeIcons=["heat":"sun.max","cool":"snowflake","auto":"arrow.triangle.2.circlepath","dry":"drop","fan":"fan"]
func modeColor(_ m:String)->Color {m=="heat" ? .orange : m=="cool" ? neonCyan : m=="dry" ? .mint : neonPink}
struct NeonStyle: ButtonStyle {
    var accent:Color=neonCyan
    var selected=false
    func makeBody(configuration:Configuration)->some View {
        configuration.label.padding(.vertical,8).padding(.horizontal,12)
            .background((selected ? accent.opacity(0.25) : Color.white.opacity(configuration.isPressed ? 0.18:0.075)),in:RoundedRectangle(cornerRadius:13))
            .overlay(RoundedRectangle(cornerRadius:13).strokeBorder(accent.opacity(selected ? 0.95:0.45),lineWidth:selected ? 1.5:0.8))
            .scaleEffect(configuration.isPressed ? 0.97:1)
    }
}
extension View {
    func card() -> some View {padding(16).background(LinearGradient(colors:[Color(red:0.15,green:0.10,blue:0.25),Color(red:0.075,green:0.08,blue:0.17)],startPoint:.topLeading,endPoint:.bottomTrailing),in:RoundedRectangle(cornerRadius:18)).overlay(RoundedRectangle(cornerRadius:18).strokeBorder(LinearGradient(colors:[neonPink.opacity(0.7),neonCyan.opacity(0.7)],startPoint:.topLeading,endPoint:.bottomTrailing),lineWidth:1))}
}
@MainActor struct Modes:View {
    @ObservedObject var store:Store
    var compact=false
    var body:some View {
        HStack(spacing:6){
            ForEach(compact ? ["heat","cool"] : ["heat","cool","auto","dry","fan"],id:\.self){m in
                Button {Task{await store.change("mode",m)}} label:{VStack(spacing:4){Image(systemName:modeIcons[m] ?? "wind").font(.system(size:20,weight:.medium));Text(label(m)).font(.caption2.weight(.semibold))}.frame(maxWidth:.infinity)}
                    .buttonStyle(NeonStyle(accent:modeColor(m),selected:store.device?.mode==m))
                    .disabled(!store.running || store.device?.modes[m] == nil)
            }
        }
    }
}
@MainActor struct FanMenu:View {
    @ObservedObject var store:Store
    var body:some View {
        Menu {ForEach(store.device?.current?.fanLevels ?? [],id:\.self){v in Button(label(v)){Task{await store.change("fanLevel",v)}}}} label:{Label(label(store.device?.acState?.fanLevel ?? "Vitesse"),systemImage:"fan")}
        .disabled(!store.running || (store.device?.current?.fanLevels ?? []).isEmpty)
    }
}
@MainActor struct TemperatureButtons:View {
    @ObservedObject var store:Store
    var body:some View {
        HStack {
            Button {Task{await store.step(-1)}} label:{Image(systemName:"minus").font(.title2)}.buttonStyle(NeonStyle()).disabled(!store.running || store.device?.step(-1)==nil)
            Spacer()
            Text(number(store.device?.acState?.targetTemperature,suffix:"°"+(store.device?.unit ?? "C"))).font(.system(size:34,weight:.semibold,design:.rounded)).foregroundColor(neonCyan)
            Spacer()
            Button {Task{await store.step(1)}} label:{Image(systemName:"plus").font(.title2)}.buttonStyle(NeonStyle()).disabled(!store.running || store.device?.step(1)==nil)
        }
    }
}
@MainActor struct Power:View {
    @ObservedObject var store:Store
    var body:some View {Button {Task {if let d=store.device{await store.change("on",!d.on)}}} label:{Image(systemName:"power").font(.title2)}.buttonStyle(NeonStyle(accent:neonPink,selected:store.device?.on==true)).disabled(!store.ready)}
}
@MainActor struct WidgetView:View {
    @ObservedObject var store:Store
    var showClose=false
    var body:some View {
        VStack(alignment:.leading,spacing:9){
            HStack {Text(store.device?.name ?? "Climate Control").font(.headline).lineLimit(1);Spacer();if showClose{Button{store.hideWidget()}label:{Image(systemName:"xmark.circle")}.buttonStyle(.plain)}}
            HStack{Text(number(store.device?.measurements?.temperature,suffix:" °C")).font(.system(size:37,weight:.semibold,design:.rounded));Spacer();Power(store:store)}
            Text((store.demo ? "DÉMO · ":"")+(store.stale ? "Non synchronisé":label(store.device?.mode ?? "—"))+" · "+number(store.device?.measurements?.humidity,suffix:" %")).foregroundColor(.secondary).font(.caption)
            TemperatureButtons(store:store)
            HStack{Modes(store:store,compact:true);FanMenu(store:store)}
        }.padding(16).frame(width:316,height:265)
        .background(.ultraThinMaterial,in:RoundedRectangle(cornerRadius:24))
        .overlay(RoundedRectangle(cornerRadius:24).strokeBorder(LinearGradient(colors:[.white.opacity(0.65),neonCyan.opacity(0.5)],startPoint:.topLeading,endPoint:.bottomTrailing),lineWidth:1))
        .preferredColorScheme(.dark)
    }
}
@MainActor private final class MainViewState: ObservableObject {
    @Published var key = ""
    @Published var settings = false
    @Published var selectedProfile = "Gaming"
    @Published var confirmProfile = false
    @Published var confirmSave = false
    @Published var minutes = 30
    @Published var humidityGraph = false
    @Published var days = 1
}
@MainActor struct MainView:View {
    @ObservedObject var store:Store
    @StateObject private var ui = MainViewState()
    var body:some View {
        ScrollView{
            VStack(alignment:.leading,spacing:14){
                HStack{
                    VStack(alignment:.leading){Text("CLIMATE CONTROL").font(.system(size:26,weight:.bold,design:.rounded));Text("NEON ARCADE · MAC").foregroundColor(neonPink).font(.caption.weight(.bold))}
                    Spacer()
                    Text(store.demo ? "DÉMO":store.stale ? "NON SYNCHRO":"CONNECTÉ").foregroundColor(neonCyan).font(.caption.weight(.bold))
                }
                HStack{
                    if !store.demo {Picker("Appareil",selection:Binding(get:{store.selected},set:{v in Task{await store.choose(v)}})){Text("Choisir").tag("");ForEach(store.devices){d in Text(d.name).tag(d.id)}}.disabled(store.busy)}
                    else {Text("Bureau · Démo").foregroundColor(.secondary)}
                    Spacer()
                    Button("Widget"){if store.widgetVisible{store.hideWidget()}else{store.showWidget()}}.buttonStyle(NeonStyle())
                    Button{Task{await store.refresh(all:true)}}label:{Image(systemName:"arrow.clockwise")}.buttonStyle(NeonStyle()).disabled(store.busy||store.demo)
                    Button{ui.settings=true}label:{Image(systemName:"gearshape")}.buttonStyle(NeonStyle()).disabled(store.busy)
                }
                HStack(alignment:.top,spacing:12){
                    VStack(spacing:12){
                        VStack(alignment:.leading){
                            Text("TEMPÉRATURE AMBIANTE").font(.caption.weight(.bold)).foregroundColor(.secondary)
                            HStack{Text(number(store.device?.measurements?.temperature,suffix:" °C")).font(.system(size:40,weight:.bold,design:.rounded));Spacer();Label(number(store.device?.measurements?.humidity,suffix:" %"),systemImage:"drop").font(.title2).foregroundColor(neonCyan)}
                        }.card()
                        VStack{HStack{Text(store.device?.on==true ? "EN MARCHE":"À L’ARRÊT").font(.caption.weight(.semibold));Spacer();Power(store:store)};TemperatureButtons(store:store);Text("Consigne").font(.caption).foregroundColor(.secondary)}.card()
                        VStack(alignment:.leading,spacing:12){Text("MODE").font(.caption.weight(.bold)).foregroundColor(neonPink);Modes(store:store);HStack{FanMenu(store:store);Spacer();Menu{ForEach(store.device?.current?.swing ?? [],id:\.self){v in Button(label(v)){Task{await store.change("swing",v)}}}}label:{Label(label(store.device?.acState?.swing ?? "Volets"),systemImage:"arrow.up.and.down")}.disabled(!store.running || (store.device?.current?.swing ?? []).isEmpty)}}.card()
                    }.frame(minWidth:350,maxWidth:.infinity)
                    VStack(spacing:12){
                        VStack(alignment:.leading,spacing:10){
                            Text("PROFILS").font(.headline)
                            Picker("Profil",selection:$ui.selectedProfile){ForEach(["Gaming","Bureau","Nuit"],id:\.self){Text($0)}}.pickerStyle(.segmented)
                            Text(store.profiles[ui.selectedProfile].map{label($0.mode)+" · "+number($0.temperature,suffix:"°"+$0.unit)} ?? "Aucun profil enregistré").font(.caption).foregroundColor(.secondary)
                            HStack{Button("Mémoriser"){ui.confirmSave=true}.buttonStyle(NeonStyle()).disabled(!store.running||store.demo);Button("Appliquer"){ui.confirmProfile=true}.buttonStyle(NeonStyle(accent:neonPink)).disabled(!store.ready||store.demo||store.profiles[ui.selectedProfile]==nil)}
                        }.card()
                        VStack(alignment:.leading,spacing:8){Text("MINUTEUR").font(.headline);if store.remaining.isEmpty{Stepper("\(ui.minutes) min",value:$ui.minutes,in:5...720,step:5);Button("Programmer"){store.setTimer(ui.minutes)}.buttonStyle(NeonStyle()).disabled(!store.running||store.demo)}else{Text(store.remaining).font(.title2.monospacedDigit());Button("Annuler"){store.cancelTimer()}.buttonStyle(NeonStyle())}}.card()
                        VStack(alignment:.leading,spacing:8){Text("HISTORIQUE LOCAL").font(.headline);HStack{Picker("Mesure",selection:$ui.humidityGraph){Text("Temp.").tag(false);Text("Humidité").tag(true)}.pickerStyle(.segmented);Picker("Période",selection:$ui.days){Text("24 h").tag(1);Text("7 j").tag(7)}.pickerStyle(.segmented)}
                            let rows=store.readings.filter{$0.device==store.device?.id && Date().timeIntervalSince($0.date)<Double(ui.days)*86400}
                            if rows.count<2 {Text("Historique en cours de collecte").font(.caption).frame(height:70)}else{Chart(rows){row in LineMark(x:.value("Date",row.date),y:.value("Valeur",ui.humidityGraph ? row.humidity : row.temperature)).foregroundStyle(ui.humidityGraph ? neonPink:neonCyan)}.frame(height:96)}
                        }.card()
                    }.frame(width:300)
                }
                VStack(alignment:.leading,spacing:8) {
                    HStack {
                        Image(systemName:"square.grid.2x2").foregroundColor(neonCyan)
                        Text("WIDGET NATIF MACOS").font(.caption.weight(.bold))
                        Spacer()
                        Button("Activer / associer"){store.enableNativeWidget()}.buttonStyle(NeonStyle()).disabled(!store.ready || store.demo)
                        Button("Révoquer"){store.disableNativeWidget()}.buttonStyle(NeonStyle(accent:neonPink))
                    }
                    Text(store.nativeWidgetStatus).font(.caption).foregroundColor(.secondary)
                    HStack {
                        Button(store.loginEnabled ? "Désactiver le démarrage auto" : "Activer le démarrage auto"){store.toggleLogin()}.buttonStyle(NeonStyle())
                        Text("Ferme la fenêtre, pas l’application : le service tourne dans la barre des menus.").font(.caption2).foregroundColor(.secondary)
                    }
                    Text("Ajoute Climate Control · Local, puis clique Activer / associer. La clé Sensibo reste dans l’application.").font(.caption2).foregroundColor(.secondary)
                }.card()
                Text(store.status).foregroundColor(.secondary).font(.caption)
            }.padding(20)
        }.frame(minWidth:740,minHeight:600).background(bg).preferredColorScheme(.dark)
        .task{await store.start()}
        .sheet(isPresented:$ui.settings){
            VStack(alignment:.leading,spacing:14){Text("Connexion Sensibo").font(.title2.bold());Link("Générer une clé API",destination:URL(string:"https://home.sensibo.com/me/api")!);SecureField("Clé API",text:$ui.key).textFieldStyle(.roundedBorder)
                Text("La clé est enregistrée dans le Trousseau macOS.").font(.caption)
                HStack{Button("Mode démo"){store.enterDemo();ui.settings=false};Spacer();Button("Annuler"){ui.settings=false};Button("Connecter"){let k=ui.key;ui.key="";ui.settings=false;Task{await store.connect(k)}}.buttonStyle(.borderedProminent).disabled(ui.key.trimmingCharacters(in:.whitespaces).isEmpty)}
            }.padding(24).frame(width:390)
        }
        .alert("Appliquer \(ui.selectedProfile) ?",isPresented:$ui.confirmProfile){Button("Annuler",role:.cancel){};Button("Appliquer"){Task{await store.applyProfile(ui.selectedProfile)}}} message:{Text("Le climatiseur sera allumé si nécessaire.")}
        .alert("Mémoriser \(ui.selectedProfile) ?",isPresented:$ui.confirmSave){Button("Annuler",role:.cancel){};Button("Enregistrer"){store.saveProfile(ui.selectedProfile)}} message:{Text("Les réglages actuels remplaceront ceux du profil.")}
    }
}
@MainActor struct MenuContent:View {
    @ObservedObject var store:Store
    @Environment(\.openWindow) var openWindow
    var body:some View {
        VStack(spacing:8){
            WidgetView(store:store)
            HStack{
                Button("Ouvrir"){openWindow(id:"main");NSApplication.shared.activate(ignoringOtherApps:true)}
                Spacer()
                Button("Widget"){if store.widgetVisible{store.hideWidget()}else{store.showWidget()}}
                Button("Quitter"){NSApplication.shared.terminate(nil)}
            }.padding(.horizontal,12).padding(.bottom,8)
        }.task{await store.start()}
    }
}
@MainActor final class AppDelegate:NSObject,NSApplicationDelegate {
    let store=Store()
    func applicationShouldTerminateAfterLastWindowClosed(_ sender:NSApplication)->Bool{false}
    func applicationDidFinishLaunching(_ notification:Notification) {
        Task { await store.start() }
        if UserDefaults.standard.bool(forKey:"launchBackground") {
            DispatchQueue.main.asyncAfter(deadline:.now()+0.8) { NSApplication.shared.hide(nil) }
        }
    }
}
@main @MainActor struct ClimateApp:App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var appDelegate
    private var store: Store { appDelegate.store }
    var body:some Scene {
        WindowGroup("Climate Control",id:"main"){MainView(store:store)}.defaultSize(width:780,height:650)
        MenuBarExtra("Climate Control",systemImage:"snowflake"){MenuContent(store:store)}.menuBarExtraStyle(.window)
    }
}
