# 家用 IoT 設備管理系統（HomeDeviceManage）

![CI](https://github.com/<你的帳號>/<repo 名稱>/actions/workflows/ci.yml/badge.svg)

以 ASP.NET Core MVC（.NET 10）開發的家用設備管理系統。透過 **Home Assistant REST API** 取得家中感測器（DHT 溫濕度、PM2.5、開關、RTSP 攝影機）與網路設備的即時狀態，並提供設備、樓層、房間的集中管理介面。

> 這是一個以完整軟體生命週期（需求分析 → 設計 → 實作 → 測試 → 驗收 → 維護）為目標的個人專案。

## 功能

| 狀態 | 功能 |
| --- | --- |
| 🚧 | 設備清單與搜尋（名稱 / 類型 / 連線狀態） |
| 🚧 | 新增設備、軟刪除、同房間名稱唯一 |
| 🚧 | 從 Home Assistant 讀取設備狀態（Online / Offline / Unknown） |
| ⏳ | 樓層 / 房間管理 |
| ⏳ | 資料庫持久化（EF Core） |

圖例：✅ 完成　🚧 進行中　⏳ 規劃中

## 技術棧

- **後端**：ASP.NET Core MVC, .NET 10, C#
- **前端**：Razor Views, Bootstrap 5
- **整合**：Home Assistant REST API
- **測試**：xUnit v3、NSubstitute、Shouldly、WebApplicationFactory、Microsoft.Testing.Platform 覆蓋率
- **CI**：GitHub Actions（每次 push / PR 自動建置與測試）

## 系統架構

```
瀏覽器 ──► ASP.NET Core MVC ──► 設備服務 ──► 設備儲存庫（目前為記憶體，規劃改 EF Core）
                                   │
                                   └──► Home Assistant REST API ──► 感測器 / 開關 / 攝影機
```

感測讀值不寫入資料庫，每次由 Home Assistant 即時取得。

## 專案結構

```
.github/workflows/ci.yml                  GitHub Actions CI
Controllers/                              MVC 控制器
Models/Device/                            設備模型與 ViewModel
Services/Devices/                         設備服務（查詢、新增、軟刪除、狀態判斷）
Services/HomeAssistant/                   HA REST API 用戶端
tests/HomeDeviceManage.UnitTests/         單元測試（xUnit v3 + NSubstitute + Shouldly）
tests/HomeDeviceManage.IntegrationTests/  整合測試（WebApplicationFactory）
```

## 快速開始

需求：[.NET 10 SDK](https://dotnet.microsoft.com/download)

```powershell
git clone https://github.com/<你的帳號>/<repo 名稱>.git
cd <repo 名稱>
dotnet run --project HomeDeviceManageMVC_NET100.csproj
```

開啟 <https://localhost:7152>（或 <http://localhost:5229>）。

### 設定 Home Assistant（機密不要提交）

用 .NET User Secrets 存放 Token，不要寫進 `appsettings.json`：

```powershell
dotnet user-secrets init
dotnet user-secrets set "HomeAssistant:BaseUrl" "http://homeassistant.local:8123/"
dotnet user-secrets set "HomeAssistant:AccessToken" "<你的 Long-Lived Access Token>"
```

## 測試

```powershell
dotnet test
```

### 覆蓋率報告

```powershell
dotnet tool restore
Remove-Item -Recurse -Force TestResults, coveragereport -ErrorAction SilentlyContinue
dotnet test --solution HomeDeviceManageMVC_NET100.slnx --coverage --coverage-output-format cobertura
dotnet reportgenerator -reports:"TestResults/*.cobertura.xml" -targetdir:coveragereport -reporttypes:"Html;TextSummary" -assemblyfilters:"+HomeDeviceManageMVC_NET100" -classfilters:"-AspNetCoreGeneratedDocument.*"
```

產生的報告在 `coveragereport/index.html`，摘要在 `coveragereport/Summary.txt`。

> 不要加 `--coverage-output <固定檔名>`：兩個測試專案都會寫到方案根目錄的 `TestResults/`，固定檔名會讓後跑的專案覆蓋前一個，報告只剩一半。不指定時每個專案各產生一個 `<guid>.cobertura.xml`，由 ReportGenerator 合併。先清掉舊的 `TestResults/` 以免混入上次結果。

### 測試慣例

- 命名：`方法_情境_預期結果`，例如 `SearchAsync_HaUnavailable_ReturnsDevicesWithUnknownStatus`
- 每個測試依 Arrange / Act / Assert 三段撰寫
- 單元測試不連外部服務；HA 以 NSubstitute 或 `StubHttpMessageHandler` 替換
- 整合測試以 `ConfigureTestServices` 換掉 HA 與資料儲存，不會連到真實的 Home Assistant

## 開發流程

- `main` 分支永遠保持可建置；新功能開 `feature/<簡述>` 分支，透過 Pull Request 合併，CI 通過才合併。
- Commit 訊息採 [Conventional Commits](https://www.conventionalcommits.org/)：`feat:`、`fix:`、`docs:`、`test:`、`refactor:`、`ci:`。
- 需求與缺陷以 GitHub Issues 管理，PR 描述寫 `Closes #編號` 自動關聯。

## 授權

MIT
