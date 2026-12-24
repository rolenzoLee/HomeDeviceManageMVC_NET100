# 部署到 Google Cloud

網站以容器部署在 **Cloud Run**，資料庫用 **Cloud SQL for PostgreSQL**，只允許經 **IAP**（Google 帳號登入）的指定使用者存取。

```
GitHub repo ──► Cloud Build ──► Artifact Registry (web / migrator 映像)
                                     │
             ┌───────────────────────┴────────────────────┐
             ▼                                            ▼
  Cloud Run Job hdm-migrate-staging          Cloud Run 服務 hdm-staging ◄── IAP ◄── 使用者
  (EF Core migrations bundle)                (ASP.NET Core MVC)
             │                                            │
             └──────────── /cloudsql Unix socket ─────────┘
                                     ▼
                     Cloud SQL hdm-pg (PostgreSQL 17)
                     連線字串存在 Secret Manager
```

## 設計重點

| 項目 | 做法 | 原因 |
| --- | --- | --- |
| 映像 | 同一個 `Dockerfile` 兩個 target：`web`、`migrator` | 同一次建置的程式碼與 Migration 一定對得上 |
| Migration | `dotnet ef migrations bundle` 產生自包含執行檔，用 Cloud Run Job 執行 | 正式環境不在網站啟動時改結構；Job 跑在 GCP 內，連得到 Cloud SQL |
| 資料庫連線 | Cloud Run 內建 Cloud SQL 連線，`Host=/cloudsql/<實例連線名稱>` | 不開公開 IP 白名單、不用自己跑 Auth Proxy |
| 機密 | 連線字串放 Secret Manager，以 `ConnectionStrings__Default` 注入 | repo 與映像內都沒有密碼 |
| 存取控制 | IAP + 自訂 OAuth 用戶端，只授權指定帳號；網站再驗證 IAP 的簽章 token | 登入交給 Google 處理；兩層各自把關，任何一層設定錯誤時還有另一層 |
| 權限 | 建置與執行各用專屬服務帳戶（`hdm-builder`、`hdm-run-staging`），只給需要的角色 | 最小權限 |
| 成本 | `db-f1-micro`、`--edition=ENTERPRISE`、Cloud Run `min-instances=0` | 試用額度內可負擔；PG16 以上不指定 edition 會預設昂貴的 Enterprise Plus |

## 自動部署（GitHub Actions）

`.github/workflows/cd.yml`：`main` 有新 commit 且 CI 通過後自動執行。

```
CI 通過 ──► build：Cloud Build 建置 web / migrator 映像（tag = commit SHA）
              │
              ▼
          deploy-staging：Migration Job → 部署 hdm-staging（自動）
              │
              ▼
          deploy-prod：等待 production 環境核准 → Migration Job → 部署 hdm-prod
```

- **建置一次、部署兩次**：staging 與 prod 用同一個映像 tag，prod 跑的就是 staging 驗證過的版本。
- **免金鑰**：以 Workload Identity Federation 用 GitHub OIDC token 換取 GCP 短效憑證；provider 的條件只接受本 repo（以 `repository_id` 判斷）的 `main` 分支。
- **部署帳戶分開**：
  - `hdm-deployer`：Cloud Build 建置，並只能更新 staging 的服務與 Migration Job。
  - `hdm-deployer-prod`：只能更新 prod 的服務與 Migration Job，而且只有 GitHub `production` 環境的工作能使用。GitHub 在核准後才簽發該環境的 token，所以 GCP 也會要求先核准。
- 部署只換映像（`--image`），其餘設定（Cloud SQL、Secret、IAP、環境變數）沿用服務現有設定。
- **核准**：GitHub → Settings → Environments → `production` 設 Required reviewers。

手動部署（例如 Cloud Shell 測試）仍可用 `sh deploy/deploy-staging.sh`。

## 一次性建置的 GCP 資源

以下指令只需執行一次（已完成），保留作為紀錄與重建依據。專案 `home-device-manage`、區域 `asia-east1`。

