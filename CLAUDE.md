# 桌寵專案（DesktopPet）

Windows 桌面寵物。角色是長髮、戴眼鏡、穿黑色帽 T 和軍綠工作褲的豬耳朵小人，有捲尾巴。

## 先讀這些文件
- `docs/構想.md`：功能構想與分期（MVP → 基本體驗 → 加分功能）
- `docs/狀態機.md`：狀態、觸發條件、轉換規則。**改行為前先更新這份**
- `docs/美術規格.md`：sprite 尺寸、格數、基準點、檔名規則

## 技術選擇
- C# + WPF，.NET 8，只支援 Windows
- 透明無邊框視窗：`WindowStyle=None`、`AllowsTransparency=True`、`Topmost=True`、`ShowInTaskbar=False`
- 系統匣：`System.Windows.Forms.NotifyIcon`（專案開 `UseWindowsForms`）
- 閒置偵測：Win32 `GetLastInputInfo`
- 工作區（扣掉工作列的範圍）：`SystemParameters.WorkArea`；多螢幕時用 `Screen.AllScreens`
- 建置：`dotnet build src/DesktopPet/DesktopPet.csproj`，執行 `src/DesktopPet/bin/Debug/net8.0-windows/DesktopPet.exe`
  - `assets/sprites/**` 和 `config/settings.json` 會在建置時複製到輸出資料夾，改了素材要重新 build
  - 只能開一隻（Mutex），重新執行前要先從右鍵選單或系統匣「離開」
  - 測試某個狀態：`DesktopPet.exe --state drive`（第一次落地後直接切過去，狀態名稱同 `PetState`，不分大小寫；`--state focus` 會開始番茄鐘）
  - 測試食物工具箱：`DesktopPet.exe --foodbox`（啟動時直接顯示工具箱，不用從系統匣叫出來）
- 打包：`powershell -ExecutionPolicy Bypass -File tools/publish.ps1 -Version x.y.z` → `dist/DesktopPet-win-x64.zip`（self-contained 單一 exe，約 63 MB）
- GitHub：公開 repo https://github.com/ssking1999/desktop-pet ，授權為保留所有權利（見 LICENSE）
  - commit 作者用 noreply 信箱（已設在 repo 的 git config），不要用私人信箱
  - 發新版：改版號 → 打包 → `gh release create vX.Y.Z dist/DesktopPet-win-x64.zip --title ... --notes ...`
  - 打包前要先關掉正在跑的桌寵，否則 dist/ 會被鎖住

## 專案結構
```
assets/raw/          原始設計圖（不直接給程式用）
assets/sprites/<狀態>/000.png...  每個狀態一個資料夾，透明 PNG 連續編號
assets/sounds/       音效
tools/               切圖、去背腳本（slice-sprites.ps1 + SpriteSlicer.cs + slice-config.json）
src/DesktopPet/
  Core/              狀態機、動畫播放器、物理（重力、落地）
  Behaviors/         每個狀態一個類別（IdleBehavior、CrawlBehavior...）
  Services/          系統匣、設定、閒置偵測、螢幕資訊
config/settings.json 使用者設定（預設值）
```

## 規則
- 新增狀態時，同時更新 `docs/狀態機.md`、`assets/sprites/<狀態>/` 和 `Behaviors/`
- 數值（速度、時間、尺寸）一律放 `config/settings.json`，不要寫死在程式裡
- 所有座標以「角色腳底中心」為基準點，詳見 `docs/美術規格.md`
- 座標單位：`Pet.X/Y`、速度、工作區都是**實體像素**（Per-Monitor V2）；設定檔的數值是 DIP，Behavior 裡要用 `pet.Px(值)` 換算；視窗內部（Canvas）是 DIP，用 `_windowScale` 換算
- 視窗是角色大小的 1.6×1.5 倍（留空間給特效），用 `SetWindowPos` 定位；透明處靠 `WS_EX_TRANSPARENT` 點穿，每幀依 sprite alpha 切換
- 動畫用 `DispatcherTimer` 或 `CompositionTarget.Rendering` 驅動，目標 30 FPS；閒置時降低更新頻率以省 CPU
- 文件與註解用繁體中文
- 開發環境：.NET 8 SDK 8.0.428（含 WindowsDesktop 執行環境，可建 WPF）；沒有 Python
- 工具腳本用 PowerShell 5.1 + 內嵌 C#（System.Drawing）
  - 腳本含中文，存檔必須是 **UTF-8 with BOM**，否則 PowerShell 5.1 會讀成亂碼
- 切圖：`powershell -ExecutionPolicy Bypass -File tools/slice-sprites.ps1 [-Preview 路徑] [-DebugCrops 路徑]`，參數在 `tools/slice-config.json`
- 素材不要帶真實品牌的商標（repo 是公開的）：開車圖的車標用 `tools/patch-car-logo.ps1` 蓋成豬鼻子
- 音效：`powershell -ExecutionPolicy Bypass -File tools/make-sounds.ps1 [-Force]` 合成暫用音效到 `assets/sounds/`（不加 -Force 不會覆蓋已有檔案，避免蓋掉真人錄音）；程式找不到某個 .wav 就安靜略過
