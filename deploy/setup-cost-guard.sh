#!/bin/sh
# 建立「費用自動煞車」（在 Cloud Shell 的 repo 根目錄執行，可重複執行）：
#   sh deploy/setup-cost-guard.sh            # 預設 DRY_RUN=true，只寫 log 不停機
#   DRY_RUN=false sh deploy/setup-cost-guard.sh
# 流程：預算（實付金額）→ Pub/Sub topic → push 訂閱（OIDC）→ Cloud Run 服務 hdm-cost-guard → 停 Cloud SQL
# 說明見 docs/cost-guard.md。
set -eu

P=home-device-manage
PN=316563436675
R=asia-east1
BA=01BAE9-BEC7F2-40F548
IMG=$R-docker.pkg.dev/$P/hdm
BUILD_SA=projects/$P/serviceAccounts/hdm-builder@$P.iam.gserviceaccount.com
TOPIC=billing-budget-alerts
SUB=hdm-cost-guard-push
SVC=hdm-cost-guard
BUDGET_NAME=hdm-cost-guard
AMOUNT=${AMOUNT:-150}            # 每月實付上限，幣別跟帳單帳戶一樣
DRY_RUN=${DRY_RUN:-true}
RUN_SA=hdm-cost-guard@$P.iam.gserviceaccount.com
PUSH_SA=hdm-cost-guard-push@$P.iam.gserviceaccount.com
TAG=$(git rev-parse --short HEAD)

echo "== 1/7 啟用 API"
gcloud services enable pubsub.googleapis.com billingbudgets.googleapis.com \
  sqladmin.googleapis.com run.googleapis.com cloudbuild.googleapis.com --project=$P

echo "== 2/7 服務帳戶與最小權限角色"
for sa in hdm-cost-guard hdm-cost-guard-push; do
  gcloud iam service-accounts describe $sa@$P.iam.gserviceaccount.com --project=$P >/dev/null 2>&1 ||
    gcloud iam service-accounts create $sa --project=$P --display-name="$sa"
done
# 只給「讀取 / 修改 Cloud SQL 實例」兩個權限，比 cloudsql.editor 小很多
gcloud iam roles describe hdmCostGuard --project=$P >/dev/null 2>&1 ||
  gcloud iam roles create hdmCostGuard --project=$P --title="HDM cost guard" \
    --description="Stop Cloud SQL instances when the budget is exceeded" \
    --permissions=cloudsql.instances.get,cloudsql.instances.update --stage=GA
gcloud projects add-iam-policy-binding $P --member=serviceAccount:$RUN_SA \
  --role=projects/$P/roles/hdmCostGuard --condition=None >/dev/null

echo "== 3/7 建置映像（Cloud Build）"
gcloud builds submit ops/cost-guard --project=$P --region=$R \
  --config=ops/cost-guard/cloudbuild.yaml \
  --service-account=$BUILD_SA \
  --gcs-source-staging-dir=gs://$P-cd-source/source \
  --substitutions=_IMG=$IMG,_TAG=$TAG

echo "== 4/7 部署 Cloud Run 服務（需驗證才能呼叫）"
gcloud run deploy $SVC --project=$P --region=$R \
  --image=$IMG/cost-guard:$TAG \
  --service-account=$RUN_SA \
  --set-env-vars=GCP_PROJECT=$P,SQL_INSTANCES=hdm-pg,BUDGET_DISPLAY_NAME=$BUDGET_NAME,DRY_RUN=$DRY_RUN \
  --memory=256Mi --cpu=1 --min-instances=0 --max-instances=1 --concurrency=1 \
  --no-allow-unauthenticated
gcloud run services add-iam-policy-binding $SVC --project=$P --region=$R \
  --member=serviceAccount:$PUSH_SA --role=roles/run.invoker >/dev/null
URL=$(gcloud run services describe $SVC --project=$P --region=$R --format='value(status.url)')

echo "== 5/7 Pub/Sub topic 與 push 訂閱"
gcloud pubsub topics describe $TOPIC --project=$P >/dev/null 2>&1 ||
  gcloud pubsub topics create $TOPIC --project=$P
# 讓 Cloud Billing 預算可以發佈到這個 topic
gcloud pubsub topics add-iam-policy-binding $TOPIC --project=$P \
  --member=serviceAccount:billing-budget-alert@system.gserviceaccount.com \
  --role=roles/pubsub.publisher >/dev/null
if gcloud pubsub subscriptions describe $SUB --project=$P >/dev/null 2>&1; then
  gcloud pubsub subscriptions update $SUB --project=$P \
    --push-endpoint=$URL --push-auth-service-account=$PUSH_SA
else
  gcloud pubsub subscriptions create $SUB --project=$P --topic=$TOPIC \
    --push-endpoint=$URL --push-auth-service-account=$PUSH_SA \
    --ack-deadline=60 --min-retry-delay=10s --max-retry-delay=600s \
    --message-retention-duration=1d
fi

echo "== 6/7 預算：只算抵免額折抵後的實付金額"
CUR=$(gcloud billing accounts describe $BA --format='value(currencyCode)')
BUDGET=$(gcloud billing budgets list --billing-account=$BA --billing-project=$P \
  --filter="displayName=$BUDGET_NAME" --format='value(name)')
if [ -z "$BUDGET" ]; then
  gcloud billing budgets create --billing-account=$BA --billing-project=$P --display-name=$BUDGET_NAME \
    --budget-amount=$AMOUNT$CUR --filter-projects=projects/$PN \
    --credit-types-treatment=include-all-credits \
    --threshold-rule=percent=0.5 --threshold-rule=percent=1.0 \
    --notifications-rule-pubsub-topic=projects/$P/topics/$TOPIC
else
  gcloud billing budgets update $BUDGET --billing-account=$BA --billing-project=$P \
    --budget-amount=$AMOUNT$CUR \
    --notifications-rule-pubsub-topic=projects/$P/topics/$TOPIC
fi

echo "== 7/7 完成"
echo "服務：$URL（DRY_RUN=$DRY_RUN，門檻 $AMOUNT $CUR / 月）"
[ "$DRY_RUN" = false ] || echo "注意：目前是 dry-run，只寫 log 不會停機；要真的動作請帶 DRY_RUN=false 重跑"
echo "演練：見 docs/cost-guard.md 的「演練」一節"
