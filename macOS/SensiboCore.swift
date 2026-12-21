import Foundation
import Security

struct ACState: Codable {
    var on: Bool?
    var mode: String?
    var targetTemperature: Double?
    var temperatureUnit: String?
    var fanLevel: String?
    var swing: String?
}
struct Capability: Codable {
    struct Temperature: Codable { var values: [Double]? }
    var temperatures: [String: Temperature]?
    var fanLevels: [String]?
    var swing: [String]?
}
struct Device: Codable, Identifiable {
    struct Room: Codable { var name: String? }
    struct Measurement: Codable { var temperature: Double?; var humidity: Double? }
    struct Connection: Codable { var isAlive: Bool? }
    struct Remote: Codable { var modes: [String: Capability]? }
    var id: String
    var room: Room?
    var acState: ACState?
    var measurements: Measurement?
    var connectionStatus: Connection?
    var remoteCapabilities: Remote?
    var name: String { room?.name ?? id }
    var on: Bool { acState?.on == true }
    var online: Bool { connectionStatus?.isAlive != false }
    var mode: String { acState?.mode ?? "" }
    var modes: [String: Capability] { remoteCapabilities?.modes ?? [:] }
    var current: Capability? { modes[mode] }
    var unit: String { acState?.temperatureUnit ?? "C" }
    var temperatures: [Double] { (current?.temperatures?[unit]?.values ?? []).sorted() }
    func step(_ n: Int) -> Double? {
        guard let t = acState?.targetTemperature else { return nil }
        return n > 0 ? temperatures.first(where: {$0 > t}) : temperatures.last(where: {$0 < t})
    }
}
struct Envelope<T: Decodable>: Decodable { var result: T }
struct Profile: Codable { var mode: String; var temperature: Double?; var unit: String; var fan: String?; var swing: String? }
struct Reading: Codable, Identifiable {
    var id: UUID = UUID(); var device: String; var date: Date; var temperature: Double; var humidity: Double
}
enum ClimateError: LocalizedError {
    case message(String)
    var errorDescription: String? { switch self { case .message(let s): return s } }
}
#if !WIDGET_EXTENSION
enum Keychain {
    static let base: [String: Any] = [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: "com.nox.climatecontrol.mac", kSecAttrAccount as String: "sensibo"]
    static func read() -> String {
        var query = base; query[kSecReturnData as String] = true; query[kSecMatchLimit as String] = kSecMatchLimitOne
        var item: CFTypeRef?
        guard SecItemCopyMatching(query as CFDictionary, &item) == errSecSuccess, let d = item as? Data else { return "" }
        return String(data: d, encoding: .utf8) ?? ""
    }
    static func save(_ key: String) throws {
        let data = Data(key.utf8)
        let result = SecItemUpdate(base as CFDictionary, [kSecValueData as String: data] as CFDictionary)
        if result == errSecItemNotFound {
            var query = base; query[kSecValueData as String] = data
            guard SecItemAdd(query as CFDictionary, nil) == errSecSuccess else { throw ClimateError.message("Enregistrement dans le Trousseau impossible.") }
        } else if result != errSecSuccess { throw ClimateError.message("Enregistrement dans le Trousseau impossible.") }
    }
}
final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) { completionHandler(nil) }
}
struct API {
    static let session = URLSession(configuration: .ephemeral, delegate: NoRedirect(), delegateQueue: nil)
    let key: String
    private let fields = "id,room,acState,measurements,remoteCapabilities,connectionStatus"
    func request(_ path: String, method: String = "GET", body: [String: Any]? = nil) async throws -> Data {
        guard let url = URL(string: "https://home.sensibo.com/api/v2/" + path) else { throw ClimateError.message("Adresse Sensibo invalide.") }
        var r = URLRequest(url: url, timeoutInterval: 15)
        r.httpMethod = method
        r.setValue(key, forHTTPHeaderField: "X-Api-Key")
        if let body = body { r.httpBody = try JSONSerialization.data(withJSONObject: body); r.setValue("application/json", forHTTPHeaderField: "Content-Type") }
        let (data, response) = try await API.session.data(for: r)
        guard let http = response as? HTTPURLResponse else { throw ClimateError.message("Réponse indisponible.") }
        guard (200...299).contains(http.statusCode) else {
            if http.statusCode == 401 || http.statusCode == 403 { throw ClimateError.message("Clé API refusée.") }
            if http.statusCode == 429 { throw ClimateError.message("Limite Sensibo atteinte.") }
            throw ClimateError.message("Sensibo a répondu HTTP \(http.statusCode).")
        }
        if let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any], obj["status"] as? String == "error" {
            throw ClimateError.message("Sensibo a refusé la commande.")
        }
        return data
    }
    func devices() async throws -> [Device] {
        let data = try await request("users/me/pods?fields=" + fields)
        return try JSONDecoder().decode(Envelope<[Device]>.self, from: data).result.filter { $0.acState != nil }
    }
    func read(_ id: String) async throws -> Device {
        let safe = id.addingPercentEncoding(withAllowedCharacters: .alphanumerics) ?? id
        let data = try await request("pods/\(safe)?fields=" + fields)
        return try JSONDecoder().decode(Envelope<Device>.self, from: data).result
    }
    func set(_ id: String, _ property: String, _ value: Any) async throws {
        let safe = id.addingPercentEncoding(withAllowedCharacters: .alphanumerics) ?? id
        _ = try await request("pods/\(safe)/acStates/\(property)", method: "PATCH", body: ["newValue": value])
    }
}
#endif
func label(_ code: String) -> String {
    ["heat":"Chaud","cool":"Froid","auto":"Auto","dry":"Sec","fan":"Ventilation","low":"Faible","medium":"Moyenne","high":"Forte","quiet":"Silencieux","turbo":"Turbo","medium_low":"Moy. basse","medium_high":"Moy. haute","stopped":"Fixe","rangeful":"Oscillation"][code] ?? code
}
func number(_ d: Double?, suffix: String = "") -> String {
    guard let d = d else { return "—" }
    return d.formatted(.number.locale(Locale(identifier: "fr_FR")).precision(.fractionLength(0...1))) + suffix
}

