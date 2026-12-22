# Snowfall 3D

一個可以在 Windows 桌面慢慢積雪、滾雪球、把球丟向窗沿，再看積雪融成水的桌面程式。

[下載 Windows x64 版](https://github.com/eugeneshih11-byte/Snowfall/releases/latest) · [觀看試滾與拋擲示範](https://github.com/eugeneshih11-byte/Snowfall/releases/download/v13.1.0/Snowfall-Rolling.mp4) · [觀看三維水槽示範](https://github.com/eugeneshih11-byte/Snowfall/releases/download/v13.0.0/Snowfall-3D.mp4)

![Snowfall 三維試驗場](docs/tank.png)

## 開始玩

1. 在 Releases 下載 `Snowfall-v13.1-win-x64.zip` 並完整解壓縮。保留 `Snowfall.exe` 和 `SnowVolume.dll` 在同一層。更新前請先從通知區結束正在執行的舊版。
2. 執行 `Snowfall.exe`。初次使用預設為 2D。可從設定右上角或通知區雪花的右鍵選單切換 **3D 模擬**。程式會記住選擇。關閉面板後可雙擊通知區雪花，或再次執行程式開啟設定。
3. 在可見窗沿、輸入框上緣或桌面底部的雪層左右滑動。按住左鍵沿著雪面推球能繼續吸雪，往上提就能拾起，移動中放開丟球。低速接觸能合併大小球，高速撞牆或落地會碎裂。按「放晴」後可把球拿到太陽旁邊。
4. 開啟 3D 後，到「三維模擬」按「開啟 3D 試驗場」。按 **試滾雪球** 可立即在鋪好雪的場地練習推球與拋擲。按「回到水槽」可觀看水流、日照和排水，拖曳畫面能改視角。試驗場和桌面各自保有一個場景。
5. 選用的 `Add-Shortcuts.cmd` 會在目前使用者的開始功能表建立或更新兩個捷徑。安裝後可用 **Ctrl + Alt + Shift + S** 開關雪景。需要直接結束時也可執行 `Stop-Snowfall.cmd`。

![三維參數](docs/settings.png)

![試滾雪球](docs/practice.png)

## 模擬方式

- 三維模式使用 C++，雪和水都有 XYZ 位置、三軸速度及等質量的離散粒子。每一步模擬時間為 0.01 秒。空間網格建立相鄰粒子清單。
- 水以位置式流體法（PBF）計算密度、壓力修正及速度平滑。雪用顆粒接觸、切向摩擦、壓實和短程黏結估計。滾球吸收的粒子保留在雪球的質量帳中，碎裂和受熱後重新釋出。
- 影像透過液面與固體深度、厚度和曲面法線重建。桌面採正面投影，水槽可以旋轉。試驗場有固定尺寸、較低的重力與自動示範時序。
- 這是互動用的三維近似模型。雪粒代表一小團雪，熔化使用簡化的熱量累積。顯示單位、壓實和破裂參數依桌面互動調校，沒有材料實驗校正。視窗會化成有前後深度的承接面，底部兩端設有出水口。
- 三維模式在獨立 CPU 執行緒運算，沿取樣路徑逐步施力，並只在有雪或水的像素重建曲面。較小的間距、較大景深或更多求解次數會讓模擬時間走得較慢。改動間距或景深會重建場景。關閉「3D 模擬」會關閉試驗場、停止三維運算，回到 Aether.Physics2D 和一維淺水模型。兩模式之間不轉換現有雪堆，重新開啟 3D 會重新積雪。
- 桌面使用主螢幕工作區。部分應用程式、被遮擋的窗沿或無法讀取的輸入框可能無法偵測。桌面會查詢視窗和游標位置，並以 Windows UI Automation 與局部像素判斷輸入框和工作列預覽位置。辨識在本機執行。設定存於 `%LOCALAPPDATA%\Snowfall\settings.ini`。
- v13 為單機版，沒有跨電腦連線或網路監聽。跨機時可沿用球的質量、三軸速度、深度及自轉狀態。網路同步仍屬後續功能。

## 從原始碼建置

使用 Windows x64、.NET Framework 4.8、Visual Studio 2022 Build Tools 的 C++ 桌面工具和 Windows SDK。PowerShell 在儲存庫根目錄執行下列指令。

```powershell
.\Build.ps1 -Test -NativeTest
```

產物位於 `dist`。加上 `-NativeTest` 會驗證三維水槽、深度交錯、撞牆、滾球、窗沿跌落、融合、融化和質量守恆。加上 `-Test` 會驗證桌面程式、原生介面、背景模擬執行緒與 WPF 繪製，並在 `validation` 建立測試結果。

`vendor` 內的 Aether.Physics2D 2.2.0 是未修改的 net40 發行檔。請保留 [Ms-PL 授權及原作者聲明](vendor/Aether-Notice.txt)。可攜版未做程式碼簽章。

