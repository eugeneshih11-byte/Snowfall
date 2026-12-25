# Snowfall

讓 Windows 桌面慢慢積雪。滑鼠掃過窗沿就能滾成雪球，抓住標題列左右搖，積雪會甩到下方視窗。旁邊有朋友的話，還能把球丟到另一台電腦或手機。

**[下載 Windows x64 最新版](https://github.com/eugeneshih11-byte/Snowfall/releases/latest)**  ·  [看搖窗甩雪](https://github.com/eugeneshih11-byte/Snowfall/releases/download/v17.0.0/Snowfall-v17-Demo.mp4)  ·  [手機單機試玩](https://eugeneshih11-byte.github.io/Snowfall/)

## 滾出第一顆雪球

1. 下載發行頁裡檔名以 `-win-x64.zip` 結尾的檔案，完整解壓縮。更新前先結束舊版。
2. 執行 **Snowfall.exe**，收起控制中心。預設使用 2D，單機遊玩不用登入或配對。
3. 等桌面底部或一般視窗頂端積了一點雪，沿雪面左右滑動滑鼠。按住雪球往上提，甩動時放開就能丟出去。想看它融化，按「放晴」，再把球拿到太陽旁邊。

Select **English** in the desktop title bar to switch languages. Use **繁中** to switch back. Your choice is saved locally.

雙擊通知區的雪花可開啟控制中心。要退出，右鍵選「結束飄雪」或執行 `Stop-Snowfall.cmd`。執行一次 `Add-Shortcuts.cmd` 可建立桌面捷徑，預設用 **Ctrl + Alt + Shift + S** 開關雪景。按控制中心左下角的快捷鍵，再按 Ctrl + Alt 加英文字母或數字（可加 Shift）即可修改，Esc 取消。請避開其他程式使用的組合。

暫停會清空桌面雪景並關閉 3D 試驗場。若沒有開啟連線服務，儲存完成後約一秒就會退出，使用快捷鍵、桌面捷徑或 Snowfall.exe 重新開始。若已開啟連線服務，會保留配對並停止模擬。

## 一起玩

- **手機**　連上同一個 Wi-Fi，開啟「裝置連線 → 新增裝置 → 掃描 QR 碼」並掃碼。手機在右邊時，電腦往右丟，手機往左甩回來。[手機與重力模式說明](docs/Playing.md#手機丟雪球)
- **另一台電腦**　在兩台電腦的「裝置連線 → 新增裝置 → 使用配對碼」對好左右位置，由左機建立配對，右機貼上完整配對碼。[配對與排錯](docs/Playing.md#兩台電腦一起玩)
- **天氣與 3D**　可以單獨關閉暴風雪、日照和融水。想玩更細緻的雪水模擬，再開啟「3D 模擬」。切換模式會重建積雪。[完整玩法](docs/Playing.md)

需要 Windows x64 與 .NET Framework 4.8。電腦與手機使用重力模式互丟時，Windows 端另需 [Microsoft Visual C++ v14 Redistributable x64](https://learn.microsoft.com/zh-tw/cpp/windows/latest-supported-vc-redist/)。請安裝最新版並保留 ZIP 內的 `datachannel.dll`。一般觸控互丟和桌面飄雪不需要這個額外元件。

可攜版未簽章。連線預設關閉，請在可信任的區網內使用，避免分享配對碼或 QR 碼。[連線資料與隱私](docs/Playing.md#資料與連線範圍)

## 開發與授權

[建置、測試與架構](docs/Development.md) · [MIT 授權](LICENSE) · [第三方元件與授權](docs/Development.md#第三方元件)
