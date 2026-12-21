# Sécurité / Security

**Do not publish Sensibo API keys, pairing codes, local data, screenshots containing credentials or logs containing sensitive information.**

- Use a separate Sensibo API key per device or app. Revoke exposed keys in your Sensibo account.
- Windows: DPAPI (current user); settings and history are local.
- macOS: the API credential is kept in Keychain. The widget only has a separate local pairing code, stored in its container. The local service binds to loopback, authenticates traffic with HMAC-SHA256 and uses timestamp/nonce replay checks. Revoke the pairing from the app if necessary.
- Stream Deck: the plugin invokes local commands and reads local state; no API credential is embedded.
- Never grant unrestricted Keychain access or disable operating-system protections to troubleshoot the widget.

If reporting a vulnerability, omit secrets and device identifiers from public issues. Contact the repository maintainer privately when available. This is a personal project; there is no formal security-response or support SLA.
