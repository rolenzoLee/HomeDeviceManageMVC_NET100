# 部署到 Google Cloud（staging）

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
| 存取控制 | IAP + 自訂 OAuth 用戶端，只授權指定帳號 | 網站尚無登入功能，先擋在 Google 帳號後面 |
| 權限 | 建置與執行各用專屬服務帳戶（`hdm-builder`、`hdm-run-staging`），只給需要的角色 | 最小權限 |
| 成本 | `db-f1-micro`、`--edition=ENTERPRISE`、Cloud Run `min-instances=0` | 試用額度內可負擔；PG16 以上不指定 edition 會預設昂貴的 Enterprise Plus |

## 日常部署

在 Cloud Shell：

```bash
git clone https://github.com/rolenzoLee/HomeDeviceManageMVC_NET100 hdm && cd hdm
sh deploy/deploy-staging.sh
```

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

## 遇過的問題

| 現象 | 原因與解法 |
| --- | --- |
| Cloud Shell `docker push` 到 `*.pkg.dev` 出現 connection refused | 改用 Cloud Build 建置與推送 |
| `gcloud builds submit` 回 `PERMISSION_DENIED` | 專案沒有預設 Compute SA；建立 `hdm-builder` 並以 `--service-account` 指定 |
| IAP 已授權仍顯示 "You don't have access" | Gmail 帳號在組織外，改用自訂 OAuth 用戶端（見上） |
| 容器啟動出現 `/bin/sh^M` | Windows checkout 把 `.sh` 轉成 CRLF；`.gitattributes` 設 `*.sh text eol=lf` |

## 待辦

- prod 環境（`hdm-prod`、`db-conn-prod` 已建立）
- GitHub Actions 自動部署（Workload Identity Federation，免金鑰）
- 以 Terraform 管理上述資源
- 經 Tailscale 連回家中 Home Assistant（`deploy/start.sh` 已預留，設定 `TS_AUTHKEY` 才啟用）
