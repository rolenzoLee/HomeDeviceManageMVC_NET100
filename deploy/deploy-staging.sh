#!/bin/sh
# 建置並部署到 staging（在 Cloud Shell 的 repo 根目錄執行）：
#   sh deploy/deploy-staging.sh
# 流程：Cloud Build 建置 web + migrator 映像 → Cloud Run Job 套用 Migration → 部署 Cloud Run 服務。
# 一次性的 GCP 資源（Cloud SQL、Secret、服務帳戶、IAP）見 docs/deploy-gcp.md。
set -eu

P=home-device-manage
R=asia-east1
IMG=$R-docker.pkg.dev/$P/hdm
SQL=$P:$R:hdm-pg
RUN_SA=hdm-run-staging@$P.iam.gserviceaccount.com
BUILD_SA=projects/$P/serviceAccounts/hdm-builder@$P.iam.gserviceaccount.com
TAG=$(git rev-parse --short HEAD)

gcloud builds submit --project=$P --region=$R \
  --config=cloudbuild.yaml \
  --service-account=$BUILD_SA \
  --substitutions=_IMG=$IMG,_TAG=$TAG .

# 先 Migration 再換新版網站：新版程式碼一定看得到新的資料表結構
gcloud run jobs deploy hdm-migrate-staging --project=$P --region=$R \
  --image=$IMG/migrator:$TAG \
  --service-account=$RUN_SA \
  --set-cloudsql-instances=$SQL \
  --set-secrets=ConnectionStrings__Default=db-conn-staging:latest \
  --max-retries=0 --execute-now --wait

gcloud run deploy hdm-staging --project=$P --region=$R \
  --image=$IMG/web:$TAG \
  --service-account=$RUN_SA \
  --add-cloudsql-instances=$SQL \
  --set-secrets=ConnectionStrings__Default=db-conn-staging:latest \
  --set-env-vars=ASPNETCORE_ENVIRONMENT=Staging,Features__AllowSwitchControl=false \
  --memory=512Mi --cpu=1 --min-instances=0 --max-instances=1 \
  --startup-probe=httpGet.path=/healthz/ready,periodSeconds=3,timeoutSeconds=3,failureThreshold=20 \
  --liveness-probe=httpGet.path=/healthz/live,periodSeconds=30,timeoutSeconds=3,failureThreshold=3 \
  --no-allow-unauthenticated

gcloud run services describe hdm-staging --project=$P --region=$R --format="value(status.url)"
