# 家用 IoT 設備管理系統（HomeDeviceManage）

[![CI](https://github.com/rolenzoLee/HomeDeviceManageMVC_NET100/actions/workflows/ci.yml/badge.svg)](https://github.com/rolenzoLee/HomeDeviceManageMVC_NET100/actions/workflows/ci.yml)

以 ASP.NET Core MVC（.NET 10）開發的家用設備管理系統。透過 **Home Assistant REST API** 取得家中感測器（DHT 溫濕度、PM2.5、開關、RTSP 攝影機）與網路設備的即時狀態，並提供設備、樓層、房間的集中管理介面。

> 這是一個以完整軟體生命週期（需求分析 → 設計 → 實作 → 測試 → 驗收 → 維護）為目標的個人專案。

## 功能

| 狀態 | 功能 |
| --- | --- |
| ✅ | 設備清單與搜尋（名稱 / 類型 / 連線狀態 / 樓層 / 房間） |
| ✅ | 設備新增、編輯、軟刪除、詳細頁；同房間名稱唯一（不分大小寫） |
| ✅ | 設備異動稽核紀錄（DeviceLog，記錄變動欄位與操作者） |
| ✅ | 登入驗證（IAP 簽章 token，預設所有頁面都要登入） |
| ✅ | 從 Home Assistant 讀取設備狀態（在線 / 離線 / 未知） |
| ✅ | 資料庫持久化（EF Core + PostgreSQL，Migration 與樓層房間 Seed） |
| ✅ | 網路拓樸樹狀圖（依上游設備 / 埠組成，顯示 LAN 網段、IP 與連線狀態） |
| ⏳ | 樓層 / 房間管理 |
| ⏳ | 智慧開關控制（功能開關 `Features:AllowSwitchControl` 已預留） |

圖例：✅ 完成　🚧 進行中　⏳ 規劃中

## 技術棧

- **後端**：ASP.NET Core MVC, .NET 10, C#
- **前端**：Razor Views, Bootstrap 5
- **資料**：EF Core 10、PostgreSQL 17（Npgsql）、Docker Compose（本機資料庫）
- **整合**：Home Assistant REST API
- **測試**：xUnit v3、NSubstitute、Shouldly、WebApplicationFactory、Testcontainers（PostgreSQL）、Microsoft.Testing.Platform 覆蓋率
- **CI/CD**：GitHub Actions（每次 push / PR 自動建置、測試、驗證 Docker 映像；main 通過後自動部署 staging，核准後部署 prod）
- **部署**：Docker、Google Cloud Run、Cloud SQL for PostgreSQL、Cloud Build、Artifact Registry、Secret Manager、IAP（見 [docs/deploy-gcp.md](docs/deploy-gcp.md)）
- **費用防護**：預算 → Pub/Sub → Cloud Run（Python），本月實付超過上限自動停止 Cloud SQL（見 [docs/cost-guard.md](docs/cost-guard.md)）

## 系統架構

分層架構（依賴方向只往內，Core 不依賴任何框架或資料庫）：

```
HomeDeviceManageMVC_NET100 (Web)   Controllers、Views、ViewModels、Program.cs
        │  參考
        ├──────────────► HomeDevice.Core            實體、列舉、DTO、介面、DeviceService、ServiceResult
        │                       ▲
        └──► HomeDevice.Infrastructure ──┘           AppDbContext、EF 設定、Migration、Repository、HA 用戶端
                     │
                     ├──► PostgreSQL
                     └──► Home Assistant REST API ──► 感測器 / 開關 / 攝影機
```

- 感測讀值不寫入資料庫；HA 來源的設備每次查詢時以 HA 即時狀態呈現，HA 無法連線時顯示資料庫中最後已知的狀態。
- 驗證錯誤以 `ServiceResult`（欄位 → 訊息）回傳，不用例外控制流程；資料庫唯一索引是最後一道防線（處理同時寫入的競態）。
- 軟刪除以 EF 全域查詢篩選實作；「同房間名稱唯一」是只涵蓋未刪除資料的部分唯一索引。
- 資料庫供應商只在 `AddInfrastructure` 決定，其餘供應商相關細節集中在 `DatabaseProviderConventions`。

## 專案結構

```
compose.yaml                               本機開發用 PostgreSQL
Dockerfile / cloudbuild.yaml               容器映像（web、migrator）與 Cloud Build 設定
deploy/                                    容器進入點與部署腳本
docs/deploy-gcp.md                         GCP 部署架構與步驟
docs/cost-guard.md                         費用自動煞車的設計與演練
ops/cost-guard/                            費用自動煞車服務（Python）與單元測試
src/HomeDeviceManageMVC_NET100/            Web（MVC）
src/HomeDevice.Core/                       核心：實體、介面、商業邏輯
src/HomeDevice.Infrastructure/             EF Core、Migrations、Repository、HA 用戶端
tests/HomeDeviceManage.UnitTests/          單元測試（DeviceService 規則、HA 用戶端；以 fake 取代資料庫）
tests/HomeDeviceManage.IntegrationTests/   整合測試（Testcontainers PostgreSQL：Repository 與完整 HTTP 流程）
```

## 快速開始

需求：[.NET 10 SDK](https://dotnet.microsoft.com/download)、[Docker Desktop](https://www.docker.com/products/docker-desktop/)

```powershell
git clone https://github.com/rolenzoLee/HomeDeviceManageMVC_NET100.git
cd HomeDeviceManageMVC_NET100
docker compose up -d          # 啟動本機 PostgreSQL
dotnet tool restore           # 安裝 dotnet-ef 等本機工具
dotnet run --project src/HomeDeviceManageMVC_NET100
```

開發環境啟動時會自動套用 Migration（建立資料表並寫入樓層 / 房間）。本機連線字串在 `appsettings.Development.json`（只供本機 Docker 使用）；雲端環境用環境變數 `ConnectionStrings__Default` 提供。

### 資料庫 Migration

```powershell
dotnet ef migrations add <名稱> --project src/HomeDevice.Infrastructure --startup-project src/HomeDeviceManageMVC_NET100 --output-dir Migrations
dotnet ef database update --project src/HomeDevice.Infrastructure --startup-project src/HomeDeviceManageMVC_NET100
```

開啟 <https://localhost:7152>（或 <http://localhost:5229>）。

### 設定 Home Assistant（機密不要提交）

用 .NET User Secrets 存放 Token，不要寫進 `appsettings.json`：

```powershell
dotnet user-secrets init
dotnet user-secrets set "HomeAssistant:BaseUrl" "http://homeassistant.local:8123/"
dotnet user-secrets set "HomeAssistant:AccessToken" "<你的 Long-Lived Access Token>"
```

### 以容器執行

```powershell
docker build --target web -t hdm-web .
docker build --target migrator -t hdm-migrator .
```

`migrator` 是 EF Core migrations bundle，以環境變數 `ConnectionStrings__Default` 連線並套用 Migration；`web` 監聽 8080。雲端部署方式見 [docs/deploy-gcp.md](docs/deploy-gcp.md)。

## 測試

```powershell
dotnet test
```

整合測試以 Testcontainers 自動啟動 PostgreSQL 容器，執行前需先開啟 Docker Desktop。

費用煞車服務的測試：`cd ops/cost-guard && pip install -r requirements-dev.txt && python -m pytest`。

### 覆蓋率報告

```powershell
dotnet tool restore
Remove-Item -Recurse -Force TestResults, coveragereport -ErrorAction SilentlyContinue
dotnet test --solution HomeDeviceManageMVC_NET100.slnx --coverage --coverage-output-format cobertura
dotnet reportgenerator -reports:"TestResults/*.cobertura.xml" -targetdir:coveragereport -reporttypes:"Html;TextSummary" -assemblyfilters:"+HomeDeviceManageMVC_NET100;+HomeDevice.Core;+HomeDevice.Infrastructure" -classfilters:"-AspNetCoreGeneratedDocument.*;-HomeDevice.Infrastructure.Migrations.*"
```

產生的報告在 `coveragereport/index.html`，摘要在 `coveragereport/Summary.txt`。

> 不要加 `--coverage-output <固定檔名>`：兩個測試專案都會寫到方案根目錄的 `TestResults/`，固定檔名會讓後跑的專案覆蓋前一個，報告只剩一半。不指定時每個專案各產生一個 `<guid>.cobertura.xml`，由 ReportGenerator 合併。先清掉舊的 `TestResults/` 以免混入上次結果。

### 測試慣例

- 命名：`方法_情境_預期結果`，例如 `SearchAsync_HaUnavailable_ReturnsDevicesWithUnknownStatus`
- 每個測試依 Arrange / Act / Assert 三段撰寫
- 單元測試不連外部服務；HA 以 NSubstitute 或 `StubHttpMessageHandler` 替換
- 整合測試以 `ConfigureTestServices` 換掉 HA，資料庫連到 Testcontainers 的獨立資料庫（每個測試一個），不會連到真實的 Home Assistant

## 開發流程

- `main` 分支永遠保持可建置；新功能開 `feature/<簡述>` 分支，透過 Pull Request 合併，CI 通過才合併。
- Commit 訊息採 [Conventional Commits](https://www.conventionalcommits.org/)：`feat:`、`fix:`、`docs:`、`test:`、`refactor:`、`ci:`。
- 需求與缺陷以 GitHub Issues 管理，PR 描述寫 `Closes #編號` 自動關聯。

## 授權

MIT
