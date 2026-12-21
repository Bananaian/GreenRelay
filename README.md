<img src="art/mark.png" width="88" alt="GreenRelay dragon">

# GreenRelay

A small Windows desktop app that runs a local sing-box bridge for WireGuard. Paste a subscription or proxy links, test the routes and export a matching WireGuard profile. No remote server deployment is required. You still need working upstream proxies.

[راهنمای فارسی](README.fa.md)

<img src="art/preview.png" width="337" alt="Bridge controls"> <img src="art/import.png" width="392" alt="Import and check proxy links">

## Getting started

1. Use 64-bit Windows 10 or 11 with .NET Framework 4.8. Install [WireGuard for Windows](https://www.wireguard.com/install/) and extract a dedicated copy of [sing-box for Windows](https://github.com/SagerNet/sing-box/releases) with WireGuard and uTLS support. Tested with sing-box 1.14.10. Neither engine nor credentials are bundled.
2. Extract the release ZIP and open GreenRelay.exe, or build from source. Run `build.cmd` from the extracted source tree. Open `bin\GreenRelay.exe`. No Python, NuGet packages or Visual Studio are required. The build uses the Windows .NET Framework compiler.
3. Choose **Paste configs** and enter one HTTPS subscription URL, a Base64 list, or one proxy link per line. Use a trusted source. Choose a dedicated sing-box executable when prompted.
4. Optionally select an extra Shadowsocks relay for recognized OpenAI traffic. Supply your own ss link or reuse compatible relays from the current local configuration. No public relay list is bundled.
5. Click **Check configs**. Wait for the accepted and skipped counts. Deactivate the previous tunnel before switching. Select **Save .conf and start bridge**, save privately and confirm. In WireGuard, import that file and click **Activate**.
6. Deactivate the tunnel before stopping the bridge. Closing GreenRelay leaves the engine running. Minimize to the tray or enable start at sign-in to launch the engine in the background. The checkbox changes the current user's Windows Run entry. WireGuard activation remains separate.

Each import generates a new key pair for each side and a new UDP port. Keep the matching profile. **Restore previous** switches back to the last saved engine settings after a profile change. Activate its matching older file in WireGuard. **Bridge settings** also accepts a trusted full sing-box JSON or compatible user-protected binary with its own matching profile. Only use a dedicated engine path because Stop can terminate a process running that executable.

## How routing works

WireGuard sends IPv4 traffic to a local UDP endpoint. sing-box selects a tested primary node. Recognized TLS connections on port 443 to chatgpt.com, openai.com, oaistatic.com and oaiusercontent.com and their subdomains can take one additional Shadowsocks hop through that same primary pool. With this option enabled, recognized QUIC for these domains is rejected to encourage TCP fallback. Domain detection can miss encrypted names. DNS queries to port 53 use Google DNS over HTTPS via the primary pool. Upstream IPv4 destinations are excluded from tunnel routes to avoid loops. This also excludes unrelated traffic to those exact IPs.

## Constraints and privacy

- Supports VLESS over WebSocket with TLS and Shadowsocks AEAD links without plugins. No VMess, Trojan, Reality, XHTTP, IPv6 tunnel or kill switch. The exported endpoint uses loopback. Keep the bridge on the same PC. The engine may listen on all network interfaces. Do not expose its UDP port to the internet.
- Up to 1 MiB per subscription. The checker considers the first 32 distinct candidate links and keeps up to 12 parsed primary nodes for testing. Unsupported, duplicate, excess and failed entries count as skipped. HTTPS redirects are disabled. Reimport to refresh changed subscriptions or server addresses.
- Checks use temporary loopback HTTP listeners and request Google's generate_204 endpoint, plus the ChatGPT homepage for extra relays. No login is supplied. Passing checks does not guarantee uninterrupted access or successful chat requests. **Bridge running** reports process status. Tunnel names come from Windows services.
- The active settings file in `%LOCALAPPDATA%\GreenRelay` references the selected executable and its SHA-256 digest. Generated server settings use Windows DPAPI for the current user. This does not protect against programs running as that user. Old encrypted profiles may remain in that directory. The exported client file contains a plaintext private key. Keep it outside the repository. Do not commit subscriptions, logs, engine files or credentials.
- The engine and upstream operators are trust dependencies. Proxies can see destination metadata. Use trusted providers and keep TLS verification enabled.

GreenRelay is an independent utility. WireGuard and sing-box are separate projects. The dragon artwork is original.
