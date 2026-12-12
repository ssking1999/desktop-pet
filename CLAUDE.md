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
- 發佈：`dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`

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
- 動畫用 `DispatcherTimer` 或 `CompositionTarget.Rendering` 驅動，目標 30 FPS；閒置時降低更新頻率以省 CPU
- 文件與註解用繁體中文
- 開發環境：.NET 8 SDK 8.0.428（含 WindowsDesktop 執行環境，可建 WPF）；沒有 Python
- 工具腳本用 PowerShell 5.1 + 內嵌 C#（System.Drawing）
  - 腳本含中文，存檔必須是 **UTF-8 with BOM**，否則 PowerShell 5.1 會讀成亂碼
- 切圖：`powershell -ExecutionPolicy Bypass -File tools/slice-sprites.ps1 [-Preview 路徑] [-DebugCrops 路徑]`，參數在 `tools/slice-config.json`
