import Foundation
import Network
import CryptoKit
import Security

// Wire protocol: only state and commands, never the Sensibo key.
// HMAC authenticates both directions; nonces and time bounds prevent replay.
struct BridgeRequest: Codable {
    let nonce: String
    let timestamp: Int64
    let action: String
    let deviceID: String
}
struct BridgeReply: Codable {
    let nonce: String
    let device: Device?
    let message: String?
}
private struct BridgePacket: Codable {
    let payload: Data
    let mac: Data
}

enum BridgeWire {
    static let kind = "ClimateControlNativeWidgetLocal"
    static let port = NWEndpoint.Port(rawValue: 49179)!
    static let maxSize = 128 * 1024
    static let queue = DispatchQueue(label: "com.nox.climatecontrol.bridge.io")
    static func key(_ code: String) throws -> SymmetricKey {
        guard let data = Data(base64Encoded: code.trimmingCharacters(in: .whitespacesAndNewlines)),
              data.count == 32 else { throw ClimateError.message("Code de liaison invalide.") }
        return SymmetricKey(data: data)
    }
    private static func authenticated(_ data: Data, domain: String) -> Data {
        Data(("ClimateControl/1/" + domain + ":").utf8) + data
    }
    static func encode<T: Encodable>(_ value: T, key: SymmetricKey, domain: String) throws -> Data {
        let bytes = try JSONEncoder().encode(value)
        let mac = HMAC<SHA256>.authenticationCode(for: authenticated(bytes, domain: domain), using: key)
        return try JSONEncoder().encode(BridgePacket(payload: bytes, mac: Data(mac)))
    }
    static func decode<T: Decodable>(_ type: T.Type, _ data: Data, key: SymmetricKey, domain: String) throws -> T {
        let p = try JSONDecoder().decode(BridgePacket.self, from: data)
        guard HMAC<SHA256>.isValidAuthenticationCode(p.mac, authenticating: authenticated(p.payload, domain: domain), using: key) else {
            throw ClimateError.message("Liaison locale non authentifiée.")
        }
        return try JSONDecoder().decode(type, from: p.payload)
    }
    static func receive(_ c: NWConnection, completion: @escaping (Result<Data, Error>) -> Void) {
        c.receive(minimumIncompleteLength: 4, maximumLength: 4) { header, _, _, error in
            if let error = error { completion(.failure(error)); return }
            guard let h = header, h.count == 4 else {
                completion(.failure(ClimateError.message("Liaison locale interrompue."))); return
            }
            let size = h.reduce(0) { ($0 << 8) | Int($1) }
            guard size > 0, size <= maxSize else {
                completion(.failure(ClimateError.message("Réponse locale invalide."))); return
            }
            c.receive(minimumIncompleteLength: size, maximumLength: size) { data, _, _, error in
                if let error = error { completion(.failure(error)); return }
                guard let data = data, data.count == size else {
                    completion(.failure(ClimateError.message("Réponse locale incomplète."))); return
                }
                completion(.success(data))
            }
        }
    }
    static func send(_ c: NWConnection, _ data: Data, completion: @escaping (Error?) -> Void) {
        guard !data.isEmpty, data.count <= maxSize else {
            completion(ClimateError.message("Message local trop long.")); return
        }
        let n = UInt32(data.count).bigEndian
        var header = withUnsafeBytes(of: n) { Data($0) }
        header.append(data)
        c.send(content: header, completion: .contentProcessed { completion($0) })
    }
}

// Only the revocable local pairing code is shared. The widget never accesses
// the Sensibo key, the main application's keychain or other user data.
enum BridgePairingFile {
    static let directoryName = "ClimateControlBridge"
    static let fileName = "pairing.code"
    static let extensionID = "com.nox.climatecontrol.mac.ClimateWidgetLocal"