```bash
P=home-device-manage; R=asia-east1

# API
gcloud services enable run.googleapis.com artifactregistry.googleapis.com cloudbuild.googleapis.com \
  secretmanager.googleapis.com sqladmin.googleapis.com iap.googleapis.com

# Cloud SQL：一個實例，staging / prod 各一個資料庫與使用者
gcloud sql instances create hdm-pg --database-version=POSTGRES_17 --edition=ENTERPRISE \
  --tier=db-f1-micro --region=$R --availability-type=zonal
gcloud sql databases create homedevice_staging --instance=hdm-pg
# 密碼隨機產生，只寫進 Secret Manager，不印出、不落地
PW=$(openssl rand -hex 24)
gcloud sql users create hdm_staging --instance=hdm-pg --password="$PW"
printf 'Host=/cloudsql/%s:%s:hdm-pg;Database=homedevice_staging;Username=hdm_staging;Password=%s' "$P" "$R" "$PW" \
  | gcloud secrets create db-conn-staging --data-file=-
unset PW

# Artifact Registry
gcloud artifacts repositories create hdm --repository-format=docker --location=$R

# 建置用服務帳戶（專案沒有預設 Compute SA，Cloud Build 必須指定）
gcloud iam service-accounts create hdm-builder
for ROLE in roles/artifactregistry.writer roles/logging.logWriter roles/storage.objectViewer; do
  gcloud projects add-iam-policy-binding $P --member=serviceAccount:hdm-builder@$P.iam.gserviceaccount.com --role=$ROLE --condition=None
done

# 執行用服務帳戶
gcloud iam service-accounts create hdm-run-staging
gcloud projects add-iam-policy-binding $P --member=serviceAccount:hdm-run-staging@$P.iam.gserviceaccount.com \
  --role=roles/cloudsql.client --condition=None
gcloud secrets add-iam-policy-binding db-conn-staging \
  --member=serviceAccount:hdm-run-staging@$P.iam.gserviceaccount.com --role=roles/secretmanager.secretAccessor
```

### prod 與 CD 用的資源

prod 與 staging 同樣做法（`hdm-run-prod`、`hdm-migrate-prod`、`hdm-prod`，`ASPNETCORE_ENVIRONMENT=Production`，`--max-instances=2`）。

```bash
REPO=rolenzoLee/HomeDeviceManageMVC_NET100; PN=316563436675
D=hdm-deployer@$P.iam.gserviceaccount.com

# Workload Identity Federation：只信任本 repo 的 GitHub Actions token
gcloud iam workload-identity-pools create github --location=global
gcloud iam workload-identity-pools providers create-oidc github-oidc --location=global --workload-identity-pool=github \
  --issuer-uri=https://token.actions.githubusercontent.com \
  --attribute-mapping="google.subject=assertion.sub,attribute.repository=assertion.repository,attribute.ref=assertion.ref,attribute.deploy_env=assertion.sub.endsWith(':environment:production') ? 'production' : 'other'" \
  --attribute-condition="assertion.repository_id=='1491268521' && assertion.ref=='refs/heads/main'"
POOL=principalSet://iam.googleapis.com/projects/$PN/locations/global/workloadIdentityPools/github

# 部署帳戶：建置與 staging
gcloud iam service-accounts create hdm-deployer
gcloud iam service-accounts add-iam-policy-binding $D --role=roles/iam.workloadIdentityUser \
  --member="$POOL/attribute.repository/$REPO"
for ROLE in roles/cloudbuild.builds.editor roles/run.viewer roles/serviceusage.serviceUsageConsumer roles/logging.viewer; do
  gcloud projects add-iam-policy-binding $P --member=serviceAccount:$D --role=$ROLE --condition=None
done
# 建置原始碼上傳用的專用 bucket（7 天後自動刪除）
gcloud storage buckets create gs://$P-cd-source --location=$R --uniform-bucket-level-access --public-access-prevention
gcloud storage buckets add-iam-policy-binding gs://$P-cd-source --member=serviceAccount:$D --role=roles/storage.admin
gcloud storage buckets add-iam-policy-binding gs://$P-cd-source --member=serviceAccount:hdm-builder@$P.iam.gserviceaccount.com --role=roles/storage.objectViewer
for SA in hdm-builder hdm-run-staging; do
  gcloud iam service-accounts add-iam-policy-binding $SA@$P.iam.gserviceaccount.com --member=serviceAccount:$D --role=roles/iam.serviceAccountUser
done
# 更新 Cloud Run Job / 服務時，Cloud Run 會以部署者身分確認映像存在
gcloud artifacts repositories add-iam-policy-binding hdm --location=$R --member=serviceAccount:$D --role=roles/artifactregistry.reader
# Cloud Run 的更新權限只給在個別服務 / Job 上，不給整個專案
gcloud run services add-iam-policy-binding hdm-staging --region=$R --member=serviceAccount:$D --role=roles/run.developer
gcloud run jobs add-iam-policy-binding hdm-migrate-staging --region=$R --member=serviceAccount:$D --role=roles/run.developer

# 部署帳戶：prod，只有 production 環境的 token 能使用
DP=hdm-deployer-prod@$P.iam.gserviceaccount.com
gcloud iam service-accounts create hdm-deployer-prod
gcloud iam service-accounts add-iam-policy-binding $DP --role=roles/iam.workloadIdentityUser \
  --member="$POOL/attribute.deploy_env/production"
gcloud run services add-iam-policy-binding hdm-prod --region=$R --member=serviceAccount:$DP --role=roles/run.developer
gcloud run jobs add-iam-policy-binding hdm-migrate-prod --region=$R --member=serviceAccount:$DP --role=roles/run.developer
gcloud iam service-accounts add-iam-policy-binding hdm-run-prod@$P.iam.gserviceaccount.com --member=serviceAccount:$DP --role=roles/iam.serviceAccountUser
gcloud artifacts repositories add-iam-policy-binding hdm --location=$R --member=serviceAccount:$DP --role=roles/artifactregistry.reader
for ROLE in roles/run.viewer roles/serviceusage.serviceUsageConsumer; do
  gcloud projects add-iam-policy-binding $P --member=serviceAccount:$DP --role=$ROLE --condition=None
done
```

