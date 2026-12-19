# Optional browser companion

The Windows launcher works without a browser. This extension is disabled until you set it up. It implements Chromium [native messaging](https://developer.chrome.com/docs/extensions/develop/concepts/native-messaging) and [optional permissions](https://developer.chrome.com/docs/extensions/reference/api/permissions). Only one browser profile can own this user's local connection at once.

1. Keep the extracted portable folder in a stable path. Open Edge or Chrome's extensions page, enable developer mode if desired, and load the browser directory as an unpacked extension.
2. Copy its ID. From the extracted app directory run `.\browser\register.ps1 -Browser Edge -ExtensionId YOUR_ID` (or Chrome). This writes a host manifest in LocalAppData and a per-user NativeMessagingHosts entry restricted to the supplied extension ID.
3. In the extension popup grant each desired source separately. Choose Reconnect. In Lumen Settings enable the optional browser companion and save.
4. Enter `tab budget`, `bookmark budget` or `history budget`. Only these prefixed queries go to the local extension. Enter activates a tab or opens an HTTP(S) result. Strict offline mode disables opening links. Switching a tab can cause the browser to reload it under the browser's own policy.

Private windows and URLs with embedded credentials are excluded. No browser profile files are read. Results and temporary activation IDs live in memory. The bridge is restricted to the current Windows user. Other processes already running as that user are part of the trust boundary. A connected browser can keep the optional host resident.

To revoke a source, uncheck it in the popup. To remove, disable the Lumen option, remove the extension and run `.\browser\register.ps1 -Browser Edge -Remove` for each registered browser. The desktop installer does not grant browser permissions. Live browser testing is pending.
