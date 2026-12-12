# 桌寵 Desktop Pet

住在 Windows 工作列上的小豬桌寵。平常坐著發呆、自己爬來爬去；用滑鼠抓起來會掙扎，放開會掉下來；你太久沒碰電腦，它就趴下睡著。

![五個狀態：待機、爬行、拖曳、睡覺、肚子餓](docs/images/preview.png)

## 下載與安裝

1. 到 [Releases](../../releases/latest) 下載 `DesktopPet-win-x64.zip`
2. 解壓縮到任意資料夾（例如 `文件\DesktopPet`）
3. 執行 `DesktopPet.exe`

不需要另外安裝 .NET。只支援 Windows 10 / 11（64 位元）。

> 第一次執行時 Windows 可能跳出「Windows 已保護您的電腦」（SmartScreen），因為這個程式沒有付費的程式碼簽章。點「其他資訊」→「仍要執行」即可。

## 怎麼玩

| 操作 | 反應 |
|---|---|
| 左鍵拖曳 | 抓起來，會「GoGi~」一聲掙扎；放開會掉下去，用力甩可以把它丟出去 |
| 左鍵點一下 | 嚇一跳「!!」，原地跳一下 |
| 左鍵點睡著的它 | 叫醒 |
| 右鍵 | 選單：餵食、睡覺／叫醒、離開 |
| 系統匣圖示 | 右鍵：顯示／隱藏、餵食、睡覺／叫醒、開機時自動啟動、開啟設定檔、離開；雙擊：顯示／隱藏 |

- 只有點在角色身上才算數，角色旁邊的透明地方可以直接點到後面的視窗
- 可以把它拖到其他螢幕，支援不同的螢幕縮放比例

- 每隔 10 分鐘它會肚子餓，摸著肚子喊「我想吃相演」，從右鍵或系統匣選「餵食」它才會好
- 你 60 分鐘沒碰鍵盤滑鼠，它會睡著；你一動它就醒
- 深夜（23:30～07:00）它會自己去睡，要點它才會醒
- 只能同時開一隻

## 設定

從系統匣選單點「開啟設定檔…」（或用記事本打開 `config\settings.json`），改完存檔就會立刻套用，不用重開。格式寫錯時會維持原本的設定。

| 設定 | 說明 | 預設 |
|---|---|---|
| `display.size` | 角色大小（像素） | 128 |
| `display.showShadow` | 顯示地上的影子 | true |
| `behavior.crawlSpeedPxPerSec` | 爬行速度 | 40 |
| `behavior.idleMinSeconds` / `idleMaxSeconds` | 每次發呆多久才去爬 | 5～20 秒 |
| `behavior.sleepAfterSeconds` | 你多久沒操作它就睡 | 3600 秒（60 分鐘） |
| `behavior.nightStart` / `nightEnd` | 深夜時段，設成一樣就停用 | 23:30～07:00 |
| `behavior.hungerIntervalMinutes` | 醒著多久會肚子餓（分鐘） | 10 |
| `behavior.hungerText` | 肚子餓時說的話 | 我想吃相演 |
| `physics.gravityPxPerSec2` | 重力 | 2400 |

## 已知限制

- 目前每個動作只有一張圖，動畫比較陽春，之後會補上連續動作
- 「開機時自動啟動」記錄的是目前 exe 的位置，搬移資料夾後要重新勾選

## 從原始碼建置

需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```powershell
dotnet build src/DesktopPet/DesktopPet.csproj
# 打包成 dist/DesktopPet-win-x64.zip
powershell -ExecutionPolicy Bypass -File tools/publish.ps1
```

專案結構與設計文件見 [CLAUDE.md](CLAUDE.md) 和 [docs/](docs/)。

## 授權

保留所有權利，詳見 [LICENSE](LICENSE)。可以免費下載使用，但未經同意不得修改、再發佈或將角色用於其他用途。角色形象取材自真實人物，已取得本人同意。