### IAP

```bash
gcloud run services update hdm-staging --region=$R --iap
gcloud iap web add-iam-policy-binding --resource-type=cloud-run --service=hdm-staging --region=$R \
  --member=user:<允許的 Google 帳號> --role=roles/iap.httpsResourceAccessor
gcloud run services add-iam-policy-binding hdm-staging --region=$R \
  --member=serviceAccount:service-<專案編號>@gcp-sa-iap.iam.gserviceaccount.com --role=roles/run.invoker
```

個人 Gmail 帳號不屬於 GCP 組織時，Google 代管的 OAuth 用戶端會擋下登入（顯示 "You don't have access"），需改用自訂 OAuth：

1. Google Auth Platform 建立品牌（使用者類型：外部），把允許的帳號加為測試使用者。
2. 建立「網頁應用程式」OAuth 用戶端，已授權的重新導向 URI 填 `https://iap.googleapis.com/v1/oauth/clientIds/<CLIENT_ID>:handleRedirect`。
3. 用 `gcloud iap settings set` 套用（client secret 以 `read -rs` 輸入，不寫進檔案或歷史紀錄）：

```bash
read -rs CS
printf 'accessSettings:\n  oauthSettings:\n    clientId: %s\n    clientSecret: %s\n' "<CLIENT_ID>" "$CS" > /tmp/iap.yaml; unset CS
gcloud iap settings set /tmp/iap.yaml --resource-type=cloud-run --region=$R --service=hdm-staging
rm -f /tmp/iap.yaml
```

### 網站端的登入驗證

IAP 放行請求時，會附上一張由 Google 簽章的 JWT（標頭 `X-Goog-IAP-JWT-Assertion`）。網站用 Google 的公鑰驗證它，通過後才處理請求，並把 token 裡的 Email 記進異動紀錄。

| 檢查 | 值 | 擋下的情況 |
| --- | --- | --- |
| 簽章 | ES256，公鑰來自 `https://www.gstatic.com/iap/verify/public_key-jwk` | 自己偽造或竄改內容的 token |
| `iss` | `https://cloud.google.com/iap` | 不是 IAP 簽發的 token |
| `aud` | `/projects/<專案編號>/locations/<區域>/services/<服務名稱>` | 發給其他服務的 token（例如拿 staging 的 token 打 prod） |
| `exp` | 未過期（容許 30 秒誤差） | 舊 token 重複使用 |