    #if WIDGET_EXTENSION
    static func read() throws -> String {
        guard let root = FileManager.default.urls(for:.applicationSupportDirectory,in:.userDomainMask).first else {
            throw ClimateError.message("Dossier du widget indisponible.")
        }
        let url = root.appendingPathComponent(directoryName).appendingPathComponent(fileName)
        guard let bytes = try? Data(contentsOf:url), bytes.count <= 128,
              let code=String(data:bytes,encoding:.utf8), (try? BridgeWire.key(code)) != nil else {
            throw ClimateError.message("Ouvre Climate Control puis clique Activer / associer.")
        }
        return code.trimmingCharacters(in:.whitespacesAndNewlines)
    }
    #else
    static func write(_ code:String) throws {
        let fm=FileManager.default
        let container=fm.homeDirectoryForCurrentUser.appendingPathComponent("Library/Containers")
            .appendingPathComponent(extensionID).appendingPathComponent("Data")
        var isDirectory:ObjCBool=false
        guard fm.fileExists(atPath:container.path,isDirectory:&isDirectory),isDirectory.boolValue else {
            throw ClimateError.message("Ajoute le nouveau widget au bureau, puis reclique sur Activer / associer.")
        }
        let directory=container.appendingPathComponent("Library/Application Support").appendingPathComponent(directoryName)
        try fm.createDirectory(at:directory,withIntermediateDirectories:true,attributes:[.posixPermissions:0o700])
        try fm.setAttributes([.posixPermissions:0o700],ofItemAtPath:directory.path)
        let file=directory.appendingPathComponent(fileName)
        try Data(code.utf8).write(to:file,options:.atomic)
        try fm.setAttributes([.posixPermissions:0o600],ofItemAtPath:file.path)
    }
    #endif
}

#if !WIDGET_EXTENSION
// This is an independent, revocable local pairing code, not a Sensibo credential.
enum BridgeTokenStore {
    static let item: [String: Any] = [kSecClass as String:kSecClassGenericPassword,
        kSecAttrService as String:"com.nox.climatecontrol.mac.local-bridge",
        kSecAttrAccount as String:"pairing"]
    static func read() -> String? {
        var q = item
        q[kSecReturnData as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var value: CFTypeRef?
        guard SecItemCopyMatching(q as CFDictionary, &value) == errSecSuccess,
              let data = value as? Data, let code = String(data:data,encoding:.utf8),
              (try? BridgeWire.key(code)) != nil else { return nil }
        return code
    }
    static func create() throws -> String {
        var bytes = [UInt8](repeating: 0, count: 32)
        let status = bytes.withUnsafeMutableBytes { raw in
            SecRandomCopyBytes(kSecRandomDefault, raw.count, raw.baseAddress!)
        }
        guard status == errSecSuccess else { throw ClimateError.message("Code aléatoire indisponible.") }
        let code = Data(bytes).base64EncodedString()
        let data = Data(code.utf8)
        let update = SecItemUpdate(item as CFDictionary, [kSecValueData as String:data] as CFDictionary)
        if update == errSecItemNotFound {
            var q = item; q[kSecValueData as String] = data
            guard SecItemAdd(q as CFDictionary, nil) == errSecSuccess else { throw ClimateError.message("Trousseau : création du code impossible.") }
        } else if update != errSecSuccess { throw ClimateError.message("Trousseau : modification du code impossible.") }
        return code
    }
    static func remove() throws {
        let status = SecItemDelete(item as CFDictionary)
        guard status == errSecSuccess || status == errSecItemNotFound else {
            throw ClimateError.message("Trousseau : révocation du code impossible.")
        }
    }
}

final class BridgeServer {
    private let listener: NWListener
    private let key: SymmetricKey
    private let handler: (BridgeRequest) async -> BridgeReply
    private var seen: [String: Int64] = [:]
    private var connections: [UUID: NWConnection] = [:]
    private var stopped = false

