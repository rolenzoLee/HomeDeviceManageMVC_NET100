# 費用自動煞車（Cost guard）

GCP 的預算（Budget）只會**寄信通知**，不會停止花費。抵免額用完或到期後，資源會繼續跑、繼續扣卡。
這個服務把「通知」變成「動作」：本月**實付金額**（抵免額折抵後）達到上限時，自動停止 Cloud SQL。

## 架構

```
Cloud Billing 預算 hdm-cost-guard（只算實付，一天通知數次）
        │ 發佈 JSON（costAmount、budgetAmount…）
        ▼
Pub/Sub topic billing-budget-alerts
        │ push 訂閱 hdm-cost-guard-push（附 OIDC 身分權杖）
        ▼
Cloud Run 服務 hdm-cost-guard（Python，需驗證才能呼叫）
        │ costAmount ≥ budgetAmount × TRIGGER_RATIO ？
        ▼
Cloud SQL Admin API：hdm-pg 的 activationPolicy 改成 NEVER（停止）
```

## 設計決定

| 決定 | 原因 |
| --- | --- |
| 預算只算「實付」（`--credit-types-treatment=include-all-credits`，即扣掉抵免額後的金額） | 抵免額還在時實付是 0，不會誤觸；抵免額用完才開始累積 |
| 只停 Cloud SQL | 它是唯一 24 小時計費的資源；Cloud Run 縮到 0 時不收費 |
| 不自動解除帳單連結 | 解除後所有服務停擺、資源可能被刪除，這種決定交給人 |
| 冪等：實例已停止就不呼叫 API | 預算一天會重複通知好幾次 |
| 壞訊息回 2xx、API 失敗回 5xx | 壞訊息重送也不會變好；API 暫時失敗則讓 Pub/Sub 退避重試 |
| 預設 `DRY_RUN=true` | 先演練確認只寫 log，再改成真的動作 |
| 自訂角色 `hdmCostGuard`（只有 `cloudsql.instances.get/update`） | 最小權限；比內建 `cloudsql.editor` 小很多 |
| push 訂閱用專屬服務帳戶 `hdm-cost-guard-push` 呼叫 | 服務不對外公開，只有 Pub/Sub 能叫它 |
| 用 Cloud Run 服務 + push 訂閱，不用 Cloud Functions | 沿用現有 Cloud Build → Artifact Registry → Cloud Run 流程與權限，不需要 Eventarc |

## 設定

在 Cloud Shell 的 repo 根目錄執行（可重複執行）：

```sh
sh deploy/setup-cost-guard.sh                  # 先用 dry-run
AMOUNT=150 DRY_RUN=false sh deploy/setup-cost-guard.sh   # 演練通過後改成真的動作
```

`AMOUNT` 是每月實付上限，幣別跟帳單帳戶相同。

> 目前線上是 `DRY_RUN=false`（真的會停機）。重跑腳本時要帶 `DRY_RUN=false`，否則會切回 dry-run。

| 環境變數 | 用途 | 預設 |
| --- | --- | --- |
| `GCP_PROJECT` | Cloud SQL 所在專案 | （必填） |
| `SQL_INSTANCES` | 要停的實例，逗號分隔 | （必填） |
| `BUDGET_DISPLAY_NAME` | 只處理這個名稱的預算 | 不過濾 |
| `TRIGGER_RATIO` | 實付達預算的幾倍就煞車 | `1.0` |
| `DRY_RUN` | `false` 才會真的停機 | `true` |

## 演練

用假的預算訊息觸發（真的預算通知之後會再送正確金額，不受影響）：

```sh
gcloud pubsub topics publish billing-budget-alerts --project=home-device-manage \
  --message='{"budgetDisplayName":"hdm-cost-guard","costAmount":999,"budgetAmount":150,"currencyCode":"TWD"}'

# 看服務的判斷結果（ALERT 等級代表觸發煞車）
gcloud logging read 'resource.type="cloud_run_revision" AND resource.labels.service_name="hdm-cost-guard"' \
  --project=home-device-manage --freshness=10m --limit=5 --format='value(jsonPayload.message,jsonPayload.results)'

# DRY_RUN=false 時確認實例狀態
gcloud sql instances describe hdm-pg --project=home-device-manage --format='value(settings.activationPolicy,state)'
```

## 演練紀錄（2026-12-24）

| 演練 | 結果 |
| --- | --- |
| dry-run：假訊息實付 NT$12 | INFO「未達門檻」，沒有呼叫 API |
| dry-run：假訊息實付 NT$999 | ALERT「已達門檻」，結果 `hdm-pg=dry-run`，實例仍 RUNNABLE |
| 真停機：假訊息實付 NT$999 | 發佈後約 3 秒服務送出停機（`hdm-pg=stopping`）；約 50 秒實例停止完成 |
| 恢復 | `--activation-policy=ALWAYS` 約 3 分鐘回到 RUNNABLE；資料庫總共中斷約 4 分鐘，prod `/healthz/ready` 恢復 Healthy |

## 觸發後恢復

```sh
gcloud sql instances patch hdm-pg --project=home-device-manage --activation-policy=ALWAYS
```

恢復前先確認費用來源，否則下一次預算通知會再把它停掉（下個月預算歸零後才會停止觸發）。

## 限制

- 帳單資料會延遲數小時，實際花費可能略超過上限。
- Cloud SQL 停止後**儲存空間仍會計費**（金額很小）；要完全不花錢需刪除實例或解除帳單連結。
- 網站在 Cloud SQL 停止期間會連不到資料庫（`/healthz/ready` 會失敗）。
- 這個服務本身的用量（每天數次請求、Pub/Sub 訊息）在免費額度內。