- 不使用 `X-Goog-Authenticated-User-Email`：那只是一般文字標頭，沒有簽章可以驗證。
- 所有頁面預設都要登入，只有 `/healthz/*`（Cloud Run 探測不經過 IAP）和錯誤頁例外。
- `aud` 放在 `appsettings.Staging.json` / `appsettings.Production.json` 的 `Iap:Audience`，不是機密。**服務改名、換區域或換專案時要一起改**，否則所有頁面都會回 401。沒有設定時網站不會啟動，Cloud Run 會繼續使用上一個版本。
- 本機開發（`Development`）沒有 IAP，固定以 `developer@localhost` 的身分登入。

## 健康檢查與監控

### 健康檢查端點

| 路徑 | 檢查內容 | Cloud Run 用途 |
| --- | --- | --- |
| `/healthz/live` | 行程有回應（不查相依服務） | 存活探測：每 30 秒，連續 3 次失敗才重啟容器 |
| `/healthz/ready` | 資料庫可連線 | 啟動探測：每 3 秒，最多等約 60 秒；失敗的新版本不會接到流量 |

- 存活探測刻意不查資料庫：資料庫短暫斷線時重啟容器沒有幫助，只會讓情況更糟。
- Home Assistant 是選用的外部服務，不列入健康檢查；HA 斷線時網站仍正常運作。
- 探測由 Cloud Run 從內部直接打容器，不經過 IAP。探測設定寫在 CD 的 `gcloud run deploy` 參數中。

### 告警（Cloud Monitoring，通知寄到 Email）

| 告警 | 條件 |
| --- | --- |
| hdm-prod 5xx errors | 5 分鐘內 5xx 回應超過 3 次 |
| hdm-prod p95 latency > 3s | p95 延遲超過 3 秒持續 5 分鐘 |
| Cloud SQL CPU > 80% | 持續 10 分鐘 |
| Cloud SQL disk > 80% | 持續 5 分鐘 |
| Migration job failed | 任一 Migration Job 執行失敗 |

網站在 IAP 後面，外部 Uptime check 只會被導向登入頁，所以改用 Cloud Run 與 Cloud SQL 內建指標。另有專案預算告警（US$5），以及超過實付上限會自動停掉 Cloud SQL 的費用煞車（見 [cost-guard.md](cost-guard.md)）。

## 遇過的問題

| 現象 | 原因與解法 |
| --- | --- |
| Cloud Shell `docker push` 到 `*.pkg.dev` 出現 connection refused | 改用 Cloud Build 建置與推送 |
| `gcloud builds submit` 回 `PERMISSION_DENIED` | 專案沒有預設 Compute SA；建立 `hdm-builder` 並以 `--service-account` 指定 |
| IAP 已授權仍顯示 "You don't have access" | Gmail 帳號在組織外，改用自訂 OAuth 用戶端（見上） |
| CD 更新 Cloud Run Job 時 `artifactregistry.repositories.downloadArtifacts` denied | 部署者需要映像倉庫的讀取權限，在 `hdm` 倉庫上給 `hdm-deployer` `artifactregistry.reader` |
| CD 的 `gcloud builds submit` 回 "forbidden from accessing the bucket [<專案>_cloudbuild]" | 預設 bucket 會檢查擁有權，需要專案層級 `storage.buckets.list`；改用專用 bucket 並以 `--gcs-source-staging-dir` 指定，權限只給在該 bucket 上 |
| 經 IAP 登入後網站仍回 401 | 網站不接受 token。看 Cloud Run 日誌的「IAP token 驗證失敗」：`Audience validation failed` 代表 `Iap:Audience` 與服務不符；`No security keys` 代表抓不到 Google 公鑰 |
| 容器啟動出現 `/bin/sh^M` | Windows checkout 把 `.sh` 轉成 CRLF；`.gitattributes` 設 `*.sh text eol=lf` |

## 待辦

- 以 Terraform 管理上述資源
- 經 Tailscale 連回家中 Home Assistant（映像目前不含 Tailscale；實作時再加入並釘選版本）
