using System.Collections.Generic;

// Chinese strings are the source keys. Settings and wire messages remain language independent.
internal static class UiLanguage
{
    internal static volatile bool English;

    internal static string Text(string key) =>
        English && key != null && translations.TryGetValue(key, out var value) ? value : key;

    static readonly Dictionary<string, string> translations = new Dictionary<string, string>
    {
        { "語言", "Language" },
        { "配對碼連線", "Pair by code" },
        { "掃碼連線", "Pair by QR" },
        { "裝置連線", "Devices" },
        { "←  所有裝置", "←  All devices" },
        { "選擇連線方式", "Choose a connection" },
        { "掃描 QR 碼", "Scan QR code" },
        { "用手機相機掃碼，透過瀏覽器連線", "Use your phone camera to connect in a browser" },
        { "使用配對碼", "Use pairing code" },
        { "兩台 Windows 電腦建立或加入配對", "Link two Windows PCs" },
        { "＋  新增裝置", "＋  Add device" },
        { "雪球傳送方向", "Throw direction" },
        { "←  左側", "←  Left" },
        { "本機", "This PC" },
        { "你的桌面", "Your desktop" },
        { "右側  →", "Right  →" },
        { "雪景已暫停。繼續雪景後即可互丟。", "Snow paused. Resume to throw snowballs." },
        {
            "兩台裝置在同一側，手機優先接球。選取下方裝置可交換位置。",
            "Both devices are on one side. The phone catches first. Select a device to swap sides."
        },
        {
            "兩側都已連線。雪球能穿過本機，飛到另一側的裝置。",
            "Both sides connected. Throw through this PC to the other side."
        },
        {
            "朝已連線的方向丟出雪球。選取下方裝置可調整方向或試丟。",
            "Throw toward a connected device. Select it below to switch sides or test a throw."
        },
        { "選取下方裝置繼續配對。", "Select a device below to finish pairing." },
        {
            "按「新增裝置」，和同一個區域網路上的裝置互丟雪球。",
            "Select Add device to throw snowballs across your local network."
        },
        { "電腦", "PC" },
        { "等待配對", "Pairing" },
        { "暫停傳送", "Paused" },
        { "同側由手機接球", "Phone catches first" },
        { "左側", "Left" },
        { "右側", "Right" },
        { "   ·   已送出 ", "   ·   Sent " },
        { "   已接收 ", "   Received " },
        { "手機", "Phone" },
        { "等待掃碼", "Awaiting scan" },
        { "手機 · 暫停", "Phone · Paused" },
        { "電腦 · 暫停", "PC · Paused" },
        { "尚未連線", "Not connected" },
        { "控制中心", "Control Center" },
        { " 開關飄雪", " Toggle snow" },
        { "設定暫停快捷鍵", "Set shortcut" },
        {
            "點一下修改暫停與繼續快捷鍵，可加 Shift。請避開其他程式的快捷鍵，Esc 取消。",
            "Click to change. Shift is optional. Avoid shortcuts used by other apps. Esc cancels."
        },
        { "修改暫停快捷鍵 ", "Change pause shortcut " },
        { "按 Ctrl + Alt + 字母或數字", "Ctrl + Alt + letter or digit" },
        { "已儲存快捷鍵", "Shortcut saved" },
        { "無法寫入快捷鍵，請檢查開始功能表捷徑", "Cannot save. Check the Start menu shortcut." },
        { "雪景已暫停", "Snow paused" },
        { "無法開啟三維模擬", "3D unavailable" },
        { "撞擊與堆積", "Impact & buildup" },
        { "水流分岔", "Split flow" },
        { "日照融雪", "Solar melt" },
        { "兩端排水", "Drainage" },
        { "雪粒碰撞", "Collisions" },
        { "雪與水", "Snow & water" },
        { "試滾雪球", "Practice" },
        { "加熱與排水", "Heating & drainage" },
        { "加熱融雪", "Melting" },
        {
            "雪粒  {0:N0}      水粒  {1:N0}      球內  {2:N0}      已排出  {3:N0}",
            "Snow {0:N0}   Water {1:N0}   Packed {2:N0}   Drained {3:N0}"
        },
        { "Snowfall  ·  3D 試驗場", "Snowfall  ·  3D Lab" },
        { "拖曳畫面可從不同角度觀察", "Drag to rotate the view" },
        { "暫停", "Pause" },
        { "回到水槽", "Water tank" },
        {
            "滑過雪面滾球，按住左鍵可拾起或拋出",
            "Roll over snow. Hold to pick up, release to throw."
        },
        { "繼續", "Resume" },
        { "投雪球", "Throw" },
        { "加速融雪", "Heat" },
        { "自動視角", "Auto view" },
        { "重新開始", "Restart" },
        { "飄雪與積雪", "Snowfall" },
        { "暴風雪", "Blizzard" },
        { "太陽與融水", "Sun & water" },
        { "雪球物理", "Snowballs" },
        { "三維模擬", "3D simulation" },
        { "一般飄雪", "Light snow" },
        { "設定會自動儲存", "Settings save automatically" },
        { "暫停雪景", "Pause snow" },
        { "Snowfall 控制中心", "Snowfall Control Center" },
        {
            "3D 粒子模擬 100 Hz · 2D Aether.Physics2D 180 Hz",
            "3D particles 100 Hz · 2D Aether.Physics2D 180 Hz"
        },
        { "3D 模擬", "3D mode" },
        { "3D 模擬總開關", "Toggle 3D simulation" },
        { "關閉可切回 2D，繼續飄雪、滾球和融雪", "Turn off to use 2D snow, rolling and melting." },
        { "最小化", "Minimize" },
        { "關閉設定", "Close settings" },
        { "目前天氣", "Weather" },
        {
            "暫停會清空雪景。未開啟連線服務時程式會退出，用快捷鍵或桌面捷徑重新開始。",
            "Pausing clears snow. Without a connection service, Snowfall exits. Use the shortcut to restart."
        },
        { "還原此頁", "Reset page" },
        { "開啟 3D 試驗場", "Open 3D lab" },
        { "飄雪", "Snow" },
        { "放晴", "Sun" },
        { "配對僅本次有效", "Pairing lasts this session" },
        { "目前使用 2D，開啟 3D 後即可進入試驗場", "Using 2D. Enable 3D to open the lab." },
        { "目前使用 2D", "Using 2D" },
        { "3D 模擬已開啟", "3D enabled" },
        { "無法", "Cannot" },
        { "已暫停", "Paused" },
        { "晴天", "Sunny" },
        { "日出", "Sunrise" },
        { "日落", "Sunset" },
        { "繼續雪景", "Resume snow" },
        { "左鍵撿起雪球", "Left-click to pick up" },
        { "繼續飄雪", "Resume snow" },
        { "暫停飄雪", "Pause snow" },
        { "已套用，正在儲存…", "Saving…" },
        { "設定已儲存", "Saved" },
        { "無法儲存，稍後重試", "Cannot save. Retrying soon." },
        { "開啟雪景設定", "Open settings" },
        { "重力控制", "Gravity controls" },
        { "搖一下", "Shake" },
        { "辨識工作列預覽邊緣", "Snow on taskbar previews" },
        { "稀疏", "Light snowfall" },
        { "太陽", "Sunlight" },
        { "融水", "Meltwater" },
        { "自動輪替天氣", "Cycle weather" },
        { "立即放晴", "Sun now" },
        { "在游標附近降暴雪（3 秒後）", "Blizzard at cursor in 3 seconds" },
        { "強烈暴風雪", "Heavy blizzard" },
        { "重新鋪雪", "Reset snow" },
        { "結束飄雪", "Exit Snowfall" },
        { "另一台電腦", "Other PC" },
        { "●   未連線", "●   Offline" },
        {
            "右機選「本機在右邊」，貼上左機的完整配對碼，再按「加入配對」。",
            "On the right PC select This PC on right, paste the full code and choose Join."
        },
        { "本機在左邊", "This PC on left" },
        { "本機在右邊", "This PC on right" },
        {
            "兩台都更新到 v15 後，就能在連線中交換位置。",
            "Update both PCs to v15 or later to swap sides while connected."
        },
        { "依 Mouse Without Borders 排列", "Match Mouse Without Borders" },
        { "拖曳電腦卡片可交換位置", "Drag the PC cards to swap sides" },
        { "對方更新至 v15 後即可交換位置", "Update the other PC to v15 to swap sides" },
        { "左", "left" },
        { "右", "right" },
        { "本機在", "This PC on " },
        { "邊  ·  ", "  ·  " },
        { "往右丟 →", "Throw right →" },
        { "← 往左丟", "← Throw left" },
        { "左機", "Left PC" },
        { "右機", "Right PC" },
        { "  ·  已配對", "  ·  Paired" },
        { "  ·  另一台", "  ·  Other PC" },
        { "邊", "" },
        { "。可拖曳交換位置。", ". Drag to swap sides." },
        {
            "從右邊丟出去，對方會從左邊接到球。",
            "Throw right to enter the other screen from the left."
        },
        {
            "從左邊丟回去，對方會從右邊接到球。",
            "Throw left to enter the other screen from the right."
        },
        {
            "目前沒有可用的區網位址，請先連上 Wi-Fi 或有線網路。",
            "Connect to Wi-Fi or Ethernet to get a local address."
        },
        { "未找到區網，按此重新搜尋", "No local network. Click to retry." },
        { "本機網路", "Network" },
        { "交換位置", "Swap sides" },
        { "依 PowerToys 排列", "Match PowerToys" },
        {
            "找不到兩台並排的電腦，可拖曳卡片手動排列。",
            "No side-by-side PCs found. Drag the cards to arrange them."
        },
        { "配對碼", "Code" },
        { "複製", "Copy" },
        { "已複製配對碼，請只交給另一台電腦。", "Code copied. Only share it with the other PC." },
        { "無法複製，可直接選取配對碼。", "Cannot copy. Select the code manually." },
        { "左機配對碼", "Left PC code" },
        { "右機 IP，可選填", "Right PC IP (optional)" },
        {
            "可留空。若一直等待，可填右機的 IPv4。貼上整組資料時只會取用斜線前的 IP。",
            "Optional. Enter the right IPv4 if pairing stalls. Only the address before the slash is used."
        },
        { "指定右機", "Set IP" },
        { "右機 IP（選填）", "Right IP (opt.)" },
        { "建立配對", "Create code" },
        { "試丟一球", "Test throw" },
        { "Wi-Fi  ·  範例", "Wi-Fi  ·  Example" },
        {
            "等待左機回應。若選錯位置，可直接點上方另一邊重新配對。",
            "Waiting for the left PC. Select the other side above to change roles."
        },
        {
            "本機在左邊。按「建立配對」，把完整配對碼交給右機。",
            "Left PC. Create a code and share it with the right PC."
        },
        {
            "本機在右邊。貼上左機產生的整組配對碼（含 IP 與斜線），按「加入配對」。",
            "Right PC. Paste the full code including the IP and slash, then select Join."
        },
        { "對方 IP", "Peer IP" },
        { "按「建立配對」取得連線資訊", "Select Create code for connection details." },
        { "中斷連線", "Disconnect" },
        { "加入配對", "Join" },
        {
            "可先試丟一球。按住飛來的雪球，往回甩再放手就能回傳。",
            "Try a throw. Grab the incoming ball and flick it back."
        },
        {
            "右機 IP 可留空。若兩台都建立了配對，請在右機改選「本機在右邊」。",
            "Right IP is optional. If both PCs made codes, choose This PC on right on the right PC."
        },
        {
            "若一直等不到回應，請把上方本機 IP 填到左機的「右機 IP」。",
            "Still waiting? Enter the IP above in the Right IP field on the left PC."
        },
        {
            "配對時先用 UDP，未連上會自動嘗試 TCP（連接埠 48762）。結束程式後配對碼失效。",
            "Uses UDP with TCP fallback on port 48762. The code expires when Snowfall exits."
        },
        {
            "已取出右機 IP，配對碼維持不變。兩台只需共用左機的配對碼。",
            "Right IP extracted. Both PCs use the original left PC code."
        },
        { "已清除指定的 IP，仍使用原本的配對碼。", "IP cleared. The original code still works." },
        {
            "已指定右機。兩台共用左機配對碼，請勿在右機另建配對。",
            "Right IP saved. Use the left PC code on both sides."
        },
        {
            "已指定右機，請確認右機輸入的是這台的完整配對碼。",
            "Right IP saved. Check the full code on the right PC."
        },
        { "請先選擇本機網路。", "Select a local network first." },
        {
            "UDP 48762 已被占用，請先結束重複執行的程式。",
            "UDP 48762 is busy. Close other instances."
        },
        {
            "無法使用選取的網路，請重新選擇本機 IP。",
            "Network unavailable. Select another local IP."
        },
        { "●   等待配對 · 雪景暫停", "●   Pairing · Paused" },
        { "●   等待配對", "●   Pairing" },
        { "●   本機已暫停", "●   Paused here" },
        { "●   對方已暫停", "●   Peer paused" },
        { "●   已連線 · ", "●   Online · " },
        {
            "同側由手機接球，請將手機換到另一側",
            "Move the phone to the other side to let this PC catch."
        },
        { "已送出 {0}    已接收 {1}", "Sent {0}    Received {1}" },
        { "    未確認 ", "    Pending " },
        {
            "配對成功。請按左下角「繼續雪景」恢復收發。",
            "Paired. Select Resume snow to start throwing."
        },
        { "請在另一台按「繼續雪景」恢復收發。", "Select Resume snow on the other PC." },
        { "試丟後可核對兩端的球徑和速度。", "Test a throw to compare size and speed." },
        {
            "{0}   {1}     直徑 {2:0.0} px     速度 {3:0.0} px/s     自轉 {4:0.0} rad/s",
            "{0}   {1}    Size {2:0.0} px    Speed {3:0.0} px/s    Spin {4:0.0} rad/s"
        },
        { "最近接收", "Last in" },
        { "最近送出", "Last out" },
        {
            "TCP 備援埠無法使用，目前使用 UDP。請確認兩台都選對網路。",
            "TCP fallback unavailable. Using UDP. Check the networks on both PCs."
        },
        {
            "尚未收到右機的配對請求。右機請選「本機在右邊」並加入。兩台更新後可自動改用 TCP。",
            "Waiting for the right PC. Choose This PC on right and join. Update both PCs for TCP fallback."
        },
        {
            "已指定右機，尚未配對。請核對右機 IP，或清空指定地址再試。",
            "Check the right IP or clear it and try again."
        },
        {
            "已接通 TCP，正在等左機驗證。請確認兩台都使用新版和同一組配對碼。",
            "TCP ready. Waiting for verification. Check both versions and pairing codes."
        },
        {
            "尚未收到左機回覆。請核對左機 IP、網卡及防火牆。兩台也可改用同一個虛擬區網。",
            "No reply from the left PC. Check its IP, adapter and firewall, or use a shared VPN."
        },
        { "重力控制已關閉", "Gravity controls off" },
        { "正在檢查加速度計…", "Checking accelerometer…" },
        {
            "未偵測到加速度計，可用下方手動控制",
            "No accelerometer. Use the manual controls below."
        },
        { "加速度計已連接，可輕輕傾斜或按回正校準", "Tilt to roll or reset to calibrate." },
        { "暫時沒有感測讀數，可用下方手動控制", "No recent readings. Use manual controls." },
        { "無法讀取加速度計，可用下方手動控制", "Cannot read sensor. Use manual controls." },
        { "左右傾斜", "Tilt" },
        {
            "向左時雪球會往左滾，向右時會往右滾。按回正可恢復水平",
            "Tilt to roll. Reset to return to level."
        },
        { "回正", "Reset" },
        {
            "將手動角度歸零，並把目前機身姿勢設為水平",
            "Clear manual tilt and calibrate the current angle as level."
        },
        { "水平", "Level" },
        { "左 ", "Left " },
        { "右 ", "Right " },
        { "雪景已暫停，繼續後可使用重力控制", "Resume snow to use tilt controls." },
        {
            "開啟重力控制後，可手動傾斜或搖動雪景",
            "Enable tilt controls to tilt or shake the scene."
        },
        {
            "缺少 datachannel.dll，請完整解壓縮 Windows x64 版。",
            "Missing datachannel.dll. Extract the full Windows x64 ZIP."
        },
        {
            "無法載入感測元件，請安裝或修復 Visual C++ v14 x64，並確認解壓完整。",
            "Cannot load motion support. Repair Visual C++ v14 x64 and extract all files."
        },
        {
            "感測元件格式或架構不符，請重新解壓縮 Windows x64 版。",
            "Incorrect motion library format. Extract the Windows x64 ZIP."
        },
        {
            "感測元件版本不相容，請從同一份 ZIP 重新解壓縮。",
            "Motion version mismatch. Extract all files from one ZIP."
        },
        {
            "重力連線未建立，請檢查區網與防火牆。仍可用觸控互丟。",
            "Check your network and firewall. Touch still works."
        },
        { "找不到網路，請先連上藍牙 PAN 或 Wi-Fi", "Connect to Wi-Fi or Bluetooth PAN." },
        { "藍牙", "Bluetooth" },
        { "點一下，交換手機與電腦的位置", "Swap phone and PC positions" },
        { "開啟後用相機掃碼", "Start to show QR code" },
        { "本次手機連線 QR 碼", "Session QR code" },
        { "選擇網路", "Network" },
        { "開啟連線", "Start link" },
        {
            "無法使用連接埠 48763，請確認網路仍已連線。",
            "Port 48763 unavailable. Check the network."
        },
        { "複製網址", "Copy URL" },
        { "已複製本次連線網址。", "Session link copied." },
        { "暫時無法複製，請再試一次。", "Cannot copy. Try again." },
        {
            "藍牙連線  ·  手機開啟藍牙網路共享或個人熱點，在 Windows 的藍牙裝置中加入手機的 PAN，接著選取上方的藍牙網路。也可以讓兩台連上同一個 Wi-Fi。",
            "For Bluetooth, enable tethering or Personal Hotspot, join the phone PAN in Windows, then choose Bluetooth above. Shared Wi-Fi also works."
        },
        { "手機已連線  ·  桌面暫停", "Phone linked · Paused" },
        { "重力連線  ·  送出 ", "Gravity · Sent " },
        { "已連線  ·  送出 ", "Linked · Sent " },
        { "  收到 ", "  Received " },
        { "等待手機掃碼", "Awaiting scan" },
        { "Android 與 iPhone", "Android and iPhone" },
        { "手機在右邊  ⇄", "Phone right  ⇄" },
        { "⇄  手機在左邊", "⇄  Phone left" },
        { "選擇本機網路", "Select a network" },
        { "按左下角「繼續雪景」即可互丟。", "Select Resume snow to start throwing." },
        {
            "電腦往右丟，手機往左丟回。手指沿著底部積雪滑動就能滾球。",
            "Throw right from the PC and left from the phone. Swipe the snow to roll."
        },
        {
            "電腦往左丟，手機往右丟回。手指沿著底部積雪滑動就能滾球。",
            "Throw left from the PC and right from the phone. Swipe the snow to roll."
        },
        {
            "用手機相機掃左邊的 QR 碼。開啟後讓頁面留在前景，就能互丟雪球。",
            "Scan the QR code with your phone. Keep the page open to throw."
        },
        {
            "選好網路後按「開啟連線」，手機掃碼就能進入雪景。一次連一支手機。",
            "Choose a network, select Start link and scan. One phone per session."
        },
        {
            "手機點「重力」開啟免登入 HTTPS 雪景。允許動作存取後，左右傾斜可滾球。",
            "Tap Gravity on your phone. Allow motion access, then tilt to roll."
        },
        {
            "僅在信任的網路使用。若無法連線，請檢查所選 IP 和 Windows 防火牆。",
            "Use a trusted network. Check your IP and Windows Firewall if needed."
        },
        {
            "用瀏覽器開啟雪景，免安裝。連線網址僅限本次使用，閒置 10 分鐘後關閉。",
            "No install. The browser link expires after 10 idle minutes."
        },
        { "閒置超過 10 分鐘，請重新開啟連線。", "Idle for 10 minutes. Start the link again." },
        { "請選擇藍牙個人區域網路或本機區網。", "Select Bluetooth PAN or a local network." },
        { "網路已中斷，請重新選擇本機網路。", "Disconnected. Select a network again." },
        { "3D 模組載入失敗，使用二維模式", "3D unavailable. Using 2D." },
        { "二維模式", "2D mode" },
        {
            "{0}   {1} FPS   雪 {2:N0}   水 {3:N0}   球 {4}",
            "{0}  {1} FPS  Snow {2:N0}  Water {3:N0}  Balls {4}"
        },
        { "流暢", "Fast" },
        { "自訂", "Custom" },
        { "準備降暴雪", "Storm coming" },
        { "請填區域網路或虛擬區網的 IPv4 位址。", "Enter a local or VPN IPv4 address." },
        {
            "這是本機的 IP。請貼上左邊那台電腦產生的配對碼。",
            "This IP is yours. Paste the code from the left PC."
        },
        {
            "請填右機「本機網路」顯示的 IPv4 位址。配對碼要在右機輸入。",
            "Enter the right PC IPv4. Paste the code on the right PC."
        },
        {
            "請貼上左機的完整配對碼，包含 IP 和 20 個英數字。",
            "Paste the full left code with its IP and 20 letters or digits."
        },
        {
            "請貼上左機的完整配對碼，包含 IP 和斜線。",
            "Paste the entire code including the IP and slash."
        },
        {
            "這是本機的配對碼。請在右機貼上左邊那台電腦產生的完整配對碼。",
            "This code is yours. Paste the left PC code on the right PC."
        },
        { "請填右邊那台電腦的 IP。", "Enter the right PC IP." },
        { "請選擇不同電腦的區網 IP。", "Select another PC on the LAN." },
        { "請先選擇左右位置。", "Choose a side first." },
        { "傳送失敗，請確認兩台的網路和 IP。", "Send failed. Check both networks and addresses." },
        {
            "兩邊選了相同位置。左機按「建立配對」，右機改選「本機在右邊」加入。",
            "Both chose the same side. Create on the left and join on the right."
        },
        {
            "收到連線請求，但配對碼不同。請在右機重新貼上左機目前的完整配對碼。",
            "Code mismatch. Paste the latest full left PC code on the right PC."
        },
        { "網路暫時無法使用，請確認連線。", "Network unavailable. Check your connection." },
        { "立即刮起暴風雪", "Start a blizzard" },
        { "先開啟暴風雪開關", "Enable blizzards first" },
        { "從日出開始放晴", "Start at sunrise" },
        { "先開啟太陽開關", "Enable sunlight first" },
        { "日照路徑預覽", "Sun path" },
        {
            "位置以螢幕左緣為起點。調整日出與日落位置可改變方向。",
            "Positions start at the left edge. Swap sunrise and sunset to reverse direction."
        },
        { "正午", "Noon" },
        { "垂直升降", "Vertical" },
        { "日出  →  日落", "Sunrise → Sunset" },
        { "日落  ←  日出", "Sunset ← Sunrise" },
        { "飄雪數量", "Snowflakes" },
        { "畫面中一般雪花的數量", "Number of flakes on screen." },
        { " 顆", " flakes" },
        { "飄落速度", "Fall speed" },
        { "調整一般雪花的下落速度", "How fast flakes drift down." },
        { "雪花大小", "Flake size" },
        { "只調整雪花的外觀", "Changes appearance only." },
        { "積雪速度", "Buildup rate" },
        { "設為 0% 可只看飄雪", "Use 0% for falling snow only." },
        { "積雪上限", "Snow depth" },
        { "調整一般視窗與桌面可堆積的高度", "Maximum depth on windows and the desktop." },
        { "工作列預覽積雪", "Taskbar previews" },
        { "偵測滑鼠停留時出現的預覽視窗", "Let snow settle on preview windows." },
        { "關閉會立即停風，自動輪替時也會跳過暴風雪", "Turn off to stop wind and skip storms." },
        {
            "只輪替已開啟的天氣，關閉後可用下方按鈕手動切換",
            "Cycle enabled weather or switch manually below."
        },
        { "暴風雪時長", "Storm duration" },
        { "控制每一場暴風雪的持續時間", "How long each blizzard lasts." },
        { " 秒", " s" },
        { "一般飄雪時長", "Calm duration" },
        { "每一輪天氣開始前的飄雪時間", "Time between weather cycles." },
        { "陣風速度", "Gust speed" },
        { "調整風帶裡斜飛的雪粉，不加快積雪", "Wind speed without extra buildup." },
        { "飛雪密度", "Blowing snow" },
        { "調整風帶內的視覺密度，不加快積雪", "Visual density without extra buildup." },
        { "風帶寬度", "Storm width" },
        { "調整暴風雪影響的範圍", "Width of the storm area." },
        { "同時增強風勢與局部降雪量", "Stronger wind and heavier local snow." },
        { "關閉後停止日照與加熱", "Turn off to stop sunlight and heat." },
        { "關閉後清除積水，雪仍會消融", "Turn off to clear water. Snow still melts." },
        { "日出位置", "Sunrise" },
        { "從螢幕左緣算起，調高可向右移", "Distance from the left edge." },
        { "日落位置", "Sunset" },
        { "小於日出位置時，太陽由右向左走", "Set below sunrise to travel right to left." },
        { "正午高度", "Noon height" },
        { "從螢幕底部往上量的最高點", "Peak height above the bottom." },
        { "晴天時長", "Day length" },
        { "從日出到日落的時間", "Time from sunrise to sunset." },
        { "融雪速度", "Melt rate" },
        { "調整日照下雪堆與雪球消融的速度", "How quickly sunlight melts snow." },
        { "靠近太陽加熱", "Near-sun heat" },
        { "拿起雪球靠近太陽時的額外熱度", "Extra heat for balls near the sun." },
        { "水滴大小", "Drop size" },
        { "調整融水聚成水滴的大小", "Size of meltwater droplets." },
        { "排水速度", "Drain speed" },
        { "積水沿雪面流動，從兩側底角排出", "Water drains at both bottom corners." },
        { "水面高度上限", "Water depth" },
        { "僅二維模式限制底部可見的水深", "Visible water limit in 2D only." },
        { "融水不透明度", "Water opacity" },
        { "降低水滴與水流對畫面的遮擋", "Lower for less visible water." },
        { "搖動視窗甩雪", "Shake windows" },
        {
            "抓住標題列快速左右搖，換向越快，積雪和雪球飛得越遠",
            "Shake the title bar to fling snow. Faster reversals throw it farther."
        },
        {
            "使用加速度計感應傾斜與晃動，也能手動控制",
            "Tilt or shake using a sensor or manual controls."
        },
        { "重力靈敏度", "Sensitivity" },
        { "控制感測反應與「搖一下」的力度", "Tilt response and shake strength." },
        { "按住拖曳，放開就能丟出", "Hold to pick up, release to throw." },
        { "重力", "Gravity" },
        { "調整雪球、碎雪和水滴的下落加速度", "Acceleration of balls, fragments and water." },
        { "滾動阻力", "Rolling resistance" },
        { "數值越高，雪球越快停下來", "Higher values stop balls sooner." },
        { "碎裂門檻", "Break threshold" },
        { "調整落地、撞牆和雪球互撞的碎裂難度", "Resistance to ground, wall and ball impacts." },
        { "滾球半徑上限", "Roll radius" },
        { "控制直接滾雪時能長到多大", "Maximum radius when rolling snow." },
        { "拋擲力道", "Throw strength" },
        { "調整放開滑鼠時的初速度", "Speed when releasing a ball." },
        { "大小雪球融合", "Merge balls" },
        { "大球緩慢碰到小球時吸收小球", "Larger balls absorb smaller ones on gentle contact." },
        {
            "關閉會回到 2D 並關閉試驗場，兩種模式的積雪分開計算",
            "Off switches to 2D and closes the lab. Switching resets snow."
        },
        { "流暢優先", "Performance mode" },
        {
            "依桌面寬度使用 7–12 px 雪粒，景深 36 px，每步求解 2 次。切換會重新積雪",
            "7–12 px spacing by desktop width, 36 px depth, two iterations. Switching resets snow."
        },
        { "雪粒間距", "Particle spacing" },
        { "間距越小，粒子越細。改動會重建場景", "Smaller particles at lower values. Resets snow." },
        { "桌面景深", "Scene depth" },
        { "前後方向的空間。改動會重建場景", "Front to back. Resets snow." },
        { "求解次數", "Iterations" },
        { "每次物理更新中校正水壓與接觸的次數", "Pressure and contact corrections per step." },
        { " 次", " passes" },
        { "雪粒黏結力", "Cohesion" },
        { "增強相鄰雪粒結團的傾向", "How strongly grains stick together." },
        { "水的黏滯度", "Viscosity" },
        { "調高會減弱粒子之間的相對運動", "Higher values resist relative motion." },
        { "螢幕位置", "Position" },
        { "自動、左邊或右邊", "Auto, left or right" },
    };
}
