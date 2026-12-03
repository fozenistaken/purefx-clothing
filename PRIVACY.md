# Privacy

- PureFX has no accounts and no telemetry. It sends none of your files, names or settings anywhere.
- The app's only call to the internet is the update check. When PureFX starts, it asks GitHub for the list of PureFX
  releases, to see if a newer version is out. It sends nothing about you, your PC or your packs; GitHub sees an ordinary
  request from your internet address, like any web visit. Turn it off in Settings, under Updates. An update is only
  downloaded when you press "Update".
- Links to Discord and purefx.dev open in your browser only when you click them.
- The window is drawn by Microsoft Edge WebView2, a part of Windows with
  [its own privacy page](https://learn.microsoft.com/microsoft-edge/webview2/concepts/data-privacy).
- The installer gets WebView2 from Microsoft if your PC doesn't have it.
- Settings and logs stay in `%APPDATA%\PureFX`, also after you uninstall.
- **Copy report** and **Report a problem** make a text or a zip on your PC. Nothing is sent until you share it. Paths
  outside your chosen folders, Windows user names and e-mail addresses are taken out first, but look at it before you
  share it.