    init(code: String, onStatus: @escaping (String) -> Void, handler: @escaping (BridgeRequest) async -> BridgeReply) throws {
        self.key = try BridgeWire.key(code)
        self.handler = handler
        let params = NWParameters.tcp
        // Explicit IPv4 loopback binding: not a LAN listener.
        // The required endpoint defines both address and port; do not pass
        // a second port or an interface constraint to the listener initializer.
        params.requiredLocalEndpoint = .hostPort(host: .ipv4(IPv4Address("127.0.0.1")!), port: BridgeWire.port)
        listener = try NWListener(using: params)
        listener.stateUpdateHandler = { [weak activeListener = listener] state in
            switch state {
            case .ready:
                guard activeListener?.port == BridgeWire.port else {
                    activeListener?.cancel()
                    onStatus("Service arrêté : port local inattendu.")
                    return
                }
                onStatus("Service local actif · code prêt à copier.")
            case .failed(let error): onStatus("Service local indisponible : " + error.localizedDescription)
            default: break
            }
        }
        listener.newConnectionHandler = { [weak self] c in self?.accept(c) }
        listener.start(queue: BridgeWire.queue)
    }
    func stop() {
        BridgeWire.queue.async { [self] in
            stopped = true
            listener.cancel()
            for c in connections.values { c.cancel() }
            connections.removeAll()
            seen.removeAll()
        }
    }
    private func accept(_ c: NWConnection) {
        guard !stopped, connections.count < 12 else { c.cancel(); return }
        let id = UUID()
        connections[id] = c
        c.stateUpdateHandler = { [weak self] state in
            switch state {
            case .ready:
                self?.handle(c,id:id)
            case .failed, .cancelled:
                self?.connections.removeValue(forKey:id)
            default: break
            }
        }
        c.start(queue: BridgeWire.queue)
        BridgeWire.queue.asyncAfter(deadline:.now()+40) { [weak self] in
            if let connection = self?.connections.removeValue(forKey:id) { connection.cancel() }
        }
    }
    private func handle(_ c: NWConnection, id: UUID) {
        BridgeWire.receive(c) { [weak self] result in
            guard let self = self, !self.stopped else { c.cancel(); return }
            do {
                let request = try BridgeWire.decode(BridgeRequest.self, try result.get(), key:self.key, domain:"request")
                let now = Int64(Date().timeIntervalSince1970)
                guard request.nonce.count == 36, request.timestamp >= now-60, request.timestamp <= now+10,
                      self.seen[request.nonce] == nil else { c.cancel(); return }
                self.seen = self.seen.filter { $0.value >= now-75 }
                guard self.seen.count < 2048 else { c.cancel(); return }
                self.seen[request.nonce] = request.timestamp
                Task {
                    let reply = await self.handler(request)
                    BridgeWire.queue.async {
                        guard !self.stopped else { c.cancel(); return }
                        do {
                            let data = try BridgeWire.encode(reply,key:self.key,domain:"reply")
                            BridgeWire.send(c,data) { _ in
                                BridgeWire.queue.asyncAfter(deadline:.now()+1) { c.cancel(); self.connections.removeValue(forKey:id) }
                            }
                        } catch { c.cancel() }
                    }
                }
            } catch { c.cancel() } // invalid authentication: no data, no response
        }
    }
}
#else
enum BridgeClient {
    static func request(code: String, action: String = "read", deviceID: String = "") async throws -> BridgeReply {
        let key = try BridgeWire.key(code)
        let request = BridgeRequest(nonce: UUID().uuidString, timestamp:Int64(Date().timeIntervalSince1970),
                                    action:action,deviceID:deviceID)
        let data = try BridgeWire.encode(request,key:key,domain:"request")
        return try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<BridgeReply, Error>) in
            let connection = NWConnection(host:"127.0.0.1", port:BridgeWire.port, using:.tcp)
            // All completion paths run on the same serial queue.
            var completed = false
            func finish(_ result: Result<BridgeReply, Error>) {
                guard !completed else { return }
                completed = true
                connection.cancel()
                continuation.resume(with:result)
            }
            connection.stateUpdateHandler = { state in
                switch state {
                case .ready:
                    BridgeWire.send(connection,data) { error in
                        if let error = error { finish(.failure(error)); return }
                        BridgeWire.receive(connection) { result in
                            do {
                                let reply = try BridgeWire.decode(BridgeReply.self,try result.get(),key:key,domain:"reply")
                                guard reply.nonce == request.nonce else { throw ClimateError.message("Réponse locale invalide.") }
                                finish(.success(reply))
                            } catch { finish(.failure(ClimateError.message("Liaison refusée. Vérifie le code du widget."))) }
                        }
                    }
                case .failed, .cancelled: finish(.failure(ClimateError.message("Ouvre Climate Control (service local).")))
                default: break
                }
            }
            connection.start(queue:BridgeWire.queue)
            BridgeWire.queue.asyncAfter(deadline:.now()+(action == "read" ? 5 : 35)) {
                finish(.failure(ClimateError.message("Service local sans réponse.")))
            }
        }
    }
}
#endif
