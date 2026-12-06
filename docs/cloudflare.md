# Cloudflare, reverse proxy and local administration

The controller is a new service. Existing Immich routes, rules, application, database and
Compose project are not modified. Frames download through the controller; the Immich API key
stays on the server. Use a **separate random edge secret** for frames rather than reusing a
phone application's existing Immich header value.

## Tunnel route

After the manager works locally, add a **Published application** route to your existing
Cloudflare tunnel: hostname `frames.example.com`, type HTTP, service `http://localhost:8095`,
blank path. Keep the protocol prefix. Cloudflare can create the tunnel CNAME automatically.
`localhost` is correct only if the tunnel connector can reach the host's loopback service
(for example host-networked cloudflared). For bridge-networked cloudflared use an appropriate
reachable private origin; inspect its network mode without dumping its secret environment.
Do not publish a router port forward for 8095 or expose ADB.

## Whole-host header gate

Create and deploy a WAF custom **Block** rule using this expression, substituting your hostname
and private header value:

```text
(http.host eq "frames.example.com"
 and not any(http.request.headers["x-immich-client"][*] eq "REPLACE_WITH_FRAME_EDGE_SECRET"))
```

It covers the **entire hostname**, including the admin HTML page, not only `/api/frames`.
Header names in the expression are lowercase. Configure the same name/value in the controller's
`Frame__DeviceProxyHeaderName` / `Frame__DeviceProxyHeaderValue` and the app's Connection Setup.
Deploy the rule and check ordering against skip/bypass rules. A saved draft is not an enabled rule.
See [Cloudflare's header field documentation](https://developers.cloudflare.com/ruleset-engine/rules-language/fields/reference/http.request.headers/).

| External request | Expected result |
|---|---|
| No header, any path | Cloudflare 403 block |
| Wrong header, any path | Cloudflare 403 block |
| Correct header, device endpoint without valid frame credential | Controller 401 |
| Correct header and current credential for that frame | Successful authorized API response |
| Correct header, admin API without admin access key | Controller 401 |

The header only opens the edge gate; individual frame tokens and the admin access key remain
required. Never put the secret in a URL, JavaScript bundle, public README or screenshot.
This custom WAF gate is not automatically a Cloudflare Access service-token policy. If replacing
it with Access, explicitly configure/test the corresponding headers and noninteractive policy.

## Private LAN admin UI

Enable the manager's LAN Compose override with the Ubuntu VM's fixed LAN address. Open
`http://192.168.1.50:8095` on the trusted LAN and sign in with the admin access key.
That path does not traverse Cloudflare and needs no edge header for the **admin** API.
The controller still requires its configured header on local device/enrollment endpoints.
LAN HTTP is unencrypted; use it only on a trusted network or add an independently configured
local HTTPS proxy. The Android app requires explicit insecure-HTTP opt-in for an HTTP endpoint.

A normal cellular browser visiting the public hostname without the header should be blocked,
even before the login page. For the pilot, admin access uses the LAN URL. Do not weaken the
whole-host rule simply to make the public admin page convenient.

## External test

After updater containment passes offline, connect the frame to an Android hotspot with the
phone's home Wi-Fi disconnected and mobile data enabled. Confirm recent heartbeat, successful
photo downloads, app update metadata and no unauthorized API access. Then interrupt/reconnect
internet and confirm cached playback continues and synchronization resumes automatically.
